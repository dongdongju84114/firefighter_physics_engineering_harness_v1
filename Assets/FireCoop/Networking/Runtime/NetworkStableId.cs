using FireCoop.Core.Networking;
using UnityEngine;

namespace FireCoop.Networking
{
    [DisallowMultipleComponent]
    public sealed class NetworkStableId : MonoBehaviour
    {
        [SerializeField]
        private ulong stableValue;

        [SerializeField, Min(1)]
        private uint generation = 1U;

        private ulong sessionEpoch;

        public ulong StableValue => stableValue;
        public uint Generation => generation;
        public ulong SessionEpoch => sessionEpoch;
        public bool IsSessionBound => sessionEpoch != 0UL;
        public NetworkObjectId ObjectId => new NetworkObjectId(
            sessionEpoch,
            stableValue,
            generation);

        public bool TryBindSession(ulong epoch)
        {
            if (epoch == 0UL || stableValue == 0UL || generation == 0U)
            {
                return false;
            }

            if (sessionEpoch != 0UL && sessionEpoch != epoch)
            {
                return false;
            }

            sessionEpoch = epoch;
            return true;
        }

        public bool TryAdvanceGeneration(ulong epoch)
        {
            if (epoch == 0UL || sessionEpoch != epoch)
            {
                return false;
            }

            AdvanceGeneration();
            return true;
        }

        public bool TryReleaseSession(ulong expectedEpoch)
        {
            if (expectedEpoch == 0UL || sessionEpoch != expectedEpoch)
            {
                return false;
            }

            sessionEpoch = 0UL;
            AdvanceGeneration();
            return true;
        }

        public bool TryRebindSession(ulong expectedEpoch, ulong nextEpoch)
        {
            if (nextEpoch == 0UL ||
                nextEpoch == expectedEpoch ||
                !TryReleaseSession(expectedEpoch))
            {
                return false;
            }

            sessionEpoch = nextEpoch;
            return true;
        }

        public bool Matches(in NetworkObjectId candidate)
        {
            return ObjectId == candidate;
        }

        public bool ConfigureForTests(ulong value, uint objectGeneration)
        {
            if (sessionEpoch != 0UL || value == 0UL || objectGeneration == 0U)
            {
                return false;
            }

            stableValue = value;
            generation = objectGeneration;
            return true;
        }

        private void OnValidate()
        {
            if (generation == 0U)
            {
                generation = 1U;
            }
        }

        private void AdvanceGeneration()
        {
            generation = unchecked(generation + 1U);
            if (generation == 0U)
            {
                generation = 1U;
            }
        }
    }
}
