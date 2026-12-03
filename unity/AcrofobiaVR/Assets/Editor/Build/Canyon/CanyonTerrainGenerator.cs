using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Acrofobia.Editor.Build.Canyon
{
    /// <summary>Bakes <see cref="CanyonLayout"/> into a TerrainData asset: heights, texture splat and trees.</summary>
    public static class CanyonTerrainGenerator
    {
        public const int GrassLayer = 0;
        public const int RockLayer = 1;
        public const int RiverbedLayer = 2;

        public static TerrainData Generate(string assetPath, TerrainLayer[] layers, GameObject[] treePrefabs)
        {
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(assetPath);
            if (data == null)
            {
                AssetUtility.EnsureFolder(System.IO.Path.GetDirectoryName(assetPath)?.Replace('\\', '/'));
                data = new TerrainData();
                AssetDatabase.CreateAsset(data, assetPath);
            }

            // Resolution must be set before size, otherwise Unity rescales the size.
            data.heightmapResolution = CanyonLayout.HeightmapResolution;
            data.size = new Vector3(CanyonLayout.TerrainSize, CanyonLayout.TerrainHeight, CanyonLayout.TerrainSize);
            data.SetHeights(0, 0, BuildHeights());

            data.terrainLayers = layers;
            data.alphamapResolution = CanyonLayout.AlphamapResolution;
            data.SetAlphamaps(0, 0, BuildSplat(data));

            data.treePrototypes = System.Array.ConvertAll(treePrefabs, prefab => new TreePrototype { prefab = prefab });
            data.SetTreeInstances(BuildTrees(data, treePrefabs.Length).ToArray(), true);

            EditorUtility.SetDirty(data);
            return data;
        }

        private static float[,] BuildHeights()
        {
            int resolution = CanyonLayout.HeightmapResolution;
            var heights = new float[resolution, resolution];
            Vector3 origin = CanyonLayout.TerrainOrigin;
            float step = CanyonLayout.TerrainSize / (resolution - 1);

            for (int row = 0; row < resolution; row++)
            {
                float z = origin.z + row * step;
                for (int column = 0; column < resolution; column++)
                {
                    float x = origin.x + column * step;
                    heights[row, column] = CanyonLayout.Height(x, z) / CanyonLayout.TerrainHeight;
                }
            }
            return heights;
        }

        private static float[,,] BuildSplat(TerrainData data)
        {
            int resolution = data.alphamapResolution;
            var splat = new float[resolution, resolution, 3];

            for (int row = 0; row < resolution; row++)
            {
                float v = (row + 0.5f) / resolution;
                for (int column = 0; column < resolution; column++)
                {
                    float u = (column + 0.5f) / resolution;
                    float steepness = data.GetSteepness(u, v);
                    float height = data.GetInterpolatedHeight(u, v);

                    float rock = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(28f, 42f, steepness));
                    float riverbed = (1f - rock) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CanyonLayout.FloorHeight + 25f, CanyonLayout.FloorHeight + 5f, height));
                    float snowlessPeaks = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(470f, 560f, height));
                    rock = Mathf.Max(rock, snowlessPeaks);
                    float grass = Mathf.Max(0f, 1f - rock - riverbed);

                    float sum = grass + rock + riverbed;
                    splat[row, column, GrassLayer] = grass / sum;
                    splat[row, column, RockLayer] = rock / sum;
                    splat[row, column, RiverbedLayer] = riverbed / sum;
                }
            }
            return splat;
        }

        private static List<TreeInstance> BuildTrees(TerrainData data, int prototypeCount)
        {
            var random = new System.Random(2024);
            var trees = new List<TreeInstance>();
            Vector3 origin = CanyonLayout.TerrainOrigin;

            for (int attempt = 0; attempt < 14000 && trees.Count < 2600; attempt++)
            {
                float u = (float)random.NextDouble();
                float v = (float)random.NextDouble();
                float x = origin.x + u * CanyonLayout.TerrainSize;
                float z = origin.z + v * CanyonLayout.TerrainSize;

                float distanceToGorge = Mathf.Abs(z - CanyonLayout.CenterZ(x)) - CanyonLayout.HalfWidthTop(x);
                bool nearBridge = Mathf.Abs(x) < 14f && Mathf.Abs(z) < CanyonLayout.BridgeSpan * 0.5f + 16f;
                if (distanceToGorge < 14f || nearBridge) continue;
                if (data.GetSteepness(u, v) > 24f) continue;

                float height = data.GetInterpolatedHeight(u, v);
                if (height > 470f) continue;

                // Clustered forest: density follows low-frequency noise.
                float density = Mathf.PerlinNoise(x / 90f + 11f, z / 90f + 4f);
                if (random.NextDouble() > density * density * 1.6f) continue;

                float scale = 0.75f + (float)random.NextDouble() * 0.6f;
                trees.Add(new TreeInstance
                {
                    position = new Vector3(u, height / CanyonLayout.TerrainHeight, v),
                    prototypeIndex = random.Next(prototypeCount),
                    widthScale = scale * (0.9f + (float)random.NextDouble() * 0.2f),
                    heightScale = scale,
                    rotation = (float)random.NextDouble() * Mathf.PI * 2f,
                    color = Color.white,
                    lightmapColor = Color.white,
                });
            }
            return trees;
        }
    }
}
