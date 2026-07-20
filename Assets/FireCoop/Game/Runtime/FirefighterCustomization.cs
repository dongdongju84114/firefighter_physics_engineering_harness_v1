using System;
using UnityEngine;

namespace FireCoop.Game
{
    [Serializable]
    public struct FirefighterAppearance
    {
        public int presetIndex;
        public int bodyStyleIndex;
        public int skinToneIndex;
        public int coatColorIndex;
        public int trouserColorIndex;
        public int helmetColorIndex;
        public int reflectiveColorIndex;
        public bool visorEnabled;
        public bool scbaEnabled;
        public bool helmetLampEnabled;
        public bool radioEnabled;
        public bool customized;

        public string Signature =>
            $"{presetIndex}:{bodyStyleIndex}:{skinToneIndex}:{coatColorIndex}:" +
            $"{trouserColorIndex}:{helmetColorIndex}:{reflectiveColorIndex}:" +
            $"{BoolDigit(visorEnabled)}{BoolDigit(scbaEnabled)}" +
            $"{BoolDigit(helmetLampEnabled)}{BoolDigit(radioEnabled)}";

        private static int BoolDigit(bool value)
        {
            return value ? 1 : 0;
        }
    }

    public readonly struct FirefighterBodyShape
    {
        public FirefighterBodyShape(
            float torsoWidth,
            float torsoDepth,
            float limbThickness,
            float headScale)
        {
            TorsoWidth = torsoWidth;
            TorsoDepth = torsoDepth;
            LimbThickness = limbThickness;
            HeadScale = headScale;
        }

        public float TorsoWidth { get; }
        public float TorsoDepth { get; }
        public float LimbThickness { get; }
        public float HeadScale { get; }
    }

    public static class FirefighterCustomizationCatalog
    {
        private static readonly string[] PresetNames =
        {
            "ENGINE CLASSIC",
            "URBAN RESCUE",
            "WILDLAND",
            "HAZMAT",
            "COMMAND",
            "NIGHT OPS",
        };

        private static readonly string[] BodyStyleNames =
        {
            "LEAN",
            "STANDARD",
            "ATHLETIC",
            "BROAD",
        };

        private static readonly FirefighterBodyShape[] BodyShapes =
        {
            new FirefighterBodyShape(0.88f, 0.92f, 0.88f, 0.96f),
            new FirefighterBodyShape(1.00f, 1.00f, 1.00f, 1.00f),
            new FirefighterBodyShape(1.04f, 0.96f, 0.95f, 0.98f),
            new FirefighterBodyShape(1.14f, 1.10f, 1.10f, 1.03f),
        };

        private static readonly string[] SkinToneNames =
        {
            "LIGHT",
            "WARM",
            "MEDIUM",
            "BRONZE",
            "DEEP",
            "ROSY",
        };

        private static readonly Color[] SkinToneColors =
        {
            new Color(0.88f, 0.69f, 0.56f),
            new Color(0.78f, 0.54f, 0.38f),
            new Color(0.64f, 0.40f, 0.27f),
            new Color(0.48f, 0.27f, 0.17f),
            new Color(0.27f, 0.14f, 0.095f),
            new Color(0.82f, 0.55f, 0.48f),
        };

        private static readonly string[] CoatColorNames =
        {
            "NAVY",
            "RESCUE RED",
            "DESERT TAN",
            "FOREST",
            "SLATE",
            "BLACK",
            "TEAL",
        };

        private static readonly Color[] CoatColors =
        {
            new Color(0.025f, 0.055f, 0.09f),
            new Color(0.46f, 0.035f, 0.045f),
            new Color(0.42f, 0.29f, 0.15f),
            new Color(0.055f, 0.19f, 0.12f),
            new Color(0.13f, 0.18f, 0.24f),
            new Color(0.018f, 0.022f, 0.028f),
            new Color(0.025f, 0.24f, 0.26f),
        };

        private static readonly string[] TrouserColorNames =
        {
            "NAVY",
            "CHARCOAL",
            "TAN",
            "FOREST",
            "SLATE",
            "BLACK",
        };

        private static readonly Color[] TrouserColors =
        {
            new Color(0.07f, 0.14f, 0.20f),
            new Color(0.10f, 0.11f, 0.13f),
            new Color(0.34f, 0.25f, 0.16f),
            new Color(0.055f, 0.15f, 0.09f),
            new Color(0.15f, 0.20f, 0.27f),
            new Color(0.02f, 0.024f, 0.03f),
        };

        private static readonly string[] HelmetColorNames =
        {
            "SAFETY YELLOW",
            "RESCUE RED",
            "COMMAND WHITE",
            "MATTE BLACK",
            "WILDLAND ORANGE",
            "NETWORK CYAN",
            "LIME",
        };

        private static readonly Color[] HelmetColors =
        {
            new Color(1f, 0.60f, 0.035f),
            new Color(0.78f, 0.035f, 0.035f),
            new Color(0.86f, 0.90f, 0.94f),
            new Color(0.018f, 0.022f, 0.028f),
            new Color(1f, 0.24f, 0.025f),
            new Color(0.03f, 0.68f, 0.92f),
            new Color(0.48f, 0.90f, 0.11f),
        };

        private static readonly string[] ReflectiveColorNames =
        {
            "LIME",
            "YELLOW",
            "SILVER",
            "ORANGE",
            "CYAN",
        };

        private static readonly Color[] ReflectiveColors =
        {
            new Color(0.76f, 0.92f, 0.72f),
            new Color(1f, 0.78f, 0.10f),
            new Color(0.78f, 0.84f, 0.90f),
            new Color(1f, 0.31f, 0.035f),
            new Color(0.10f, 0.82f, 1f),
        };

        public static int PresetCount => PresetNames.Length;
        public static int BodyStyleCount => BodyStyleNames.Length;
        public static int SkinToneCount => SkinToneNames.Length;
        public static int CoatColorCount => CoatColorNames.Length;
        public static int TrouserColorCount => TrouserColorNames.Length;
        public static int HelmetColorCount => HelmetColorNames.Length;
        public static int ReflectiveColorCount => ReflectiveColorNames.Length;

        public static FirefighterAppearance DefaultAppearance => GetPreset(0);

        public static FirefighterAppearance GetPreset(int index)
        {
            index = Wrap(index, PresetCount);
            switch (index)
            {
                case 1:
                    return CreateAppearance(index, 3, 1, 1, 1, 1, 2, false, true, true, true);
                case 2:
                    return CreateAppearance(index, 0, 3, 2, 3, 4, 1, false, false, false, true);
                case 3:
                    return CreateAppearance(index, 1, 0, 6, 1, 0, 4, true, true, true, false);
                case 4:
                    return CreateAppearance(index, 2, 4, 5, 1, 2, 3, true, true, false, true);
                case 5:
                    return CreateAppearance(index, 2, 5, 4, 5, 3, 4, true, true, true, true);
                default:
                    return CreateAppearance(index, 1, 2, 0, 0, 0, 0, true, true, true, true);
            }
        }

        public static FirefighterAppearance Sanitize(FirefighterAppearance appearance)
        {
            appearance.presetIndex = Mathf.Clamp(appearance.presetIndex, 0, PresetCount - 1);
            appearance.bodyStyleIndex = Mathf.Clamp(
                appearance.bodyStyleIndex,
                0,
                BodyStyleCount - 1);
            appearance.skinToneIndex = Mathf.Clamp(
                appearance.skinToneIndex,
                0,
                SkinToneCount - 1);
            appearance.coatColorIndex = Mathf.Clamp(
                appearance.coatColorIndex,
                0,
                CoatColorCount - 1);
            appearance.trouserColorIndex = Mathf.Clamp(
                appearance.trouserColorIndex,
                0,
                TrouserColorCount - 1);
            appearance.helmetColorIndex = Mathf.Clamp(
                appearance.helmetColorIndex,
                0,
                HelmetColorCount - 1);
            appearance.reflectiveColorIndex = Mathf.Clamp(
                appearance.reflectiveColorIndex,
                0,
                ReflectiveColorCount - 1);
            return appearance;
        }

        public static string GetPresetName(int index)
        {
            return PresetNames[Mathf.Clamp(index, 0, PresetCount - 1)];
        }

        public static string GetBodyStyleName(int index)
        {
            return BodyStyleNames[Mathf.Clamp(index, 0, BodyStyleCount - 1)];
        }

        public static FirefighterBodyShape GetBodyShape(int index)
        {
            return BodyShapes[Mathf.Clamp(index, 0, BodyStyleCount - 1)];
        }

        public static string GetSkinToneName(int index)
        {
            return SkinToneNames[Mathf.Clamp(index, 0, SkinToneCount - 1)];
        }

        public static Color GetSkinToneColor(int index)
        {
            return SkinToneColors[Mathf.Clamp(index, 0, SkinToneCount - 1)];
        }

        public static string GetCoatColorName(int index)
        {
            return CoatColorNames[Mathf.Clamp(index, 0, CoatColorCount - 1)];
        }

        public static Color GetCoatColor(int index)
        {
            return CoatColors[Mathf.Clamp(index, 0, CoatColorCount - 1)];
        }

        public static string GetTrouserColorName(int index)
        {
            return TrouserColorNames[Mathf.Clamp(index, 0, TrouserColorCount - 1)];
        }

        public static Color GetTrouserColor(int index)
        {
            return TrouserColors[Mathf.Clamp(index, 0, TrouserColorCount - 1)];
        }

        public static string GetHelmetColorName(int index)
        {
            return HelmetColorNames[Mathf.Clamp(index, 0, HelmetColorCount - 1)];
        }

        public static Color GetHelmetColor(int index)
        {
            return HelmetColors[Mathf.Clamp(index, 0, HelmetColorCount - 1)];
        }

        public static string GetReflectiveColorName(int index)
        {
            return ReflectiveColorNames[Mathf.Clamp(index, 0, ReflectiveColorCount - 1)];
        }

        public static Color GetReflectiveColor(int index)
        {
            return ReflectiveColors[Mathf.Clamp(index, 0, ReflectiveColorCount - 1)];
        }

        public static int Wrap(int value, int count)
        {
            if (count <= 0)
            {
                return 0;
            }

            return ((value % count) + count) % count;
        }

        private static FirefighterAppearance CreateAppearance(
            int presetIndex,
            int bodyStyleIndex,
            int skinToneIndex,
            int coatColorIndex,
            int trouserColorIndex,
            int helmetColorIndex,
            int reflectiveColorIndex,
            bool visorEnabled,
            bool scbaEnabled,
            bool helmetLampEnabled,
            bool radioEnabled)
        {
            return new FirefighterAppearance
            {
                presetIndex = presetIndex,
                bodyStyleIndex = bodyStyleIndex,
                skinToneIndex = skinToneIndex,
                coatColorIndex = coatColorIndex,
                trouserColorIndex = trouserColorIndex,
                helmetColorIndex = helmetColorIndex,
                reflectiveColorIndex = reflectiveColorIndex,
                visorEnabled = visorEnabled,
                scbaEnabled = scbaEnabled,
                helmetLampEnabled = helmetLampEnabled,
                radioEnabled = radioEnabled,
                customized = false,
            };
        }
    }

    public static class FirefighterCustomizationStore
    {
        public const string PlayerPrefsKey = "FireCoop.CharacterCustomization";
        public const int CurrentVersion = 1;

        [Serializable]
        private struct StoredAppearance
        {
            public int version;
            public bool hasAppearance;
            public FirefighterAppearance appearance;
        }

        public static FirefighterAppearance Load(string key = PlayerPrefsKey)
        {
            return TryDeserialize(PlayerPrefs.GetString(key, string.Empty), out var appearance)
                ? appearance
                : FirefighterCustomizationCatalog.DefaultAppearance;
        }

        public static void Save(
            FirefighterAppearance appearance,
            string key = PlayerPrefsKey)
        {
            PlayerPrefs.SetString(key, Serialize(appearance));
            PlayerPrefs.Save();
        }

        public static void Delete(string key = PlayerPrefsKey)
        {
            PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }

        public static string Serialize(FirefighterAppearance appearance)
        {
            var stored = new StoredAppearance
            {
                version = CurrentVersion,
                hasAppearance = true,
                appearance = FirefighterCustomizationCatalog.Sanitize(appearance),
            };
            return JsonUtility.ToJson(stored);
        }

        public static bool TryDeserialize(
            string json,
            out FirefighterAppearance appearance)
        {
            appearance = FirefighterCustomizationCatalog.DefaultAppearance;
            if (string.IsNullOrWhiteSpace(json))
            {
                return false;
            }

            try
            {
                var stored = JsonUtility.FromJson<StoredAppearance>(json);
                if (stored.version != CurrentVersion || !stored.hasAppearance)
                {
                    return false;
                }

                appearance = FirefighterCustomizationCatalog.Sanitize(stored.appearance);
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }
    }
}
