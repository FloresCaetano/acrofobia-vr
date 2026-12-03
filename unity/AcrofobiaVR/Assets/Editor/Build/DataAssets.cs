using Acrofobia.Data;
using Acrofobia.Network;
using Acrofobia.Stimuli;
using Acrofobia.Suds;
using UnityEditor;

namespace Acrofobia.Editor.Build
{
    /// <summary>
    /// Data assets (stimulus mapping, levels, runtime channels). They are created with code defaults only
    /// when missing, so values tuned in the Inspector survive a rebuild.
    /// </summary>
    public sealed class DataAssets
    {
        public StimulusSettings StimulusSettings { get; private set; }
        public StimulusState StimulusState { get; private set; }
        public LevelCatalog Levels { get; private set; }
        public SudsSettings Suds { get; private set; }
        public NetworkSettings Network { get; private set; }

        public static DataAssets Build()
        {
            var assets = new DataAssets
            {
                StimulusSettings = AssetUtility.LoadOrCreate<StimulusSettings>($"{BuildPaths.Data}/StimulusSettings.asset"),
                StimulusState = AssetUtility.LoadOrCreate<StimulusState>($"{BuildPaths.Data}/StimulusState.asset"),
                Levels = LevelCatalogOrDefaults(),
                Suds = SudsSettingsOrDefaults(),
                Network = AssetUtility.LoadOrCreate<NetworkSettings>($"{BuildPaths.Data}/NetworkSettings.asset"),
            };

            AssetUtility.SetField(assets.StimulusState, "settings", assets.StimulusSettings);
            AssetDatabase.SaveAssets();
            return assets;
        }

        private static SudsSettings SudsSettingsOrDefaults()
        {
            const string path = BuildPaths.Data + "/SudsSettings.asset";
            var existing = AssetDatabase.LoadAssetAtPath<SudsSettings>(path);
            if (existing != null) return existing;

            var settings = AssetUtility.LoadOrCreate<SudsSettings>(path);
            settings.intervalSeconds = 30f; // Demo pacing; clinical use is 120 s.
            EditorUtility.SetDirty(settings);
            return settings;
        }

        private static LevelCatalog LevelCatalogOrDefaults()
        {
            const string path = BuildPaths.Levels + "/LevelCatalog.asset";
            var existing = AssetDatabase.LoadAssetAtPath<LevelCatalog>(path);
            if (existing != null) return existing;

            var catalog = AssetUtility.LoadOrCreate<LevelCatalog>(path);
            AssetUtility.SetArray(catalog, "levels",
                Level(1, "La orilla",
                    "Sobre tierra firme, en la plataforma de entrada, mirando el puente.",
                    "Estás en tierra firme. Observa el puente con calma.",
                    spawn: -3.5f, min: -5.6f, max: -0.6f, pitch: -4f,
                    new StimulusValues(35f, 15f, 0f, 25f, 55f)),
                Level(2, "Primer tramo",
                    "Los primeros metros del puente, todavía cerca del borde.",
                    "Puedes avanzar o retroceder despacio con W y S.",
                    spawn: 3f, min: 0.5f, max: 18f, pitch: -6f,
                    new StimulusValues(45f, 25f, 20f, 20f, 65f)),
                Level(3, "Centro",
                    "La mitad del puente, el punto más alto sobre el río.",
                    "Estás en el centro del puente. Respira despacio.",
                    spawn: 41f, min: 36f, max: 54f, pitch: -8f,
                    new StimulusValues(75f, 40f, 40f, 12f, 75f)),
                Level(4, "Mirar abajo",
                    "El centro del puente con viento y balanceo fuertes. Falta la tabla de adelante.",
                    "Cuando te sientas listo, mira hacia abajo.",
                    spawn: 44.2f, min: 42.4f, max: 44.4f, pitch: 20f,
                    new StimulusValues(100f, 70f, 65f, 5f, 85f), missingPlankAt: 45f));
            return catalog;
        }

        private static LevelDefinition Level(int number, string name, string description, string hint,
            float spawn, float min, float max, float pitch, StimulusValues stimuli, float? missingPlankAt = null)
        {
            var level = AssetUtility.LoadOrCreate<LevelDefinition>($"{BuildPaths.Levels}/Level{number}.asset");
            level.number = number;
            level.displayName = name;
            level.description = description;
            level.hint = hint;
            level.spawnDistance = spawn;
            level.minDistance = min;
            level.maxDistance = max;
            level.spawnPitch = pitch;
            level.defaultStimuli = stimuli;
            level.missingPlank = missingPlankAt.HasValue;
            level.missingPlankDistance = missingPlankAt ?? 0f;
            EditorUtility.SetDirty(level);
            return level;
        }
    }
}
