using System;
using System.Collections.Generic;
using UnityEngine;

namespace FireCoop.Interaction
{
    public sealed class CollisionIgnoreRegistry : MonoBehaviour
    {
        private readonly Dictionary<ColliderPairKey, ColliderPairEntry> entries =
            new Dictionary<ColliderPairKey, ColliderPairEntry>();
        private readonly List<ColliderPairKey> staleKeys = new List<ColliderPairKey>();

        public int ActivePairCount => entries.Count;

        public int TotalReferenceCount
        {
            get
            {
                int total = 0;
                foreach (ColliderPairEntry entry in entries.Values)
                {
                    total += entry.ReferenceCount;
                }

                return total;
            }
        }

        public bool Acquire(Collider first, Collider second)
        {
            if (!isActiveAndEnabled || !TryCreateKey(first, second, out ColliderPairKey key))
            {
                return false;
            }

            if (entries.TryGetValue(key, out ColliderPairEntry entry))
            {
                if (entry.First != null && entry.Second != null)
                {
                    entry.ReferenceCount++;
                    entries[key] = entry;
                    return true;
                }

                entries.Remove(key);
            }

            UnityEngine.Physics.IgnoreCollision(first, second, true);
            entries.Add(key, new ColliderPairEntry(first, second, 1));
            return true;
        }

        public bool Release(Collider first, Collider second)
        {
            if (!TryCreateKey(first, second, out ColliderPairKey key)
                || !entries.TryGetValue(key, out ColliderPairEntry entry))
            {
                return false;
            }

            if (entry.ReferenceCount > 1)
            {
                entry.ReferenceCount--;
                entries[key] = entry;
                return true;
            }

            Restore(entry);
            entries.Remove(key);
            return true;
        }

        public bool TryGetReferenceCount(Collider first, Collider second, out int referenceCount)
        {
            if (TryCreateKey(first, second, out ColliderPairKey key)
                && entries.TryGetValue(key, out ColliderPairEntry entry))
            {
                referenceCount = entry.ReferenceCount;
                return true;
            }

            referenceCount = 0;
            return false;
        }

        public int GetReferenceCount(Collider first, Collider second)
        {
            return TryGetReferenceCount(first, second, out int referenceCount)
                ? referenceCount
                : 0;
        }

        public int PurgeStalePairs()
        {
            if (entries.Count == 0)
            {
                return 0;
            }

            staleKeys.Clear();
            foreach (KeyValuePair<ColliderPairKey, ColliderPairEntry> pair in entries)
            {
                if (pair.Value.First == null || pair.Value.Second == null)
                {
                    staleKeys.Add(pair.Key);
                }
            }

            for (int i = 0; i < staleKeys.Count; i++)
            {
                ColliderPairKey key = staleKeys[i];
                ColliderPairEntry entry = entries[key];
                Restore(entry);
                entries.Remove(key);
            }

            int removedCount = staleKeys.Count;
            staleKeys.Clear();
            return removedCount;
        }

        public void RestoreAll()
        {
            foreach (ColliderPairEntry entry in entries.Values)
            {
                Restore(entry);
            }

            entries.Clear();
            staleKeys.Clear();
        }

        private void OnDisable()
        {
            RestoreAll();
        }

        private static void Restore(ColliderPairEntry entry)
        {
            if (entry.First == null || entry.Second == null)
            {
                return;
            }

            UnityEngine.Physics.IgnoreCollision(entry.First, entry.Second, false);
        }

        private static bool TryCreateKey(
            Collider first,
            Collider second,
            out ColliderPairKey key)
        {
            if (first == null || second == null || first == second)
            {
                key = default;
                return false;
            }

            int firstId = first.GetInstanceID();
            int secondId = second.GetInstanceID();
            key = firstId < secondId
                ? new ColliderPairKey(firstId, secondId)
                : new ColliderPairKey(secondId, firstId);
            return true;
        }

        private readonly struct ColliderPairKey : IEquatable<ColliderPairKey>
        {
            private readonly int firstId;
            private readonly int secondId;

            public ColliderPairKey(int firstId, int secondId)
            {
                this.firstId = firstId;
                this.secondId = secondId;
            }

            public bool Equals(ColliderPairKey other)
            {
                return firstId == other.firstId && secondId == other.secondId;
            }

            public override bool Equals(object obj)
            {
                return obj is ColliderPairKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    return (firstId * 397) ^ secondId;
                }
            }
        }

        private struct ColliderPairEntry
        {
            public Collider First { get; }
            public Collider Second { get; }
            public int ReferenceCount { get; set; }

            public ColliderPairEntry(Collider first, Collider second, int referenceCount)
            {
                First = first;
                Second = second;
                ReferenceCount = referenceCount;
            }
        }
    }
}
