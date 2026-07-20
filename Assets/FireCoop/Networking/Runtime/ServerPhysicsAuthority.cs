using System;
using FireCoop.Core.Networking;
using FireCoop.Core.Physics;
using FireCoop.Physics;
using UnityEngine;

namespace FireCoop.Networking
{
    [DefaultExecutionOrder(-9000)]
    [DisallowMultipleComponent]
    public sealed class ServerPhysicsAuthority : MonoBehaviour,
        IPhysicsAuthority,
        IPhysicsTickable,
        ICommandValidationContextProvider
    {
        private const int MaximumPendingCommandsPerCharacter = 64;

        private sealed class CharacterSlot
        {
            public readonly CharacterPhysicsCommand[] PendingCommands =
                new CharacterPhysicsCommand[MaximumPendingCommandsPerCharacter];

            public CharacterPhysicsFacade Facade;
            public uint LastAcceptedSequence;
            public uint LastAcceptedClientTick;
            public bool HasAcceptedSequence;
            public int PendingCount;
        }

        [SerializeField]
        private PhysicsTickCoordinator tickCoordinator;

        [SerializeField]
        private MonoBehaviour diagnosticsSinkSource;

        [SerializeField, Min(1)]
        private int maximumCharacters = 8;

        [SerializeField]
        private int stableRegistrationId = 50;

        [SerializeField]
        private bool isServer;

        private CharacterSlot[] characterSlots = Array.Empty<CharacterSlot>();
        private IServerCommandValidator commandValidator;
        private IPhysicsDiagnosticsSink diagnosticsSink;
        private ulong sessionEpoch;
        private uint maximumCommandAgeTicks = 18U;
        private uint maximumFutureTicks = 3U;
        private uint minimumTicksBetweenCommands;
        private int characterCount;
        private bool registered;

        public bool HasSimulationAuthority =>
            isServer &&
            tickCoordinator != null &&
            tickCoordinator.HasSimulationAuthority;
        public uint SimulationTick => tickCoordinator != null
            ? tickCoordinator.SimulationTick
            : 0U;
        public int TickOrder => 50;
        public int CharacterCount => characterCount;
        public int PendingCommandCount { get; private set; }
        public int AcceptedCommandCount { get; private set; }
        public int RejectedCommandCount { get; private set; }
        public int AppliedCommandCount { get; private set; }
        public int AuthorityViolationCount { get; private set; }

        private void Awake()
        {
            tickCoordinator ??= PhysicsTickCoordinator.Instance;
            diagnosticsSink = diagnosticsSinkSource as IPhysicsDiagnosticsSink;
            EnsureCapacity();
        }

        private void OnEnable()
        {
            tickCoordinator ??= PhysicsTickCoordinator.Instance;
            RegisterWithCoordinator();
        }

        private void OnDisable()
        {
            if (HasSimulationAuthority)
            {
                CleanupAllCharacters();
            }

            if (registered && tickCoordinator != null)
            {
                tickCoordinator.Unregister(this);
            }

            registered = false;
            ClearPendingCommands();
        }

        public void Configure(
            PhysicsTickCoordinator coordinator,
            IServerCommandValidator validator,
            IPhysicsDiagnosticsSink sink,
            ulong activeSessionEpoch,
            bool serverRole,
            int characterCapacity = 8,
            uint commandAgeTicks = 18U,
            uint futureTicks = 3U,
            uint commandSpacingTicks = 0U,
            int registrationId = 50)
        {
            if (registered && tickCoordinator != null)
            {
                tickCoordinator.Unregister(this);
                registered = false;
            }

            CleanupAllCharacters();
            tickCoordinator = coordinator;
            commandValidator = validator;
            diagnosticsSink = sink;
            diagnosticsSinkSource = sink as MonoBehaviour;
            sessionEpoch = activeSessionEpoch;
            isServer = serverRole;
            maximumCharacters = Mathf.Max(1, characterCapacity);
            maximumCommandAgeTicks = commandAgeTicks;
            maximumFutureTicks = futureTicks;
            minimumTicksBetweenCommands = commandSpacingTicks;
            stableRegistrationId = registrationId;
            characterSlots = new CharacterSlot[maximumCharacters];
            characterCount = 0;
            ResetCounters();
            if (isActiveAndEnabled)
            {
                RegisterWithCoordinator();
            }
        }

        public bool TryRegisterCharacter(CharacterPhysicsFacade facade)
        {
            if (facade == null ||
                !facade.IsConfigured ||
                !ReferenceEquals(facade.Authority, this) ||
                facade.CharacterId.SessionEpoch != sessionEpoch ||
                characterCount >= characterSlots.Length ||
                FindSlotIndex(facade.CharacterId) >= 0)
            {
                return false;
            }

            var slot = new CharacterSlot
            {
                Facade = facade,
            };
            var insertionIndex = characterCount;
            while (insertionIndex > 0 &&
                   CompareIds(
                       slot.Facade.CharacterId,
                       characterSlots[insertionIndex - 1].Facade.CharacterId) < 0)
            {
                characterSlots[insertionIndex] = characterSlots[insertionIndex - 1];
                insertionIndex--;
            }

            characterSlots[insertionIndex] = slot;
            characterCount++;
            return true;
        }

        public bool UnregisterCharacter(in NetworkObjectId characterId, bool cleanup = true)
        {
            var index = FindSlotIndex(characterId);
            if (index < 0)
            {
                return false;
            }

            var slot = characterSlots[index];
            if (cleanup && HasSimulationAuthority && slot.Facade != null)
            {
                slot.Facade.TryCleanupDisconnectedPeer(slot.Facade.OwnerPeerId);
            }

            PendingCommandCount -= slot.PendingCount;
            for (var i = index; i < characterCount - 1; i++)
            {
                characterSlots[i] = characterSlots[i + 1];
            }

            characterCount--;
            characterSlots[characterCount] = null;
            return true;
        }

        public bool TryEnqueueCommand(
            ulong sourcePeerId,
            in CharacterPhysicsCommand command,
            out CommandValidationFailure failure)
        {
            failure = CommandValidationFailure.None;
            if (!HasSimulationAuthority)
            {
                AuthorityViolationCount++;
                failure = CommandValidationFailure.OwnerMismatch;
                ReportAuthorityViolation(command.CharacterId);
                return false;
            }

            var slotIndex = FindSlotIndex(command.CharacterId);
            if (slotIndex < 0)
            {
                RejectedCommandCount++;
                failure = CommandValidationFailure.UnknownCharacter;
                return false;
            }

            var slot = characterSlots[slotIndex];
            if (slot.PendingCount >= slot.PendingCommands.Length)
            {
                RejectedCommandCount++;
                failure = CommandValidationFailure.RateExceeded;
                return false;
            }

            var context = new CommandValidationContext(
                sessionEpoch,
                sourcePeerId,
                slot.Facade.OwnerPeerId,
                slot.Facade.CharacterId,
                SimulationTick,
                slot.LastAcceptedSequence,
                slot.HasAcceptedSequence,
                maximumCommandAgeTicks,
                maximumFutureTicks,
                minimumTicksBetweenCommands,
                slot.LastAcceptedClientTick);

            if (commandValidator == null)
            {
                RejectedCommandCount++;
                failure = CommandValidationFailure.Malformed;
                return false;
            }

            if (!commandValidator.TryValidate(
                    in command,
                    in context,
                    out var sanitized,
                    out failure))
            {
                RejectedCommandCount++;
                return false;
            }

            slot.PendingCommands[slot.PendingCount++] = sanitized;
            slot.LastAcceptedSequence = sanitized.Sequence;
            slot.LastAcceptedClientTick = sanitized.ClientTick;
            slot.HasAcceptedSequence = true;
            PendingCommandCount++;
            AcceptedCommandCount++;
            return true;
        }

        public bool TryCreateContext(
            in CharacterPhysicsCommand command,
            ulong sourcePeerId,
            uint serverTick,
            out CommandValidationContext context)
        {
            context = default;
            if (!HasSimulationAuthority || sourcePeerId == 0UL)
            {
                return false;
            }

            var slotIndex = FindSlotIndex(command.CharacterId);
            if (slotIndex < 0)
            {
                return false;
            }

            var slot = characterSlots[slotIndex];
            context = new CommandValidationContext(
                sessionEpoch,
                sourcePeerId,
                slot.Facade.OwnerPeerId,
                slot.Facade.CharacterId,
                serverTick,
                slot.LastAcceptedSequence,
                slot.HasAcceptedSequence,
                maximumCommandAgeTicks,
                maximumFutureTicks,
                minimumTicksBetweenCommands,
                slot.LastAcceptedClientTick);
            return true;
        }

        public void NotifyCommandAccepted(
            in CharacterPhysicsCommand command,
            ulong sourcePeerId)
        {
            // The bridge performs the first validation pass. TryEnqueueCommand immediately
            // performs the authoritative pass and is the only place that commits sequence state.
        }

        public bool DisconnectPeer(ulong peerId)
        {
            if (peerId == 0UL || !HasSimulationAuthority)
            {
                return false;
            }

            var success = true;
            for (var i = characterCount - 1; i >= 0; i--)
            {
                var slot = characterSlots[i];
                if (slot.Facade == null || slot.Facade.OwnerPeerId != peerId)
                {
                    continue;
                }

                var cleaned = slot.Facade.TryCleanupDisconnectedPeer(peerId);
                success &= cleaned;
                if (cleaned)
                {
                    UnregisterCharacter(slot.Facade.CharacterId, false);
                }
            }

            return success;
        }

        public void PhysicsTick(in PhysicsTickContext context)
        {
            if (!isServer || !context.HasSimulationAuthority)
            {
                if (PendingCommandCount > 0)
                {
                    AuthorityViolationCount++;
                    ClearPendingCommands();
                }

                return;
            }

            // Slots are maintained in stable network-ID order. Commands within a slot are
            // accepted in sequence order by the validator, so this loop is deterministic.
            for (var i = 0; i < characterCount; i++)
            {
                var slot = characterSlots[i];
                for (var commandIndex = 0; commandIndex < slot.PendingCount; commandIndex++)
                {
                    if (slot.Facade != null &&
                        slot.Facade.TryApplyCommand(in slot.PendingCommands[commandIndex]))
                    {
                        AppliedCommandCount++;
                    }
                }

                PendingCommandCount -= slot.PendingCount;
                slot.PendingCount = 0;
            }
        }

        private void EnsureCapacity()
        {
            if (characterSlots.Length == Mathf.Max(1, maximumCharacters))
            {
                return;
            }

            characterSlots = new CharacterSlot[Mathf.Max(1, maximumCharacters)];
            characterCount = 0;
        }

        private void RegisterWithCoordinator()
        {
            if (registered || tickCoordinator == null || stableRegistrationId == 0)
            {
                return;
            }

            registered = tickCoordinator.Register(this, stableRegistrationId);
        }

        private int FindSlotIndex(in NetworkObjectId characterId)
        {
            for (var i = 0; i < characterCount; i++)
            {
                if (characterSlots[i].Facade != null &&
                    characterSlots[i].Facade.CharacterId == characterId)
                {
                    return i;
                }
            }

            return -1;
        }

        private static int CompareIds(in NetworkObjectId left, in NetworkObjectId right)
        {
            var epochComparison = left.SessionEpoch.CompareTo(right.SessionEpoch);
            if (epochComparison != 0)
            {
                return epochComparison;
            }

            var valueComparison = left.Value.CompareTo(right.Value);
            return valueComparison != 0
                ? valueComparison
                : left.Generation.CompareTo(right.Generation);
        }

        private void CleanupAllCharacters()
        {
            if (HasSimulationAuthority)
            {
                for (var i = 0; i < characterCount; i++)
                {
                    var facade = characterSlots[i]?.Facade;
                    if (facade != null)
                    {
                        facade.TryCleanupDisconnectedPeer(facade.OwnerPeerId);
                    }
                }
            }

            ClearPendingCommands();
        }

        private void ClearPendingCommands()
        {
            for (var i = 0; i < characterCount; i++)
            {
                characterSlots[i].PendingCount = 0;
            }

            PendingCommandCount = 0;
        }

        private void ResetCounters()
        {
            PendingCommandCount = 0;
            AcceptedCommandCount = 0;
            RejectedCommandCount = 0;
            AppliedCommandCount = 0;
            AuthorityViolationCount = 0;
        }

        private void ReportAuthorityViolation(in NetworkObjectId objectId)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Debug.LogAssertion("NETWORK_SERVER_AUTHORITY_VIOLATION", this);
#endif
            if (diagnosticsSink == null)
            {
                return;
            }

            diagnosticsSink.Report(new PhysicsDiagnosticSample(
                GetInstanceID(),
                SimulationTick,
                PhysicsDiagnosticSeverity.Error,
                "NETWORK_SERVER_AUTHORITY_VIOLATION",
                objectId.Value));
        }
    }
}
