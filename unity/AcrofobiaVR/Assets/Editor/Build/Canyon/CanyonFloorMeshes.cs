using System.Collections.Generic;
using Acrofobia.Rendering;
using UnityEngine;

namespace Acrofobia.Editor.Build.Canyon
{
    /// <summary>
    /// Geometry of the movable canyon floor, in the floor's local space (y = 0 is the base level).
    /// The strip follows the gorge and is slightly wider than it, so its edges hide inside the walls.
    /// </summary>
    public static class CanyonFloorMeshes
    {
        private const float Extent = CanyonLayout.TerrainSize * 0.5f;
        private const float WallOverlap = 6f;

        /// <summary>Height of the water surface in floor space.</summary>
        public const float WaterLevel = -0.35f;

        public static float SurfaceHeight(float x, float z)
        {
            float fromRiver = Mathf.Abs(z - CanyonLayout.CenterZ(x));
            float width = RiverHalfWidth(x);
            float banks = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(6f, 22f, fromRiver));
            // The channel is about two meters deep; its width varies along the river, so the shoreline
            // (where the bed crosses the water level) meanders instead of running parallel to the center.
            float channel = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(width - 3.5f, width + 1.5f, fromRiver));
            float pools = 0.6f * Mathf.Max(0f, Noise.Fbm2(x / 40f + 11f, z / 40f, 2));
            float bed = Noise.Fbm2(x / 6f, z / 6f, 2) * 0.25f;
            return Noise.Fbm2(x / 25f, z / 25f, 3) * 1.6f * banks - channel * (2.0f + pools - bed) + banks * 0.4f;
        }

        public static float RiverHalfWidth(float x) => 5.5f + 1.5f * Noise.Fbm2(x / 70f, 2.3f, 2);

        public static Mesh Ground()
        {
            return Strip("CanyonFloorGround", 4f, 72,
                x => CanyonLayout.HalfWidthTop(x) + WallOverlap,
                (x, z) => SurfaceHeight(x, z), (x, z) => new Vector2(x, z) / 10f);
        }

        public static Mesh River()
        {
            // Wider than the channel, so the mesh edges stay buried under the banks and the visible
            // shoreline is wherever the bed rises above the water. UVs are meters: U along the current, V across.
            return Strip("CanyonRiver", 3f, 12, x => RiverHalfWidth(x) + 4.5f, (_, _) => WaterLevel,
                (x, z) => new Vector2(x, z - CanyonLayout.CenterZ(x)));
        }

        private static Mesh Strip(string name, float stepX, int acrossSegments, System.Func<float, float> halfWidth,
            System.Func<float, float, float> height, System.Func<float, float, Vector2> uv)
        {
            int columns = Mathf.CeilToInt(Extent * 2f / stepX) + 1;
            int rows = acrossSegments + 1;
            var vertices = new List<Vector3>(columns * rows);
            var uvs = new List<Vector2>(columns * rows);
            var triangles = new List<int>((columns - 1) * acrossSegments * 6);

            for (int i = 0; i < columns; i++)
            {
                float x = -Extent + i * stepX;
                float center = CanyonLayout.CenterZ(x);
                float width = halfWidth(x);
                for (int j = 0; j < rows; j++)
                {
                    float z = center + Mathf.Lerp(-width, width, j / (float)acrossSegments);
                    vertices.Add(new Vector3(x, height(x, z), z));
                    uvs.Add(uv(x, z));
                }
            }

            for (int i = 0; i < columns - 1; i++)
            {
                for (int j = 0; j < acrossSegments; j++)
                {
                    int a = i * rows + j, b = a + rows;
                    triangles.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });
                }
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
