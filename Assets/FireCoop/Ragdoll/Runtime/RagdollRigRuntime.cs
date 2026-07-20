using System;
using System.Collections.Generic;
using UnityEngine;

namespace FireCoop.Ragdoll
{
    public sealed class RagdollRigRuntime : MonoBehaviour
    {
        [SerializeField]
        private RagdollRigAuthoring authoring;

        private RagdollBone[] bones = Array.Empty<RagdollBone>();

        public bool IsInitialized { get; private set; }
        public string InitializationError { get; private set; }
        public RagdollBone[] Bones => bones;
        public RagdollRigAuthoring Authoring => authoring;
        public Rigidbody RootBody => bones.Length > 0 ? bones[FindRootIndex()].Body : null;

        private void Awake()
        {
            var error = authoring == null ? "Ragdoll authoring is missing." : null;
            if (authoring == null || !TryInitialize(authoring, out error))
            {
                InitializationError = error;
                DisableAuthoredBodies(authoring);
                Debug.LogError($"[RagdollRigRuntime] {InitializationError}", this);
                enabled = false;
            }
        }

        public void SetAuthoring(RagdollRigAuthoring value)
        {
            authoring = value;
        }

        public bool TryInitialize(RagdollRigAuthoring source, out string error)
        {
            IsInitialized = false;
            bones = Array.Empty<RagdollBone>();

            if (source == null)
            {
                error = "Authoring is null.";
                return false;
            }

            var entries = source.Bones;
            if (entries == null || entries.Length == 0)
            {
                error = "At least one ragdoll bone is required.";
                return false;
            }

            if (!ValidateEntries(entries, out error))
            {
                return false;
            }

            var initialized = new RagdollBone[entries.Length];
            for (var i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                var bindRotation = entry.Target.localRotation;
                var cache = default(JointSpaceCache);
                if (entry.ParentIndex >= 0 &&
                    !JointSpaceUtility.TryCreateCache(
                        bindRotation,
                        entry.Joint.axis,
                        entry.Joint.secondaryAxis,
                        out cache))
                {
                    error = $"Bone {i} has invalid joint axes or bind rotation.";
                    return false;
                }

                initialized[i] = new RagdollBone(
                    entry.BoneId,
                    i,
                    entry.ParentIndex,
                    entry.Target,
                    entry.Body,
                    entry.Joint,
                    entry.DriveProfile,
                    bindRotation,
                    cache);
            }

            bones = initialized;
            authoring = source;
            IsInitialized = true;
            InitializationError = null;
            error = null;
            return true;
        }

        public static bool ValidateEntries(RagdollBoneAuthoring[] entries, out string error)
        {
            if (entries == null || entries.Length == 0)
            {
                error = "Bone entries are empty.";
                return false;
            }

            var bodySet = new HashSet<Rigidbody>();
            var jointSet = new HashSet<ConfigurableJoint>();
            var idSet = new HashSet<int>();
            var rootCount = 0;

            for (var i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                if (entry == null || entry.Target == null || entry.Body == null || entry.DriveProfile == null)
                {
                    error = $"Bone {i} has a null target, body, or drive profile.";
                    return false;
                }

                if (entry.BoneId == 0 || !idSet.Add(entry.BoneId))
                {
                    error = $"Bone {i} has an invalid or duplicate bone ID.";
                    return false;
                }

                if (!bodySet.Add(entry.Body))
                {
                    error = $"Bone {i} reuses a Rigidbody.";
                    return false;
                }

                if (entry.ParentIndex == -1)
                {
                    rootCount++;
                }
                else
                {
                    if (entry.ParentIndex < 0 || entry.ParentIndex >= entries.Length || entry.ParentIndex == i)
                    {
                        error = $"Bone {i} has an invalid parent index.";
                        return false;
                    }

                    if (entry.Joint == null || !jointSet.Add(entry.Joint))
                    {
                        error = $"Bone {i} has a null or duplicate joint.";
                        return false;
                    }

                    if (entry.Joint.connectedBody != entries[entry.ParentIndex]?.Body)
                    {
                        error = $"Bone {i} joint is not connected to its authored parent body.";
                        return false;
                    }
                }
            }

            if (rootCount != 1)
            {
                error = "The rig must have exactly one root bone.";
                return false;
            }

            var visitState = new byte[entries.Length];
            for (var i = 0; i < entries.Length; i++)
            {
                if (HasCycle(entries, i, visitState))
                {
                    error = "The authored parent graph contains a cycle.";
                    return false;
                }
            }

            error = null;
            return true;
        }

        private static bool HasCycle(RagdollBoneAuthoring[] entries, int index, byte[] visitState)
        {
            if (visitState[index] == 1)
            {
                return true;
            }

            if (visitState[index] == 2)
            {
                return false;
            }

            visitState[index] = 1;
            var parent = entries[index].ParentIndex;
            if (parent >= 0 && HasCycle(entries, parent, visitState))
            {
                return true;
            }

            visitState[index] = 2;
            return false;
        }

        private int FindRootIndex()
        {
            for (var i = 0; i < bones.Length; i++)
            {
                if (bones[i].ParentIndex == -1)
                {
                    return i;
                }
            }

            return -1;
        }

        private static void DisableAuthoredBodies(RagdollRigAuthoring source)
        {
            if (source == null || source.Bones == null)
            {
                return;
            }

            var entries = source.Bones;
            for (var i = 0; i < entries.Length; i++)
            {
                var body = entries[i]?.Body;
                if (body != null)
                {
                    body.isKinematic = true;
                }
            }
        }
    }
}
