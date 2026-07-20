using FireCoop.Core.Interaction;
using FireCoop.Core.Physics;
using UnityEngine;

namespace FireCoop.Interaction
{
    [DisallowMultipleComponent]
    public sealed class GripTargetScanner : MonoBehaviour
    {
        private const int FallbackBufferSize = 32;

        [SerializeField]
        private GripTargetRegistry registry;

        [SerializeField]
        private GripProfile profile;

        [SerializeField]
        private MonoBehaviour diagnosticsSinkSource;

        private Collider[] overlapBuffer;
        private GripCandidate[] rawCandidateBuffer;
        private GripCandidate[] candidateBuffer;
        private IPhysicsDiagnosticsSink diagnosticsSink;
        private bool overflowReported;
        private int bufferedCandidateCount;

        public int LastCandidateCount { get; private set; }
        public bool LastScanOverflowed { get; private set; }

        private void Awake()
        {
            diagnosticsSink = diagnosticsSinkSource as IPhysicsDiagnosticsSink;
            EnsureBuffers(GetRequestedBufferSize());
        }

        private void OnEnable()
        {
            EnsureBuffers(GetRequestedBufferSize());
        }

        public void Configure(
            GripTargetRegistry targetRegistry,
            GripProfile gripProfile,
            IPhysicsDiagnosticsSink sink = null)
        {
            registry = targetRegistry;
            profile = gripProfile;
            diagnosticsSink = sink;
            diagnosticsSinkSource = sink as MonoBehaviour;
            EnsureBuffers(GetRequestedBufferSize());
        }

        public bool TryScan(in GripQuery query, out GripCandidate candidate)
        {
            candidate = default;
            ClearBufferedCandidates();
            LastCandidateCount = 0;
            LastScanOverflowed = false;

            var targetRegistry = registry != null && registry.isActiveAndEnabled
                ? registry
                : GripTargetRegistry.Instance;
            if (targetRegistry == null ||
                !IsFinite(query.WorldAnchor) ||
                !IsFinite(query.AimDirection))
            {
                return false;
            }

            EnsureBuffers(GetRequestedBufferSize());
            var maximumDistance = GetMaximumDistance(query.MaxDistance);
            var scanRadius = profile != null
                ? Mathf.Min(profile.ScanRadius, maximumDistance)
                : maximumDistance;
            var layerMask = GetLayerMask(query.LayerMask);
            if (scanRadius <= 0f || layerMask == 0)
            {
                return false;
            }

            var effectiveQuery = new GripQuery(
                query.Hand,
                query.HandBody,
                query.WorldAnchor,
                query.AimDirection,
                maximumDistance,
                layerMask,
                query.Tick);
            var hitCount = UnityEngine.Physics.OverlapSphereNonAlloc(
                query.WorldAnchor,
                scanRadius,
                overlapBuffer,
                layerMask,
                QueryTriggerInteraction.Ignore);

            LastScanOverflowed = hitCount >= overlapBuffer.Length;
            if (LastScanOverflowed)
            {
                ReportOverflow(query.Tick, hitCount);
                for (var i = 0; i < overlapBuffer.Length; i++)
                {
                    overlapBuffer[i] = null;
                }

                return false;
            }
            else
            {
                overflowReported = false;
            }

            var rawCount = 0;
            for (var i = 0; i < hitCount && i < overlapBuffer.Length; i++)
            {
                var hitCollider = overlapBuffer[i];
                overlapBuffer[i] = null;
                if (hitCollider == null ||
                    !targetRegistry.TryResolve(hitCollider, out var grippable) ||
                    !grippable.TryGetGripCandidate(in effectiveQuery, out var hitCandidate) ||
                    rawCount >= rawCandidateBuffer.Length)
                {
                    continue;
                }

                rawCandidateBuffer[rawCount++] = hitCandidate;
            }

            LastCandidateCount = CollapseAndSortCandidates(
                rawCandidateBuffer,
                rawCount,
                candidateBuffer);
            bufferedCandidateCount = LastCandidateCount;
            for (var i = 0; i < rawCount; i++)
            {
                rawCandidateBuffer[i] = default;
            }

            if (LastCandidateCount == 0)
            {
                return false;
            }

            candidate = candidateBuffer[0];
            return true;
        }

        public bool TryGetCandidate(int index, out GripCandidate candidate)
        {
            if (index >= 0 && index < LastCandidateCount)
            {
                candidate = candidateBuffer[index];
                return true;
            }

            candidate = default;
            return false;
        }

        public static bool TrySelectBestCandidate(
            GripCandidate[] candidates,
            int count,
            out GripCandidate candidate)
        {
            candidate = default;
            if (candidates == null || count <= 0)
            {
                return false;
            }

            var boundedCount = Mathf.Min(count, candidates.Length);
            var hasCandidate = false;
            for (var i = 0; i < boundedCount; i++)
            {
                var current = candidates[i];
                if (!IsSelectableCandidate(in current))
                {
                    continue;
                }

                if (!hasCandidate || CompareCandidates(in current, in candidate) < 0)
                {
                    candidate = current;
                    hasCandidate = true;
                }
            }

            return hasCandidate;
        }

        public static int CollapseAndSortCandidates(
            GripCandidate[] source,
            int count,
            GripCandidate[] destination)
        {
            if (source == null || destination == null || count <= 0 || destination.Length == 0)
            {
                return 0;
            }

            var boundedCount = Mathf.Min(count, source.Length);
            var uniqueCount = 0;
            for (var i = 0; i < boundedCount; i++)
            {
                var current = source[i];
                if (!IsSelectableCandidate(in current))
                {
                    continue;
                }

                var duplicateIndex = FindStableId(destination, uniqueCount, current.StableTargetId);
                if (duplicateIndex >= 0)
                {
                    if (CompareCandidates(in current, in destination[duplicateIndex]) < 0)
                    {
                        destination[duplicateIndex] = current;
                    }

                    continue;
                }

                if (uniqueCount >= destination.Length)
                {
                    break;
                }

                destination[uniqueCount++] = current;
            }

            InsertionSort(destination, uniqueCount);
            return uniqueCount;
        }

        public static int CompareCandidates(in GripCandidate left, in GripCandidate right)
        {
            var comparison = right.Priority.CompareTo(left.Priority);
            if (comparison != 0)
            {
                return comparison;
            }

            comparison = left.Distance.CompareTo(right.Distance);
            if (comparison != 0)
            {
                return comparison;
            }

            comparison = right.Alignment.CompareTo(left.Alignment);
            if (comparison != 0)
            {
                return comparison;
            }

            comparison = left.StableTargetId.CompareTo(right.StableTargetId);
            if (comparison != 0)
            {
                return comparison;
            }

            comparison = left.SubtargetId.CompareTo(right.SubtargetId);
            if (comparison != 0)
            {
                return comparison;
            }

            return left.ColliderId.CompareTo(right.ColliderId);
        }

        private static void InsertionSort(GripCandidate[] candidates, int count)
        {
            for (var i = 1; i < count; i++)
            {
                var current = candidates[i];
                var insertionIndex = i - 1;
                while (insertionIndex >= 0 &&
                       CompareCandidates(in current, in candidates[insertionIndex]) < 0)
                {
                    candidates[insertionIndex + 1] = candidates[insertionIndex];
                    insertionIndex--;
                }

                candidates[insertionIndex + 1] = current;
            }
        }

        private static int FindStableId(
            GripCandidate[] candidates,
            int count,
            ulong stableTargetId)
        {
            for (var i = 0; i < count; i++)
            {
                if (candidates[i].StableTargetId == stableTargetId)
                {
                    return i;
                }
            }

            return -1;
        }

        private int GetRequestedBufferSize()
        {
            return profile != null
                ? Mathf.Clamp(profile.ScanBufferSize, 1, 1024)
                : FallbackBufferSize;
        }

        private float GetMaximumDistance(float requestedDistance)
        {
            var profileDistance = profile != null
                ? profile.MaximumGripDistance
                : requestedDistance;
            if (!IsFinite(requestedDistance) || requestedDistance <= 0f)
            {
                return profileDistance;
            }

            return Mathf.Min(requestedDistance, profileDistance);
        }

        private int GetLayerMask(int requestedMask)
        {
            return profile != null
                ? requestedMask & profile.ScanLayerMask.value
                : requestedMask;
        }

        private void EnsureBuffers(int requestedSize)
        {
            var size = Mathf.Clamp(requestedSize, 1, 1024);
            if (overlapBuffer != null && overlapBuffer.Length == size)
            {
                return;
            }

            overlapBuffer = new Collider[size];
            rawCandidateBuffer = new GripCandidate[size];
            candidateBuffer = new GripCandidate[size];
            LastCandidateCount = 0;
            bufferedCandidateCount = 0;
        }

        private void ClearBufferedCandidates()
        {
            for (var i = 0; i < bufferedCandidateCount; i++)
            {
                candidateBuffer[i] = default;
            }

            bufferedCandidateCount = 0;
        }

        private void ReportOverflow(uint tick, int hitCount)
        {
            if (overflowReported)
            {
                return;
            }

            overflowReported = true;
            if (diagnosticsSink != null)
            {
                var sample = new PhysicsDiagnosticSample(
                    GetInstanceID(),
                    tick,
                    PhysicsDiagnosticSeverity.Warning,
                    "GRIP_SCAN_BUFFER_OVERFLOW",
                    hitCount);
                diagnosticsSink.Report(in sample);
                return;
            }

            Debug.LogWarning(
                $"[Grip:GRIP_SCAN_BUFFER_OVERFLOW] source={GetInstanceID()} " +
                $"tick={tick} capacity={overlapBuffer.Length}",
                this);
        }

        private static bool IsSelectableCandidate(in GripCandidate candidate)
        {
            return candidate.StableTargetId != 0UL &&
                   IsFinite(candidate.Distance) &&
                   candidate.Distance >= 0f &&
                   IsFinite(candidate.Alignment);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        }
    }
}
