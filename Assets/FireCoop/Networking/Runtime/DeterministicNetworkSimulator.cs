using System;
using FireCoop.Core.Networking;

namespace FireCoop.Networking
{
    public readonly struct NetworkSimulationSettings
    {
        private const int MaximumDelayTicks = 1000000;

        public int OneWayDelayTicks { get; }
        public int JitterTicks { get; }
        public ushort PacketLossPermille { get; }
        public ushort DuplicationPermille { get; }
        public ushort ReorderPermille { get; }

        public NetworkSimulationSettings(
            int oneWayDelayTicks,
            int jitterTicks,
            ushort packetLossPermille,
            ushort duplicationPermille,
            ushort reorderPermille)
        {
            OneWayDelayTicks = Math.Max(0, Math.Min(MaximumDelayTicks, oneWayDelayTicks));
            JitterTicks = Math.Max(0, Math.Min(MaximumDelayTicks, jitterTicks));
            PacketLossPermille = ClampPermille(packetLossPermille);
            DuplicationPermille = ClampPermille(duplicationPermille);
            ReorderPermille = ClampPermille(reorderPermille);
        }

        private static ushort ClampPermille(ushort value)
        {
            return value > 1000 ? (ushort)1000 : value;
        }
    }

    public readonly struct NetworkSimulatorCounters
    {
        public ulong Scheduled { get; }
        public ulong Delivered { get; }
        public ulong Dropped { get; }
        public ulong Duplicated { get; }
        public ulong Reordered { get; }
        public ulong ReliableRetries { get; }
        public ulong QueueOverflows { get; }
        public ulong ScheduledBytes { get; }
        public ulong DeliveredBytes { get; }

        public NetworkSimulatorCounters(
            ulong scheduled,
            ulong delivered,
            ulong dropped,
            ulong duplicated,
            ulong reordered,
            ulong reliableRetries,
            ulong queueOverflows,
            ulong scheduledBytes,
            ulong deliveredBytes)
        {
            Scheduled = scheduled;
            Delivered = delivered;
            Dropped = dropped;
            Duplicated = duplicated;
            Reordered = reordered;
            ReliableRetries = reliableRetries;
            QueueOverflows = queueOverflows;
            ScheduledBytes = scheduledBytes;
            DeliveredBytes = deliveredBytes;
        }
    }

    /// <summary>
    /// Fixed-capacity packet impairment simulator. Packet storage is allocated once at construction;
    /// scheduling and delivery perform no managed allocations.
    /// </summary>
    public sealed class DeterministicNetworkSimulator
    {
        private struct PacketSlot
        {
            public bool Occupied;
            public uint DeliveryTick;
            public NetworkPacketHeader Header;
            public NetworkPacketKind Kind;
            public NetworkDelivery Delivery;
            public ulong SourcePeerId;
            public ulong DestinationPeerId;
            public byte[] Buffer;
            public int Length;
        }

        private readonly PacketSlot[] slots;
        private readonly int maximumPacketBytes;
        private NetworkSimulationSettings settings;
        private uint randomState;
        private int searchStart;
        private int pendingCount;
        private ulong scheduled;
        private ulong delivered;
        private ulong dropped;
        private ulong duplicated;
        private ulong reordered;
        private ulong reliableRetries;
        private ulong queueOverflows;
        private ulong scheduledBytes;
        private ulong deliveredBytes;

        public int Capacity => slots.Length;
        public int PendingCount => pendingCount;
        public int MaximumPacketBytes => maximumPacketBytes;
        public NetworkSimulationSettings Settings => settings;

        public NetworkSimulatorCounters Counters => new NetworkSimulatorCounters(
            scheduled,
            delivered,
            dropped,
            duplicated,
            reordered,
            reliableRetries,
            queueOverflows,
            scheduledBytes,
            deliveredBytes);

        public DeterministicNetworkSimulator(
            int seed,
            in NetworkSimulationSettings settings,
            int capacity = 1024,
            int maximumPacketBytes = 8192)
        {
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity));
            }

            if (maximumPacketBytes <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maximumPacketBytes));
            }

            this.settings = settings;
            this.maximumPacketBytes = maximumPacketBytes;
            randomState = unchecked((uint)seed);
            if (randomState == 0U)
            {
                randomState = 0x9E3779B9U;
            }

            slots = new PacketSlot[capacity];
            for (var i = 0; i < slots.Length; i++)
            {
                slots[i].Buffer = new byte[maximumPacketBytes];
            }
        }

        public void Configure(in NetworkSimulationSettings value)
        {
            settings = value;
        }

        public bool TrySchedule(in NetworkPacket packet, uint currentTick)
        {
            if (!packet.HasValidPayload || packet.Length > maximumPacketBytes)
            {
                dropped++;
                return false;
            }

            var loss = Roll(settings.PacketLossPermille);
            if (loss && packet.Delivery != NetworkDelivery.ReliableOrdered)
            {
                dropped++;
                return true;
            }

            var delay = CalculateDelayTicks();
            if (loss)
            {
                // Reliable traffic models a transport retry instead of silently violating reliability.
                delay += Math.Max(1, settings.OneWayDelayTicks + settings.JitterTicks);
                reliableRetries++;
            }

            var isReordered =
                packet.Delivery != NetworkDelivery.ReliableOrdered &&
                Roll(settings.ReorderPermille);
            if (isReordered)
            {
                delay += Math.Max(1, settings.JitterTicks + 1);
                reordered++;
            }

            var deliveryTick = unchecked(currentTick + (uint)delay);
            if (packet.Delivery == NetworkDelivery.ReliableOrdered)
            {
                deliveryTick = ApplyReliableOrdering(packet.SourcePeerId, packet.DestinationPeerId, deliveryTick);
            }

            if (!TryStore(packet, deliveryTick))
            {
                queueOverflows++;
                dropped++;
                return false;
            }

            if (packet.Delivery != NetworkDelivery.ReliableOrdered && Roll(settings.DuplicationPermille))
            {
                var duplicateTick = unchecked(deliveryTick + 1U);
                if (TryStore(packet, duplicateTick))
                {
                    duplicated++;
                }
                else
                {
                    queueOverflows++;
                }
            }

            return true;
        }

        /// <summary>
        /// Restores a reliable packet after the simulator released it but the concrete transport
        /// applied transient backpressure. Later packets in the same reliable stream are shifted
        /// together so retrying the head cannot reorder the stream.
        /// </summary>
        public bool TryRetryReliable(in NetworkPacket packet, uint currentTick)
        {
            if (packet.Delivery != NetworkDelivery.ReliableOrdered ||
                !packet.HasValidPayload ||
                packet.Length > maximumPacketBytes)
            {
                return false;
            }

            var retryTick = unchecked(currentTick + 1U);
            var hasLaterPacket = false;
            var earliestLaterTick = 0U;
            for (var i = 0; i < slots.Length; i++)
            {
                ref var slot = ref slots[i];
                if (!IsSameReliableStream(in slot, in packet))
                {
                    continue;
                }

                if (!hasLaterPacket || IsNewerTick(earliestLaterTick, slot.DeliveryTick))
                {
                    earliestLaterTick = slot.DeliveryTick;
                    hasLaterPacket = true;
                }
            }

            if (hasLaterPacket && IsTickDue(retryTick, earliestLaterTick))
            {
                var shift = unchecked(retryTick - earliestLaterTick + 1U);
                for (var i = 0; i < slots.Length; i++)
                {
                    ref var slot = ref slots[i];
                    if (IsSameReliableStream(in slot, in packet))
                    {
                        slot.DeliveryTick = unchecked(slot.DeliveryTick + shift);
                    }
                }
            }

            if (!TryStore(packet, retryTick))
            {
                queueOverflows++;
                return false;
            }

            reliableRetries++;
            return true;
        }

        /// <summary>
        /// Returns one due packet for a peer. The returned payload is owned by the simulator and must
        /// be consumed before another scheduling call can reuse the slot.
        /// </summary>
        public bool TryDequeue(uint currentTick, ulong destinationPeerId, out NetworkPacket packet)
        {
            var selectedIndex = -1;
            var selectedTick = 0U;
            for (var i = 0; i < slots.Length; i++)
            {
                ref var slot = ref slots[i];
                if (!slot.Occupied ||
                    slot.DestinationPeerId != destinationPeerId ||
                    !IsTickDue(currentTick, slot.DeliveryTick))
                {
                    continue;
                }

                if (selectedIndex < 0 || IsNewerTick(selectedTick, slot.DeliveryTick))
                {
                    selectedIndex = i;
                    selectedTick = slot.DeliveryTick;
                }
            }

            return TryRelease(selectedIndex, out packet);
        }

        public bool TryDequeueNext(uint currentTick, ulong sourcePeerId, out NetworkPacket packet)
        {
            var selectedIndex = -1;
            var selectedTick = 0U;
            for (var i = 0; i < slots.Length; i++)
            {
                ref var slot = ref slots[i];
                if (!slot.Occupied ||
                    slot.SourcePeerId != sourcePeerId ||
                    !IsTickDue(currentTick, slot.DeliveryTick))
                {
                    continue;
                }

                if (selectedIndex < 0 || IsNewerTick(selectedTick, slot.DeliveryTick))
                {
                    selectedIndex = i;
                    selectedTick = slot.DeliveryTick;
                }
            }

            return TryRelease(selectedIndex, out packet);
        }

        private bool TryRelease(int selectedIndex, out NetworkPacket packet)
        {
            if (selectedIndex < 0)
            {
                packet = default;
                return false;
            }

            ref var selected = ref slots[selectedIndex];
            packet = new NetworkPacket(
                selected.Header,
                selected.Kind,
                selected.Delivery,
                selected.SourcePeerId,
                selected.DestinationPeerId,
                selected.Buffer,
                0,
                selected.Length);
            selected.Occupied = false;
            pendingCount--;
            delivered++;
            deliveredBytes += unchecked((ulong)selected.Length);
            searchStart = selectedIndex;
            return true;
        }

        public int DiscardPeer(ulong peerId)
        {
            var discarded = 0;
            for (var i = 0; i < slots.Length; i++)
            {
                ref var slot = ref slots[i];
                if (!slot.Occupied ||
                    (slot.SourcePeerId != peerId && slot.DestinationPeerId != peerId))
                {
                    continue;
                }

                slot.Occupied = false;
                discarded++;
            }

            pendingCount -= discarded;
            dropped += unchecked((ulong)discarded);
            return discarded;
        }

        public void Reset(int seed)
        {
            for (var i = 0; i < slots.Length; i++)
            {
                slots[i].Occupied = false;
            }

            randomState = unchecked((uint)seed);
            if (randomState == 0U)
            {
                randomState = 0x9E3779B9U;
            }

            searchStart = 0;
            pendingCount = 0;
            scheduled = 0UL;
            delivered = 0UL;
            dropped = 0UL;
            duplicated = 0UL;
            reordered = 0UL;
            reliableRetries = 0UL;
            queueOverflows = 0UL;
            scheduledBytes = 0UL;
            deliveredBytes = 0UL;
        }

        private bool TryStore(in NetworkPacket packet, uint deliveryTick)
        {
            var index = FindFreeSlot();
            if (index < 0)
            {
                return false;
            }

            ref var slot = ref slots[index];
            Buffer.BlockCopy(packet.Buffer, packet.Offset, slot.Buffer, 0, packet.Length);
            slot.Header = packet.Header;
            slot.Kind = packet.Kind;
            slot.Delivery = packet.Delivery;
            slot.SourcePeerId = packet.SourcePeerId;
            slot.DestinationPeerId = packet.DestinationPeerId;
            slot.Length = packet.Length;
            slot.DeliveryTick = deliveryTick;
            slot.Occupied = true;
            pendingCount++;
            scheduled++;
            scheduledBytes += unchecked((ulong)packet.Length);
            searchStart = index + 1;
            if (searchStart == slots.Length)
            {
                searchStart = 0;
            }

            return true;
        }

        private static bool IsSameReliableStream(
            in PacketSlot slot,
            in NetworkPacket packet)
        {
            return slot.Occupied &&
                   slot.Delivery == NetworkDelivery.ReliableOrdered &&
                   slot.SourcePeerId == packet.SourcePeerId &&
                   slot.DestinationPeerId == packet.DestinationPeerId;
        }

        private int FindFreeSlot()
        {
            for (var offset = 0; offset < slots.Length; offset++)
            {
                var index = searchStart + offset;
                if (index >= slots.Length)
                {
                    index -= slots.Length;
                }

                if (!slots[index].Occupied)
                {
                    return index;
                }
            }

            return -1;
        }

        private uint ApplyReliableOrdering(ulong sourcePeerId, ulong destinationPeerId, uint deliveryTick)
        {
            var latestTick = deliveryTick;
            var found = false;
            for (var i = 0; i < slots.Length; i++)
            {
                ref var slot = ref slots[i];
                if (!slot.Occupied ||
                    slot.Delivery != NetworkDelivery.ReliableOrdered ||
                    slot.SourcePeerId != sourcePeerId ||
                    slot.DestinationPeerId != destinationPeerId)
                {
                    continue;
                }

                if (!found || IsNewerTick(slot.DeliveryTick, latestTick))
                {
                    latestTick = slot.DeliveryTick;
                    found = true;
                }
            }

            return found && !IsNewerTick(deliveryTick, latestTick)
                ? unchecked(latestTick + 1U)
                : deliveryTick;
        }

        private int CalculateDelayTicks()
        {
            var jitter = settings.JitterTicks;
            if (jitter == 0)
            {
                return settings.OneWayDelayTicks;
            }

            var width = (jitter * 2) + 1;
            var offset = (int)(NextRandom() % unchecked((uint)width)) - jitter;
            return Math.Max(0, settings.OneWayDelayTicks + offset);
        }

        private bool Roll(ushort thresholdPermille)
        {
            return thresholdPermille != 0 && NextRandom() % 1000U < thresholdPermille;
        }

        private uint NextRandom()
        {
            var value = randomState;
            value ^= value << 13;
            value ^= value >> 17;
            value ^= value << 5;
            randomState = value;
            return value;
        }

        private static bool IsTickDue(uint currentTick, uint deliveryTick)
        {
            return unchecked(currentTick - deliveryTick) < 0x80000000U;
        }

        private static bool IsNewerTick(uint candidate, uint baseline)
        {
            return candidate != baseline && unchecked(candidate - baseline) < 0x80000000U;
        }
    }
}
