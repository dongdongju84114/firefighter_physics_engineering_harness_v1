using System.Collections.Generic;
using UnityEngine;

namespace FireCoop.Game
{
    public static class ApartmentInteriorFactory
    {
        public static InteractiveHouseholdProp CreateChair(
            Transform parent,
            Vector3 position,
            Quaternion rotation,
            ulong stableId,
            string displayName,
            Material material,
            FireCoopGamePalette palette,
            ref int generated)
        {
            var root = CreateRoot(parent, displayName, position, rotation);
            Part(root, "Seat", PrimitiveType.Cube, new Vector3(0f, 0.52f, 0f),
                new Vector3(0.72f, 0.12f, 0.72f), material, ref generated);
            Part(root, "Back", PrimitiveType.Cube, new Vector3(0f, 1.02f, 0.31f),
                new Vector3(0.72f, 0.90f, 0.12f), material, ref generated);
            for (var x = -1; x <= 1; x += 2)
            {
                for (var z = -1; z <= 1; z += 2)
                {
                    Part(root, "Chair Leg", PrimitiveType.Cylinder,
                        new Vector3(x * 0.27f, 0.25f, z * 0.27f),
                        new Vector3(0.055f, 0.25f, 0.055f),
                        palette.Steel, ref generated);
                }
            }

            return Complete(
                root,
                stableId,
                displayName,
                HouseholdPropSize.Medium,
                3.2f);
        }

        public static InteractiveHouseholdProp CreateKettle(
            Transform parent,
            Vector3 position,
            Quaternion rotation,
            ulong stableId,
            FireCoopGamePalette palette,
            ref int generated)
        {
            const string displayName = "TEA KETTLE";
            var root = CreateRoot(parent, displayName, position, rotation);
            Part(root, "Kettle Body", PrimitiveType.Sphere, new Vector3(0f, 0.25f, 0f),
                new Vector3(0.50f, 0.42f, 0.50f), palette.Steel, ref generated);
            Part(root, "Kettle Base", PrimitiveType.Cylinder, new Vector3(0f, 0.07f, 0f),
                new Vector3(0.24f, 0.06f, 0.24f), palette.Black, ref generated);
            Part(root, "Kettle Lid", PrimitiveType.Cylinder, new Vector3(0f, 0.47f, 0f),
                new Vector3(0.20f, 0.035f, 0.20f), palette.Black, ref generated);
            Part(root, "Spout", PrimitiveType.Cylinder, new Vector3(0.30f, 0.30f, 0f),
                new Vector3(0.075f, 0.30f, 0.075f), palette.Steel, ref generated,
                Quaternion.Euler(0f, 0f, -55f));
            Part(root, "Handle Top", PrimitiveType.Cube, new Vector3(0f, 0.66f, 0f),
                new Vector3(0.48f, 0.06f, 0.07f), palette.Black, ref generated);
            Part(root, "Handle Left", PrimitiveType.Cube, new Vector3(-0.22f, 0.54f, 0f),
                new Vector3(0.06f, 0.25f, 0.07f), palette.Black, ref generated);
            Part(root, "Handle Right", PrimitiveType.Cube, new Vector3(0.22f, 0.54f, 0f),
                new Vector3(0.06f, 0.25f, 0.07f), palette.Black, ref generated);
            return Complete(root, stableId, displayName, HouseholdPropSize.Small, 1.1f);
        }

        public static InteractiveHouseholdProp CreateCookingPot(
            Transform parent,
            Vector3 position,
            Quaternion rotation,
            ulong stableId,
            FireCoopGamePalette palette,
            ref int generated)
        {
            const string displayName = "COOKING POT";
            var root = CreateRoot(parent, displayName, position, rotation);
            Part(root, "Pot Body", PrimitiveType.Cylinder, new Vector3(0f, 0.18f, 0f),
                new Vector3(0.30f, 0.18f, 0.30f), palette.Steel, ref generated);
            Part(root, "Pot Lid", PrimitiveType.Cylinder, new Vector3(0f, 0.39f, 0f),
                new Vector3(0.32f, 0.035f, 0.32f), palette.ConcreteDark, ref generated);
            Part(root, "Lid Knob", PrimitiveType.Sphere, new Vector3(0f, 0.47f, 0f),
                new Vector3(0.10f, 0.08f, 0.10f), palette.Black, ref generated);
            Part(root, "Left Handle", PrimitiveType.Cube, new Vector3(-0.40f, 0.26f, 0f),
                new Vector3(0.24f, 0.08f, 0.12f), palette.Black, ref generated);
            Part(root, "Right Handle", PrimitiveType.Cube, new Vector3(0.40f, 0.26f, 0f),
                new Vector3(0.24f, 0.08f, 0.12f), palette.Black, ref generated);
            return Complete(root, stableId, displayName, HouseholdPropSize.Small, 1.6f);
        }

        public static InteractiveHouseholdProp CreateFryingPan(
            Transform parent,
            Vector3 position,
            Quaternion rotation,
            ulong stableId,
            FireCoopGamePalette palette,
            ref int generated)
        {
            const string displayName = "FRYING PAN";
            var root = CreateRoot(parent, displayName, position, rotation);
            Part(root, "Pan", PrimitiveType.Cylinder, new Vector3(0f, 0.10f, 0f),
                new Vector3(0.34f, 0.08f, 0.34f), palette.Black, ref generated);
            Part(root, "Pan Rim", PrimitiveType.Cylinder, new Vector3(0f, 0.17f, 0f),
                new Vector3(0.36f, 0.025f, 0.36f), palette.Steel, ref generated);
            Part(root, "Pan Handle", PrimitiveType.Cube, new Vector3(0.62f, 0.12f, 0f),
                new Vector3(0.74f, 0.10f, 0.14f), palette.Black, ref generated);
            return Complete(root, stableId, displayName, HouseholdPropSize.Small, 0.85f);
        }

        public static InteractiveHouseholdProp CreateMug(
            Transform parent,
            Vector3 position,
            Quaternion rotation,
            ulong stableId,
            FireCoopGamePalette palette,
            ref int generated)
        {
            const string displayName = "CERAMIC MUG";
            var root = CreateRoot(parent, displayName, position, rotation);
            Part(root, "Mug", PrimitiveType.Cylinder, new Vector3(0f, 0.16f, 0f),
                new Vector3(0.15f, 0.16f, 0.15f), palette.Ceramic, ref generated);
            Part(root, "Mug Handle Top", PrimitiveType.Cube, new Vector3(0.20f, 0.23f, 0f),
                new Vector3(0.18f, 0.045f, 0.055f), palette.Ceramic, ref generated);
            Part(root, "Mug Handle Bottom", PrimitiveType.Cube, new Vector3(0.20f, 0.10f, 0f),
                new Vector3(0.18f, 0.045f, 0.055f), palette.Ceramic, ref generated);
            return Complete(root, stableId, displayName, HouseholdPropSize.Small, 0.45f);
        }

        public static InteractiveHouseholdProp CreateRiceCooker(
            Transform parent,
            Vector3 position,
            Quaternion rotation,
            ulong stableId,
            FireCoopGamePalette palette,
            ref int generated)
        {
            const string displayName = "RICE COOKER";
            var root = CreateRoot(parent, displayName, position, rotation);
            Part(root, "Cooker Body", PrimitiveType.Cylinder, new Vector3(0f, 0.25f, 0f),
                new Vector3(0.34f, 0.25f, 0.34f), palette.White, ref generated);
            Part(root, "Cooker Lid", PrimitiveType.Cylinder, new Vector3(0f, 0.53f, 0f),
                new Vector3(0.35f, 0.045f, 0.35f), palette.ConcreteDark, ref generated);
            Part(root, "Cooker Display", PrimitiveType.Cube, new Vector3(0f, 0.22f, -0.35f),
                new Vector3(0.28f, 0.14f, 0.04f), palette.NetworkCyan, ref generated);
            return Complete(root, stableId, displayName, HouseholdPropSize.Medium, 3.8f);
        }

        public static InteractiveHouseholdProp CreateTelevision(
            Transform parent,
            Vector3 position,
            Quaternion rotation,
            ulong stableId,
            FireCoopGamePalette palette,
            ref int generated)
        {
            const string displayName = "TELEVISION";
            var root = CreateRoot(parent, displayName, position, rotation);
            Part(root, "TV Chassis", PrimitiveType.Cube, new Vector3(0f, 0.72f, 0f),
                new Vector3(1.45f, 0.86f, 0.18f), palette.Black, ref generated);
            Part(root, "TV Screen", PrimitiveType.Cube, new Vector3(0f, 0.72f, -0.10f),
                new Vector3(1.29f, 0.70f, 0.035f), palette.Window, ref generated);
            Part(root, "TV Stand", PrimitiveType.Cube, new Vector3(0f, 0.20f, 0f),
                new Vector3(0.62f, 0.10f, 0.42f), palette.Steel, ref generated);
            return Complete(root, stableId, displayName, HouseholdPropSize.Medium, 7.5f);
        }

        public static InteractiveHouseholdProp CreateDiningTable(
            Transform parent,
            Vector3 position,
            Quaternion rotation,
            ulong stableId,
            string displayName,
            FireCoopGamePalette palette,
            ref int generated)
        {
            var root = CreateRoot(parent, displayName, position, rotation);
            Part(root, "Table Top", PrimitiveType.Cube, new Vector3(0f, 0.80f, 0f),
                new Vector3(2.25f, 0.16f, 1.10f), palette.Wood, ref generated);
            for (var x = -1; x <= 1; x += 2)
            {
                for (var z = -1; z <= 1; z += 2)
                {
                    Part(root, "Table Leg", PrimitiveType.Cube,
                        new Vector3(x * 0.88f, 0.39f, z * 0.38f),
                        new Vector3(0.13f, 0.78f, 0.13f),
                        palette.WoodDark, ref generated);
                }
            }

            return Complete(root, stableId, displayName, HouseholdPropSize.Heavy, 24f);
        }

        public static InteractiveHouseholdProp CreateSofa(
            Transform parent,
            Vector3 position,
            Quaternion rotation,
            ulong stableId,
            string displayName,
            Material fabric,
            FireCoopGamePalette palette,
            ref int generated)
        {
            var root = CreateRoot(parent, displayName, position, rotation);
            Part(root, "Sofa Base", PrimitiveType.Cube, new Vector3(0f, 0.34f, 0f),
                new Vector3(2.55f, 0.48f, 1.00f), palette.WoodDark, ref generated);
            Part(root, "Sofa Seat", PrimitiveType.Cube, new Vector3(0f, 0.62f, -0.05f),
                new Vector3(2.25f, 0.24f, 0.82f), fabric, ref generated);
            Part(root, "Sofa Back", PrimitiveType.Cube, new Vector3(0f, 1.12f, 0.40f),
                new Vector3(2.45f, 0.85f, 0.24f), fabric, ref generated);
            Part(root, "Left Arm", PrimitiveType.Cube, new Vector3(-1.19f, 0.83f, 0f),
                new Vector3(0.24f, 0.54f, 1.02f), fabric, ref generated);
            Part(root, "Right Arm", PrimitiveType.Cube, new Vector3(1.19f, 0.83f, 0f),
                new Vector3(0.24f, 0.54f, 1.02f), fabric, ref generated);
            return Complete(root, stableId, displayName, HouseholdPropSize.Heavy, 32f);
        }

        public static InteractiveHouseholdProp CreateBookcase(
            Transform parent,
            Vector3 position,
            Quaternion rotation,
            ulong stableId,
            string displayName,
            FireCoopGamePalette palette,
            ref int generated)
        {
            var root = CreateRoot(parent, displayName, position, rotation);
            Part(root, "Bookcase Back", PrimitiveType.Cube, new Vector3(0f, 1.15f, 0.20f),
                new Vector3(1.55f, 2.30f, 0.15f), palette.WoodDark, ref generated);
            Part(root, "Bookcase Left", PrimitiveType.Cube, new Vector3(-0.72f, 1.15f, 0f),
                new Vector3(0.14f, 2.30f, 0.48f), palette.Wood, ref generated);
            Part(root, "Bookcase Right", PrimitiveType.Cube, new Vector3(0.72f, 1.15f, 0f),
                new Vector3(0.14f, 2.30f, 0.48f), palette.Wood, ref generated);
            for (var shelf = 0; shelf < 4; shelf++)
            {
                Part(root, "Bookcase Shelf", PrimitiveType.Cube,
                    new Vector3(0f, 0.10f + shelf * 0.68f, 0f),
                    new Vector3(1.50f, 0.10f, 0.48f), palette.Wood, ref generated);
            }

            return Complete(root, stableId, displayName, HouseholdPropSize.Heavy, 38f);
        }

        public static InteractiveHouseholdProp CreateRefrigerator(
            Transform parent,
            Vector3 position,
            Quaternion rotation,
            ulong stableId,
            string displayName,
            FireCoopGamePalette palette,
            ref int generated)
        {
            var root = CreateRoot(parent, displayName, position, rotation);
            Part(root, "Refrigerator Body", PrimitiveType.Cube, new Vector3(0f, 1.05f, 0f),
                new Vector3(1.20f, 2.10f, 0.92f), palette.White, ref generated);
            Part(root, "Freezer Seam", PrimitiveType.Cube, new Vector3(0f, 1.38f, -0.47f),
                new Vector3(1.08f, 0.04f, 0.035f), palette.ConcreteDark, ref generated);
            Part(root, "Door Handle", PrimitiveType.Cube, new Vector3(0.42f, 1.16f, -0.51f),
                new Vector3(0.07f, 0.65f, 0.07f), palette.Steel, ref generated);
            return Complete(root, stableId, displayName, HouseholdPropSize.Heavy, 46f);
        }

        public static InteractiveHouseholdProp CreateBed(
            Transform parent,
            Vector3 position,
            Quaternion rotation,
            ulong stableId,
            string displayName,
            Material blanket,
            FireCoopGamePalette palette,
            ref int generated)
        {
            var root = CreateRoot(parent, displayName, position, rotation);
            Part(root, "Bed Frame", PrimitiveType.Cube, new Vector3(0f, 0.30f, 0f),
                new Vector3(1.65f, 0.34f, 2.35f), palette.WoodDark, ref generated);
            Part(root, "Mattress", PrimitiveType.Cube, new Vector3(0f, 0.55f, 0f),
                new Vector3(1.55f, 0.32f, 2.20f), palette.White, ref generated);
            Part(root, "Blanket", PrimitiveType.Cube, new Vector3(0f, 0.74f, -0.35f),
                new Vector3(1.47f, 0.09f, 1.35f), blanket, ref generated);
            Part(root, "Pillow", PrimitiveType.Cube, new Vector3(0f, 0.76f, 0.77f),
                new Vector3(1.05f, 0.16f, 0.42f), palette.Ceramic, ref generated);
            return Complete(root, stableId, displayName, HouseholdPropSize.Heavy, 42f);
        }

        private static Transform CreateRoot(
            Transform parent,
            string displayName,
            Vector3 position,
            Quaternion rotation)
        {
            var root = new GameObject($"Interactive Prop - {displayName}").transform;
            root.SetParent(parent, false);
            root.SetPositionAndRotation(position, rotation);
            return root;
        }

        private static GameObject Part(
            Transform parent,
            string name,
            PrimitiveType type,
            Vector3 localPosition,
            Vector3 localScale,
            Material material,
            ref int generated,
            Quaternion? rotation = null)
        {
            generated++;
            return ProceduralSceneUtility.CreatePrimitive(
                parent,
                name,
                type,
                localPosition,
                localScale,
                material,
                rotation,
                true);
        }

        private static InteractiveHouseholdProp Complete(
            Transform root,
            ulong stableId,
            string displayName,
            HouseholdPropSize size,
            float mass)
        {
            var supportHeight = root.position.y;
            UnityEngine.Physics.SyncTransforms();
            var colliders = new List<Collider>(root.GetComponentsInChildren<Collider>());
            var lowestPoint = float.PositiveInfinity;
            for (var i = 0; i < colliders.Count; i++)
            {
                if (colliders[i] != null)
                {
                    lowestPoint = Mathf.Min(lowestPoint, colliders[i].bounds.min.y);
                }
            }

            if (!float.IsInfinity(lowestPoint))
            {
                root.position += Vector3.up * (supportHeight - lowestPoint);
            }

            var body = root.gameObject.AddComponent<Rigidbody>();
            body.mass = Mathf.Max(0.1f, mass);
            body.useGravity = true;
            body.linearDamping = size == HouseholdPropSize.Small ? 0.18f : 0.32f;
            body.angularDamping = size == HouseholdPropSize.Small ? 0.20f : 0.58f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = size == HouseholdPropSize.Small
                ? CollisionDetectionMode.ContinuousDynamic
                : CollisionDetectionMode.ContinuousSpeculative;
            body.maxLinearVelocity = size == HouseholdPropSize.Small ? 9f : 6f;
            body.maxAngularVelocity = size == HouseholdPropSize.Small ? 24f : 12f;

            var prop = root.gameObject.AddComponent<InteractiveHouseholdProp>();
            prop.ConfigureDefinition(
                stableId,
                displayName,
                size,
                body,
                colliders.ToArray(),
                supportHeight);
            body.WakeUp();
            return prop;
        }
    }
}
