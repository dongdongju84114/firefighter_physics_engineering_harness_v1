using System;
using System.Collections.Generic;
using FireCoop.Physics;
using FireCoop.Ragdoll;
using UnityEditor;
using UnityEngine;

namespace FireCoop.Editor
{
    public enum RagdollValidationSeverity : byte
    {
        Warning,
        Error,
    }

    public readonly struct RagdollValidationIssue
    {
        public RagdollValidationSeverity Severity { get; }
        public string Code { get; }
        public int BoneIndex { get; }
        public string Message { get; }

        public RagdollValidationIssue(
            RagdollValidationSeverity severity,
            string code,
            int boneIndex,
            string message)
        {
            Severity = severity;
            Code = code;
            BoneIndex = boneIndex;
            Message = message;
        }
    }

    public sealed class RagdollValidationReport
    {
        private readonly List<RagdollValidationIssue> issues = new List<RagdollValidationIssue>();

        public IReadOnlyList<RagdollValidationIssue> Issues => issues;
        public bool HasErrors { get; private set; }

        public void Add(RagdollValidationSeverity severity, string code, int boneIndex, string message)
        {
            issues.Add(new RagdollValidationIssue(severity, code, boneIndex, message));
            HasErrors |= severity == RagdollValidationSeverity.Error;
        }
    }

    public static class RagdollRigValidator
    {
        private const float ScaleTolerance = 0.0001f;
        private const float AnchorTolerance = 0.005f;
        private const float AxisDotTolerance = 0.01f;
        private const float TinyLimitDegrees = 5f;

        public static RagdollValidationReport Validate(RagdollRigAuthoring authoring)
        {
            var report = new RagdollValidationReport();
            if (authoring == null)
            {
                report.Add(RagdollValidationSeverity.Error, "NULL_AUTHORING", -1, "Ragdoll authoring is null.");
                return report;
            }

            var entries = authoring.Bones;
            if (!RagdollRigRuntime.ValidateEntries(entries, out var runtimeError))
            {
                report.Add(RagdollValidationSeverity.Error, "INVALID_GRAPH", -1, runtimeError);
            }

            ValidateRigRoots(authoring, report);
            if (entries == null)
            {
                return report;
            }

            for (var i = 0; i < entries.Length; i++)
            {
                ValidateBone(entries, i, report);
            }

            ValidateInitialOverlaps(entries, report);
            return report;
        }

        private static void ValidateRigRoots(RagdollRigAuthoring authoring, RagdollValidationReport report)
        {
            var targetRoot = authoring.TargetRigRoot;
            var physicsRoot = authoring.PhysicsRigRoot;
            if (targetRoot == null || physicsRoot == null)
            {
                report.Add(RagdollValidationSeverity.Error, "NULL_RIG_ROOT", -1, "TargetRig and PhysicsRig roots are required.");
                return;
            }

            if (targetRoot == physicsRoot || physicsRoot.IsChildOf(targetRoot) || targetRoot.IsChildOf(physicsRoot))
            {
                report.Add(
                    RagdollValidationSeverity.Error,
                    "MIXED_RIG_HIERARCHY",
                    -1,
                    "TargetRig and PhysicsRig must be sibling hierarchies.");
            }

            if (targetRoot.GetComponentsInChildren<Collider>(true).Length > 0 ||
                targetRoot.GetComponentsInChildren<Joint>(true).Length > 0)
            {
                report.Add(
                    RagdollValidationSeverity.Error,
                    "TARGET_RIG_PHYSICS_COMPONENT",
                    -1,
                    "TargetRig must not contain Colliders or Joints.");
            }

            var animator = authoring.TargetAnimator;
            if (animator != null && animator.transform == physicsRoot)
            {
                report.Add(
                    RagdollValidationSeverity.Error,
                    "ANIMATOR_ON_PHYSICS_RIG",
                    -1,
                    "Animator must drive the TargetRig, not the PhysicsRig.");
            }
        }

        private static void ValidateBone(
            RagdollBoneAuthoring[] entries,
            int index,
            RagdollValidationReport report)
        {
            var entry = entries[index];
            if (entry == null || entry.Body == null)
            {
                return;
            }

            if (!IsUnitScale(entry.Body.transform.lossyScale))
            {
                report.Add(RagdollValidationSeverity.Error, "NON_UNIT_SCALE", index, "Physics body scale must be (1,1,1).");
            }

            var body = entry.Body;
            var colliders = body.GetComponents<Collider>();
            for (var i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] is MeshCollider mesh && !mesh.convex && !body.isKinematic)
                {
                    report.Add(
                        RagdollValidationSeverity.Error,
                        "CONCAVE_DYNAMIC_MESH",
                        index,
                        "Dynamic ragdoll bodies cannot use concave MeshColliders.");
                }
            }

            var joint = entry.Joint;
            if (entry.ParentIndex < 0 || joint == null)
            {
                return;
            }

            if (!IsUnitScale(joint.transform.lossyScale))
            {
                report.Add(RagdollValidationSeverity.Error, "NON_UNIT_JOINT_SCALE", index, "Joint scale must be (1,1,1).");
            }

            if (!PhysicsMath.IsFinite(joint.axis) ||
                !PhysicsMath.IsFinite(joint.secondaryAxis) ||
                joint.axis.sqrMagnitude < 0.000001f ||
                joint.secondaryAxis.sqrMagnitude < 0.000001f ||
                Mathf.Abs(Vector3.Dot(joint.axis.normalized, joint.secondaryAxis.normalized)) >= AxisDotTolerance)
            {
                report.Add(RagdollValidationSeverity.Error, "INVALID_JOINT_AXES", index, "Joint axes must be finite and orthogonal.");
            }

            if (joint.connectedBody != null)
            {
                var anchorWorld = joint.transform.TransformPoint(joint.anchor);
                var connectedAnchorWorld = joint.connectedBody.transform.TransformPoint(joint.connectedAnchor);
                if (Vector3.Distance(anchorWorld, connectedAnchorWorld) > AnchorTolerance)
                {
                    report.Add(RagdollValidationSeverity.Error, "ANCHOR_MISMATCH", index, "Joint anchors differ by more than 0.005 m.");
                }

                var massRatio = Mathf.Max(body.mass, joint.connectedBody.mass) /
                                Mathf.Max(0.0001f, Mathf.Min(body.mass, joint.connectedBody.mass));
                if (massRatio > 8f)
                {
                    report.Add(RagdollValidationSeverity.Error, "MASS_RATIO_ERROR", index, "Adjacent mass ratio exceeds 8:1.");
                }
                else if (massRatio > 4f)
                {
                    report.Add(RagdollValidationSeverity.Warning, "MASS_RATIO_WARNING", index, "Adjacent mass ratio exceeds 4:1.");
                }
            }

            ValidateAngularLimits(joint, index, report);
        }

        private static void ValidateAngularLimits(
            ConfigurableJoint joint,
            int boneIndex,
            RagdollValidationReport report)
        {
            if (joint.angularXMotion == ConfigurableJointMotion.Limited)
            {
                var range = joint.highAngularXLimit.limit - joint.lowAngularXLimit.limit;
                if (range > 0f && range < TinyLimitDegrees)
                {
                    report.Add(RagdollValidationSeverity.Error, "TINY_X_LIMIT", boneIndex, "Angular X range is below 5 degrees.");
                }
            }

            if (joint.angularYMotion == ConfigurableJointMotion.Limited &&
                joint.angularYLimit.limit > 0f &&
                joint.angularYLimit.limit < TinyLimitDegrees)
            {
                report.Add(RagdollValidationSeverity.Error, "TINY_Y_LIMIT", boneIndex, "Angular Y limit is below 5 degrees.");
            }

            if (joint.angularZMotion == ConfigurableJointMotion.Limited &&
                joint.angularZLimit.limit > 0f &&
                joint.angularZLimit.limit < TinyLimitDegrees)
            {
                report.Add(RagdollValidationSeverity.Error, "TINY_Z_LIMIT", boneIndex, "Angular Z limit is below 5 degrees.");
            }
        }

        private static void ValidateInitialOverlaps(
            RagdollBoneAuthoring[] entries,
            RagdollValidationReport report)
        {
            for (var i = 0; i < entries.Length; i++)
            {
                var firstBody = entries[i]?.Body;
                if (firstBody == null)
                {
                    continue;
                }

                var firstColliders = firstBody.GetComponents<Collider>();
                for (var j = i + 1; j < entries.Length; j++)
                {
                    var secondBody = entries[j]?.Body;
                    if (secondBody == null)
                    {
                        continue;
                    }

                    var secondColliders = secondBody.GetComponents<Collider>();
                    for (var first = 0; first < firstColliders.Length; first++)
                    {
                        for (var second = 0; second < secondColliders.Length; second++)
                        {
                            if (UnityEngine.Physics.ComputePenetration(
                                    firstColliders[first],
                                    firstColliders[first].transform.position,
                                    firstColliders[first].transform.rotation,
                                    secondColliders[second],
                                    secondColliders[second].transform.position,
                                    secondColliders[second].transform.rotation,
                                    out _,
                                    out var distance) &&
                                distance > 0.001f)
                            {
                                report.Add(
                                    RagdollValidationSeverity.Warning,
                                    "INITIAL_COLLIDER_OVERLAP",
                                    i,
                                    $"Bodies {i} and {j} overlap by {distance:F4} m in the authored pose.");
                            }
                        }
                    }
                }
            }
        }

        private static bool IsUnitScale(Vector3 scale)
        {
            return Mathf.Abs(scale.x - 1f) <= ScaleTolerance &&
                   Mathf.Abs(scale.y - 1f) <= ScaleTolerance &&
                   Mathf.Abs(scale.z - 1f) <= ScaleTolerance;
        }
    }

    [CustomEditor(typeof(RagdollRigAuthoring))]
    public sealed class RagdollRigAuthoringInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            if (!GUILayout.Button("Validate Ragdoll Rig"))
            {
                return;
            }

            var report = RagdollRigValidator.Validate((RagdollRigAuthoring)target);
            for (var i = 0; i < report.Issues.Count; i++)
            {
                var issue = report.Issues[i];
                var message = $"[{issue.Code}] bone={issue.BoneIndex}: {issue.Message}";
                if (issue.Severity == RagdollValidationSeverity.Error)
                {
                    Debug.LogError(message, target);
                }
                else
                {
                    Debug.LogWarning(message, target);
                }
            }

            if (report.Issues.Count == 0)
            {
                Debug.Log("Ragdoll rig validation passed.", target);
            }
        }
    }
}
