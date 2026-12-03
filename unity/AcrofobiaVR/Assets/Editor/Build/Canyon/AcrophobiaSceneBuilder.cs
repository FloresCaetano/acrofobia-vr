using Acrofobia.Environment;
using Acrofobia.Environment.Audio;
using Acrofobia.Environment.Bridge;
using Acrofobia.Environment.Canyon;
using UnityEngine;
using UnityEngine.Rendering;
using static Acrofobia.Editor.Build.SceneBuilderUtility;

namespace Acrofobia.Editor.Build.Canyon
{
    /// <summary>Assembles the canyon scene: terrain, bridge, movable floor, wind and lighting.</summary>
    public static class AcrophobiaSceneBuilder
    {
        public static void Build(ArtLibrary art, DataAssets data)
        {
            var root = Create("Acrophobia");
            var environment = root.AddComponent<AcrophobiaEnvironment>();

            EnvironmentLighting.Apply(new LightingRecipe
            {
                Skybox = art.CanyonSky,
                Reflection = art.CanyonCubemap,
                SunEuler = new Vector3(34f, 18f, 0f),
                SunColor = new Color(1f, 0.92f, 0.8f),
                SunIntensity = 2.1f,
                AmbientSky = new Color(0.50f, 0.60f, 0.75f),
                AmbientEquator = new Color(0.52f, 0.52f, 0.50f),
                AmbientGround = new Color(0.24f, 0.21f, 0.18f),
                FogColor = new Color(0.68f, 0.76f, 0.84f),
                FogDensity = 0.002f,
                PostExposure = 0.15f,
                Contrast = 12f,
                Saturation = 8f,
                Temperature = 6f,
                BloomIntensity = 0.35f,
                Vignette = 0.18f,
            }, $"{BuildPaths.Rendering}/CanyonVolume.asset", Create("Lighting", root.transform).transform);

            BuildTerrain(art, root.transform);
            var bridge = BuildBridge(art, root.transform);
            var floor = BuildCanyonFloor(art, root.transform, out var river);
            BuildRimRocks(art, root.transform);
            // Baked last, so the probe sees the finished gorge. It moves with the floor.
            ReflectionProbeBaker.Bake("River Reflections", floor.transform, new Vector3(0f, 2f, CanyonLayout.CenterZ(0f)),
                new Vector3(760f, 70f, 220f), $"{BuildPaths.Rendering}/CanyonRiverReflection.exr", river);
            var wind = BuildWindParticles(art, root.transform);
            var windAudio = Create<ProceduralWindAudio>("Wind Audio", root.transform);

            AssetUtility.SetField(environment, "stimuli", data.StimulusState);
            AssetUtility.SetField(environment, "bridge", bridge);
            AssetUtility.SetField(environment, "canyonFloor", floor);
            AssetUtility.SetField(environment, "windParticles", wind);
            AssetUtility.SetField(environment, "windAudio", windAudio);
        }

        private static void BuildTerrain(ArtLibrary art, Transform parent)
        {
            var terrainData = CanyonTerrainGenerator.Generate($"{BuildPaths.Terrain}/CanyonTerrain.asset", art.CanyonLayers, art.Pines);
            var terrainObject = Terrain.CreateTerrainGameObject(terrainData);
            terrainObject.name = "Canyon Terrain";
            terrainObject.transform.SetParent(parent, false);
            terrainObject.transform.position = CanyonLayout.TerrainOrigin;

            var terrain = terrainObject.GetComponent<Terrain>();
            terrain.materialTemplate = art.CanyonTerrainMaterial;
            terrain.heightmapPixelError = 3f;
            // The precomputed base map is planar and would stretch the far cliffs again.
            terrain.basemapDistance = 3000f;
            terrain.treeDistance = 1400f;
            terrain.drawInstanced = true;
            terrain.shadowCastingMode = ShadowCastingMode.TwoSided;
        }

        private static SuspensionBridge BuildBridge(ArtLibrary art, Transform parent)
        {
            var go = Create("Suspension Bridge", parent, new Vector3(0f, CanyonLayout.DeckHeight, 0f));
            var bridge = go.AddComponent<SuspensionBridge>();
            AssetUtility.SetArray(bridge, "plankMaterials", art.Planks);
            AssetUtility.SetField(bridge, "ropeMaterial", art.Rope);
            AssetUtility.SetField(bridge, "postMaterial", art.Post);
            return bridge;
        }

        private static CanyonFloor BuildCanyonFloor(ArtLibrary art, Transform parent, out MeshRenderer river)
        {
            var go = Create("Canyon Floor", parent, new Vector3(0f, CanyonLayout.DeckHeight - 100f, 0f));
            var floor = go.AddComponent<CanyonFloor>();

            CreateMesh("Riverbed", go.transform, CanyonFloorMeshes.Ground(), art.Riverbed);
            river = CreateMesh("River", go.transform, CanyonFloorMeshes.River(), art.Water, ShadowCastingMode.Off);

            var rocks = Create("Rocks", go.transform).transform;
            var random = new System.Random(77);
            for (int i = 0; i < 90; i++)
            {
                float x = Mathf.Lerp(-300f, 300f, (float)random.NextDouble());
                float side = random.Next(2) == 0 ? -1f : 1f;
                float z = CanyonLayout.CenterZ(x) + side * Mathf.Lerp(7.5f, 30f, (float)random.NextDouble());
                float scale = Mathf.Lerp(0.7f, 4.2f, Mathf.Pow((float)random.NextDouble(), 2f));
                PlaceRock(art, rocks, random, new Vector3(x, CanyonFloorMeshes.SurfaceHeight(x, z) - scale * 0.2f, z), scale);
            }

            // Boulders in the shallows: some break the surface and the water foams around them.
            for (int i = 0; i < 40; i++)
            {
                float x = Mathf.Lerp(-260f, 260f, (float)random.NextDouble());
                float side = random.Next(2) == 0 ? -1f : 1f;
                float width = CanyonFloorMeshes.RiverHalfWidth(x);
                float z = CanyonLayout.CenterZ(x) + side * Mathf.Lerp(width - 3.5f, width + 0.5f, (float)random.NextDouble());
                float scale = Mathf.Lerp(0.6f, 2.2f, (float)random.NextDouble());
                PlaceRock(art, rocks, random, new Vector3(x, CanyonFloorMeshes.SurfaceHeight(x, z) - scale * 0.25f, z), scale);
            }
            return floor;
        }

        private static void BuildRimRocks(ArtLibrary art, Transform parent)
        {
            var rocks = Create("Rim Rocks", parent).transform;
            var random = new System.Random(31);
            float anchor = CanyonLayout.BridgeSpan * 0.5f;
            foreach (float end in new[] { -1f, 1f })
            {
                for (int i = 0; i < 7; i++)
                {
                    float x = (random.Next(2) == 0 ? -1f : 1f) * Mathf.Lerp(3f, 11f, (float)random.NextDouble());
                    float z = end * (anchor + Mathf.Lerp(-2f, 9f, (float)random.NextDouble()));
                    float scale = Mathf.Lerp(0.4f, 1.4f, (float)random.NextDouble());
                    PlaceRock(art, rocks, random, new Vector3(x, CanyonLayout.Height(x, z) - scale * 0.25f, z), scale);
                }
            }
        }

        private static void PlaceRock(ArtLibrary art, Transform parent, System.Random random, Vector3 position, float scale)
        {
            var rock = CreateMesh("Rock", parent, art.Rocks[random.Next(art.Rocks.Length)], art.Rock).transform;
            rock.localPosition = position;
            rock.localRotation = Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f);
            rock.localScale = Vector3.one * scale;
        }

        private static WindParticles BuildWindParticles(ArtLibrary art, Transform parent)
        {
            var go = Create("Wind Particles", parent, new Vector3(-30f, CanyonLayout.DeckHeight, 0f));
            var particles = go.AddComponent<ParticleSystem>();

            var main = particles.main;
            main.loop = true;
            main.duration = 5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 8f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.07f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.95f, 0.85f, 0.7f), new Color(0.75f, 0.65f, 0.5f, 0.5f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 3000;

            var emission = particles.emission;
            emission.rateOverTime = 0f;

            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(6f, 18f, 120f);

            var velocity = particles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(7f, 13f);
            velocity.y = new ParticleSystem.MinMaxCurve(-0.6f, 0.8f);
            velocity.z = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);

            var noise = particles.noise;
            noise.enabled = true;
            noise.strength = 1.3f;
            noise.frequency = 0.35f;
            noise.scrollSpeed = 0.4f;

            var fade = particles.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.035f;
            renderer.lengthScale = 2f;
            renderer.sharedMaterial = art.Dust;
            renderer.shadowCastingMode = ShadowCastingMode.Off;

            return go.AddComponent<WindParticles>();
        }
    }
}
