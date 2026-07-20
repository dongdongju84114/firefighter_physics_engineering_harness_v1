using UnityEngine;

namespace FireCoop.Game
{
    [DisallowMultipleComponent]
    public sealed class ProceduralFirefighterView : MonoBehaviour
    {
        private Transform visualRoot;
        private Transform aimRig;
        private Transform leftLegPivot;
        private Transform rightLegPivot;
        private Transform leftArmRoot;
        private Transform rightArmRoot;
        private TextMesh peerLabel;
        private bool initialized;
        private bool localPlayer;

        public Transform NozzleOutlet { get; private set; }
        public Transform HoseAttachment { get; private set; }
        public Transform Chest { get; private set; }
        public Vector3 BodyForward =>
            visualRoot != null ? visualRoot.forward : transform.forward;
        public string PeerLabel => peerLabel != null ? peerLabel.text : string.Empty;
        public int GeneratedPartCount { get; private set; }

        public void Build(
            FireCoopGamePalette palette,
            Material accentMaterial,
            string displayName,
            bool isLocalPlayer)
        {
            if (initialized || palette == null || accentMaterial == null)
            {
                return;
            }

            initialized = true;
            localPlayer = isLocalPlayer;
            gameObject.name = isLocalPlayer
                ? "Player Firefighter"
                : $"Loopback Firefighter - {displayName}";

            visualRoot = CreateNode("Visual Rig", transform);
            CreateBody(palette, accentMaterial);
            CreateAimRig(palette, accentMaterial);
            CreateEquipment(palette, accentMaterial);
            if (!isLocalPlayer)
            {
                CreatePeerLabel(displayName, accentMaterial.color);
            }
        }

        public void SetPresentation(
            float move01,
            float bodyFacingOffsetDegrees,
            float aimPitchDegrees,
            float pressure01,
            bool spraying,
            float time)
        {
            if (!initialized)
            {
                return;
            }

            move01 = Mathf.Clamp01(move01);
            pressure01 = Mathf.Clamp01(pressure01);
            var stride = Mathf.Sin(time * Mathf.Lerp(4f, 10f, move01)) *
                         31f * move01;
            leftLegPivot.localRotation = Quaternion.Euler(stride, 0f, 0f);
            rightLegPivot.localRotation = Quaternion.Euler(-stride, 0f, 0f);
            var bob = Mathf.Abs(Mathf.Sin(time * 9f)) * 0.035f * move01;
            visualRoot.localPosition = new Vector3(0f, bob, 0f);
            var bodyRotation = Quaternion.Euler(0f, bodyFacingOffsetDegrees, 0f);
            visualRoot.localRotation = bodyRotation;

            var recoil = spraying
                ? Mathf.Sin(time * 22f) * 1.4f * pressure01
                : 0f;
            aimRig.localRotation = Quaternion.Inverse(bodyRotation) *
                                   Quaternion.Euler(
                                       -Mathf.Clamp(aimPitchDegrees, -28f, 48f) + recoil,
                                       0f,
                                       0f);
            leftArmRoot.localRotation = Quaternion.Euler(
                0f,
                0f,
                spraying ? -2f - pressure01 * 2f : 0f);
            rightArmRoot.localRotation = Quaternion.Euler(
                0f,
                0f,
                spraying ? 2f + pressure01 * 2f : 0f);

            if (peerLabel != null && Camera.main != null)
            {
                var direction = peerLabel.transform.position - Camera.main.transform.position;
                if (direction.sqrMagnitude > 0.001f)
                {
                    peerLabel.transform.rotation = Quaternion.LookRotation(direction.normalized);
                }
            }
        }

        private void CreateBody(FireCoopGamePalette palette, Material accent)
        {
            var pelvis = ProceduralSceneUtility.CreatePrimitive(
                visualRoot,
                "Turnout Pants",
                PrimitiveType.Cube,
                new Vector3(0f, 0.92f, 0f),
                new Vector3(0.58f, 0.38f, 0.36f),
                palette.NavyLight);
            Count(pelvis);

            var torso = ProceduralSceneUtility.CreatePrimitive(
                visualRoot,
                "Turnout Coat",
                PrimitiveType.Cube,
                new Vector3(0f, 1.48f, 0f),
                new Vector3(0.76f, 0.82f, 0.42f),
                palette.Navy);
            Chest = torso.transform;
            Count(torso);

            Count(ProceduralSceneUtility.CreatePrimitive(
                visualRoot,
                "Chest Reflective Stripe",
                PrimitiveType.Cube,
                new Vector3(0f, 1.39f, 0.217f),
                new Vector3(0.80f, 0.075f, 0.025f),
                palette.Reflective));
            Count(ProceduralSceneUtility.CreatePrimitive(
                visualRoot,
                "Waist Reflective Stripe",
                PrimitiveType.Cube,
                new Vector3(0f, 1.13f, 0.217f),
                new Vector3(0.73f, 0.065f, 0.025f),
                palette.SafetyYellow));

            CreateHeadAndHelmet(palette, accent);
            CreateLegs(palette);
        }

        private void CreateHeadAndHelmet(FireCoopGamePalette palette, Material accent)
        {
            Count(ProceduralSceneUtility.CreatePrimitive(
                visualRoot,
                "Head",
                PrimitiveType.Sphere,
                new Vector3(0f, 2.07f, 0.01f),
                new Vector3(0.42f, 0.48f, 0.40f),
                palette.Skin));
            Count(ProceduralSceneUtility.CreatePrimitive(
                visualRoot,
                "Helmet Crown",
                PrimitiveType.Sphere,
                new Vector3(0f, 2.25f, -0.01f),
                new Vector3(0.58f, 0.33f, 0.55f),
                accent));
            Count(ProceduralSceneUtility.CreatePrimitive(
                visualRoot,
                "Helmet Brim",
                PrimitiveType.Cylinder,
                new Vector3(0f, 2.18f, 0f),
                new Vector3(0.36f, 0.035f, 0.36f),
                palette.Rubber));
            Count(ProceduralSceneUtility.CreatePrimitive(
                visualRoot,
                "Helmet Shield",
                PrimitiveType.Cube,
                new Vector3(0f, 2.25f, 0.285f),
                new Vector3(0.19f, 0.20f, 0.035f),
                palette.White,
                Quaternion.Euler(-10f, 0f, 0f)));
            Count(ProceduralSceneUtility.CreatePrimitive(
                visualRoot,
                "Face Visor",
                PrimitiveType.Cube,
                new Vector3(0f, 2.08f, 0.235f),
                new Vector3(0.36f, 0.18f, 0.022f),
                palette.Window,
                Quaternion.Euler(7f, 0f, 0f)));
        }

        private void CreateLegs(FireCoopGamePalette palette)
        {
            leftLegPivot = CreateNode("Left Leg Pivot", visualRoot);
            leftLegPivot.localPosition = new Vector3(-0.18f, 0.86f, 0f);
            rightLegPivot = CreateNode("Right Leg Pivot", visualRoot);
            rightLegPivot.localPosition = new Vector3(0.18f, 0.86f, 0f);
            CreateLeg(leftLegPivot, palette, "Left");
            CreateLeg(rightLegPivot, palette, "Right");
        }

        private void CreateLeg(Transform pivot, FireCoopGamePalette palette, string side)
        {
            Count(ProceduralSceneUtility.CreatePrimitive(
                pivot,
                $"{side} Trouser Leg",
                PrimitiveType.Capsule,
                new Vector3(0f, -0.36f, 0f),
                new Vector3(0.24f, 0.40f, 0.24f),
                palette.NavyLight));
            Count(ProceduralSceneUtility.CreatePrimitive(
                pivot,
                $"{side} Leg Stripe",
                PrimitiveType.Cylinder,
                new Vector3(0f, -0.50f, 0f),
                new Vector3(0.145f, 0.035f, 0.145f),
                palette.Reflective));
            Count(ProceduralSceneUtility.CreatePrimitive(
                pivot,
                $"{side} Boot",
                PrimitiveType.Cube,
                new Vector3(0f, -0.77f, 0.08f),
                new Vector3(0.30f, 0.30f, 0.48f),
                palette.Rubber));
        }

        private void CreateAimRig(FireCoopGamePalette palette, Material accent)
        {
            aimRig = CreateNode("Hose Aim Rig", visualRoot);
            aimRig.localPosition = new Vector3(0f, 1.58f, 0f);
            leftArmRoot = CreateNode("Left Arm", aimRig);
            rightArmRoot = CreateNode("Right Arm", aimRig);

            CreateArm(
                leftArmRoot,
                palette,
                "Left",
                new Vector3(-0.39f, 0.17f, 0f),
                new Vector3(-0.16f, -0.08f, 0.58f));
            CreateArm(
                rightArmRoot,
                palette,
                "Right",
                new Vector3(0.39f, 0.17f, 0f),
                new Vector3(0.18f, -0.03f, 0.78f));

            var nozzleRoot = CreateNode("Visual Nozzle", aimRig);
            nozzleRoot.localPosition = new Vector3(0.08f, -0.04f, 0.83f);
            Count(ProceduralSceneUtility.CreatePrimitive(
                nozzleRoot,
                "Nozzle Barrel",
                PrimitiveType.Cylinder,
                Vector3.zero,
                new Vector3(0.095f, 0.29f, 0.095f),
                palette.Steel,
                Quaternion.Euler(90f, 0f, 0f)));
            Count(ProceduralSceneUtility.CreatePrimitive(
                nozzleRoot,
                "Nozzle Grip",
                PrimitiveType.Cube,
                new Vector3(0f, -0.16f, -0.04f),
                new Vector3(0.10f, 0.28f, 0.11f),
                palette.Rubber,
                Quaternion.Euler(-12f, 0f, 0f)));
            Count(ProceduralSceneUtility.CreatePrimitive(
                nozzleRoot,
                "Nozzle Guard",
                PrimitiveType.Cylinder,
                new Vector3(0f, 0f, 0.31f),
                new Vector3(0.14f, 0.07f, 0.14f),
                accent,
                Quaternion.Euler(90f, 0f, 0f)));

            NozzleOutlet = CreateNode("Nozzle Outlet", nozzleRoot);
            NozzleOutlet.localPosition = new Vector3(0f, 0f, 0.42f);
        }

        private void CreateArm(
            Transform parent,
            FireCoopGamePalette palette,
            string side,
            Vector3 shoulder,
            Vector3 hand)
        {
            var elbow = Vector3.Lerp(shoulder, hand, 0.54f) +
                        new Vector3(side == "Left" ? -0.08f : 0.08f, -0.12f, 0f);
            CreateSegment(parent, $"{side} Upper Arm", shoulder, elbow, 0.14f, palette.Navy);
            CreateSegment(parent, $"{side} Forearm", elbow, hand, 0.125f, palette.NavyLight);
            Count(ProceduralSceneUtility.CreatePrimitive(
                parent,
                $"{side} Glove",
                PrimitiveType.Sphere,
                hand,
                new Vector3(0.24f, 0.20f, 0.25f),
                palette.Rubber));
        }

        private void CreateEquipment(FireCoopGamePalette palette, Material accent)
        {
            var equipmentRoot = CreateNode("SCBA Equipment", visualRoot);
            Count(ProceduralSceneUtility.CreatePrimitive(
                equipmentRoot,
                "SCBA Backplate",
                PrimitiveType.Cube,
                new Vector3(0f, 1.48f, -0.26f),
                new Vector3(0.48f, 0.78f, 0.14f),
                palette.Black));
            Count(ProceduralSceneUtility.CreatePrimitive(
                equipmentRoot,
                "Air Cylinder Left",
                PrimitiveType.Cylinder,
                new Vector3(-0.13f, 1.48f, -0.39f),
                new Vector3(0.13f, 0.34f, 0.13f),
                palette.Steel));
            Count(ProceduralSceneUtility.CreatePrimitive(
                equipmentRoot,
                "Air Cylinder Right",
                PrimitiveType.Cylinder,
                new Vector3(0.13f, 1.48f, -0.39f),
                new Vector3(0.13f, 0.34f, 0.13f),
                palette.Steel));
            Count(ProceduralSceneUtility.CreatePrimitive(
                equipmentRoot,
                "SCBA Valve",
                PrimitiveType.Sphere,
                new Vector3(0f, 1.93f, -0.39f),
                new Vector3(0.18f, 0.16f, 0.18f),
                accent));
            HoseAttachment = CreateNode("Hose Attachment", equipmentRoot);
            HoseAttachment.localPosition = new Vector3(-0.30f, 1.12f, -0.25f);
        }

        private void CreatePeerLabel(string displayName, Color accentColor)
        {
            var labelObject = new GameObject("Peer Status Label");
            labelObject.transform.SetParent(visualRoot, false);
            labelObject.transform.localPosition = new Vector3(0f, 2.72f, 0f);
            peerLabel = labelObject.AddComponent<TextMesh>();
            peerLabel.text = displayName;
            peerLabel.anchor = TextAnchor.LowerCenter;
            peerLabel.alignment = TextAlignment.Center;
            peerLabel.fontSize = 48;
            peerLabel.characterSize = 0.035f;
            peerLabel.color = accentColor;
            peerLabel.fontStyle = FontStyle.Bold;
        }

        private void CreateSegment(
            Transform parent,
            string name,
            Vector3 start,
            Vector3 end,
            float radius,
            Material material)
        {
            var direction = end - start;
            var length = direction.magnitude;
            if (length <= 0.001f)
            {
                return;
            }

            var rotation = Quaternion.FromToRotation(Vector3.up, direction / length);
            Count(ProceduralSceneUtility.CreatePrimitive(
                parent,
                name,
                PrimitiveType.Capsule,
                (start + end) * 0.5f,
                new Vector3(radius, length * 0.5f, radius),
                material,
                rotation));
        }

        private static Transform CreateNode(string name, Transform parent)
        {
            var node = new GameObject(name).transform;
            node.SetParent(parent, false);
            return node;
        }

        private void Count(GameObject generated)
        {
            if (generated != null)
            {
                GeneratedPartCount++;
            }
        }
    }
}
