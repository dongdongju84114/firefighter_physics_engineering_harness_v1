using System;
using System.Collections.Generic;
using UnityEngine;

namespace FireCoop.Game
{
    public enum RescueCivilianState : byte
    {
        Trapped,
        Following,
        Rescued,
    }

    [DisallowMultipleComponent]
    public sealed class RescueCivilian : MonoBehaviour
    {
        private const float BreadcrumbSpacing = 0.38f;
        private const int FollowBreadcrumbLag = 3;
        private const int MaximumBreadcrumbCount = 320;
        private const float EscortSpeed = 3.65f;
        private const float TurnSharpness = 9f;
        private const float CollisionRadius = 0.30f;
        private const float CollisionBottomHeight = 0.38f;
        private const float CollisionTopHeight = 1.72f;
        private const float CollisionSkin = 0.035f;
        private const float MinimumMoveDistance = 0.001f;
        private const float MinimumSlideRatio = 0.20f;
        private const int MaximumSlideIterations = 3;
        private const int OverlapBufferCapacity = 32;
        private const int CastBufferCapacity = 32;

        private readonly List<Vector3> breadcrumbs = new List<Vector3>(64);
        private readonly Collider[] overlapBuffer = new Collider[OverlapBufferCapacity];
        private readonly RaycastHit[] castBuffer = new RaycastHit[CastBufferCapacity];

        private Transform visualRoot;
        private TextMesh statusLabel;
        private Renderer vestRenderer;
        private MaterialPropertyBlock propertyBlock;
        private Camera labelCamera;
        private Vector3 spawnPosition;
        private Quaternion spawnRotation;
        private Vector3 lastPlayerBreadcrumb;
        private float gaitPhase;

        public event Action<RescueCivilian, RescueCivilianState> StateChanged;

        public int CivilianId { get; private set; }
        public string DisplayName { get; private set; } = "CIVILIAN";
        public int RequiredFireIndex { get; private set; } = -1;
        public RescueCivilianState State { get; private set; }
        public bool IsRescued => State == RescueCivilianState.Rescued;
        public bool IsFollowing => State == RescueCivilianState.Following;
        public Vector3 InteractionPoint => transform.position + Vector3.up * 1.15f;
        public Vector3 SpawnPosition => spawnPosition;
        public int BreadcrumbCount => breadcrumbs.Count;

        public void Configure(
            int civilianId,
            string displayName,
            Vector3 position,
            int requiredFireIndex,
            FireCoopGamePalette palette)
        {
            CivilianId = civilianId;
            DisplayName = string.IsNullOrWhiteSpace(displayName)
                ? $"CIVILIAN {civilianId:00}"
                : displayName;
            RequiredFireIndex = requiredFireIndex;
            transform.SetPositionAndRotation(position, Quaternion.identity);
            spawnPosition = position;
            spawnRotation = Quaternion.identity;
            propertyBlock = new MaterialPropertyBlock();
            BuildVisual(palette);
            ResetCivilian();
        }

        public bool TryBeginEscort(bool roomIsSafe, Vector3 playerPosition)
        {
            if (State != RescueCivilianState.Trapped || !roomIsSafe)
            {
                return false;
            }

            breadcrumbs.Clear();
            lastPlayerBreadcrumb = playerPosition;
            breadcrumbs.Add(playerPosition);
            SetState(RescueCivilianState.Following);
            return true;
        }

        public void UpdateEscort(
            Vector3 playerPosition,
            Vector3 playerForward,
            float deltaTime)
        {
            if (State != RescueCivilianState.Following || deltaTime <= 0f)
            {
                return;
            }

            if ((playerPosition - lastPlayerBreadcrumb).sqrMagnitude >=
                BreadcrumbSpacing * BreadcrumbSpacing)
            {
                lastPlayerBreadcrumb = playerPosition;
                breadcrumbs.Add(playerPosition);
                if (breadcrumbs.Count > MaximumBreadcrumbCount)
                {
                    breadcrumbs.RemoveAt(0);
                }
            }

            Vector3 target;
            if (breadcrumbs.Count > FollowBreadcrumbLag)
            {
                target = breadcrumbs[0];
                if (PlanarDistance(transform.position, target) <= 0.18f)
                {
                    breadcrumbs.RemoveAt(0);
                    target = breadcrumbs.Count > 0
                        ? breadcrumbs[0]
                        : playerPosition - playerForward * 1.1f;
                }
            }
            else
            {
                target = playerPosition - playerForward * 1.1f;
            }

            target.y = spawnPosition.y;
            var current = transform.position;
            var desiredTravel = Vector3.MoveTowards(
                                    current,
                                    target,
                                    EscortSpeed * deltaTime) -
                                current;
            var next = MoveWithCollision(current, desiredTravel);
            var travel = next - current;
            transform.position = next;
            if (travel.sqrMagnitude > 0.0001f)
            {
                var direction = Vector3.ProjectOnPlane(travel, Vector3.up).normalized;
                transform.rotation = Quaternion.Slerp(
                    transform.rotation,
                    Quaternion.LookRotation(direction, Vector3.up),
                    1f - Mathf.Exp(-TurnSharpness * deltaTime));
                gaitPhase += travel.magnitude * 7f;
            }
        }

        private Vector3 MoveWithCollision(
            Vector3 startPosition,
            Vector3 desiredTravel)
        {
            desiredTravel.y = 0f;
            var position = startPosition;
            var remaining = desiredTravel;
            for (var iteration = 0;
                 iteration < MaximumSlideIterations &&
                 remaining.sqrMagnitude > MinimumMoveDistance * MinimumMoveDistance;
                 iteration++)
            {
                var distance = remaining.magnitude;
                var direction = remaining / distance;
                if (!TryGetClosestBlockingHit(
                        position,
                        direction,
                        distance + CollisionSkin,
                        out var hit))
                {
                    var candidate = position + remaining;
                    if (IsCollisionCapsuleClear(candidate))
                    {
                        position = candidate;
                    }

                    break;
                }

                var allowedDistance = Mathf.Clamp(
                    hit.distance - CollisionSkin,
                    0f,
                    distance);
                if (allowedDistance > MinimumMoveDistance)
                {
                    var candidate = position + direction * allowedDistance;
                    if (!IsCollisionCapsuleClear(candidate))
                    {
                        break;
                    }

                    position = candidate;
                }

                var consumed = direction * allowedDistance;
                var unconsumed = remaining - consumed;
                var planarNormal = Vector3.ProjectOnPlane(hit.normal, Vector3.up);
                if (planarNormal.sqrMagnitude <= 0.0001f)
                {
                    break;
                }

                planarNormal.Normalize();
                var slide = Vector3.ProjectOnPlane(unconsumed, planarNormal);
                slide.y = 0f;
                var minimumSlideDistance = unconsumed.magnitude * MinimumSlideRatio;
                if (slide.sqrMagnitude <
                    minimumSlideDistance * minimumSlideDistance)
                {
                    slide = GetAvoidanceTangent(
                                hit.collider,
                                position,
                                planarNormal) *
                            unconsumed.magnitude;
                }

                remaining = slide;
            }

            position.y = spawnPosition.y;
            return position;
        }

        private bool TryGetClosestBlockingHit(
            Vector3 position,
            Vector3 direction,
            float distance,
            out RaycastHit closestHit)
        {
            GetCollisionCapsule(position, out var bottom, out var top);
            var overlapCount = UnityEngine.Physics.OverlapCapsuleNonAlloc(
                bottom,
                top,
                CollisionRadius,
                overlapBuffer,
                ~0,
                QueryTriggerInteraction.Ignore);
            var hitCount = UnityEngine.Physics.CapsuleCastNonAlloc(
                bottom,
                top,
                CollisionRadius,
                direction,
                castBuffer,
                distance,
                ~0,
                QueryTriggerInteraction.Ignore);

            closestHit = default;
            var closestDistance = float.PositiveInfinity;
            for (var hitIndex = 0; hitIndex < hitCount; hitIndex++)
            {
                var hit = castBuffer[hitIndex];
                if (hit.collider == null)
                {
                    continue;
                }

                if (ContainsOverlap(hit.collider, overlapCount) &&
                    IsMovingOutOfOverlap(hit.collider, position, direction))
                {
                    continue;
                }

                if (hit.distance < closestDistance)
                {
                    closestHit = hit;
                    closestDistance = hit.distance;
                }
            }

            return !float.IsPositiveInfinity(closestDistance);
        }

        private bool ContainsOverlap(Collider collider, int overlapCount)
        {
            for (var overlapIndex = 0;
                 overlapIndex < overlapCount && overlapIndex < overlapBuffer.Length;
                 overlapIndex++)
            {
                if (overlapBuffer[overlapIndex] == collider)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsMovingOutOfOverlap(
            Collider collider,
            Vector3 position,
            Vector3 direction)
        {
            var bounds = collider.bounds;
            var boundsSample = new Vector3(
                position.x,
                bounds.center.y,
                position.z);
            var awayFromClosestPoint = boundsSample - bounds.ClosestPoint(boundsSample);
            awayFromClosestPoint.y = 0f;
            if (awayFromClosestPoint.sqrMagnitude <= 0.0001f)
            {
                awayFromClosestPoint = Vector3.ProjectOnPlane(
                    position - bounds.center,
                    Vector3.up);
            }

            return Vector3.Dot(direction, awayFromClosestPoint) > 0.0001f;
        }

        private Vector3 GetAvoidanceTangent(
            Collider collider,
            Vector3 position,
            Vector3 planarNormal)
        {
            var tangent = Vector3.Cross(Vector3.up, planarNormal).normalized;
            var awayFromCenter = Vector3.ProjectOnPlane(
                position - collider.bounds.center,
                Vector3.up);
            var side = Vector3.Dot(tangent, awayFromCenter);
            if (Mathf.Abs(side) <= 0.0001f)
            {
                side = (CivilianId & 1) == 0 ? 1f : -1f;
            }

            return side >= 0f ? tangent : -tangent;
        }

        private bool IsCollisionCapsuleClear(Vector3 position)
        {
            GetCollisionCapsule(position, out var bottom, out var top);
            var overlapCount = UnityEngine.Physics.OverlapCapsuleNonAlloc(
                bottom,
                top,
                CollisionRadius,
                overlapBuffer,
                ~0,
                QueryTriggerInteraction.Ignore);
            if (overlapCount <= 0)
            {
                return true;
            }

            // A full buffer is treated as blocked. This fails closed in a cluttered room
            // without allocating a larger temporary collection during escort updates.
            return false;
        }

        private static void GetCollisionCapsule(
            Vector3 position,
            out Vector3 bottom,
            out Vector3 top)
        {
            bottom = position + Vector3.up * CollisionBottomHeight;
            top = position + Vector3.up * CollisionTopHeight;
        }

        public bool TryCompleteRescue(Vector3 zoneCenter, float zoneRadius)
        {
            if (State != RescueCivilianState.Following || zoneRadius <= 0f)
            {
                return false;
            }

            if (PlanarDistance(transform.position, zoneCenter) > zoneRadius)
            {
                return false;
            }

            breadcrumbs.Clear();
            SetState(RescueCivilianState.Rescued);
            return true;
        }

        public void ResetCivilian()
        {
            breadcrumbs.Clear();
            transform.SetPositionAndRotation(spawnPosition, spawnRotation);
            gaitPhase = 0f;
            SetState(RescueCivilianState.Trapped, false);
        }

        public void UpdatePresentation(float time)
        {
            if (visualRoot == null)
            {
                return;
            }

            if (State == RescueCivilianState.Rescued)
            {
                visualRoot.localPosition = Vector3.up * 0.02f;
                visualRoot.localRotation = Quaternion.Euler(0f, 0f, -4f);
                return;
            }

            var movement = State == RescueCivilianState.Following
                ? Mathf.Sin(gaitPhase) * 5f
                : Mathf.Sin(time * 2.7f + CivilianId) * 1.8f;
            var cough = State == RescueCivilianState.Trapped
                ? Mathf.Max(0f, Mathf.Sin(time * 1.35f + CivilianId * 0.9f)) * 7f
                : 0f;
            visualRoot.localPosition = Vector3.up *
                                       (Mathf.Abs(Mathf.Sin(gaitPhase)) * 0.025f);
            visualRoot.localRotation = Quaternion.Euler(cough, 0f, movement);
        }

        private void LateUpdate()
        {
            if (statusLabel == null)
            {
                return;
            }

            labelCamera ??= Camera.main;
            if (labelCamera == null)
            {
                return;
            }

            var awayFromCamera = statusLabel.transform.position -
                                 labelCamera.transform.position;
            if (awayFromCamera.sqrMagnitude > 0.001f)
            {
                statusLabel.transform.rotation = Quaternion.LookRotation(
                    awayFromCamera.normalized,
                    Vector3.up);
            }
        }

        private void BuildVisual(FireCoopGamePalette palette)
        {
            visualRoot = new GameObject("Civilian Visual").transform;
            visualRoot.SetParent(transform, false);

            var trouserMaterial = CivilianId % 2 == 0
                ? palette.Navy
                : palette.ConcreteDark;
            var shirtMaterial = CivilianId % 3 == 0
                ? palette.NetworkPurple
                : CivilianId % 2 == 0
                    ? palette.NetworkCyan
                    : palette.NetworkGreen;

            CreatePart(
                "Torso",
                PrimitiveType.Capsule,
                new Vector3(0f, 1.18f, 0f),
                new Vector3(0.42f, 0.48f, 0.30f),
                shirtMaterial);
            vestRenderer = CreatePart(
                    "Rescue Vest",
                    PrimitiveType.Cube,
                    new Vector3(0f, 1.28f, -0.22f),
                    new Vector3(0.54f, 0.52f, 0.08f),
                    palette.SafetyYellow)
                .GetComponent<Renderer>();
            CreatePart(
                "Head",
                PrimitiveType.Sphere,
                new Vector3(0f, 1.88f, 0f),
                new Vector3(0.38f, 0.42f, 0.38f),
                palette.Skin);
            CreatePart(
                "Hair",
                PrimitiveType.Sphere,
                new Vector3(0f, 2.05f, 0.025f),
                new Vector3(0.40f, 0.20f, 0.40f),
                palette.Black);

            for (var side = -1; side <= 1; side += 2)
            {
                CreatePart(
                    side < 0 ? "Left Arm" : "Right Arm",
                    PrimitiveType.Capsule,
                    new Vector3(side * 0.34f, 1.18f, 0f),
                    new Vector3(0.14f, 0.40f, 0.14f),
                    shirtMaterial,
                    Quaternion.Euler(0f, 0f, side * 7f));
                CreatePart(
                    side < 0 ? "Left Leg" : "Right Leg",
                    PrimitiveType.Capsule,
                    new Vector3(side * 0.16f, 0.48f, 0f),
                    new Vector3(0.17f, 0.46f, 0.17f),
                    trouserMaterial);
                CreatePart(
                    side < 0 ? "Left Shoe" : "Right Shoe",
                    PrimitiveType.Cube,
                    new Vector3(side * 0.16f, 0.08f, 0.10f),
                    new Vector3(0.28f, 0.16f, 0.46f),
                    palette.Black);
            }

            var labelObject = new GameObject("Civilian Status Label");
            labelObject.transform.SetParent(transform, false);
            labelObject.transform.localPosition = new Vector3(0f, 2.55f, 0f);
            statusLabel = labelObject.AddComponent<TextMesh>();
            statusLabel.anchor = TextAnchor.MiddleCenter;
            statusLabel.alignment = TextAlignment.Center;
            statusLabel.fontSize = 52;
            statusLabel.characterSize = 0.055f;
            statusLabel.fontStyle = FontStyle.Bold;
        }

        private GameObject CreatePart(
            string name,
            PrimitiveType primitiveType,
            Vector3 localPosition,
            Vector3 localScale,
            Material material,
            Quaternion? rotation = null)
        {
            return ProceduralSceneUtility.CreatePrimitive(
                visualRoot,
                name,
                primitiveType,
                localPosition,
                localScale,
                material,
                rotation,
                false);
        }

        private void SetState(
            RescueCivilianState state,
            bool raiseEvent = true)
        {
            var changed = State != state;
            State = state;
            if (statusLabel != null)
            {
                switch (state)
                {
                    case RescueCivilianState.Trapped:
                        statusLabel.text = $"!  {DisplayName}\nNEEDS ASSISTANCE";
                        statusLabel.color = new Color(1f, 0.62f, 0.08f);
                        break;
                    case RescueCivilianState.Following:
                        statusLabel.text = $"↳  {DisplayName}\nESCORTING";
                        statusLabel.color = new Color(0.18f, 0.86f, 1f);
                        break;
                    default:
                        statusLabel.text = $"✓  {DisplayName}\nSAFE";
                        statusLabel.color = new Color(0.20f, 0.94f, 0.50f);
                        break;
                }
            }

            if (vestRenderer != null && propertyBlock != null)
            {
                var color = state switch
                {
                    RescueCivilianState.Trapped => new Color(1f, 0.35f, 0.04f),
                    RescueCivilianState.Following => new Color(0.10f, 0.70f, 1f),
                    _ => new Color(0.12f, 0.90f, 0.38f),
                };
                ProceduralSceneUtility.SetRendererColor(
                    vestRenderer,
                    propertyBlock,
                    color,
                    0.45f);
            }

            if (changed && raiseEvent)
            {
                StateChanged?.Invoke(this, state);
            }
        }

        private static float PlanarDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }
    }
}
