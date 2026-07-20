using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireCoop.Game
{
    public sealed class FireCoopGamePalette
    {
        private readonly List<Material> materials = new List<Material>(48);

        public Material Asphalt { get; }
        public Material Concrete { get; }
        public Material ConcreteDark { get; }
        public Material Navy { get; }
        public Material NavyLight { get; }
        public Material Rubber { get; }
        public Material Skin { get; }
        public Material SafetyYellow { get; }
        public Material Reflective { get; }
        public Material FireRed { get; }
        public Material FireOrange { get; }
        public Material White { get; }
        public Material Black { get; }
        public Material Steel { get; }
        public Material Window { get; }
        public Material Water { get; }
        public Material WetSurface { get; }
        public Material NetworkCyan { get; }
        public Material NetworkGreen { get; }
        public Material NetworkPurple { get; }
        public Material FlameParticle { get; }
        public Material SmokeParticle { get; }
        public Material EmberParticle { get; }
        public Material WallCream { get; }
        public Material Wood { get; }
        public Material WoodDark { get; }
        public Material Ceramic { get; }
        public Material FabricBlue { get; }
        public Material FabricGreen { get; }
        public Material PlantGreen { get; }
        public Material BathroomTile { get; }

        public FireCoopGamePalette()
        {
            Asphalt = CreateLit("Asphalt", new Color(0.075f, 0.085f, 0.10f), 0.05f);
            Concrete = CreateLit("Concrete", new Color(0.34f, 0.38f, 0.43f), 0.12f);
            ConcreteDark = CreateLit("Concrete Dark", new Color(0.16f, 0.19f, 0.23f), 0.15f);
            Navy = CreateLit("Firefighter Navy", new Color(0.025f, 0.055f, 0.09f), 0.28f);
            NavyLight = CreateLit("Firefighter Navy Light", new Color(0.07f, 0.14f, 0.20f), 0.32f);
            Rubber = CreateLit("Rubber", new Color(0.015f, 0.018f, 0.022f), 0.20f);
            Skin = CreateLit("Skin", new Color(0.58f, 0.35f, 0.24f), 0.22f);
            SafetyYellow = CreateLit(
                "Safety Yellow",
                new Color(1f, 0.60f, 0.035f),
                0.36f,
                new Color(0.35f, 0.13f, 0.005f));
            Reflective = CreateLit(
                "Reflective Stripe",
                new Color(0.76f, 0.92f, 0.72f),
                0.65f,
                new Color(0.25f, 0.50f, 0.22f));
            FireRed = CreateLit(
                "Fire Engine Red",
                new Color(0.62f, 0.025f, 0.025f),
                0.45f,
                new Color(0.08f, 0f, 0f));
            FireOrange = CreateLit(
                "Fire Orange",
                new Color(1f, 0.17f, 0.015f),
                0.20f,
                new Color(0.65f, 0.06f, 0f));
            White = CreateLit("White", new Color(0.82f, 0.86f, 0.90f), 0.30f);
            Black = CreateLit("Black", new Color(0.01f, 0.012f, 0.016f), 0.12f);
            Steel = CreateLit("Steel", new Color(0.35f, 0.42f, 0.48f), 0.72f, null, 0.65f);
            Window = CreateTransparent(
                "Window",
                new Color(0.08f, 0.30f, 0.42f, 0.62f),
                0.78f);
            Water = CreateTransparent(
                "Water Jet",
                new Color(0.30f, 0.86f, 1f, 0.84f),
                0.55f,
                new Color(0.02f, 0.24f, 0.40f));
            WetSurface = CreateTransparent(
                "Wet Surface",
                new Color(0.04f, 0.45f, 0.66f, 0.78f),
                0.88f,
                new Color(0.01f, 0.16f, 0.26f));
            NetworkCyan = CreateLit(
                "Network Cyan",
                new Color(0.03f, 0.68f, 0.92f),
                0.45f,
                new Color(0.01f, 0.20f, 0.34f));
            NetworkGreen = CreateLit(
                "Network Green",
                new Color(0.12f, 0.80f, 0.40f),
                0.45f,
                new Color(0.02f, 0.22f, 0.07f));
            NetworkPurple = CreateLit(
                "Network Purple",
                new Color(0.61f, 0.31f, 0.96f),
                0.45f,
                new Color(0.13f, 0.03f, 0.30f));
            FlameParticle = CreateParticle(
                "Flame Particle",
                new Color(1f, 0.17f, 0.01f, 0.88f));
            SmokeParticle = CreateParticle(
                "Smoke Particle",
                new Color(0.08f, 0.09f, 0.11f, 0.50f));
            EmberParticle = CreateParticle(
                "Ember Particle",
                new Color(1f, 0.52f, 0.04f, 0.92f));
            WallCream = CreateLit(
                "Apartment Warm Wall",
                new Color(0.78f, 0.74f, 0.65f),
                0.18f);
            Wood = CreateLit(
                "Apartment Oak",
                new Color(0.48f, 0.25f, 0.09f),
                0.38f);
            WoodDark = CreateLit(
                "Apartment Dark Wood",
                new Color(0.19f, 0.075f, 0.025f),
                0.30f);
            Ceramic = CreateLit(
                "Apartment Ceramic",
                new Color(0.88f, 0.91f, 0.92f),
                0.72f);
            FabricBlue = CreateLit(
                "Apartment Blue Fabric",
                new Color(0.08f, 0.26f, 0.43f),
                0.12f);
            FabricGreen = CreateLit(
                "Apartment Green Fabric",
                new Color(0.16f, 0.38f, 0.27f),
                0.10f);
            PlantGreen = CreateLit(
                "Apartment Plant Green",
                new Color(0.08f, 0.40f, 0.15f),
                0.16f);
            BathroomTile = CreateLit(
                "Apartment Bathroom Tile",
                new Color(0.60f, 0.76f, 0.80f),
                0.58f);
        }

        public void DestroyAll()
        {
            for (var i = 0; i < materials.Count; i++)
            {
                if (materials[i] != null)
                {
                    Object.Destroy(materials[i]);
                }
            }

            materials.Clear();
        }

        private Material CreateLit(
            string name,
            Color color,
            float smoothness,
            Color? emission = null,
            float metallic = 0f)
        {
            var shader = Shader.Find("Standard") ?? Shader.Find("Diffuse");
            var material = new Material(shader)
            {
                name = name,
                color = color,
            };
            material.SetColor("_Color", color);
            material.SetFloat("_Glossiness", smoothness);
            material.SetFloat("_Metallic", metallic);
            if (emission.HasValue)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", emission.Value);
            }

            materials.Add(material);
            return material;
        }

        private Material CreateTransparent(
            string name,
            Color color,
            float smoothness,
            Color? emission = null)
        {
            var material = CreateLit(name, color, smoothness, emission);
            material.SetFloat("_Mode", 3f);
            material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite", 0);
            material.DisableKeyword("_ALPHATEST_ON");
            material.EnableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.renderQueue = (int)RenderQueue.Transparent;
            return material;
        }

        private Material CreateParticle(string name, Color color)
        {
            var shader = Shader.Find("Particles/Standard Unlit") ??
                         Shader.Find("Legacy Shaders/Particles/Alpha Blended") ??
                         Shader.Find("Sprites/Default");
            var material = new Material(shader)
            {
                name = name,
                color = color,
                renderQueue = (int)RenderQueue.Transparent,
            };
            material.SetColor("_Color", color);
            materials.Add(material);
            return material;
        }
    }

    public static class ProceduralSceneUtility
    {
        public static GameObject CreatePrimitive(
            Transform parent,
            string name,
            PrimitiveType type,
            Vector3 localPosition,
            Vector3 localScale,
            Material material,
            Quaternion? localRotation = null,
            bool keepCollider = false)
        {
            var primitive = GameObject.CreatePrimitive(type);
            primitive.name = name;
            primitive.transform.SetParent(parent, false);
            primitive.transform.localPosition = localPosition;
            primitive.transform.localRotation = localRotation ?? Quaternion.identity;
            primitive.transform.localScale = localScale;

            var renderer = primitive.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
            }

            if (!keepCollider)
            {
                var collider = primitive.GetComponent<Collider>();
                if (collider != null)
                {
                    collider.enabled = false;
                    Object.Destroy(collider);
                }
            }

            return primitive;
        }

        public static GameObject CreateWorldBox(
            Transform parent,
            string name,
            Vector3 position,
            Vector3 scale,
            Material material,
            bool collider = true,
            Quaternion? rotation = null)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.SetPositionAndRotation(position, rotation ?? Quaternion.identity);
            box.transform.localScale = scale;
            var renderer = box.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
            }

            var boxCollider = box.GetComponent<Collider>();
            if (!collider && boxCollider != null)
            {
                boxCollider.enabled = false;
                Object.Destroy(boxCollider);
            }

            return box;
        }

        public static GameObject CreateWorldCylinder(
            Transform parent,
            string name,
            Vector3 position,
            Vector3 scale,
            Material material,
            Quaternion rotation,
            bool collider = false)
        {
            var cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cylinder.name = name;
            cylinder.transform.SetParent(parent, false);
            cylinder.transform.SetPositionAndRotation(position, rotation);
            cylinder.transform.localScale = scale;
            var renderer = cylinder.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
            }

            var cylinderCollider = cylinder.GetComponent<Collider>();
            if (!collider && cylinderCollider != null)
            {
                cylinderCollider.enabled = false;
                Object.Destroy(cylinderCollider);
            }

            return cylinder;
        }

        public static void SetRendererColor(
            Renderer renderer,
            MaterialPropertyBlock block,
            Color color,
            float smoothness = 0.5f)
        {
            if (renderer == null || block == null)
            {
                return;
            }

            renderer.GetPropertyBlock(block);
            block.SetColor("_Color", color);
            block.SetColor("_BaseColor", color);
            block.SetFloat("_Glossiness", smoothness);
            block.SetFloat("_Smoothness", smoothness);
            renderer.SetPropertyBlock(block);
        }
    }
}
