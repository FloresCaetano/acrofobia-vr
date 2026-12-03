using UnityEditor;
using UnityEngine;

namespace Acrofobia.Editor.Build
{
    /// <summary>Creates (or refreshes) every material, texture and prop asset the scenes use.</summary>
    public sealed class ArtLibrary
    {
        public Material[] Planks { get; private set; }
        public Material Post { get; private set; }
        public Material Rope { get; private set; }
        public Material Rock { get; private set; }
        public Material Riverbed { get; private set; }
        public Material Water { get; private set; }
        public Material Dust { get; private set; }
        public Material CanyonSky { get; private set; }
        public Material MeadowSky { get; private set; }
        public Cubemap CanyonCubemap { get; private set; }
        public Cubemap MeadowCubemap { get; private set; }
        public Material TerrainMaterial { get; private set; }
        public Material CanyonTerrainMaterial { get; private set; }
        public TerrainLayer[] CanyonLayers { get; private set; }
        public TerrainLayer[] MeadowLayers { get; private set; }
        public GameObject[] Pines { get; private set; }
        public GameObject[] Broadleaves { get; private set; }
        public Mesh[] Rocks { get; private set; }
        public Texture2D GrassTuft { get; private set; }
        public Texture2D FlowerTuft { get; private set; }
        public Material Pollen { get; private set; }
        public Material Pond { get; private set; }

        public static ArtLibrary Build()
        {
            var library = new ArtLibrary();
            library.BuildMaterials();
            library.BuildSkies();
            library.BuildTerrainLayers();
            library.BuildProps();
            AssetDatabase.SaveAssets();
            return library;
        }

        private void BuildMaterials()
        {
            string m = BuildPaths.Materials;
            var woodAlbedo = TextureUtility.Color(BuildPaths.PolyHavenTexture("rough_wood", "diff", "1k"), 1024);
            var woodNormal = TextureUtility.Normal(BuildPaths.PolyHavenTexture("rough_wood", "nor_gl", "1k"), 1024);
            var rockAlbedo = TextureUtility.Color(BuildPaths.PolyHavenTexture("rock_face_03", "diff", "2k"));
            var rockNormal = TextureUtility.Normal(BuildPaths.PolyHavenTexture("rock_face_03", "nor_gl", "2k"));
            var bedAlbedo = TextureUtility.Color(BuildPaths.PolyHavenTexture("dry_riverbed_rock", "diff", "2k"));
            var bedNormal = TextureUtility.Normal(BuildPaths.PolyHavenTexture("dry_riverbed_rock", "nor_gl", "2k"));
            var waterNormal = TextureUtility.GenerateWaterNormalMap(BuildPaths.Textures + "/WaterNormal.png", 512, 42);
            var foam = TextureUtility.GenerateFoamMap(BuildPaths.Textures + "/WaterFoam.png", 256, 7);
            var dot = TextureUtility.GenerateSoftDot(BuildPaths.Textures + "/SoftDot.png", 64);

            Planks = new[]
            {
                MaterialUtility.Lit($"{m}/Plank_A.mat", new Color(1.00f, 0.80f, 0.60f), 0.22f, woodAlbedo, woodNormal),
                MaterialUtility.Lit($"{m}/Plank_B.mat", new Color(0.90f, 0.70f, 0.50f), 0.20f, woodAlbedo, woodNormal),
                MaterialUtility.Lit($"{m}/Plank_C.mat", new Color(1.05f, 0.86f, 0.66f), 0.25f, woodAlbedo, woodNormal),
            };
            Post = MaterialUtility.Lit($"{m}/Post.mat", new Color(0.70f, 0.54f, 0.40f), 0.18f, woodAlbedo, woodNormal);
            var ropeAlbedo = TextureUtility.GenerateRopeAlbedo(BuildPaths.Textures + "/RopeAlbedo.png", 128);
            Rope = MaterialUtility.Lit($"{m}/Rope.mat", new Color(0.62f, 0.50f, 0.36f), 0.1f, ropeAlbedo, null, 1f, new Vector2(10f, 1f));
            Rock = MaterialUtility.Lit($"{m}/Rock.mat", new Color(0.95f, 0.90f, 0.86f), 0.18f, rockAlbedo, rockNormal, 1.2f, new Vector2(0.35f, 0.35f));
            Riverbed = MaterialUtility.Lit($"{m}/Riverbed.mat", new Color(0.92f, 0.88f, 0.82f), 0.15f, bedAlbedo, bedNormal);
            // Mountain river: clear turquoise water over stones, flowing along the gorge (+X) at about 1.3 m/s.
            Water = MaterialUtility.Water($"{m}/Water.mat", new WaterLook
            {
                NormalStrength = 0.8f,
                NormalTiling = 1f / 5f,
                Flow = new Vector2(1.3f, 0f),
                // Glacial water: fine rock flour scatters a milky turquoise that reads from high above.
                Scatter = new Color(0.07f, 0.27f, 0.25f),
                Absorption = new Vector4(0.35f, 0.08f, 0.07f, 0f),
                Turbidity = 0.5f,
                Refraction = 0.05f,
                Smoothness = 0.93f,
                ReflectionDistance = 160f,
                SunSpecular = 5f,
                FoamTiling = 1f / 7f,
                ShoreFoamDepth = 0.45f,
                FlowFoam = 0.35f,
                Caustics = 1.1f,
                CausticsScale = 0.8f,
                EdgeFade = 0.15f,
            }, waterNormal, foam);
            Dust = MaterialUtility.TransparentParticle($"{m}/WindDust.mat", dot, new Color(0.92f, 0.86f, 0.74f, 0.55f));
            Pollen = MaterialUtility.TransparentParticle($"{m}/Pollen.mat", dot, new Color(1f, 0.9f, 0.6f, 0.8f));
            // Still pond: darker, greener water with a little tannin; gentle ripples drifting with the breeze.
            Pond = MaterialUtility.Water($"{m}/Pond.mat", new WaterLook
            {
                NormalStrength = 0.11f,
                NormalTiling = 1f / 5f,
                Flow = new Vector2(0.06f, 0.035f),
                Scatter = new Color(0.03f, 0.08f, 0.05f),
                Absorption = new Vector4(0.55f, 0.24f, 0.32f, 0f),
                Turbidity = 0.55f,
                Refraction = 0.02f,
                Smoothness = 0.97f,
                ReflectionDistance = 140f,
                SunSpecular = 7f,
                FoamTiling = 1f / 3f,
                ShoreFoamDepth = 0.06f,
                FlowFoam = 0f,
                Caustics = 0.8f,
                CausticsScale = 1.3f,
                EdgeFade = 0.1f,
            }, waterNormal, foam);
            GrassTuft = TextureUtility.GenerateGrassTuft(BuildPaths.Textures + "/GrassTuft.png", 256, 11, false);
            FlowerTuft = TextureUtility.GenerateGrassTuft(BuildPaths.Textures + "/FlowerTuft.png", 256, 23, true);
            TerrainMaterial = MaterialUtility.Terrain($"{m}/Terrain.mat");
            CanyonTerrainMaterial = MaterialUtility.TriplanarTerrain($"{m}/CanyonTerrain.mat", Canyon.CanyonLayout.TerrainSize);
        }

        private void BuildSkies()
        {
            CanyonCubemap = TextureUtility.Sky(BuildPaths.CanyonSky);
            MeadowCubemap = TextureUtility.Sky(BuildPaths.MeadowSky);
            CanyonSky = MaterialUtility.Skybox($"{BuildPaths.Materials}/Sky_Canyon.mat", CanyonCubemap, 1.0f, 220f, new Color(0.5f, 0.5f, 0.5f));
            MeadowSky = MaterialUtility.Skybox($"{BuildPaths.Materials}/Sky_Meadow.mat", MeadowCubemap, 1.0f, 0f, new Color(0.5f, 0.5f, 0.5f));
        }

        private void BuildTerrainLayers()
        {
            TerrainLayer Layer(string name, string id, float tile, Color tint, float smoothness)
            {
                var layer = new TerrainLayer
                {
                    diffuseTexture = TextureUtility.Color(BuildPaths.PolyHavenTexture(id, "diff", "2k")),
                    normalMapTexture = TextureUtility.Normal(BuildPaths.PolyHavenTexture(id, "nor_gl", "2k")),
                    tileSize = new Vector2(tile, tile),
                    diffuseRemapMax = tint,
                    smoothness = smoothness,
                    normalScale = 1f,
                };
                return AssetUtility.CreateOrReplace(layer, $"{BuildPaths.Terrain}/{name}.terrainlayer");
            }

            CanyonLayers = new[]
            {
                Layer("CanyonGrass", "aerial_grass_rock", 9f, new Color(0.95f, 1f, 0.9f, 1f), 0.05f),
                Layer("CanyonRock", "rock_face_03", 18f, new Color(0.86f, 0.78f, 0.72f, 1f), 0.1f),
                Layer("CanyonRiverbed", "dry_riverbed_rock", 10f, Color.white, 0.1f),
            };
            MeadowLayers = new[]
            {
                Layer("MeadowGrass", "aerial_grass_rock", 8f, new Color(0.72f, 1.0f, 0.6f, 1f), 0.05f),
                Layer("MeadowGround", "leafy_grass", 6f, new Color(0.95f, 1f, 0.85f, 1f), 0.05f),
                Layer("MeadowPondBed", "dry_riverbed_rock", 5f, new Color(0.62f, 0.58f, 0.50f, 1f), 0.25f),
            };
        }

        private void BuildProps()
        {
            string t = BuildPaths.Textures, m = BuildPaths.Materials;
            var (barkAlbedo, barkNormal) = TextureUtility.GenerateBark($"{t}/BarkAlbedo.png", $"{t}/BarkNormal.png", 256, 17);
            var pineBark = MaterialUtility.Lit($"{m}/PineBark.mat", new Color(0.85f, 0.62f, 0.48f), 0.08f, barkAlbedo, barkNormal, 1.2f);
            var broadleafBark = MaterialUtility.Lit($"{m}/BroadleafBark.mat", new Color(0.78f, 0.74f, 0.70f), 0.1f, barkAlbedo, barkNormal, 1.2f);

            // Needle and leaf textures already carry their own color; the material tints add variety between species.
            var needles = TextureUtility.GenerateNeedleBranch($"{t}/NeedleBranch.png", 512, 23);
            var needleTints = new[] { new Color(0.95f, 1f, 0.95f), new Color(1.05f, 1.1f, 0.95f), new Color(1.15f, 1.12f, 0.9f) };
            Pines = new GameObject[needleTints.Length];
            for (int i = 0; i < Pines.Length; i++)
            {
                var material = MaterialUtility.Foliage($"{m}/PineNeedles_{i}.mat", needleTints[i], needles, 0.05f);
                var mesh = AssetUtility.CreateOrReplace(PropMeshes.Pine(100 + i, 11f + i * 2.5f, 3 + i), $"{BuildPaths.Meshes}/Pine_{i}.asset");
                Pines[i] = SavePrefab($"Pine_{i}", mesh, pineBark, material);
            }

            var leafTextures = new[]
            {
                TextureUtility.GenerateLeafCluster($"{t}/LeafCluster_0.png", 512, 31),
                TextureUtility.GenerateLeafCluster($"{t}/LeafCluster_1.png", 512, 47),
            };
            var leafTints = new[] { new Color(0.95f, 1f, 0.9f), new Color(1.12f, 1.05f, 0.82f) };
            Broadleaves = new GameObject[leafTints.Length];
            for (int i = 0; i < Broadleaves.Length; i++)
            {
                var material = MaterialUtility.Foliage($"{m}/Leaves_{i}.mat", leafTints[i], leafTextures[i], 0.08f);
                var mesh = AssetUtility.CreateOrReplace(PropMeshes.Broadleaf(300 + i, 8f + i * 2f), $"{BuildPaths.Meshes}/Broadleaf_{i}.asset");
                Broadleaves[i] = SavePrefab($"Broadleaf_{i}", mesh, broadleafBark, material);
            }

            Rocks = new Mesh[4];
            for (int i = 0; i < Rocks.Length; i++)
            {
                var squash = new Vector3(1f + i * 0.15f, 0.65f + i * 0.08f, 0.9f);
                Rocks[i] = AssetUtility.CreateOrReplace(PropMeshes.Rock(500 + i, 1f, squash), $"{BuildPaths.Meshes}/Rock_{i}.asset");
            }
        }

        private static GameObject SavePrefab(string name, Mesh mesh, params Material[] materials)
        {
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            // A LODGroup marks the prefab as a mesh tree, so Terrain accepts URP Lit materials.
            go.AddComponent<LODGroup>().SetLODs(new[] { new LOD(0.004f, new Renderer[] { renderer }) });
            AssetUtility.EnsureFolder(BuildPaths.Prefabs);
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{BuildPaths.Prefabs}/{name}.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }
    }
}
