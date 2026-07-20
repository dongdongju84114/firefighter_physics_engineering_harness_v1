using System;
using System.Collections.Generic;
using FireCoop.Core.Physics;
using FireCoop.Hose;
using FireCoop.Surface;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FireCoop.Editor
{
    public static class WetSurfaceTileAuthoring
    {
        public const string TileRootName = "__FireCoopWetSurfaceTiles";
        public const string SourceMissingCode = "SURFACE_TILE_SOURCE_MISSING";
        public const string SourceDisabledCode = "SURFACE_TILE_SOURCE_DISABLED";
        public const string ProfileMissingCode = "SURFACE_TILE_PROFILE_MISSING";
        public const string ProfileInvalidCode = "SURFACE_TILE_PROFILE_INVALID";
        public const string SchedulerMissingCode = "SURFACE_TILE_SCHEDULER_MISSING";
        public const string TileSizeInvalidCode = "SURFACE_TILE_SIZE_INVALID";
        public const string SourceBoundsInvalidCode = "SURFACE_TILE_BOUNDS_INVALID";
        public const string NonuniformScaleCode = "SURFACE_TILE_NONUNIFORM_SCALE";
        public const string ExistingTilesCode = "SURFACE_TILE_ALREADY_EXISTS";
        public const string StableIdInvalidCode = "SURFACE_TILE_STABLE_ID_INVALID";
        public const string DuplicateStableIdCode = "SURFACE_TILE_STABLE_ID_DUPLICATE";
        public const string StableIdOverflowCode = "SURFACE_TILE_STABLE_ID_OVERFLOW";
        public const string CreationFailedCode = "SURFACE_TILE_CREATION_FAILED";

        private const float MinimumTileSize = 1f;
        private const float MaximumTileSize = 2f;
        private const float ScaleTolerance = 0.0001f;

        [MenuItem("FireCoop/Surface/Open Wet Surface Tile Authoring")]
        private static void OpenWindow()
        {
            var window = EditorWindow.GetWindow<WetSurfaceTileAuthoringWindow>();
            window.titleContent = new GUIContent("Wet Surface Tiles");
            window.minSize = new Vector2(390f, 285f);
            window.Show();
        }

        public static bool HasExistingTiles(BoxCollider source)
        {
            if (source == null)
            {
                return false;
            }

            var marker = source.transform.Find(TileRootName);
            if (marker != null)
            {
                return true;
            }

            var surfaces = source.GetComponentsInChildren<WettableSurface>(true);
            return surfaces != null && surfaces.Length > 0;
        }

        public static bool HasUniformPositiveScale(Transform transform)
        {
            if (transform == null)
            {
                return false;
            }

            for (var current = transform; current != null; current = current.parent)
            {
                var scale = current.localScale;
                if (!IsFinitePositive(scale.x) ||
                    !IsFinitePositive(scale.y) ||
                    !IsFinitePositive(scale.z) ||
                    Mathf.Abs(scale.x - scale.y) > ScaleTolerance ||
                    Mathf.Abs(scale.x - scale.z) > ScaleTolerance)
                {
                    return false;
                }
            }

            return true;
        }

        public static int CalculateTileCount(float worldLength, float preferredTileSize)
        {
            if (!IsFinite(worldLength) ||
                !IsFinite(preferredTileSize) ||
                worldLength < MinimumTileSize ||
                preferredTileSize < MinimumTileSize ||
                preferredTileSize > MaximumTileSize)
            {
                return 0;
            }

            var minimumCount = Mathf.Max(1, Mathf.CeilToInt(worldLength / MaximumTileSize));
            var maximumCount = Mathf.Max(1, Mathf.FloorToInt(worldLength / MinimumTileSize));
            var preferredCount = Mathf.Max(1, Mathf.RoundToInt(worldLength / preferredTileSize));
            return Mathf.Clamp(preferredCount, minimumCount, maximumCount);
        }

        public static ulong GenerateSuggestedStableId(BoxCollider source)
        {
            if (source == null)
            {
                return 1UL;
            }

            var globalId = GlobalObjectId.GetGlobalObjectIdSlow(source).ToString();
            unchecked
            {
                const ulong offset = 14695981039346656037UL;
                const ulong prime = 1099511628211UL;
                var hash = offset;
                for (var i = 0; i < globalId.Length; i++)
                {
                    hash ^= globalId[i];
                    hash *= prime;
                }

                hash &= 0x7FFFFFFFFFFFFFFFUL;
                return hash == 0UL ? 1UL : hash;
            }
        }

        public static bool TryCreateTiles(
            BoxCollider source,
            SurfaceProfile profile,
            SurfaceUpdateScheduler scheduler,
            IPhysicsDiagnosticsSink diagnostics,
            float preferredTileSize,
            ulong firstStableId,
            out GameObject tileRoot,
            out string errorCode)
        {
            return TryCreateTiles(
                source,
                profile,
                scheduler,
                null,
                diagnostics,
                preferredTileSize,
                firstStableId,
                out tileRoot,
                out errorCode);
        }

        public static bool TryCreateTiles(
            BoxCollider source,
            SurfaceProfile profile,
            SurfaceUpdateScheduler scheduler,
            FluidReceiverRegistry receiverRegistry,
            IPhysicsDiagnosticsSink diagnostics,
            float preferredTileSize,
            ulong firstStableId,
            out GameObject tileRoot,
            out string errorCode)
        {
            tileRoot = null;
            errorCode = string.Empty;
            if (!TryValidateRequest(
                    source,
                    profile,
                    scheduler,
                    preferredTileSize,
                    firstStableId,
                    out var columns,
                    out var rows,
                    out errorCode))
            {
                return false;
            }

            var tileCount = columns * rows;
            if (firstStableId > ulong.MaxValue - (ulong)(tileCount - 1))
            {
                errorCode = StableIdOverflowCode;
                return false;
            }

            var usedIds = CollectLoadedStableIds();
            for (var index = 0; index < tileCount; index++)
            {
                if (usedIds.Contains(firstStableId + (ulong)index))
                {
                    errorCode = DuplicateStableIdCode;
                    return false;
                }
            }

            Undo.IncrementCurrentGroup();
            var undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Create Wet Surface Collider Tiles");
            try
            {
                tileRoot = new GameObject(TileRootName);
                tileRoot.SetActive(true);
                Undo.RegisterCreatedObjectUndo(
                    tileRoot,
                    "Create Wet Surface Collider Tiles");
                Undo.SetTransformParent(
                    tileRoot.transform,
                    source.transform,
                    "Parent Wet Surface Collider Tiles");
                tileRoot.transform.localPosition = Vector3.zero;
                tileRoot.transform.localRotation = Quaternion.identity;
                tileRoot.transform.localScale = Vector3.one;
                tileRoot.layer = source.gameObject.layer;
                tileRoot.isStatic = source.gameObject.isStatic;

                var tileSizeX = source.size.x / columns;
                var tileSizeZ = source.size.z / rows;
                var minimumX = source.center.x - source.size.x * 0.5f;
                var minimumZ = source.center.z - source.size.z * 0.5f;
                var tileIndex = 0;
                for (var row = 0; row < rows; row++)
                {
                    for (var column = 0; column < columns; column++)
                    {
                        CreateTile(
                            source,
                            profile,
                            scheduler,
                            receiverRegistry,
                            diagnostics,
                            tileRoot.transform,
                            row,
                            column,
                            tileSizeX,
                            tileSizeZ,
                            minimumX,
                            minimumZ,
                            firstStableId + (ulong)tileIndex);
                        tileIndex++;
                    }
                }

                Undo.RecordObject(source, "Disable Source Collider After Tiling");
                source.enabled = false;
                tileRoot.SetActive(true);
                EditorUtility.SetDirty(source);
                Undo.CollapseUndoOperations(undoGroup);
                Selection.activeGameObject = tileRoot;
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, source);
                Undo.RevertAllDownToGroup(undoGroup);
                tileRoot = null;
                errorCode = CreationFailedCode;
                return false;
            }
        }

        private static bool TryValidateRequest(
            BoxCollider source,
            SurfaceProfile profile,
            SurfaceUpdateScheduler scheduler,
            float preferredTileSize,
            ulong firstStableId,
            out int columns,
            out int rows,
            out string errorCode)
        {
            columns = 0;
            rows = 0;
            errorCode = string.Empty;
            if (source == null)
            {
                errorCode = SourceMissingCode;
                return false;
            }

            if (!source.enabled)
            {
                errorCode = SourceDisabledCode;
                return false;
            }

            if (profile == null)
            {
                errorCode = ProfileMissingCode;
                return false;
            }

            if (!profile.IsValid(out _))
            {
                errorCode = ProfileInvalidCode;
                return false;
            }

            if (scheduler == null)
            {
                errorCode = SchedulerMissingCode;
                return false;
            }

            if (!IsFinite(preferredTileSize) ||
                preferredTileSize < MinimumTileSize ||
                preferredTileSize > MaximumTileSize)
            {
                errorCode = TileSizeInvalidCode;
                return false;
            }

            if (!HasUniformPositiveScale(source.transform))
            {
                errorCode = NonuniformScaleCode;
                return false;
            }

            if (HasExistingTiles(source))
            {
                errorCode = ExistingTilesCode;
                return false;
            }

            if (firstStableId == 0UL)
            {
                errorCode = StableIdInvalidCode;
                return false;
            }

            var uniformScale = source.transform.lossyScale.x;
            var worldWidth = source.size.x * uniformScale;
            var worldDepth = source.size.z * uniformScale;
            if (!IsFinitePositive(source.size.x) ||
                !IsFinitePositive(source.size.y) ||
                !IsFinitePositive(source.size.z) ||
                worldWidth < MinimumTileSize ||
                worldDepth < MinimumTileSize)
            {
                errorCode = SourceBoundsInvalidCode;
                return false;
            }

            columns = CalculateTileCount(worldWidth, preferredTileSize);
            rows = CalculateTileCount(worldDepth, preferredTileSize);
            if (columns <= 0 || rows <= 0)
            {
                errorCode = SourceBoundsInvalidCode;
                return false;
            }

            return true;
        }

        private static void CreateTile(
            BoxCollider source,
            SurfaceProfile profile,
            SurfaceUpdateScheduler scheduler,
            FluidReceiverRegistry receiverRegistry,
            IPhysicsDiagnosticsSink diagnostics,
            Transform parent,
            int row,
            int column,
            float tileSizeX,
            float tileSizeZ,
            float minimumX,
            float minimumZ,
            ulong stableId)
        {
            var tile = new GameObject($"WetSurfaceTile_{row + 1:00}_{column + 1:00}");
            tile.SetActive(false);
            Undo.RegisterCreatedObjectUndo(tile, "Create Wet Surface Tile");
            Undo.SetTransformParent(tile.transform, parent, "Parent Wet Surface Tile");
            tile.transform.localPosition = new Vector3(
                minimumX + (column + 0.5f) * tileSizeX,
                source.center.y,
                minimumZ + (row + 0.5f) * tileSizeZ);
            tile.transform.localRotation = Quaternion.identity;
            tile.transform.localScale = Vector3.one;
            tile.layer = source.gameObject.layer;
            tile.isStatic = source.gameObject.isStatic;

            var tileCollider = Undo.AddComponent<BoxCollider>(tile);
            tileCollider.center = Vector3.zero;
            tileCollider.size = new Vector3(tileSizeX, source.size.y, tileSizeZ);
            tileCollider.isTrigger = source.isTrigger;
            tileCollider.sharedMaterial = source.sharedMaterial;
            tileCollider.includeLayers = source.includeLayers;
            tileCollider.excludeLayers = source.excludeLayers;
            tileCollider.layerOverridePriority = source.layerOverridePriority;
            tileCollider.providesContacts = source.providesContacts;
            tileCollider.hasModifiableContacts = false;

            var surface = Undo.AddComponent<WettableSurface>(tile);
            var binding = Undo.AddComponent<FluidReceiverBinding>(tile);
            tile.SetActive(true);
            Undo.RecordObject(surface, "Configure Wet Surface Tile");
            surface.Configure(stableId, tileCollider, profile, scheduler, diagnostics);
            EditorUtility.SetDirty(surface);
            Undo.RecordObject(binding, "Configure Wet Surface Fluid Receiver");
            binding.Configure(
                surface,
                new Collider[] { tileCollider },
                new[] { 1 },
                receiverRegistry);
            EditorUtility.SetDirty(binding);
        }

        private static HashSet<ulong> CollectLoadedStableIds()
        {
            var result = new HashSet<ulong>();
            var loaded = Object.FindObjectsByType<WettableSurface>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            for (var i = 0; i < loaded.Length; i++)
            {
                if (loaded[i] != null && loaded[i].StableId != 0UL)
                {
                    result.Add(loaded[i].StableId);
                }
            }

            return result;
        }

        private static bool IsFinitePositive(float value)
        {
            return IsFinite(value) && value > 0f;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }

    internal sealed class WetSurfaceTileAuthoringWindow : EditorWindow
    {
        [SerializeField]
        private BoxCollider source;

        [SerializeField]
        private SurfaceProfile profile;

        [SerializeField]
        private SurfaceUpdateScheduler scheduler;

        [SerializeField]
        private FluidReceiverRegistry receiverRegistry;

        [SerializeField]
        private MonoBehaviour diagnosticsSinkSource;

        [SerializeField]
        private float preferredTileSize = 1.5f;

        [SerializeField]
        private string firstStableId = "1";

        private string lastErrorCode;

        private void OnEnable()
        {
            TryUseSelection();
        }

        private void OnSelectionChange()
        {
            TryUseSelection();
            Repaint();
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Collider-only Wet Surface Tiles", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "1~2m BoxCollider tile만 생성합니다. Render mesh는 복제하지 않으며, " +
                "원본 collider는 Undo 가능한 방식으로 비활성화됩니다.",
                MessageType.Info);
            source = (BoxCollider)EditorGUILayout.ObjectField(
                "Source Box Collider",
                source,
                typeof(BoxCollider),
                true);
            profile = (SurfaceProfile)EditorGUILayout.ObjectField(
                "Surface Profile",
                profile,
                typeof(SurfaceProfile),
                false);
            scheduler = (SurfaceUpdateScheduler)EditorGUILayout.ObjectField(
                "Update Scheduler",
                scheduler,
                typeof(SurfaceUpdateScheduler),
                true);
            receiverRegistry = (FluidReceiverRegistry)EditorGUILayout.ObjectField(
                "Fluid Receiver Registry",
                receiverRegistry,
                typeof(FluidReceiverRegistry),
                true);
            diagnosticsSinkSource = (MonoBehaviour)EditorGUILayout.ObjectField(
                "Diagnostics Sink",
                diagnosticsSinkSource,
                typeof(MonoBehaviour),
                true);
            preferredTileSize = EditorGUILayout.FloatField(
                "Preferred Tile Size (m)",
                preferredTileSize);
            firstStableId = EditorGUILayout.TextField("First Stable ID", firstStableId);

            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(source == null))
            {
                if (GUILayout.Button("Use Suggested Stable ID"))
                {
                    firstStableId = WetSurfaceTileAuthoring
                        .GenerateSuggestedStableId(source)
                        .ToString();
                }
            }

            if (GUILayout.Button("Create Collider Tiles"))
            {
                CreateTiles();
            }

            if (!string.IsNullOrEmpty(lastErrorCode))
            {
                EditorGUILayout.HelpBox(lastErrorCode, MessageType.Error);
            }
        }

        private void TryUseSelection()
        {
            var selected = Selection.activeGameObject;
            var selectedCollider = selected != null
                ? selected.GetComponent<BoxCollider>()
                : null;
            if (selectedCollider == null || selectedCollider == source)
            {
                return;
            }

            source = selectedCollider;
            firstStableId = WetSurfaceTileAuthoring
                .GenerateSuggestedStableId(source)
                .ToString();
        }

        private void CreateTiles()
        {
            if (!ulong.TryParse(firstStableId, out var parsedStableId))
            {
                lastErrorCode = WetSurfaceTileAuthoring.StableIdInvalidCode;
                return;
            }

            var diagnostics = diagnosticsSinkSource as IPhysicsDiagnosticsSink;
            if (diagnosticsSinkSource != null && diagnostics == null)
            {
                lastErrorCode = "SURFACE_TILE_DIAGNOSTICS_TYPE_INVALID";
                return;
            }

            if (!WetSurfaceTileAuthoring.TryCreateTiles(
                    source,
                    profile,
                    scheduler,
                    receiverRegistry,
                    diagnostics,
                    preferredTileSize,
                    parsedStableId,
                    out _,
                    out lastErrorCode))
            {
                return;
            }

            lastErrorCode = string.Empty;
        }
    }
}
