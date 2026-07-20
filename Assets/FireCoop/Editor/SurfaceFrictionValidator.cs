using System;
using System.Collections.Generic;
using FireCoop.Surface;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FireCoop.Editor
{
    public enum SurfaceValidationSeverity : byte
    {
        Info,
        Warning,
        Error,
    }

    public readonly struct SurfaceValidationIssue
    {
        public string Code { get; }
        public SurfaceValidationSeverity Severity { get; }
        public string Message { get; }
        public Object Context { get; }

        public SurfaceValidationIssue(
            string code,
            SurfaceValidationSeverity severity,
            string message,
            Object context = null)
        {
            Code = code ?? string.Empty;
            Severity = severity;
            Message = message ?? string.Empty;
            Context = context;
        }
    }

    public sealed class SurfaceValidationReport
    {
        private readonly List<SurfaceValidationIssue> issues =
            new List<SurfaceValidationIssue>(16);

        public IReadOnlyList<SurfaceValidationIssue> Issues => issues;
        public int Count => issues.Count;
        public int ErrorCount { get; private set; }
        public int WarningCount { get; private set; }
        public bool HasErrors => ErrorCount > 0;

        public bool ContainsCode(string code)
        {
            for (var i = 0; i < issues.Count; i++)
            {
                if (string.Equals(issues[i].Code, code, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        public void Add(in SurfaceValidationIssue issue)
        {
            issues.Add(issue);
            if (issue.Severity == SurfaceValidationSeverity.Error)
            {
                ErrorCount++;
            }
            else if (issue.Severity == SurfaceValidationSeverity.Warning)
            {
                WarningCount++;
            }
        }

        public void Append(SurfaceValidationReport report)
        {
            if (report == null)
            {
                return;
            }

            for (var i = 0; i < report.issues.Count; i++)
            {
                Add(report.issues[i]);
            }
        }
    }

    public static class SurfaceFrictionValidator
    {
        public const string ProfileMissingCode = "SURFACE_PROFILE_MISSING";
        public const string ThresholdOrderInvalidCode =
            "SURFACE_THRESHOLD_ORDER_INVALID";
        public const string MaterialSetMissingCode = "SURFACE_MATERIAL_SET_MISSING";
        public const string MaterialMissingCode = "SURFACE_MATERIAL_MISSING";
        public const string MaterialNotPersistentCode =
            "SURFACE_MATERIAL_NOT_PERSISTENT_ASSET";
        public const string StaticFrictionOrderInvalidCode =
            "SURFACE_STATIC_FRICTION_ORDER_INVALID";
        public const string DynamicFrictionOrderInvalidCode =
            "SURFACE_DYNAMIC_FRICTION_ORDER_INVALID";
        public const string BouncinessNonzeroCode =
            "SURFACE_MATERIAL_BOUNCINESS_NONZERO";
        public const string MaximumFrictionCombineCode =
            "SURFACE_MAXIMUM_FRICTION_COMBINE";
        public const string MaximumBounceCombineCode =
            "SURFACE_MAXIMUM_BOUNCE_COMBINE";
        public const string ColliderMissingCode = "SURFACE_COLLIDER_MISSING";
        public const string LargeColliderCode = "SURFACE_LARGE_COLLIDER";
        public const string StableIdMissingCode = "SURFACE_STABLE_ID_MISSING";
        public const string DuplicateStableIdCode = "SURFACE_DUPLICATE_STABLE_ID";
        public const string ContactModificationUnsupportedCode =
            "SURFACE_CONTACT_MODIFICATION_NOT_SUPPORTED";

        public static SurfaceValidationReport ValidateProfile(SurfaceProfile profile)
        {
            var report = new SurfaceValidationReport();
            if (profile == null)
            {
                Add(
                    report,
                    ProfileMissingCode,
                    SurfaceValidationSeverity.Error,
                    "SurfaceProfile이 지정되지 않았습니다.");
                return report;
            }

            ValidateThresholds(profile, report);
            ValidateMaterialSet(profile.MaterialSet, profile, report);
            if (profile.ContactModificationEnabled)
            {
                Add(
                    report,
                    ContactModificationUnsupportedCode,
                    SurfaceValidationSeverity.Error,
                    "Thread-safe contact snapshot이 없어 contact modification을 사용할 수 없습니다.",
                    profile);
            }

            return report;
        }

        public static SurfaceValidationReport ValidateCollider(
            Collider collider,
            SurfaceProfile profile)
        {
            var report = new SurfaceValidationReport();
            if (collider == null)
            {
                Add(
                    report,
                    ColliderMissingCode,
                    SurfaceValidationSeverity.Error,
                    "WettableSurface collider가 지정되지 않았습니다.");
                return report;
            }

            if (profile == null)
            {
                Add(
                    report,
                    ProfileMissingCode,
                    SurfaceValidationSeverity.Error,
                    "Collider 크기를 검사할 SurfaceProfile이 없습니다.",
                    collider);
                return report;
            }

            var bounds = collider.bounds;
            var horizontalExtent = Mathf.Max(bounds.size.x, bounds.size.z);
            if (horizontalExtent > profile.TileSizeWarningThreshold)
            {
                Add(
                    report,
                    LargeColliderCode,
                    SurfaceValidationSeverity.Warning,
                    $"Collider 수평 크기 {horizontalExtent:F2}m가 경고 기준 " +
                    $"{profile.TileSizeWarningThreshold:F2}m를 넘습니다. " +
                    "공간적 wetness가 필요하면 collider tile로 분할하세요.",
                    collider);
            }

            return report;
        }

        public static SurfaceValidationReport ValidateSurface(WettableSurface surface)
        {
            var report = new SurfaceValidationReport();
            if (surface == null)
            {
                Add(
                    report,
                    ColliderMissingCode,
                    SurfaceValidationSeverity.Error,
                    "WettableSurface가 없습니다.");
                return report;
            }

            if (surface.StableId == 0UL)
            {
                Add(
                    report,
                    StableIdMissingCode,
                    SurfaceValidationSeverity.Error,
                    "Stable surface ID는 0일 수 없습니다.",
                    surface);
            }

            report.Append(ValidateProfile(surface.Profile));
            report.Append(ValidateCollider(surface.TargetCollider, surface.Profile));
            return report;
        }

        public static SurfaceValidationReport ValidateSurfaces(
            IEnumerable<WettableSurface> surfaces)
        {
            var report = new SurfaceValidationReport();
            if (surfaces == null)
            {
                return report;
            }

            var stableIds = new Dictionary<ulong, WettableSurface>();
            foreach (var surface in surfaces)
            {
                if (surface == null)
                {
                    continue;
                }

                report.Append(ValidateSurface(surface));
                if (surface.StableId == 0UL)
                {
                    continue;
                }

                if (!stableIds.TryGetValue(surface.StableId, out var existing))
                {
                    stableIds.Add(surface.StableId, surface);
                    continue;
                }

                Add(
                    report,
                    DuplicateStableIdCode,
                    SurfaceValidationSeverity.Error,
                    $"Stable surface ID {surface.StableId}가 " +
                    $"'{existing.name}'과 중복됩니다.",
                    surface);
            }

            return report;
        }

        public static SurfaceValidationReport ValidateLoadedSurfaces(
            SurfaceProfile profile = null)
        {
            var loaded = Object.FindObjectsByType<WettableSurface>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            if (profile == null)
            {
                return ValidateSurfaces(loaded);
            }

            var matching = new List<WettableSurface>(loaded.Length);
            for (var i = 0; i < loaded.Length; i++)
            {
                if (loaded[i] != null && loaded[i].Profile == profile)
                {
                    matching.Add(loaded[i]);
                }
            }

            var report = ValidateProfile(profile);
            report.Append(ValidateSurfaces(matching));
            return report;
        }

        public static void LogReport(SurfaceValidationReport report, Object context = null)
        {
            if (report == null || report.Count == 0)
            {
                Debug.Log("[SurfaceValidator] 검증 오류나 경고가 없습니다.", context);
                return;
            }

            for (var i = 0; i < report.Issues.Count; i++)
            {
                var issue = report.Issues[i];
                var issueContext = issue.Context != null ? issue.Context : context;
                var message = $"[SurfaceValidator:{issue.Code}] {issue.Message}";
                switch (issue.Severity)
                {
                    case SurfaceValidationSeverity.Info:
                        Debug.Log(message, issueContext);
                        break;
                    case SurfaceValidationSeverity.Warning:
                        Debug.LogWarning(message, issueContext);
                        break;
                    default:
                        Debug.LogError(message, issueContext);
                        break;
                }
            }
        }

        private static void ValidateThresholds(
            SurfaceProfile profile,
            SurfaceValidationReport report)
        {
            var valid = IsUnitInterval(profile.DryToDampThreshold) &&
                        IsUnitInterval(profile.DampToWetThreshold) &&
                        IsUnitInterval(profile.WetToSaturatedThreshold) &&
                        IsUnitInterval(profile.SaturatedToWetThreshold) &&
                        IsUnitInterval(profile.WetToDampThreshold) &&
                        IsUnitInterval(profile.DampToDryThreshold) &&
                        profile.DryToDampThreshold < profile.DampToWetThreshold &&
                        profile.DampToWetThreshold < profile.WetToSaturatedThreshold &&
                        profile.DampToDryThreshold < profile.WetToDampThreshold &&
                        profile.WetToDampThreshold < profile.SaturatedToWetThreshold &&
                        profile.DampToDryThreshold < profile.DryToDampThreshold &&
                        profile.WetToDampThreshold < profile.DampToWetThreshold &&
                        profile.SaturatedToWetThreshold <
                        profile.WetToSaturatedThreshold;
            if (!valid)
            {
                Add(
                    report,
                    ThresholdOrderInvalidCode,
                    SurfaceValidationSeverity.Error,
                    "Wetness threshold 순서 또는 hysteresis 간격이 올바르지 않습니다.",
                    profile);
            }
        }

        private static void ValidateMaterialSet(
            SurfaceMaterialSet materialSet,
            Object context,
            SurfaceValidationReport report)
        {
            if (materialSet == null)
            {
                Add(
                    report,
                    MaterialSetMissingCode,
                    SurfaceValidationSeverity.Error,
                    "SurfaceMaterialSet이 지정되지 않았습니다.",
                    context);
                return;
            }

            var materials = new[]
            {
                materialSet.DryMaterial,
                materialSet.DampMaterial,
                materialSet.WetMaterial,
                materialSet.SaturatedMaterial,
                materialSet.AgentMaterial,
            };
            var labels = new[] { "Dry", "Damp", "Wet", "Saturated", "Agent" };
            for (var i = 0; i < 4; i++)
            {
                if (materials[i] == null)
                {
                    Add(
                        report,
                        MaterialMissingCode,
                        SurfaceValidationSeverity.Error,
                        $"{labels[i]} PhysicsMaterial이 지정되지 않았습니다.",
                        context);
                }
            }

            for (var i = 0; i < materials.Length; i++)
            {
                if (materials[i] != null)
                {
                    ValidateMaterial(materials[i], labels[i], report);
                }
            }

            if (materials[0] == null ||
                materials[1] == null ||
                materials[2] == null ||
                materials[3] == null)
            {
                return;
            }

            if (!IsDescending(
                    materials[0].staticFriction,
                    materials[1].staticFriction,
                    materials[2].staticFriction,
                    materials[3].staticFriction))
            {
                Add(
                    report,
                    StaticFrictionOrderInvalidCode,
                    SurfaceValidationSeverity.Error,
                    "Static friction은 Dry >= Damp >= Wet >= Saturated 순이어야 합니다.",
                    context);
            }

            if (!IsDescending(
                    materials[0].dynamicFriction,
                    materials[1].dynamicFriction,
                    materials[2].dynamicFriction,
                    materials[3].dynamicFriction))
            {
                Add(
                    report,
                    DynamicFrictionOrderInvalidCode,
                    SurfaceValidationSeverity.Error,
                    "Dynamic friction은 Dry >= Damp >= Wet >= Saturated 순이어야 합니다.",
                    context);
            }
        }

        private static void ValidateMaterial(
            PhysicsMaterial material,
            string label,
            SurfaceValidationReport report)
        {
            if (!EditorUtility.IsPersistent(material))
            {
                Add(
                    report,
                    MaterialNotPersistentCode,
                    SurfaceValidationSeverity.Error,
                    $"{label} material은 저장된 PhysicsMaterial asset이어야 합니다.",
                    material);
            }

            if (!Mathf.Approximately(material.bounciness, 0f))
            {
                Add(
                    report,
                    BouncinessNonzeroCode,
                    SurfaceValidationSeverity.Warning,
                    $"{label} material의 bounciness가 0이 아닙니다.",
                    material);
            }

            if (material.frictionCombine == PhysicsMaterialCombine.Maximum)
            {
                Add(
                    report,
                    MaximumFrictionCombineCode,
                    SurfaceValidationSeverity.Error,
                    $"{label} material은 Maximum friction combine을 사용할 수 없습니다.",
                    material);
            }

            if (material.bounceCombine == PhysicsMaterialCombine.Maximum)
            {
                Add(
                    report,
                    MaximumBounceCombineCode,
                    SurfaceValidationSeverity.Warning,
                    $"{label} material은 Maximum bounce combine을 사용하지 않는 것이 안전합니다.",
                    material);
            }
        }

        private static bool IsDescending(
            float first,
            float second,
            float third,
            float fourth)
        {
            return IsFinite(first) &&
                   IsFinite(second) &&
                   IsFinite(third) &&
                   IsFinite(fourth) &&
                   first >= second &&
                   second >= third &&
                   third >= fourth &&
                   first > fourth;
        }

        private static bool IsUnitInterval(float value)
        {
            return IsFinite(value) && value >= 0f && value <= 1f;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static void Add(
            SurfaceValidationReport report,
            string code,
            SurfaceValidationSeverity severity,
            string message,
            Object context = null)
        {
            var issue = new SurfaceValidationIssue(code, severity, message, context);
            report.Add(in issue);
        }
    }

    [CustomEditor(typeof(SurfaceProfile))]
    internal sealed class SurfaceProfileInspector : UnityEditor.Editor
    {
        private SurfaceValidationReport lastReport;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space();
            if (GUILayout.Button("Validate Surface Profile and Loaded Tiles"))
            {
                lastReport = SurfaceFrictionValidator.ValidateLoadedSurfaces(
                    target as SurfaceProfile);
                SurfaceFrictionValidator.LogReport(lastReport, target);
            }

            DrawReport(lastReport);
        }

        private static void DrawReport(SurfaceValidationReport report)
        {
            if (report == null)
            {
                return;
            }

            if (report.Count == 0)
            {
                EditorGUILayout.HelpBox("검증 오류나 경고가 없습니다.", MessageType.Info);
                return;
            }

            for (var i = 0; i < report.Issues.Count; i++)
            {
                var issue = report.Issues[i];
                var messageType = issue.Severity switch
                {
                    SurfaceValidationSeverity.Info => MessageType.Info,
                    SurfaceValidationSeverity.Warning => MessageType.Warning,
                    _ => MessageType.Error,
                };
                EditorGUILayout.HelpBox(
                    $"{issue.Code}: {issue.Message}",
                    messageType);
            }
        }
    }
}
