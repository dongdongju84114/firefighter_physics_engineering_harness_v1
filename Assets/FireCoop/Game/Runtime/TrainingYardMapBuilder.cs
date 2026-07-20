using UnityEngine;

namespace FireCoop.Game
{
    public readonly struct TrainingYardLayout
    {
        public Vector3 PlayerSpawn { get; }
        public Transform HydrantOutlet { get; }
        public Vector3[] FirePositions { get; }
        public Vector3[] FireApproachPositions { get; }
        public string[] FireNames { get; }
        public Vector3[] CivilianPositions { get; }
        public Vector3[] CivilianApproachPositions { get; }
        public Vector3[][] CivilianEvacuationRoutes { get; }
        public string[] CivilianNames { get; }
        public int[] CivilianRequiredFireIndices { get; }
        public Vector3 RescueZonePosition { get; }
        public float RescueZoneRadius { get; }
        public int GeneratedPartCount { get; }

        public TrainingYardLayout(
            Vector3 playerSpawn,
            Transform hydrantOutlet,
            Vector3[] firePositions,
            Vector3[] fireApproachPositions,
            string[] fireNames,
            Vector3[] civilianPositions,
            Vector3[] civilianApproachPositions,
            Vector3[][] civilianEvacuationRoutes,
            string[] civilianNames,
            int[] civilianRequiredFireIndices,
            Vector3 rescueZonePosition,
            float rescueZoneRadius,
            int generatedPartCount)
        {
            PlayerSpawn = playerSpawn;
            HydrantOutlet = hydrantOutlet;
            FirePositions = firePositions;
            FireApproachPositions = fireApproachPositions;
            FireNames = fireNames;
            CivilianPositions = civilianPositions;
            CivilianApproachPositions = civilianApproachPositions;
            CivilianEvacuationRoutes = civilianEvacuationRoutes;
            CivilianNames = civilianNames;
            CivilianRequiredFireIndices = civilianRequiredFireIndices;
            RescueZonePosition = rescueZonePosition;
            RescueZoneRadius = rescueZoneRadius;
            GeneratedPartCount = generatedPartCount;
        }
    }

    public static class TrainingYardMapBuilder
    {
        private const float DistrictCenterZ = 7f;
        private const float DistrictWidth = 144f;
        private const float DistrictDepth = 84f;
        private const float DistrictWestEdge = -72f;
        private const float DistrictEastEdge = 72f;
        private const float DistrictSouthEdge = -35f;
        private const float DistrictNorthEdge = 49f;

        public static TrainingYardLayout Build(
            Transform parent,
            FireCoopGamePalette palette)
        {
            var generated = 0;
            var mapRoot = new GameObject("Procedural Training Yard").transform;
            mapRoot.SetParent(parent, false);

            CreateGround(mapRoot, palette, ref generated);
            CreateExpandedDistrictAmenities(mapRoot, palette, ref generated);
            CreateStation(mapRoot, palette, ref generated);
            CreateTrainingTower(mapRoot, palette, ref generated);
            CreateContainers(mapRoot, palette, ref generated);
            CreateFireTruck(mapRoot, palette, ref generated);
            CreateFences(mapRoot, palette, ref generated);
            CreatePropsAndMarkings(mapRoot, palette, ref generated);
            var hydrant = CreateHydrant(mapRoot, palette, ref generated);
            CreateYardLights(mapRoot, palette, ref generated);
            CreateCorridorApartment(mapRoot, palette, ref generated);
            CreateTowerApartment(mapRoot, palette, ref generated);
            var rescueZone = CreateRescueZone(mapRoot, palette, ref generated);

            var firePositions = new[]
            {
                new Vector3(-7.8f, 0.03f, 7.6f),
                new Vector3(-4.3f, 0.03f, 1.3f),
                new Vector3(-44.0f, 1.13f, 13.1f),
                new Vector3(-25.0f, 0.03f, 7.0f),
                new Vector3(24.0f, 0.03f, 15.0f),
                new Vector3(42.4f, 0.03f, 2.5f),
            };
            var fireApproachPositions = new[]
            {
                new Vector3(-7.8f, 0.05f, 2.5f),
                new Vector3(-4.3f, 0.05f, -3.6f),
                new Vector3(-44.2f, 0.05f, 7.4f),
                new Vector3(-25.0f, 0.05f, 4.3f),
                new Vector3(23.5f, 0.05f, 9.5f),
                new Vector3(39.2f, 0.05f, 4.5f),
            };
            var fireNames = new[]
            {
                "CONTAINER A",
                "VEHICLE PROP",
                "CORRIDOR APT 101 KITCHEN",
                "CORRIDOR APT 103 LIVING",
                "TOWER APT 201 BEDROOM",
                "TOWER APT 204 KITCHEN",
            };
            CreateFireScenarioProps(mapRoot, palette, firePositions, ref generated);

            var civilianPositions = new[]
            {
                new Vector3(-40.9f, 0.05f, 14.1f),
                new Vector3(-23.2f, 0.05f, 12.8f),
                new Vector3(23.8f, 0.05f, 17.2f),
                new Vector3(42.5f, 0.05f, 4.6f),
            };
            var civilianNames = new[]
            {
                "CIVILIAN 101-A",
                "CIVILIAN 103-B",
                "CIVILIAN 201-A",
                "CIVILIAN 204-B",
            };
            var civilianApproachPositions = new[]
            {
                new Vector3(-40.9f, 0.05f, 12.7f),
                new Vector3(-24.7f, 0.05f, 12.05f),
                new Vector3(22.45f, 0.05f, 17.2f),
                new Vector3(44.2f, 0.05f, 4.6f),
            };
            var civilianEvacuationRoutes = new[]
            {
                new[]
                {
                    new Vector3(-42.2f, 0.05f, 11.35f),
                    new Vector3(-42.2f, 0.05f, 9.7f),
                    new Vector3(-41.3f, 0.05f, 8.8f),
                    new Vector3(-41.3f, 0.05f, 4.2f),
                    new Vector3(-41.0f, 0.05f, 1.8f),
                    new Vector3(-30.0f, 0.05f, -3.5f),
                    new Vector3(-15.0f, 0.05f, -10.0f),
                    rescueZone,
                },
                new[]
                {
                    new Vector3(-24.7f, 0.05f, 12.05f),
                    new Vector3(-26.65f, 0.05f, 11.35f),
                    new Vector3(-26.65f, 0.05f, 9.7f),
                    new Vector3(-22.0f, 0.05f, 8.8f),
                    new Vector3(-22.0f, 0.05f, 4.2f),
                    new Vector3(-25.0f, 0.05f, 3.8f),
                    new Vector3(-25.0f, 0.05f, 1.8f),
                    new Vector3(-25.0f, 0.05f, -2.8f),
                    new Vector3(-20.0f, 0.05f, -3.0f),
                    new Vector3(-16.0f, 0.05f, -5.5f),
                    rescueZone,
                },
                new[]
                {
                    new Vector3(22.35f, 0.05f, 13.55f),
                    new Vector3(23.5f, 0.05f, 13.0f),
                    new Vector3(23.5f, 0.05f, 11.5f),
                    new Vector3(24.5f, 0.05f, 9.0f),
                    new Vector3(20.4f, 0.05f, 9.0f),
                    new Vector3(14.0f, 0.05f, 4.0f),
                    new Vector3(8.0f, 0.05f, -5.0f),
                    rescueZone,
                },
                new[]
                {
                    new Vector3(40.3f, 0.05f, 4.1f),
                    new Vector3(39.4f, 0.05f, 4.3f),
                    new Vector3(39.5f, 0.05f, 6.4f),
                    new Vector3(32.2f, 0.05f, 6.3f),
                    new Vector3(27.0f, 0.05f, 6.3f),
                    new Vector3(24.5f, 0.05f, 9.0f),
                    new Vector3(20.4f, 0.05f, 9.0f),
                    new Vector3(14.0f, 0.05f, 4.0f),
                    new Vector3(8.0f, 0.05f, -5.0f),
                    rescueZone,
                },
            };
            var civilianRequiredFireIndices = new[] { 2, 3, 4, 5 };

            return new TrainingYardLayout(
                new Vector3(0f, 0.05f, -6.4f),
                hydrant,
                firePositions,
                fireApproachPositions,
                fireNames,
                civilianPositions,
                civilianApproachPositions,
                civilianEvacuationRoutes,
                civilianNames,
                civilianRequiredFireIndices,
                rescueZone,
                3.6f,
                generated);
        }

        private static void CreateGround(
            Transform parent,
            FireCoopGamePalette palette,
            ref int generated)
        {
            Box(parent, "Training District Asphalt",
                new Vector3(0f, -0.22f, DistrictCenterZ),
                new Vector3(DistrictWidth, 0.42f, DistrictDepth),
                palette.Asphalt, true, ref generated);
            Box(parent, "Station Apron", new Vector3(0f, -0.005f, 10.8f),
                new Vector3(17f, 0.045f, 9f), palette.Concrete, false, ref generated);
            Box(parent, "Entry Road", new Vector3(0f, -0.005f, -9.8f),
                new Vector3(11f, 0.045f, 17f), palette.ConcreteDark, false, ref generated);
            Box(parent, "Corridor Apartment Access", new Vector3(-28f, -0.005f, -1f),
                new Vector3(42f, 0.045f, 6f), palette.Concrete, false, ref generated);
            Box(parent, "Tower Apartment Access", new Vector3(29f, -0.005f, 8.5f),
                new Vector3(42f, 0.045f, 6f), palette.Concrete, false, ref generated);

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

        private static void CreateExpandedDistrictAmenities(
            Transform parent,
            FireCoopGamePalette palette,
            ref int generated)
        {
            var amenities = new GameObject("Expanded District Amenities").transform;
            amenities.SetParent(parent, false);

            Box(amenities, "West Service Road", new Vector3(-60f, -0.005f, 7f),
                new Vector3(13.5f, 0.045f, 77f), palette.ConcreteDark, false,
                ref generated);
            Box(amenities, "West Service Road Edge Outer",
                new Vector3(-66.65f, 0.025f, 7f),
                new Vector3(0.10f, 0.025f, 77f), palette.White, false,
                ref generated);
            Box(amenities, "West Service Road Edge Inner",
                new Vector3(-53.35f, 0.025f, 7f),
                new Vector3(0.10f, 0.025f, 77f), palette.White, false,
                ref generated);
            for (var z = -29f; z <= 43f; z += 6f)
            {
                Box(amenities, "West Service Road Center Mark",
                    new Vector3(-60f, 0.025f, z),
                    new Vector3(0.13f, 0.025f, 2.5f), palette.SafetyYellow, false,
                    ref generated);
            }

            Box(amenities, "North Connector Road", new Vector3(0f, -0.005f, 29f),
                new Vector3(126f, 0.045f, 7f), palette.ConcreteDark, false,
                ref generated);
            for (var x = -55f; x <= 55f; x += 6f)
            {
                Box(amenities, "North Connector Center Mark",
                    new Vector3(x, 0.025f, 29f),
                    new Vector3(2.6f, 0.025f, 0.13f), palette.SafetyYellow, false,
                    ref generated);
            }

            Box(amenities, "South Emergency Access",
                new Vector3(0f, -0.005f, -26.5f),
                new Vector3(11f, 0.045f, 17f), palette.ConcreteDark, false,
                ref generated);
            for (var z = -32f; z <= -21f; z += 4f)
            {
                Box(amenities, "South Emergency Access Center Mark",
                    new Vector3(0f, 0.025f, z),
                    new Vector3(0.13f, 0.025f, 1.8f), palette.SafetyYellow, false,
                    ref generated);
            }

            CreateEastMusterParking(amenities, palette, ref generated);
            CreateNorthRestPark(amenities, palette, ref generated);
        }

        private static void CreateEastMusterParking(
            Transform parent,
            FireCoopGamePalette palette,
            ref int generated)
        {
            var parking = new GameObject("East Fire Crew Muster Parking").transform;
            parking.SetParent(parent, false);
            Box(parking, "Muster Parking Surface", new Vector3(59f, -0.005f, 8f),
                new Vector3(22f, 0.045f, 38f), palette.Concrete, false,
                ref generated);
            Box(parking, "Muster Parking West Border", new Vector3(48.2f, 0.025f, 8f),
                new Vector3(0.12f, 0.025f, 37.5f), palette.White, false,
                ref generated);
            Box(parking, "Muster Parking East Border", new Vector3(69.8f, 0.025f, 8f),
                new Vector3(0.12f, 0.025f, 37.5f), palette.White, false,
                ref generated);
            Box(parking, "Muster Parking South Border", new Vector3(59f, 0.025f, -10.8f),
                new Vector3(21.7f, 0.025f, 0.12f), palette.White, false,
                ref generated);
            Box(parking, "Muster Parking North Border", new Vector3(59f, 0.025f, 26.8f),
                new Vector3(21.7f, 0.025f, 0.12f), palette.White, false,
                ref generated);

            for (var x = 53.6f; x <= 64.4f; x += 5.4f)
            {
                Box(parking, "Fire Engine Bay Divider", new Vector3(x, 0.027f, 12.2f),
                    new Vector3(0.11f, 0.025f, 25f), palette.White, false,
                    ref generated);
            }

            for (var bay = 0; bay < 4; bay++)
            {
                var bayX = 50.9f + bay * 5.4f;
                Box(parking, "Fire Engine Stop Bar", new Vector3(bayX, 0.028f, 22.8f),
                    new Vector3(4.25f, 0.025f, 0.16f), palette.SafetyYellow, false,
                    ref generated);
                Box(parking, "Crew Muster Position", new Vector3(bayX, 0.029f, -6.3f),
                    new Vector3(2.8f, 0.025f, 2.8f),
                    bay % 2 == 0 ? palette.NetworkCyan : palette.NetworkGreen,
                    false, ref generated);
            }

            CreateText(
                parking,
                "FIRE CREW MUSTER  //  ENGINE STAGING",
                new Vector3(59f, 0.045f, -9.4f),
                Quaternion.Euler(90f, 0f, 0f),
                0.085f,
                new Color(0.92f, 0.96f, 1f));
            generated++;
        }

        private static void CreateNorthRestPark(
            Transform parent,
            FireCoopGamePalette palette,
            ref int generated)
        {
            var park = new GameObject("North Rehab Rest Park").transform;
            park.SetParent(parent, false);
            Box(park, "Rest Park Lawn", new Vector3(-10f, -0.005f, 41f),
                new Vector3(31f, 0.045f, 11.5f), palette.PlantGreen, false,
                ref generated);
            Box(park, "Rest Park Walkway", new Vector3(-10f, 0.02f, 41f),
                new Vector3(2.2f, 0.025f, 11.2f), palette.Concrete, false,
                ref generated);
            Box(park, "Rehab Rest Pad", new Vector3(0.5f, 0.02f, 41f),
                new Vector3(7.5f, 0.025f, 6.2f), palette.Concrete, false,
                ref generated);

            CreateParkBench(
                park, new Vector3(-17.5f, 0f, 38.3f), Quaternion.identity,
                palette, ref generated);
            CreateParkBench(
                park, new Vector3(-17.5f, 0f, 43.7f), Quaternion.Euler(0f, 180f, 0f),
                palette, ref generated);
            CreateParkBench(
                park, new Vector3(0.5f, 0f, 41f), Quaternion.Euler(0f, 90f, 0f),
                palette, ref generated);

            var treePositions = new[]
            {
                new Vector3(-23f, 0f, 38f),
                new Vector3(-23f, 0f, 44f),
                new Vector3(-4f, 0f, 37f),
                new Vector3(-4f, 0f, 45f),
            };
            for (var i = 0; i < treePositions.Length; i++)
            {
                CreateParkTree(park, treePositions[i], palette, ref generated);
            }

            CreateText(
                park,
                "REHAB / REST PARK",
                new Vector3(-10f, 0.05f, 46.1f),
                Quaternion.Euler(90f, 0f, 0f),
                0.09f,
                new Color(0.78f, 1f, 0.72f));
            generated++;
        }

        private static void CreateParkBench(
            Transform parent,
            Vector3 position,
            Quaternion rotation,
            FireCoopGamePalette palette,
            ref int generated)
        {
            RotatedBox(parent, "Park Bench Seat", position + Vector3.up * 0.52f,
                new Vector3(2.4f, 0.16f, 0.58f), palette.Wood, rotation, true,
                ref generated);
            RotatedBox(parent, "Park Bench Back",
                position + rotation * new Vector3(0f, 0.96f, 0.25f),
                new Vector3(2.4f, 0.72f, 0.12f), palette.Wood, rotation, true,
                ref generated);
            for (var side = -1; side <= 1; side += 2)
            {
                RotatedBox(parent, "Park Bench Leg",
                    position + rotation * new Vector3(side * 0.82f, 0.25f, 0f),
                    new Vector3(0.16f, 0.50f, 0.45f), palette.Steel, rotation, true,
                    ref generated);
            }
        }

        private static void CreateParkTree(
            Transform parent,
            Vector3 position,
            FireCoopGamePalette palette,
            ref int generated)
        {
            Cylinder(parent, "Rest Park Tree Trunk", position + Vector3.up * 1.15f,
                new Vector3(0.20f, 1.15f, 0.20f), palette.WoodDark,
                Quaternion.identity, true, ref generated);
            Cylinder(parent, "Rest Park Tree Canopy", position + Vector3.up * 2.85f,
                new Vector3(1.45f, 0.88f, 1.45f), palette.PlantGreen,
                Quaternion.identity, false, ref generated);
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
            for (var z = DistrictSouthEdge + 1f; z <= DistrictNorthEdge; z += 3f)
            {
                CreateFencePost(
                    parent,
                    new Vector3(DistrictWestEdge, 1.25f, z),
                    palette,
                    ref generated);
                CreateFencePost(
                    parent,
                    new Vector3(DistrictEastEdge, 1.25f, z),
                    palette,
                    ref generated);
            }

            for (var x = DistrictWestEdge + 3f;
                 x <= DistrictEastEdge - 3f;
                 x += 3f)
            {
                CreateFencePost(
                    parent,
                    new Vector3(x, 1.25f, DistrictNorthEdge),
                    palette,
                    ref generated);
                if (Mathf.Abs(x) > 5f)
                {
                    CreateFencePost(
                        parent,
                        new Vector3(x, 1.25f, DistrictSouthEdge),
                        palette,
                        ref generated);
                }
            }

            Box(parent, "Fence Left Rail",
                new Vector3(DistrictWestEdge, 1.25f, DistrictCenterZ),
                new Vector3(0.08f, 0.08f, DistrictDepth),
                palette.Steel, false, ref generated);
            Box(parent, "Fence Right Rail",
                new Vector3(DistrictEastEdge, 1.25f, DistrictCenterZ),
                new Vector3(0.08f, 0.08f, DistrictDepth),
                palette.Steel, false, ref generated);
            Box(parent, "Fence Rear Rail",
                new Vector3(0f, 1.25f, DistrictNorthEdge),
                new Vector3(DistrictWidth, 0.08f, 0.08f),
                palette.Steel, false, ref generated);

            CreateInvisibleBoundary(
                parent,
                "Yard Boundary Left",
                new Vector3(DistrictWestEdge, 1.5f, DistrictCenterZ),
                new Vector3(0.24f, 3f, DistrictDepth),
                palette,
                ref generated);
            CreateInvisibleBoundary(
                parent,
                "Yard Boundary Right",
                new Vector3(DistrictEastEdge, 1.5f, DistrictCenterZ),
                new Vector3(0.24f, 3f, DistrictDepth),
                palette,
                ref generated);
            CreateInvisibleBoundary(
                parent,
                "Yard Boundary Rear",
                new Vector3(0f, 1.5f, DistrictNorthEdge),
                new Vector3(DistrictWidth, 3f, 0.24f),
                palette,
                ref generated);
            CreateInvisibleBoundary(
                parent,
                "Yard Boundary Front",
                new Vector3(0f, 1.5f, DistrictSouthEdge),
                new Vector3(DistrictWidth, 3f, 0.24f),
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
                new Vector3(-60f, 0f, -18f),
                new Vector3(-60f, 0f, 24f),
                new Vector3(57f, 0f, -5f),
                new Vector3(57f, 0f, 20f),
                new Vector3(-10f, 0f, 40f),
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

        private static void CreateCorridorApartment(
            Transform parent,
            FireCoopGamePalette palette,
            ref int generated)
        {
            var apartment = new GameObject("Korean Corridor Apartment A").transform;
            apartment.SetParent(parent, false);

            Box(apartment, "Corridor Apartment Foundation",
                new Vector3(-33f, -0.14f, 7.5f),
                new Vector3(24.5f, 0.22f, 19.5f), palette.ConcreteDark, true,
                ref generated);
            Box(apartment, "Open Shared Corridor Floor",
                new Vector3(-33f, 0f, 0.35f),
                new Vector3(24f, 0.08f, 4.7f), palette.Concrete, true,
                ref generated);
            Box(apartment, "Apartment Oak Floor",
                new Vector3(-33f, 0f, 10f),
                new Vector3(24f, 0.08f, 14f), palette.Wood, true,
                ref generated);

            Box(apartment, "West Exterior Wall", new Vector3(-45f, 1.72f, 7.5f),
                new Vector3(0.28f, 3.35f, 19f), palette.WallCream, true,
                ref generated);
            Box(apartment, "East Exterior Wall", new Vector3(-21f, 1.72f, 7.5f),
                new Vector3(0.28f, 3.35f, 19f), palette.WallCream, true,
                ref generated);
            Box(apartment, "North Exterior Wall", new Vector3(-33f, 1.72f, 17f),
                new Vector3(24f, 3.35f, 0.28f), palette.WallCream, true,
                ref generated);

            var unitCenters = new[] { -41f, -33f, -25f };
            for (var unit = 0; unit < unitCenters.Length; unit++)
            {
                var centerX = unitCenters[unit];
                CreateWallWithDoorAlongX(
                    apartment,
                    $"Unit {101 + unit} Entry Wall",
                    centerX,
                    3f,
                    8f,
                    centerX,
                    2.05f,
                    palette.WallCream,
                    ref generated);
                CreateWallWithDoorAlongX(
                    apartment,
                    $"Unit {101 + unit} Bedroom Wall",
                    centerX,
                    10.5f,
                    8f,
                    centerX - 2.2f,
                    2.8f,
                    palette.WallCream,
                    ref generated);

                Box(apartment, $"Unit {101 + unit} Kitchen Counter",
                    new Vector3(centerX - 2.65f, 0.58f, 12.2f),
                    new Vector3(0.75f, 0.94f, 3.1f), palette.Ceramic, true,
                    ref generated);
                Box(apartment, $"Unit {101 + unit} Kitchen Worktop",
                    new Vector3(centerX - 2.65f, 1.08f, 12.2f),
                    new Vector3(0.88f, 0.10f, 3.25f), palette.ConcreteDark, true,
                    ref generated);
                Box(apartment, $"Unit {101 + unit} Bathroom Tile",
                    new Vector3(centerX + 2.45f, 0.19f, 12.6f),
                    new Vector3(2.8f, 0.06f, 3.2f), palette.BathroomTile, false,
                    ref generated);
                CreateWallWithDoorAlongZ(
                    apartment,
                    $"Unit {101 + unit} Bathroom Divider",
                    centerX + 1.1f,
                    14.0f,
                    5.8f,
                    12.1f,
                    1.55f,
                    palette.WallCream,
                    ref generated);
                Cylinder(apartment, $"Unit {101 + unit} Wash Basin",
                    new Vector3(centerX + 2.35f, 0.82f, 13.6f),
                    new Vector3(0.36f, 0.16f, 0.36f), palette.Ceramic,
                    Quaternion.identity, true, ref generated);
                Box(apartment, $"Unit {101 + unit} Shower",
                    new Vector3(centerX + 2.8f, 0.72f, 15.4f),
                    new Vector3(1.25f, 1.30f, 1.25f), palette.Window, true,
                    ref generated);

                Box(apartment, $"Unit {101 + unit} Balcony Floor",
                    new Vector3(centerX, 0.13f, 17.85f),
                    new Vector3(5.8f, 0.14f, 1.35f), palette.Concrete, true,
                    ref generated);
                Box(apartment, $"Unit {101 + unit} Balcony Rail",
                    new Vector3(centerX, 0.72f, 18.48f),
                    new Vector3(5.8f, 1.05f, 0.10f), palette.Steel, true,
                    ref generated);

                CreateFloorLabel(
                    apartment,
                    $"APT {101 + unit}  •  LIVING / KITCHEN",
                    new Vector3(centerX, 0.20f, 6.2f),
                    0.070f,
                    new Color(0.25f, 0.12f, 0.035f),
                    ref generated);
                CreateFloorLabel(
                    apartment,
                    "BEDROOM",
                    new Vector3(centerX - 0.6f, 0.20f, 14.0f),
                    0.055f,
                    new Color(0.32f, 0.18f, 0.06f),
                    ref generated);
            }

            Box(apartment, "Unit Divider 101 102", new Vector3(-37f, 1.72f, 10f),
                new Vector3(0.25f, 3.35f, 14f), palette.WallCream, true,
                ref generated);
            Box(apartment, "Unit Divider 102 103", new Vector3(-29f, 1.72f, 10f),
                new Vector3(0.25f, 3.35f, 14f), palette.WallCream, true,
                ref generated);

            for (var segment = 0; segment < 3; segment++)
            {
                var centerX = -41f + segment * 8f;
                Box(apartment, "Corridor Guard Left",
                    new Vector3(centerX - 2.7f, 0.68f, -1.92f),
                    new Vector3(2.6f, 1.15f, 0.10f), palette.Steel, true,
                    ref generated);
                Box(apartment, "Corridor Guard Right",
                    new Vector3(centerX + 2.7f, 0.68f, -1.92f),
                    new Vector3(2.6f, 1.15f, 0.10f), palette.Steel, true,
                    ref generated);
                Box(apartment, "Apartment Number Plate",
                    new Vector3(centerX - 1.30f, 2.20f, 2.82f),
                    new Vector3(0.85f, 0.36f, 0.08f), palette.NetworkCyan, false,
                    ref generated);
                CreateText(
                    apartment,
                    $"{101 + segment}",
                    new Vector3(centerX - 1.30f, 2.20f, 2.76f),
                    Quaternion.identity,
                    0.07f,
                    Color.white);
                generated++;
            }

            Box(apartment, "Corridor Canopy Beam",
                new Vector3(-33f, 3.42f, 0.20f),
                new Vector3(24.4f, 0.30f, 0.35f), palette.ConcreteDark, true,
                ref generated);
            Box(apartment, "Upper Apartment Rear Mass",
                new Vector3(-33f, 8.0f, 17.35f),
                new Vector3(24.2f, 9.0f, 0.55f), palette.ConcreteDark, true,
                ref generated);
            for (var floor = 0; floor < 3; floor++)
            {
                var y = 4.45f + floor * 2.65f;
                Box(apartment, "Upper Corridor Balcony",
                    new Vector3(-33f, y, 15.95f),
                    new Vector3(23.5f, 0.18f, 2.4f), palette.Concrete, true,
                    ref generated);
                Box(apartment, "Upper Corridor Rail",
                    new Vector3(-33f, y + 0.60f, 14.82f),
                    new Vector3(23.5f, 1.0f, 0.10f), palette.Steel, false,
                    ref generated);
                for (var unit = 0; unit < 3; unit++)
                {
                    Box(apartment, "Upper Apartment Window",
                        new Vector3(-41f + unit * 8f, y + 0.85f, 17.02f),
                        new Vector3(2.9f, 1.25f, 0.10f), palette.Window, false,
                        ref generated);
                }
            }

            CreateText(
                apartment,
                "K-CORRIDOR APARTMENT  A  •  101—103",
                new Vector3(-33f, 3.52f, -1.78f),
                Quaternion.identity,
                0.105f,
                new Color(1f, 0.74f, 0.16f));
            generated++;
            CreateFloorLabel(
                apartment,
                "OPEN ACCESS CORRIDOR",
                new Vector3(-33f, 0.21f, 0.15f),
                0.08f,
                new Color(0.12f, 0.62f, 0.88f),
                ref generated);

            CreateCorridorApartmentFurniture(apartment, palette, ref generated);
            CreateInteriorLights(
                apartment,
                palette,
                new[]
                {
                    new Vector3(-41f, 2.85f, 7.0f),
                    new Vector3(-41f, 2.85f, 14.0f),
                    new Vector3(-33f, 2.85f, 7.0f),
                    new Vector3(-33f, 2.85f, 14.0f),
                    new Vector3(-25f, 2.85f, 7.0f),
                    new Vector3(-25f, 2.85f, 14.0f),
                },
                new Color(1f, 0.72f, 0.42f),
                ref generated);
        }

        private static void CreateTowerApartment(
            Transform parent,
            FireCoopGamePalette palette,
            ref int generated)
        {
            var apartment = new GameObject("Korean Tower Apartment B").transform;
            apartment.SetParent(parent, false);

            Box(apartment, "Tower Apartment Foundation",
                new Vector3(33f, -0.14f, 9f),
                new Vector3(24.5f, 0.22f, 22.5f), palette.ConcreteDark, true,
                ref generated);
            Box(apartment, "Tower Apartment Living Floor",
                new Vector3(33f, 0f, 9f),
                new Vector3(24f, 0.08f, 22f), palette.Wood, true,
                ref generated);
            Box(apartment, "Tower Foyer Tile",
                new Vector3(24f, 0.18f, 9f),
                new Vector3(5.8f, 0.06f, 4.4f), palette.Ceramic, false,
                ref generated);

            CreateWallWithDoorAlongZ(
                apartment,
                "Tower West Entrance Wall",
                21f,
                9f,
                22f,
                9f,
                3.2f,
                palette.WallCream,
                ref generated);
            Box(apartment, "Tower East Exterior Wall", new Vector3(45f, 1.72f, 9f),
                new Vector3(0.28f, 3.35f, 22f), palette.WallCream, true,
                ref generated);
            Box(apartment, "Tower North Exterior Wall", new Vector3(33f, 1.72f, 20f),
                new Vector3(24f, 3.35f, 0.28f), palette.WallCream, true,
                ref generated);
            Box(apartment, "Tower South Exterior Wall", new Vector3(33f, 1.72f, -2f),
                new Vector3(24f, 3.35f, 0.28f), palette.WallCream, true,
                ref generated);

            Box(apartment, "Elevator Core", new Vector3(29.5f, 1.72f, 9f),
                new Vector3(3.8f, 3.35f, 4.6f), palette.ConcreteDark, true,
                ref generated);
            Box(apartment, "Elevator Door", new Vector3(27.55f, 1.30f, 9f),
                new Vector3(0.10f, 2.35f, 1.55f), palette.Steel, false,
                ref generated);
            CreateWallWithDoorAlongX(
                apartment,
                "Foyer North Screen",
                25.0f,
                12.2f,
                7.8f,
                23.5f,
                1.8f,
                palette.WallCream,
                ref generated);
            Box(apartment, "Foyer South Screen", new Vector3(25.0f, 1.72f, 5.8f),
                new Vector3(7.8f, 3.35f, 0.22f), palette.WallCream, true,
                ref generated);

            CreateWallWithDoorAlongX(
                apartment,
                "North Bedroom Wing Wall",
                37f,
                12.2f,
                16f,
                35.5f,
                1.8f,
                palette.WallCream,
                ref generated);
            CreateWallWithDoorAlongX(
                apartment,
                "South Bedroom Wing Wall",
                37f,
                5.8f,
                16f,
                39.5f,
                1.8f,
                palette.WallCream,
                ref generated);
            RotatedBox(apartment, "North West Bedroom Divider",
                new Vector3(27.2f, 1.72f, 16.1f),
                new Vector3(0.22f, 3.35f, 8.2f), palette.WallCream,
                Quaternion.Euler(0f, -18f, 0f), true, ref generated);
            CreateRotatedWallWithDoorAlongZ(
                apartment,
                "South East Bedroom Divider",
                new Vector3(40.2f, 0f, 2.1f),
                7.8f,
                2.15f,
                1.65f,
                Quaternion.Euler(0f, 16f, 0f),
                palette.WallCream,
                ref generated);

            Box(apartment, "Tower Kitchen Counter",
                new Vector3(41.4f, 0.58f, 10.4f),
                new Vector3(0.82f, 0.94f, 5.2f), palette.Ceramic, true,
                ref generated);
            Box(apartment, "Tower Kitchen Worktop",
                new Vector3(41.4f, 1.08f, 10.4f),
                new Vector3(0.94f, 0.10f, 5.35f), palette.ConcreteDark, true,
                ref generated);
            Box(apartment, "Tower Kitchen Island",
                new Vector3(36.8f, 0.56f, 9.4f),
                new Vector3(2.8f, 0.92f, 1.15f), palette.Ceramic, true,
                ref generated);
            Box(apartment, "Tower Kitchen Island Top",
                new Vector3(36.8f, 1.06f, 9.4f),
                new Vector3(3.0f, 0.10f, 1.30f), palette.WoodDark, true,
                ref generated);

            Box(apartment, "Tower Bathroom Tile North",
                new Vector3(38.6f, 0.19f, 17.2f),
                new Vector3(4.2f, 0.06f, 4.6f), palette.BathroomTile, false,
                ref generated);
            Box(apartment, "Tower Bathroom Divider North",
                new Vector3(36.5f, 1.72f, 17.2f),
                new Vector3(0.22f, 3.35f, 4.8f), palette.WallCream, true,
                ref generated);
            Cylinder(apartment, "Tower North Wash Basin",
                new Vector3(39.0f, 0.82f, 18.1f),
                new Vector3(0.38f, 0.16f, 0.38f), palette.Ceramic,
                Quaternion.identity, true, ref generated);

            Box(apartment, "Tower Fan Balcony Floor",
                new Vector3(33f, 0.13f, -2.85f),
                new Vector3(8.0f, 0.14f, 1.45f), palette.Concrete, true,
                ref generated);
            Box(apartment, "Tower Fan Balcony Rail",
                new Vector3(33f, 0.72f, -3.55f),
                new Vector3(8.0f, 1.05f, 0.10f), palette.Steel, true,
                ref generated);

            CreateFloorLabel(
                apartment,
                "TOWER-TYPE CENTRAL LIVING",
                new Vector3(35f, 0.20f, 7.4f),
                0.075f,
                new Color(0.25f, 0.12f, 0.035f),
                ref generated);
            CreateFloorLabel(
                apartment,
                "KITCHEN / DINING",
                new Vector3(39.2f, 0.20f, 12.2f),
                0.055f,
                new Color(0.32f, 0.18f, 0.06f),
                ref generated);
            CreateFloorLabel(
                apartment,
                "FOYER / CORE",
                new Vector3(24f, 0.24f, 9f),
                0.055f,
                new Color(0.10f, 0.50f, 0.70f),
                ref generated);

            Box(apartment, "Tower Upper Rear Mass",
                new Vector3(33f, 9.0f, 20.35f),
                new Vector3(24.2f, 12f, 0.60f), palette.ConcreteDark, true,
                ref generated);
            Box(apartment, "Tower Upper East Mass",
                new Vector3(45.35f, 9.0f, 9f),
                new Vector3(0.60f, 12f, 22.2f), palette.ConcreteDark, true,
                ref generated);
            for (var floor = 0; floor < 4; floor++)
            {
                var y = 4.5f + floor * 2.7f;
                Box(apartment, "Tower Upper Balcony",
                    new Vector3(33f, y, 18.9f),
                    new Vector3(20f, 0.18f, 2.1f), palette.Concrete, true,
                    ref generated);
                for (var window = 0; window < 4; window++)
                {
                    Box(apartment, "Tower Upper Window",
                        new Vector3(25.5f + window * 5f, y + 0.85f, 20.02f),
                        new Vector3(2.4f, 1.25f, 0.10f), palette.Window, false,
                        ref generated);
                }
            }

            CreateText(
                apartment,
                "K-TOWER APARTMENT  B  •  CORE PLAN",
                new Vector3(21.12f, 3.30f, 9f),
                Quaternion.Euler(0f, 90f, 0f),
                0.105f,
                new Color(1f, 0.74f, 0.16f));
            generated++;

            CreateTowerApartmentFurniture(apartment, palette, ref generated);
            CreateInteriorLights(
                apartment,
                palette,
                new[]
                {
                    new Vector3(25f, 2.85f, 9f),
                    new Vector3(34f, 2.85f, 8f),
                    new Vector3(39f, 2.85f, 11.5f),
                    new Vector3(26f, 2.85f, 16f),
                    new Vector3(40f, 2.85f, 3f),
                    new Vector3(39f, 2.85f, 17f),
                },
                new Color(1f, 0.76f, 0.46f),
                ref generated);
        }

        private static void CreateCorridorApartmentFurniture(
            Transform parent,
            FireCoopGamePalette palette,
            ref int generated)
        {
            ApartmentInteriorFactory.CreateSofa(
                parent, new Vector3(-42.5f, 0.04f, 6.5f), Quaternion.Euler(0f, 90f, 0f),
                9301UL, "SOFA 101", palette.FabricBlue, palette, ref generated);
            ApartmentInteriorFactory.CreateDiningTable(
                parent, new Vector3(-39.4f, 0.04f, 8.4f), Quaternion.identity,
                9302UL, "DINING TABLE 101", palette, ref generated);
            ApartmentInteriorFactory.CreateChair(
                parent, new Vector3(-39.4f, 0.04f, 7.35f), Quaternion.identity,
                9303UL, "DINING CHAIR 101", palette.Wood, palette, ref generated);
            Box(
                parent,
                "Unit 101 Kettle Sideboard",
                new Vector3(-38.6f, 0.45f, 5.25f),
                new Vector3(1.25f, 0.82f, 0.72f),
                palette.WoodDark,
                true,
                ref generated);
            ApartmentInteriorFactory.CreateKettle(
                parent, new Vector3(-38.6f, 0.86f, 5.25f),
                Quaternion.identity,
                9304UL, palette, ref generated);
            ApartmentInteriorFactory.CreateCookingPot(
                parent, new Vector3(-43.55f, 1.13f, 12.1f),
                Quaternion.Euler(0f, 90f, 0f),
                9305UL, palette, ref generated);
            ApartmentInteriorFactory.CreateBed(
                parent, new Vector3(-42.2f, 0.04f, 15.4f), Quaternion.Euler(0f, 90f, 0f),
                9306UL, "BED 101", palette.FabricGreen, palette, ref generated);

            ApartmentInteriorFactory.CreateSofa(
                parent, new Vector3(-34.5f, 0.04f, 6.6f), Quaternion.Euler(0f, 90f, 0f),
                9307UL, "SOFA 102", palette.FabricGreen, palette, ref generated);
            ApartmentInteriorFactory.CreateTelevision(
                parent, new Vector3(-30.4f, 0.04f, 6.3f), Quaternion.Euler(0f, -90f, 0f),
                9308UL, palette, ref generated);
            ApartmentInteriorFactory.CreateRiceCooker(
                parent, new Vector3(-35.65f, 1.13f, 12.4f), Quaternion.identity,
                9309UL, palette, ref generated);
            ApartmentInteriorFactory.CreateMug(
                parent, new Vector3(-32.8f, 0.04f, 8.2f), Quaternion.identity,
                9310UL, palette, ref generated);
            ApartmentInteriorFactory.CreateBookcase(
                parent, new Vector3(-34.8f, 0.04f, 15.7f), Quaternion.Euler(0f, 180f, 0f),
                9311UL, "BOOKCASE 102", palette, ref generated);

            ApartmentInteriorFactory.CreateSofa(
                parent, new Vector3(-26.8f, 0.04f, 7.6f), Quaternion.Euler(0f, 90f, 0f),
                9312UL, "SOFA 103", palette.FabricBlue, palette, ref generated);
            ApartmentInteriorFactory.CreateChair(
                parent, new Vector3(-23.6f, 0.04f, 6.0f), Quaternion.Euler(0f, 180f, 0f),
                9313UL, "LOUNGE CHAIR 103", palette.FabricGreen, palette, ref generated);
            ApartmentInteriorFactory.CreateFryingPan(
                parent, new Vector3(-27.65f, 1.13f, 11.6f),
                Quaternion.Euler(0f, 180f, 0f),
                9314UL, palette, ref generated);
            ApartmentInteriorFactory.CreateRefrigerator(
                parent, new Vector3(-27.5f, 0.04f, 15.7f), Quaternion.Euler(0f, 90f, 0f),
                9315UL, "REFRIGERATOR 103", palette, ref generated);
            ApartmentInteriorFactory.CreateBed(
                parent, new Vector3(-26.0f, 0.04f, 14.5f), Quaternion.Euler(0f, 90f, 0f),
                9316UL, "BED 103", palette.FabricBlue, palette, ref generated);
        }

        private static void CreateTowerApartmentFurniture(
            Transform parent,
            FireCoopGamePalette palette,
            ref int generated)
        {
            ApartmentInteriorFactory.CreateSofa(
                parent, new Vector3(34.0f, 0.04f, 4.0f), Quaternion.identity,
                9401UL, "TOWER SECTIONAL SOFA", palette.FabricGreen, palette, ref generated);
            ApartmentInteriorFactory.CreateDiningTable(
                parent, new Vector3(38.0f, 0.04f, 13.65f), Quaternion.Euler(0f, 90f, 0f),
                9402UL, "TOWER DINING TABLE", palette, ref generated);
            ApartmentInteriorFactory.CreateChair(
                parent, new Vector3(36.8f, 0.04f, 13.65f), Quaternion.Euler(0f, 90f, 0f),
                9403UL, "TOWER DINING CHAIR", palette.Wood, palette, ref generated);
            ApartmentInteriorFactory.CreateChair(
                parent, new Vector3(39.2f, 0.04f, 13.65f), Quaternion.Euler(0f, -90f, 0f),
                9404UL, "TOWER EXTRA CHAIR", palette.FabricBlue, palette, ref generated);
            ApartmentInteriorFactory.CreateKettle(
                parent, new Vector3(41.3f, 1.13f, 9.5f), Quaternion.identity,
                9405UL, palette, ref generated);
            ApartmentInteriorFactory.CreateCookingPot(
                parent, new Vector3(41.3f, 1.13f, 10.8f), Quaternion.identity,
                9406UL, palette, ref generated);
            ApartmentInteriorFactory.CreateRiceCooker(
                parent, new Vector3(41.3f, 1.13f, 12.0f), Quaternion.identity,
                9407UL, palette, ref generated);
            ApartmentInteriorFactory.CreateMug(
                parent, new Vector3(36.8f, 1.11f, 9.4f), Quaternion.identity,
                9408UL, palette, ref generated);
            ApartmentInteriorFactory.CreateFryingPan(
                parent, new Vector3(37.6f, 1.11f, 9.4f), Quaternion.identity,
                9409UL, palette, ref generated);
            ApartmentInteriorFactory.CreateTelevision(
                parent, new Vector3(32.0f, 0.04f, 0.4f), Quaternion.identity,
                9410UL, palette, ref generated);
            ApartmentInteriorFactory.CreateBookcase(
                parent, new Vector3(43.4f, 0.04f, 7.0f), Quaternion.Euler(0f, -90f, 0f),
                9411UL, "TOWER BOOKCASE", palette, ref generated);
            ApartmentInteriorFactory.CreateRefrigerator(
                parent, new Vector3(43.5f, 0.04f, 14.0f), Quaternion.identity,
                9412UL, "TOWER REFRIGERATOR", palette, ref generated);
            ApartmentInteriorFactory.CreateBed(
                parent, new Vector3(25.0f, 0.04f, 16.3f), Quaternion.Euler(0f, -18f, 0f),
                9413UL, "BED 201", palette.FabricBlue, palette, ref generated);
            ApartmentInteriorFactory.CreateBed(
                parent, new Vector3(42.8f, 0.04f, 0.0f), Quaternion.Euler(0f, 16f, 0f),
                9414UL, "BED 204", palette.FabricGreen, palette, ref generated);
        }

        private static Vector3 CreateRescueZone(
            Transform parent,
            FireCoopGamePalette palette,
            ref int generated)
        {
            var center = new Vector3(0f, 0.05f, -15.5f);
            Box(parent, "Civilian Rescue Zone", center,
                new Vector3(7.2f, 0.08f, 7.2f), palette.NetworkGreen, false,
                ref generated);
            Box(parent, "Rescue Zone North Border", center + new Vector3(0f, 0.05f, 3.55f),
                new Vector3(7.2f, 0.10f, 0.12f), palette.Reflective, false,
                ref generated);
            Box(parent, "Rescue Zone South Border", center + new Vector3(0f, 0.05f, -3.55f),
                new Vector3(7.2f, 0.10f, 0.12f), palette.Reflective, false,
                ref generated);
            Box(parent, "Rescue Zone West Border", center + new Vector3(-3.55f, 0.05f, 0f),
                new Vector3(0.12f, 0.10f, 7.2f), palette.Reflective, false,
                ref generated);
            Box(parent, "Rescue Zone East Border", center + new Vector3(3.55f, 0.05f, 0f),
                new Vector3(0.12f, 0.10f, 7.2f), palette.Reflective, false,
                ref generated);
            CreateFloorLabel(
                parent,
                "SAFE RESCUE ZONE  •  ESCORT CIVILIANS HERE",
                center + Vector3.up * 0.08f,
                0.075f,
                new Color(0.10f, 0.92f, 0.45f),
                ref generated);

            for (var side = -1; side <= 1; side += 2)
            {
                Cylinder(parent, "Rescue Beacon Pole",
                    center + new Vector3(side * 3.2f, 1.25f, -3.2f),
                    new Vector3(0.07f, 1.25f, 0.07f), palette.Steel,
                    Quaternion.identity, false, ref generated);
                var lightObject = new GameObject("Rescue Zone Beacon");
                lightObject.transform.SetParent(parent, false);
                lightObject.transform.position =
                    center + new Vector3(side * 3.2f, 2.55f, -3.2f);
                var light = lightObject.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(0.10f, 1f, 0.42f);
                light.range = 7f;
                light.intensity = 1.6f;
                light.shadows = LightShadows.None;
                generated++;
            }

            return center;
        }

        private static void CreateWallWithDoorAlongX(
            Transform parent,
            string name,
            float wallCenterX,
            float z,
            float width,
            float doorCenterX,
            float doorWidth,
            Material material,
            ref int generated)
        {
            var leftEdge = wallCenterX - width * 0.5f;
            var rightEdge = wallCenterX + width * 0.5f;
            var doorLeft = doorCenterX - doorWidth * 0.5f;
            var doorRight = doorCenterX + doorWidth * 0.5f;
            var leftWidth = Mathf.Max(0f, doorLeft - leftEdge);
            var rightWidth = Mathf.Max(0f, rightEdge - doorRight);
            if (leftWidth > 0.05f)
            {
                Box(parent, name + " Left",
                    new Vector3(leftEdge + leftWidth * 0.5f, 1.72f, z),
                    new Vector3(leftWidth, 3.35f, 0.22f), material, true,
                    ref generated);
            }

            if (rightWidth > 0.05f)
            {
                Box(parent, name + " Right",
                    new Vector3(doorRight + rightWidth * 0.5f, 1.72f, z),
                    new Vector3(rightWidth, 3.35f, 0.22f), material, true,
                    ref generated);
            }

            Box(parent, name + " Header",
                new Vector3(doorCenterX, 3.02f, z),
                new Vector3(doorWidth, 0.75f, 0.22f), material, true,
                ref generated);
            RotatedBox(parent, name + " Open Door",
                new Vector3(doorLeft + 0.07f, 1.28f, z + 0.73f),
                new Vector3(0.10f, 2.45f, 1.45f), material,
                Quaternion.identity, false, ref generated);
        }

        private static void CreateWallWithDoorAlongZ(
            Transform parent,
            string name,
            float x,
            float wallCenterZ,
            float depth,
            float doorCenterZ,
            float doorWidth,
            Material material,
            ref int generated)
        {
            var nearEdge = wallCenterZ - depth * 0.5f;
            var farEdge = wallCenterZ + depth * 0.5f;
            var doorNear = doorCenterZ - doorWidth * 0.5f;
            var doorFar = doorCenterZ + doorWidth * 0.5f;
            var nearDepth = Mathf.Max(0f, doorNear - nearEdge);
            var farDepth = Mathf.Max(0f, farEdge - doorFar);
            if (nearDepth > 0.05f)
            {
                Box(parent, name + " Near",
                    new Vector3(x, 1.72f, nearEdge + nearDepth * 0.5f),
                    new Vector3(0.22f, 3.35f, nearDepth), material, true,
                    ref generated);
            }

            if (farDepth > 0.05f)
            {
                Box(parent, name + " Far",
                    new Vector3(x, 1.72f, doorFar + farDepth * 0.5f),
                    new Vector3(0.22f, 3.35f, farDepth), material, true,
                    ref generated);
            }

            Box(parent, name + " Header",
                new Vector3(x, 3.02f, doorCenterZ),
                new Vector3(0.22f, 0.75f, doorWidth), material, true,
                ref generated);
        }

        private static void CreateRotatedWallWithDoorAlongZ(
            Transform parent,
            string name,
            Vector3 wallCenter,
            float depth,
            float doorCenterOffset,
            float doorWidth,
            Quaternion rotation,
            Material material,
            ref int generated)
        {
            var nearEdge = -depth * 0.5f;
            var farEdge = depth * 0.5f;
            var doorNear = Mathf.Clamp(
                doorCenterOffset - doorWidth * 0.5f,
                nearEdge,
                farEdge);
            var doorFar = Mathf.Clamp(
                doorCenterOffset + doorWidth * 0.5f,
                nearEdge,
                farEdge);
            var nearDepth = Mathf.Max(0f, doorNear - nearEdge);
            var farDepth = Mathf.Max(0f, farEdge - doorFar);
            if (nearDepth > 0.05f)
            {
                var localCenter = nearEdge + nearDepth * 0.5f;
                RotatedBox(
                    parent,
                    name + " Near",
                    wallCenter + rotation * new Vector3(0f, 1.72f, localCenter),
                    new Vector3(0.22f, 3.35f, nearDepth),
                    material,
                    rotation,
                    true,
                    ref generated);
            }

            if (farDepth > 0.05f)
            {
                var localCenter = doorFar + farDepth * 0.5f;
                RotatedBox(
                    parent,
                    name + " Far",
                    wallCenter + rotation * new Vector3(0f, 1.72f, localCenter),
                    new Vector3(0.22f, 3.35f, farDepth),
                    material,
                    rotation,
                    true,
                    ref generated);
            }

            RotatedBox(
                parent,
                name + " Header",
                wallCenter + rotation * new Vector3(0f, 3.02f, doorCenterOffset),
                new Vector3(0.22f, 0.75f, doorWidth),
                material,
                rotation,
                true,
                ref generated);
        }

        private static void CreateFloorLabel(
            Transform parent,
            string value,
            Vector3 position,
            float characterSize,
            Color color,
            ref int generated)
        {
            CreateText(
                parent,
                value,
                position,
                Quaternion.Euler(90f, 0f, 0f),
                characterSize,
                color);
            generated++;
        }

        private static void CreateInteriorLights(
            Transform parent,
            FireCoopGamePalette palette,
            Vector3[] positions,
            Color color,
            ref int generated)
        {
            for (var i = 0; i < positions.Length; i++)
            {
                var fixture = positions[i];
                Cylinder(parent, "Apartment Ceiling Light Fixture", fixture,
                    new Vector3(0.28f, 0.04f, 0.28f), palette.White,
                    Quaternion.identity, false, ref generated);
                var lightObject = new GameObject("Apartment Warm Light");
                lightObject.transform.SetParent(parent, false);
                lightObject.transform.position = fixture - Vector3.up * 0.12f;
                var light = lightObject.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = color;
                light.range = 7.5f;
                light.intensity = 0.85f;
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
            Box(parent, "Vehicle Prop Chassis", firePositions[1] + new Vector3(0f, 0.45f, 0f),
                new Vector3(3.0f, 0.70f, 1.55f), palette.ConcreteDark, true,
                ref generated);
            Box(parent, "Vehicle Prop Cabin", firePositions[1] + new Vector3(0.35f, 1.05f, 0f),
                new Vector3(1.35f, 0.75f, 1.40f), palette.Steel, true,
                ref generated);

            for (var i = 2; i < firePositions.Length; i++)
            {
                Cylinder(parent, "Apartment Fire Pan",
                    firePositions[i] + new Vector3(0f, 0.10f, 0f),
                    new Vector3(0.62f, 0.10f, 0.62f), palette.Black,
                    Quaternion.identity, true, ref generated);
                Box(parent, "Apartment Burn Prop",
                    firePositions[i] + new Vector3(0.72f, 0.34f, 0f),
                    new Vector3(0.42f, 0.50f, 0.82f), palette.ConcreteDark, false,
                    ref generated);
            }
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

        private static GameObject RotatedBox(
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
            return ProceduralSceneUtility.CreateWorldBox(
                parent,
                name,
                position,
                scale,
                material,
                collider,
                rotation);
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
