using UnityEngine;

namespace FireCoop.Game
{
    public readonly struct TrainingYardLayout
    {
        public Vector3 PlayerSpawn { get; }
        public Transform HydrantOutlet { get; }
        public Vector3[] FirePositions { get; }
        public string[] FireNames { get; }
        public int GeneratedPartCount { get; }

        public TrainingYardLayout(
            Vector3 playerSpawn,
            Transform hydrantOutlet,
            Vector3[] firePositions,
            string[] fireNames,
            int generatedPartCount)
        {
            PlayerSpawn = playerSpawn;
            HydrantOutlet = hydrantOutlet;
            FirePositions = firePositions;
            FireNames = fireNames;
            GeneratedPartCount = generatedPartCount;
        }
    }

    public static class TrainingYardMapBuilder
    {
        public static TrainingYardLayout Build(
            Transform parent,
            FireCoopGamePalette palette)
        {
            var generated = 0;
            var mapRoot = new GameObject("Procedural Training Yard").transform;
            mapRoot.SetParent(parent, false);

            CreateGround(mapRoot, palette, ref generated);
            CreateStation(mapRoot, palette, ref generated);
            CreateTrainingTower(mapRoot, palette, ref generated);
            CreateContainers(mapRoot, palette, ref generated);
            CreateFireTruck(mapRoot, palette, ref generated);
            CreateFences(mapRoot, palette, ref generated);
            CreatePropsAndMarkings(mapRoot, palette, ref generated);
            var hydrant = CreateHydrant(mapRoot, palette, ref generated);
            CreateYardLights(mapRoot, palette, ref generated);

            var firePositions = new[]
            {
                new Vector3(-7.8f, 0.03f, 7.6f),
                new Vector3(0.1f, 0.03f, 10.7f),
                new Vector3(10.5f, 3.62f, 7.24f),
                new Vector3(-4.3f, 0.03f, 1.3f),
            };
            var fireNames = new[]
            {
                "CONTAINER A",
                "LOADING BAY",
                "TOWER LEVEL 2",
                "VEHICLE PROP",
            };
            CreateFireScenarioProps(mapRoot, palette, firePositions, ref generated);

            return new TrainingYardLayout(
                new Vector3(0f, 0.05f, -6.4f),
                hydrant,
                firePositions,
                fireNames,
                generated);
        }

        private static void CreateGround(
            Transform parent,
            FireCoopGamePalette palette,
            ref int generated)
        {
            Box(parent, "Training Yard Asphalt", new Vector3(0f, -0.22f, 4f),
                new Vector3(35f, 0.42f, 35f), palette.Asphalt, true, ref generated);
            Box(parent, "Station Apron", new Vector3(0f, -0.005f, 10.8f),
                new Vector3(17f, 0.045f, 9f), palette.Concrete, false, ref generated);
            Box(parent, "Entry Road", new Vector3(0f, -0.005f, -9.8f),
                new Vector3(9f, 0.045f, 7f), palette.ConcreteDark, false, ref generated);

            for (var z = -12f; z <= 17f; z += 2.4f)
            {
                Box(parent, "Road Center Mark", new Vector3(0f, 0.025f, z),
                    new Vector3(0.12f, 0.025f, 1.2f), palette.SafetyYellow, false,
                    ref generated);
            }

            Box(parent, "Wet Lab Border Left", new Vector3(-2.15f, 0.025f, 4f),
                new Vector3(0.06f, 0.025f, 2.65f), palette.NetworkCyan, false,
                ref generated);
            Box(parent, "Wet Lab Border Right", new Vector3(2.15f, 0.025f, 4f),
                new Vector3(0.06f, 0.025f, 2.65f), palette.NetworkCyan, false,
                ref generated);
            Box(parent, "Wet Lab Border Front", new Vector3(0f, 0.025f, 2.7f),
                new Vector3(4.35f, 0.025f, 0.06f), palette.NetworkCyan, false,
                ref generated);
            Box(parent, "Wet Lab Border Back", new Vector3(0f, 0.025f, 5.3f),
                new Vector3(4.35f, 0.025f, 0.06f), palette.NetworkCyan, false,
                ref generated);
            CreateText(
                parent,
                "WET SURFACE LAB",
                new Vector3(0f, 0.04f, 2.42f),
                Quaternion.Euler(90f, 0f, 0f),
                0.10f,
                new Color(0.18f, 0.80f, 1f));
            generated++;
        }

        private static void CreateStation(
            Transform parent,
            FireCoopGamePalette palette,
            ref int generated)
        {
            var station = new GameObject("Fire Training Station").transform;
            station.SetParent(parent, false);
            Box(station, "Station Main Block", new Vector3(0f, 3.1f, 16.1f),
                new Vector3(17f, 6.2f, 4.3f), palette.ConcreteDark, true,
                ref generated);
            Box(station, "Station Fascia", new Vector3(0f, 6.0f, 13.84f),
                new Vector3(17.4f, 0.55f, 0.35f), palette.FireRed, false,
                ref generated);
            Box(station, "Bay Door Left", new Vector3(-4.2f, 2.3f, 13.88f),
                new Vector3(6.4f, 4.45f, 0.18f), palette.Steel, false,
                ref generated);
            Box(station, "Bay Door Right", new Vector3(4.2f, 2.3f, 13.88f),
                new Vector3(6.4f, 4.45f, 0.18f), palette.Steel, false,
                ref generated);
            for (var y = 0.45f; y <= 4.25f; y += 0.62f)
            {
                Box(station, "Bay Door Seam", new Vector3(-4.2f, y, 13.76f),
                    new Vector3(6.15f, 0.035f, 0.04f), palette.Black, false,
                    ref generated);
                Box(station, "Bay Door Seam", new Vector3(4.2f, y, 13.76f),
                    new Vector3(6.15f, 0.035f, 0.04f), palette.Black, false,
                    ref generated);
            }

            CreateText(
                station,
                "FIRECOOP  |  TRAINING COMMAND",
                new Vector3(0f, 5.95f, 13.62f),
                Quaternion.identity,
                0.12f,
                new Color(1f, 0.76f, 0.18f));
            generated++;

            for (var x = -7f; x <= 7f; x += 2.8f)
            {
                Box(station, "Roof Vent", new Vector3(x, 6.55f, 16.2f),
                    new Vector3(0.9f, 0.45f, 0.9f), palette.Black, false,
                    ref generated);
            }
        }

        private static void CreateTrainingTower(
            Transform parent,
            FireCoopGamePalette palette,
            ref int generated)
        {
            var tower = new GameObject("Training Tower").transform;
            tower.SetParent(parent, false);
            Box(tower, "Tower Block", new Vector3(10.5f, 4.2f, 11.2f),
                new Vector3(5.4f, 8.4f, 5.4f), palette.ConcreteDark, true,
                ref generated);
            Box(tower, "Tower Stripe", new Vector3(10.5f, 7.2f, 8.45f),
                new Vector3(5.6f, 0.42f, 0.25f), palette.FireRed, false,
                ref generated);
            for (var level = 1; level <= 3; level++)
            {
                var y = level * 2.15f;
                Box(tower, $"Tower Window {level}", new Vector3(10.5f, y, 8.42f),
                    new Vector3(1.5f, 1.15f, 0.12f), palette.Window, false,
                    ref generated);
                Box(tower, $"Tower Balcony {level}", new Vector3(10.5f, y - 0.75f, 7.9f),
                    new Vector3(4.7f, 0.18f, 1.2f), palette.Steel, true,
                    ref generated);
                Box(tower, $"Tower Balcony Rail {level}", new Vector3(10.5f, y - 0.10f, 7.35f),
                    new Vector3(4.7f, 0.09f, 0.09f), palette.SafetyYellow, false,
                    ref generated);
            }

            CreateText(
                tower,
                "TOWER 04",
                new Vector3(10.5f, 8.0f, 8.31f),
                Quaternion.identity,
                0.12f,
                Color.white);
            generated++;
        }

        private static void CreateContainers(
            Transform parent,
            FireCoopGamePalette palette,
            ref int generated)
        {
            CreateContainer(parent, new Vector3(-10.6f, 1.35f, 9.2f),
                new Vector3(5.8f, 2.7f, 2.6f), palette.FireRed, "A-17", ref generated);
            CreateContainer(parent, new Vector3(-11.5f, 1.35f, 13.0f),
                new Vector3(5.6f, 2.7f, 2.6f), palette.NetworkCyan, "B-04", ref generated);
        }

        private static void CreateContainer(
            Transform parent,
            Vector3 position,
            Vector3 scale,
            Material material,
            string code,
            ref int generated)
        {
            var root = new GameObject($"Container {code}").transform;
            root.SetParent(parent, false);
            Box(root, "Container Body", position, scale, material, true, ref generated);
            for (var x = -2.35f; x <= 2.35f; x += 0.58f)
            {
                Box(root, "Container Rib", position + new Vector3(x, 0f, -scale.z * 0.51f),
                    new Vector3(0.08f, scale.y * 0.92f, 0.10f), material, false,
                    ref generated);
            }

            CreateText(
                root,
                $"FIRECOOP  {code}",
                position + new Vector3(0f, 0f, -scale.z * 0.53f),
                Quaternion.identity,
                0.08f,
                Color.white);
            generated++;
        }

        private static void CreateFireTruck(
            Transform parent,
            FireCoopGamePalette palette,
            ref int generated)
        {
            var truck = new GameObject("Procedural Fire Engine").transform;
            truck.SetParent(parent, false);
            var basePosition = new Vector3(-10.3f, 0f, -4.2f);
            Box(truck, "Engine Body", basePosition + new Vector3(0f, 1.35f, 0f),
                new Vector3(6.3f, 2.1f, 2.45f), palette.FireRed, true,
                ref generated);
            Box(truck, "Engine Cab", basePosition + new Vector3(2.0f, 2.1f, 0f),
                new Vector3(2.2f, 2.4f, 2.35f), palette.FireRed, true,
                ref generated);
            Box(truck, "Cab Windshield", basePosition + new Vector3(3.12f, 2.45f, 0f),
                new Vector3(0.12f, 1.05f, 1.75f), palette.Window, false,
                ref generated);
            Box(truck, "White Equipment Stripe", basePosition + new Vector3(-0.4f, 1.55f, -1.24f),
                new Vector3(5.3f, 0.27f, 0.06f), palette.White, false,
                ref generated);
            Box(truck, "Roof Ladder", basePosition + new Vector3(-0.6f, 2.62f, 0f),
                new Vector3(4.7f, 0.12f, 0.42f), palette.Steel, false,
                ref generated);
            for (var x = -1.9f; x <= 2.1f; x += 4f)
            {
                for (var z = -1.20f; z <= 1.20f; z += 2.4f)
                {
                    Cylinder(
                        truck,
                        "Engine Wheel",
                        basePosition + new Vector3(x, 0.72f, z),
                        new Vector3(0.52f, 0.20f, 0.52f),
                        palette.Rubber,
                        Quaternion.Euler(90f, 0f, 0f),
                        false,
                        ref generated);
                    Cylinder(
                        truck,
                        "Wheel Hub",
                        basePosition + new Vector3(x, 0.72f, z * 1.01f),
                        new Vector3(0.22f, 0.215f, 0.22f),
                        palette.Steel,
                        Quaternion.Euler(90f, 0f, 0f),
                        false,
                        ref generated);
                }
            }

            Box(truck, "Emergency Light Red", basePosition + new Vector3(2.25f, 3.42f, -0.55f),
                new Vector3(0.42f, 0.16f, 0.28f), palette.FireOrange, false,
                ref generated);
            Box(truck, "Emergency Light Blue", basePosition + new Vector3(2.25f, 3.42f, 0.55f),
                new Vector3(0.42f, 0.16f, 0.28f), palette.NetworkCyan, false,
                ref generated);
        }

        private static void CreateFences(
            Transform parent,
            FireCoopGamePalette palette,
            ref int generated)
        {
            for (var z = -12f; z <= 18f; z += 3f)
            {
                CreateFencePost(parent, new Vector3(-17.2f, 1.25f, z), palette, ref generated);
                CreateFencePost(parent, new Vector3(17.2f, 1.25f, z), palette, ref generated);
            }

            for (var x = -15f; x <= 15f; x += 3f)
            {
                CreateFencePost(parent, new Vector3(x, 1.25f, 18.0f), palette, ref generated);
                if (Mathf.Abs(x) > 4f)
                {
                    CreateFencePost(parent, new Vector3(x, 1.25f, -13.0f), palette, ref generated);
                }
            }

            Box(parent, "Fence Left Rail", new Vector3(-17.2f, 1.25f, 3f),
                new Vector3(0.08f, 0.08f, 30f), palette.Steel, false, ref generated);
            Box(parent, "Fence Right Rail", new Vector3(17.2f, 1.25f, 3f),
                new Vector3(0.08f, 0.08f, 30f), palette.Steel, false, ref generated);
            Box(parent, "Fence Rear Rail", new Vector3(0f, 1.25f, 18f),
                new Vector3(34f, 0.08f, 0.08f), palette.Steel, false, ref generated);

            CreateInvisibleBoundary(
                parent,
                "Yard Boundary Left",
                new Vector3(-17.2f, 1.5f, 4f),
                new Vector3(0.24f, 3f, 35f),
                palette,
                ref generated);
            CreateInvisibleBoundary(
                parent,
                "Yard Boundary Right",
                new Vector3(17.2f, 1.5f, 4f),
                new Vector3(0.24f, 3f, 35f),
                palette,
                ref generated);
            CreateInvisibleBoundary(
                parent,
                "Yard Boundary Rear",
                new Vector3(0f, 1.5f, 18f),
                new Vector3(34f, 3f, 0.24f),
                palette,
                ref generated);
            CreateInvisibleBoundary(
                parent,
                "Yard Boundary Front",
                new Vector3(0f, 1.5f, -13f),
                new Vector3(34f, 3f, 0.24f),
                palette,
                ref generated);
        }

        private static void CreateInvisibleBoundary(
            Transform parent,
            string name,
            Vector3 position,
            Vector3 scale,
            FireCoopGamePalette palette,
            ref int generated)
        {
            var boundary = Box(
                parent,
                name,
                position,
                scale,
                palette.Steel,
                true,
                ref generated);
            var renderer = boundary.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.enabled = false;
            }
        }

        private static void CreateFencePost(
            Transform parent,
            Vector3 position,
            FireCoopGamePalette palette,
            ref int generated)
        {
            Cylinder(parent, "Fence Post", position, new Vector3(0.07f, 1.25f, 0.07f),
                palette.Steel, Quaternion.identity, false, ref generated);
        }

        private static void CreatePropsAndMarkings(
            Transform parent,
            FireCoopGamePalette palette,
            ref int generated)
        {
            for (var i = 0; i < 8; i++)
            {
                var side = i % 2 == 0 ? -1f : 1f;
                var z = -1.4f + (i / 2) * 1.1f;
                CreateCone(parent, new Vector3(side * 2.75f, 0f, z), palette, ref generated);
            }

            for (var i = 0; i < 5; i++)
            {
                Box(parent, "Equipment Barrier", new Vector3(5.8f + i * 0.65f, 0.48f, -4.7f),
                    new Vector3(0.12f, 0.95f, 2.2f),
                    i % 2 == 0 ? palette.SafetyYellow : palette.Black,
                    false,
                    ref generated);
            }

            Box(parent, "Mission Start Line", new Vector3(0f, 0.03f, -5.0f),
                new Vector3(5.5f, 0.025f, 0.12f), palette.White, false,
                ref generated);
            CreateText(
                parent,
                "ENGINE 04  //  START ZONE",
                new Vector3(0f, 0.04f, -5.35f),
                Quaternion.Euler(90f, 0f, 0f),
                0.09f,
                Color.white);
            generated++;
        }

        private static Transform CreateHydrant(
            Transform parent,
            FireCoopGamePalette palette,
            ref int generated)
        {
            var hydrant = new GameObject("Hydrant Supply").transform;
            hydrant.SetParent(parent, false);
            hydrant.position = new Vector3(-7.0f, 0f, -7.0f);
            Cylinder(hydrant, "Hydrant Body", new Vector3(-7f, 0.52f, -7f),
                new Vector3(0.28f, 0.52f, 0.28f), palette.FireRed,
                Quaternion.identity, true, ref generated);
            Cylinder(hydrant, "Hydrant Cap", new Vector3(-7f, 1.07f, -7f),
                new Vector3(0.38f, 0.10f, 0.38f), palette.SafetyYellow,
                Quaternion.identity, false, ref generated);
            Cylinder(hydrant, "Hydrant Side Port", new Vector3(-6.62f, 0.64f, -7f),
                new Vector3(0.22f, 0.25f, 0.22f), palette.Steel,
                Quaternion.Euler(0f, 0f, 90f), false, ref generated);
            var outlet = new GameObject("Hydrant Hose Outlet").transform;
            outlet.SetParent(hydrant, false);
            outlet.position = new Vector3(-6.38f, 0.64f, -7f);
            return outlet;
        }

        private static void CreateYardLights(
            Transform parent,
            FireCoopGamePalette palette,
            ref int generated)
        {
            var positions = new[]
            {
                new Vector3(-14f, 0f, -9f),
                new Vector3(14f, 0f, -9f),
                new Vector3(-14f, 0f, 8f),
                new Vector3(14f, 0f, 6f),
            };
            for (var i = 0; i < positions.Length; i++)
            {
                var position = positions[i];
                Cylinder(parent, "Yard Light Pole", position + Vector3.up * 3.2f,
                    new Vector3(0.07f, 3.2f, 0.07f), palette.Steel,
                    Quaternion.identity, false, ref generated);
                Box(parent, "Yard Light Head", position + new Vector3(0f, 6.35f, 0.25f),
                    new Vector3(0.65f, 0.20f, 0.55f), palette.White, false,
                    ref generated);
                var lightObject = new GameObject("Yard Area Light");
                lightObject.transform.SetParent(parent, false);
                lightObject.transform.position = position + new Vector3(0f, 5.9f, 0f);
                var light = lightObject.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(0.72f, 0.87f, 1f);
                light.range = 11f;
                light.intensity = 1.15f;
                light.shadows = LightShadows.None;
                generated++;
            }
        }

        private static void CreateFireScenarioProps(
            Transform parent,
            FireCoopGamePalette palette,
            Vector3[] firePositions,
            ref int generated)
        {
            Box(parent, "Container Fire Pallet", firePositions[0] + new Vector3(0f, 0.22f, 0f),
                new Vector3(1.8f, 0.42f, 1.5f), palette.ConcreteDark, true,
                ref generated);
            for (var i = -1; i <= 1; i++)
            {
                Box(parent, "Loading Bay Crate", firePositions[1] + new Vector3(i * 0.65f, 0.38f, 0f),
                    new Vector3(0.58f, 0.76f, 0.72f), palette.Concrete, true,
                    ref generated);
            }

            Box(parent, "Vehicle Prop Chassis", firePositions[3] + new Vector3(0f, 0.45f, 0f),
                new Vector3(3.0f, 0.70f, 1.55f), palette.ConcreteDark, true,
                ref generated);
            Box(parent, "Vehicle Prop Cabin", firePositions[3] + new Vector3(0.35f, 1.05f, 0f),
                new Vector3(1.35f, 0.75f, 1.40f), palette.Steel, true,
                ref generated);
        }

        private static void CreateCone(
            Transform parent,
            Vector3 position,
            FireCoopGamePalette palette,
            ref int generated)
        {
            Cylinder(parent, "Safety Cone", position + Vector3.up * 0.24f,
                new Vector3(0.18f, 0.25f, 0.18f), palette.FireOrange,
                Quaternion.identity, false, ref generated);
            Box(parent, "Cone Base", position + Vector3.up * 0.035f,
                new Vector3(0.48f, 0.07f, 0.48f), palette.Rubber, false,
                ref generated);
        }

        private static void CreateText(
            Transform parent,
            string value,
            Vector3 position,
            Quaternion rotation,
            float characterSize,
            Color color)
        {
            var textObject = new GameObject($"Label - {value}");
            textObject.transform.SetParent(parent, false);
            textObject.transform.SetPositionAndRotation(position, rotation);
            var text = textObject.AddComponent<TextMesh>();
            text.text = value;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.fontSize = 64;
            text.characterSize = characterSize;
            text.fontStyle = FontStyle.Bold;
            text.color = color;
        }

        private static GameObject Box(
            Transform parent,
            string name,
            Vector3 position,
            Vector3 scale,
            Material material,
            bool collider,
            ref int generated)
        {
            generated++;
            return ProceduralSceneUtility.CreateWorldBox(
                parent,
                name,
                position,
                scale,
                material,
                collider);
        }

        private static GameObject Cylinder(
            Transform parent,
            string name,
            Vector3 position,
            Vector3 scale,
            Material material,
            Quaternion rotation,
            bool collider,
            ref int generated)
        {
            generated++;
            return ProceduralSceneUtility.CreateWorldCylinder(
                parent,
                name,
                position,
                scale,
                material,
                rotation,
                collider);
        }
    }
}
