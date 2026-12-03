using System.Collections.Generic;
using Acrofobia.Environment.Audio;
using Acrofobia.Environment.Meadow;
using Acrofobia.Rendering;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Acrofobia.Editor.Build.SceneBuilderUtility;

namespace Acrofobia.Editor.Build.Meadow
{
    /// <summary>
    /// The safe place: a wide meadow at golden hour with a pond, trees on gentle hills and no sense of height.
    /// The player walks a short flat path that faces the pond and the low sun.
    /// </summary>
    public static class NeutralSceneBuilder
    {
        private const float Size = 600f;
        private const float MaxHeight = 90f;
        private const int Resolution = 513;
        private const float BaseHeight = 20f;
        private static readonly Vector3 Origin = new(-Size * 0.5f, 0f, -Size * 0.5f);
        private static readonly Vector3 PathStart = new(0f, 0f, -14f);
        private const float PathLength = 30f;
        private static readonly Vector2 PondCenter = new(9f, 34f);
        private const float PondRadius = 13f;

        public static void Build(ArtLibrary art)
        {
            var root = Create("Neutral");
            var environment = root.AddComponent<NeutralEnvironment>();

            EnvironmentLighting.Apply(new LightingRecipe
            {
                Skybox = art.MeadowSky,
                Reflection = art.MeadowCubemap,
                SunEuler = new Vector3(20f, 125f, 0f),
                SunColor = new Color(1f, 0.80f, 0.60f),
                SunIntensity = 1.8f,
                AmbientSky = new Color(0.55f, 0.55f, 0.62f),
                AmbientEquator = new Color(0.58f, 0.50f, 0.42f),
                AmbientGround = new Color(0.24f, 0.22f, 0.16f),
                FogColor = new Color(0.86f, 0.74f, 0.60f),
                FogDensity = 0.0028f,
                PostExposure = 0.2f,
                Contrast = 8f,
                Saturation = 12f,
                Temperature = 10f,
                BloomIntensity = 0.55f,
                Vignette = 0.2f,
            }, $"{BuildPaths.Rendering}/MeadowVolume.asset", Create("Lighting", root.transform).transform);

            var terrain = BuildTerrain(art, root.transform);
            var pond = BuildPond(art, root.transform);
            BuildPollen(art, root.transform);
            BuildAudio(root.transform);
            ReflectionProbeBaker.Bake("Pond Reflections", root.transform,
                new Vector3(PondCenter.x, BaseHeight + 0.6f, PondCenter.y), new Vector3(70f, 24f, 70f),
                $"{BuildPaths.Rendering}/PondReflection.exr", pond);

            var pathStart = Create("Path Start", root.transform);
            pathStart.transform.SetPositionAndRotation(PathStart + Vector3.up * BaseHeight, Quaternion.identity);

            AssetUtility.SetField(environment, "terrain", terrain);
            AssetUtility.SetField(environment, "pathStart", pathStart.transform);
        }

        private static float Height(float x, float z)
        {
            float radial = Mathf.Sqrt(x * x + (z - 10f) * (z - 10f));
            // Almost flat near the player, rolling hills further out, a ring of higher hills on the horizon.
            float rolling = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(30f, 110f, radial));
            float hills = (Noise.Fbm2(x / 70f + 3f, z / 70f + 8f, 4) * 0.5f + 0.5f) * 9f * rolling;
            float ring = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(130f, 280f, radial)) * (30f + Noise.Fbm2(x / 90f, z / 90f, 3) * 25f);
            float ripples = Noise.Fbm2(x / 18f, z / 18f, 2) * 0.35f;
            float height = BaseHeight + hills + Mathf.Max(0f, ring) + ripples;

            // Shallow pond basin.
            float fromPond = Vector2.Distance(new Vector2(x, z), PondCenter) / PondRadius;
            if (fromPond < 1.5f) height -= 1.6f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 1.5f, fromPond)));
            return height;
        }

        private static Terrain BuildTerrain(ArtLibrary art, Transform parent)
        {
            string path = $"{BuildPaths.Terrain}/MeadowTerrain.asset";
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
            if (data == null)
            {
                data = new TerrainData();
                AssetDatabase.CreateAsset(data, path);
            }

            data.heightmapResolution = Resolution;
            data.size = new Vector3(Size, MaxHeight, Size);
            var heights = new float[Resolution, Resolution];
            float step = Size / (Resolution - 1);
            for (int row = 0; row < Resolution; row++)
            {
                for (int column = 0; column < Resolution; column++)
                {
                    heights[row, column] = Height(Origin.x + column * step, Origin.z + row * step) / MaxHeight;
                }
            }
            data.SetHeights(0, 0, heights);

            data.terrainLayers = art.MeadowLayers;
            data.alphamapResolution = 512;
            var splat = new float[512, 512, 3];
            for (int row = 0; row < 512; row++)
            {
                for (int column = 0; column < 512; column++)
                {
                    float u = (column + 0.5f) / 512f, v = (row + 0.5f) / 512f;
                    float patches = Mathf.Clamp01(Mathf.PerlinNoise(u * 18f, v * 18f) * 1.6f - 0.6f);
                    float ground = Mathf.Max(patches * 0.6f, Mathf.InverseLerp(14f, 26f, data.GetSteepness(u, v)));
                    // Stones and silt under the pond and on its muddy rim.
                    float fromPond = Vector2.Distance(new Vector2(Origin.x + u * Size, Origin.z + v * Size), PondCenter) / PondRadius;
                    float bed = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.95f, 1.2f, fromPond + Mathf.PerlinNoise(u * 300f, v * 300f) * 0.12f));
                    splat[row, column, 0] = (1f - ground) * (1f - bed);
                    splat[row, column, 1] = ground * (1f - bed);
                    splat[row, column, 2] = bed;
                }
            }
            data.SetAlphamaps(0, 0, splat);

            BuildDetails(data, art);
            BuildTrees(data, art);
            EditorUtility.SetDirty(data);

            var terrainObject = Terrain.CreateTerrainGameObject(data);
            terrainObject.name = "Meadow Terrain";
            terrainObject.transform.SetParent(parent, false);
            terrainObject.transform.position = Origin;
            var terrain = terrainObject.GetComponent<Terrain>();
            terrain.materialTemplate = art.TerrainMaterial;
            terrain.drawInstanced = true;
            terrain.detailObjectDistance = 120f;
            terrain.detailObjectDensity = 1f;
            terrain.treeDistance = 600f;
            return terrain;
        }

        private static void BuildDetails(TerrainData data, ArtLibrary art)
        {
            data.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
            data.SetDetailResolution(512, 16);
            data.detailPrototypes = new[]
            {
                new DetailPrototype
                {
                    prototypeTexture = art.GrassTuft,
                    renderMode = DetailRenderMode.GrassBillboard,
                    healthyColor = new Color(0.46f, 0.68f, 0.28f),
                    dryColor = new Color(0.66f, 0.68f, 0.34f),
                    minWidth = 0.3f, maxWidth = 0.55f, minHeight = 0.25f, maxHeight = 0.6f,
                    noiseSpread = 0.6f,
                },
                new DetailPrototype
                {
                    prototypeTexture = art.FlowerTuft,
                    renderMode = DetailRenderMode.GrassBillboard,
                    healthyColor = new Color(1f, 0.95f, 0.8f),
                    dryColor = new Color(0.95f, 0.75f, 0.85f),
                    minWidth = 0.3f, maxWidth = 0.5f, minHeight = 0.3f, maxHeight = 0.5f,
                    noiseSpread = 0.5f,
                },
            };

            var random = new System.Random(5);
            var grass = new int[512, 512];
            var flowers = new int[512, 512];
            for (int row = 0; row < 512; row++)
            {
                for (int column = 0; column < 512; column++)
                {
                    float x = Origin.x + (column + 0.5f) / 512f * Size;
                    float z = Origin.z + (row + 0.5f) / 512f * Size;
                    bool onPath = Mathf.Abs(x - PathStart.x) < 1.2f && z > PathStart.z - 1f && z < PathStart.z + PathLength + 1f;
                    bool inPond = Vector2.Distance(new Vector2(x, z), PondCenter) < PondRadius * 1.2f;
                    if (onPath || inPond) continue;

                    float density = Mathf.PerlinNoise(x / 25f, z / 25f);
                    grass[row, column] = Mathf.RoundToInt(Mathf.Lerp(10f, 24f, density));
                    flowers[row, column] = Mathf.PerlinNoise(x / 12f + 40f, z / 12f) > 0.62f && random.NextDouble() < 0.6 ? 2 : 0;
                }
            }
            data.SetDetailLayer(0, 0, 0, grass);
            data.SetDetailLayer(0, 0, 1, flowers);
        }

        private static void BuildTrees(TerrainData data, ArtLibrary art)
        {
            var prefabs = new List<GameObject>(art.Broadleaves);
            prefabs.AddRange(art.Pines);
            data.treePrototypes = prefabs.ConvertAll(prefab => new TreePrototype { prefab = prefab }).ToArray();

            var random = new System.Random(9);
            var trees = new List<TreeInstance>();
            for (int attempt = 0; attempt < 6000 && trees.Count < 900; attempt++)
            {
                float u = (float)random.NextDouble(), v = (float)random.NextDouble();
                float x = Origin.x + u * Size, z = Origin.z + v * Size;
                float fromPath = Mathf.Abs(x - PathStart.x);
                bool clearing = fromPath < 26f && z > PathStart.z - 30f && z < PathStart.z + PathLength + 45f;
                bool pond = Vector2.Distance(new Vector2(x, z), PondCenter) < PondRadius + 4f;
                if (clearing || pond) continue;

                float grove = Mathf.PerlinNoise(x / 60f + 7f, z / 60f + 2f);
                if (random.NextDouble() > grove * grove * 1.8f) continue;

                bool broadleaf = Mathf.Sqrt(x * x + z * z) < 160f ? random.NextDouble() < 0.7 : random.NextDouble() < 0.25;
                int prototype = broadleaf ? random.Next(art.Broadleaves.Length) : art.Broadleaves.Length + random.Next(art.Pines.Length);
                float scale = 0.8f + (float)random.NextDouble() * 0.5f;
                trees.Add(new TreeInstance
                {
                    position = new Vector3(u, 0f, v),
                    prototypeIndex = prototype,
                    widthScale = scale,
                    heightScale = scale,
                    rotation = (float)random.NextDouble() * Mathf.PI * 2f,
                    color = Color.white,
                    lightmapColor = Color.white,
                });
            }
            data.SetTreeInstances(trees.ToArray(), true);
        }

        private static MeshRenderer BuildPond(ArtLibrary art, Transform parent)
        {
            // Larger than the basin: the edge of the disc stays under the ground and the visible shore is
            // the irregular line where the terrain crosses the water level. UVs are in meters.
            var mesh = AssetUtility.CreateOrReplace(PropMeshes.Disc(PondRadius * 1.5f, 64, 1f), $"{BuildPaths.Meshes}/Pond.asset");
            var pond = CreateMesh("Pond", parent, mesh, art.Pond, ShadowCastingMode.Off);
            pond.transform.position = new Vector3(PondCenter.x, BaseHeight - 0.45f, PondCenter.y);
            return pond;
        }

        private static void BuildPollen(ArtLibrary art, Transform parent)
        {
            var go = Create("Pollen", parent, new Vector3(0f, BaseHeight + 2.5f, PathStart.z + PathLength * 0.5f));
            var particles = go.AddComponent<ParticleSystem>();
            var main = particles.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(8f, 14f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.25f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.08f);
            main.maxParticles = 600;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.prewarm = true;

            var emission = particles.emission;
            emission.rateOverTime = 35f;

            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(50f, 4f, 60f);

            var noise = particles.noise;
            noise.enabled = true;
            noise.strength = 0.3f;
            noise.frequency = 0.2f;

            var fade = particles.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = art.Pollen;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static void BuildAudio(Transform parent)
        {
            var breeze = Create<ProceduralWindAudio>("Breeze Audio", parent);
            var serialized = new SerializedObject(breeze);
            serialized.FindProperty("volume").floatValue = 0.18f;
            serialized.FindProperty("intensity").floatValue = 0.12f;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            Create<ProceduralBirdsong>("Birdsong Audio", parent);
        }
    }
}
