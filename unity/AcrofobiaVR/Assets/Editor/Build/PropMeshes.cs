using System.Collections.Generic;
using Acrofobia.Rendering;
using UnityEngine;

namespace Acrofobia.Editor.Build
{
    /// <summary>
    /// Vegetation meshes generated in code. Submesh 0 is bark (tapered tubes with bark UVs),
    /// submesh 1 is foliage (alpha-tested cards). Foliage normals point away from the crown center,
    /// so the whole crown is lit as one soft volume instead of as many flat cards.
    /// </summary>
    public static class PropMeshes
    {
        /// <summary>Conifer: straight trunk and drooping whorls of needle branches that shorten toward the top.</summary>
        public static Mesh Pine(int seed, float height, int density)
        {
            var random = new System.Random(seed);
            var builder = new TreeMeshBuilder();
            float trunkRadius = height * 0.022f;
            builder.Tube(new[] { Vector3.zero, new Vector3(0f, height * 0.5f, 0f), new Vector3(0f, height, 0f) },
                new[] { trunkRadius * 1.25f, trunkRadius * 0.6f, trunkRadius * 0.08f }, 8, 0);

            int whorls = 10 + density * 2;
            float crownBase = height * 0.16f;
            for (int w = 0; w < whorls; w++)
            {
                float t = w / (float)(whorls - 1);
                float y = Mathf.Lerp(crownBase, height * 0.97f, Mathf.Pow(t, 0.9f));
                float length = Mathf.Lerp(height * 0.27f, height * 0.035f, Mathf.Pow(t, 0.85f)) * Rand(random, 0.85f, 1.15f);
                int branches = t > 0.85f ? 4 : Rand(random, 5, 7);
                float azimuth = Rand(random, 0f, 360f);
                for (int b = 0; b < branches; b++)
                {
                    float angle = (azimuth + b * 360f / branches + Rand(random, -15f, 15f)) * Mathf.Deg2Rad;
                    var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    var start = new Vector3(0f, y, 0f) + outward * trunkRadius * (1f - t);
                    float droop = Mathf.Lerp(0.45f, 0.1f, t) * Rand(random, 0.8f, 1.2f);
                    builder.BranchCards(start, outward, length, length * 0.75f, droop, random,
                        new Vector3(0f, y, 0f), new Vector3(1f, 0.6f, 1f));
                }
            }

            // Leader at the very top.
            var top = new Vector3(0f, height * 0.93f, 0f);
            builder.BranchCards(top, Vector3.up, height * 0.09f, height * 0.05f, 0f, random, top, Vector3.one);
            return builder.Build($"Pine_{seed}");
        }

        /// <summary>Deciduous tree: trunk that splits into curved limbs, with clusters of leaf cards on the outer crown.</summary>
        public static Mesh Broadleaf(int seed, float height)
        {
            var random = new System.Random(seed);
            var builder = new TreeMeshBuilder();
            float trunkRadius = height * 0.04f;
            float forkHeight = height * Rand(random, 0.38f, 0.48f);
            var lean = new Vector3(Rand(random, -0.06f, 0.06f), 0f, Rand(random, -0.06f, 0.06f)) * height;
            var forkPoint = new Vector3(0f, forkHeight, 0f) + lean * 0.5f;
            builder.Tube(new[] { Vector3.zero, new Vector3(0f, forkHeight * 0.5f, 0f) + lean * 0.15f, forkPoint },
                new[] { trunkRadius * 1.5f, trunkRadius, trunkRadius * 0.85f }, 10, 0);

            var crownCenter = new Vector3(0f, height * 0.66f, 0f) + lean;
            var crownRadii = new Vector3(height * 0.36f, height * 0.29f, height * 0.36f);
            var tips = new List<Vector3>();

            int limbs = Rand(random, 4, 6);
            float limbAzimuth = Rand(random, 0f, 360f);
            for (int l = 0; l < limbs; l++)
            {
                float angle = (limbAzimuth + l * 360f / limbs + Rand(random, -20f, 20f)) * Mathf.Deg2Rad;
                var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                float rise = Rand(random, 0.9f, 1.6f);
                var limbStart = forkPoint + Vector3.up * Rand(random, 0f, height * 0.08f);
                var limbEnd = crownCenter + Vector3.Scale(outward * Rand(random, 0.55f, 0.8f) + Vector3.up * (rise - 1f) * 0.6f, crownRadii);
                var middle = Vector3.Lerp(limbStart, limbEnd, 0.5f) + Vector3.up * height * 0.05f;
                builder.Tube(new[] { limbStart, middle, limbEnd }, new[] { trunkRadius * 0.6f, trunkRadius * 0.38f, trunkRadius * 0.12f }, 6, 0);
                tips.Add(limbEnd);

                // Two or three twigs off each limb, toward the outside of the crown.
                int twigs = Rand(random, 2, 3);
                for (int k = 0; k < twigs; k++)
                {
                    var from = Vector3.Lerp(middle, limbEnd, Rand(random, 0.1f, 0.6f));
                    var direction = (from - crownCenter).normalized + Random3(random) * 0.5f;
                    var to = from + direction.normalized * height * Rand(random, 0.1f, 0.16f);
                    builder.Tube(new[] { from, to }, new[] { trunkRadius * 0.16f, trunkRadius * 0.05f }, 4, 0);
                    tips.Add(to);
                }
            }

            // Leaf clusters: most around the branch tips, the rest filling the outer shell of the crown.
            int cards = 170 + Rand(random, 0, 40);
            for (int c = 0; c < cards; c++)
            {
                Vector3 position;
                if (c < tips.Count * 4)
                {
                    position = tips[c % tips.Count] + Vector3.Scale(Random3(random), crownRadii) * 0.28f;
                }
                else
                {
                    var direction = Random3(random).normalized;
                    if (direction.y < -0.55f) direction.y = -direction.y * 0.5f;
                    position = crownCenter + Vector3.Scale(direction.normalized, crownRadii) * Rand(random, 0.35f, 1f);
                }
                float size = height * Rand(random, 0.2f, 0.3f);
                builder.LeafCard(position, size, random, crownCenter, crownRadii);
            }
            return builder.Build($"Broadleaf_{seed}");
        }

        public static Mesh Rock(int seed, float radius, Vector3 squash) => MeshFactory.Rock(seed, radius, squash);

        /// <summary>Flat disc in the XZ plane facing up, with planar UVs in meters.</summary>
        public static Mesh Disc(float radius, int segments, float uvMetersPerTile)
        {
            var vertices = new List<Vector3> { Vector3.zero };
            var uvs = new List<Vector2> { Vector2.zero };
            var triangles = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float angle = i / (float)segments * Mathf.PI * 2f;
                var point = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                vertices.Add(point);
                uvs.Add(new Vector2(point.x, point.z) / uvMetersPerTile);
            }
            for (int i = 1; i <= segments; i++) triangles.AddRange(new[] { 0, i + 1, i });

            var mesh = new Mesh { name = "Disc" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static float Rand(System.Random random, float min, float max) => min + (float)random.NextDouble() * (max - min);

        private static int Rand(System.Random random, int min, int maxInclusive) => random.Next(min, maxInclusive + 1);

        private static Vector3 Random3(System.Random random) =>
            new(Rand(random, -1f, 1f), Rand(random, -1f, 1f), Rand(random, -1f, 1f));

        /// <summary>Accumulates tubes and cards with explicit normals and UVs.</summary>
        private sealed class TreeMeshBuilder
        {
            private readonly List<Vector3> vertices = new();
            private readonly List<Vector3> normals = new();
            private readonly List<Vector2> uvs = new();
            private readonly List<int> bark = new();
            private readonly List<int> foliage = new();

            /// <summary>Tapered tube through the given points. Bark UVs: U around (two tiles), V along the length in meters.</summary>
            public void Tube(Vector3[] points, float[] radii, int sides, int submesh)
            {
                var triangles = submesh == 0 ? bark : foliage;
                float travelled = 0f;
                int start = vertices.Count;
                for (int i = 0; i < points.Length; i++)
                {
                    var axis = (i < points.Length - 1 ? points[i + 1] - points[i] : points[i] - points[i - 1]).normalized;
                    var side = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
                    var other = Vector3.Cross(axis, side);
                    if (i > 0) travelled += Vector3.Distance(points[i], points[i - 1]);
                    for (int s = 0; s <= sides; s++)
                    {
                        float angle = s / (float)sides * Mathf.PI * 2f;
                        var radial = side * Mathf.Cos(angle) + other * Mathf.Sin(angle);
                        vertices.Add(points[i] + radial * radii[i]);
                        normals.Add(radial);
                        uvs.Add(new Vector2(s / (float)sides * 2f, travelled / 1.5f));
                    }
                }

                int ring = sides + 1;
                for (int i = 0; i < points.Length - 1; i++)
                {
                    for (int s = 0; s < sides; s++)
                    {
                        int a = start + i * ring + s, b = a + 1, c = a + ring, d = c + 1;
                        // Clockwise seen from outside, which is Unity's front face.
                        triangles.AddRange(new[] { a, b, c, b, d, c });
                    }
                }
            }

            /// <summary>
            /// Two crossed cards along a branch that bends down by <paramref name="droop"/> (fraction of its length)
            /// toward the tip. The needle texture has the twig base at U = 0 and the tip at U = 1.
            /// </summary>
            public void BranchCards(Vector3 start, Vector3 direction, float length, float width, float droop,
                System.Random random, Vector3 volumeCenter, Vector3 volumeScale)
            {
                direction = direction.normalized;
                var flatSide = Vector3.Cross(direction, Mathf.Abs(direction.y) > 0.95f ? Vector3.forward : Vector3.up).normalized;
                var middle = start + direction * length * 0.5f + Vector3.up * length * 0.04f;
                var tip = start + direction * length + Vector3.down * length * droop;
                var path = new[] { start, middle, tip };

                // One card nearly flat (like a fan of needles seen from above) and one tilted steeply.
                float roll = Rand(random, -0.25f, 0.25f);
                var flatAcross = (flatSide * Mathf.Cos(roll) + Vector3.up * Mathf.Sin(roll)).normalized;
                Strip(path, flatAcross * width * 0.5f, volumeCenter, volumeScale, 1f);
                var tiltedAcross = (flatSide * 0.35f + Vector3.up * 0.94f).normalized;
                Strip(path, tiltedAcross * width * 0.32f, volumeCenter, volumeScale, 0.62f);
            }

            /// <summary>A square card with a random orientation, centered on <paramref name="center"/>.</summary>
            public void LeafCard(Vector3 center, float size, System.Random random, Vector3 volumeCenter, Vector3 volumeScale)
            {
                var normal = Random3(random).normalized;
                var outward = (center - volumeCenter).normalized;
                // Face mostly outward so the clusters are seen face-on from outside the crown.
                normal = (normal + outward * 1.2f).normalized;
                var right = Vector3.Cross(normal, Mathf.Abs(normal.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
                var up = Vector3.Cross(right, normal);
                float spin = Rand(random, 0f, Mathf.PI * 2f);
                var u = (right * Mathf.Cos(spin) + up * Mathf.Sin(spin)) * size * 0.5f;
                var v = Vector3.Cross(normal, u);

                int start = vertices.Count;
                AddFoliageVertex(center - u - v, new Vector2(0f, 0f), volumeCenter, volumeScale);
                AddFoliageVertex(center - u + v, new Vector2(0f, 1f), volumeCenter, volumeScale);
                AddFoliageVertex(center + u + v, new Vector2(1f, 1f), volumeCenter, volumeScale);
                AddFoliageVertex(center + u - v, new Vector2(1f, 0f), volumeCenter, volumeScale);
                foliage.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.indexFormat = vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uvs);
                mesh.subMeshCount = 2;
                mesh.SetTriangles(bark, 0);
                mesh.SetTriangles(foliage, 1);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                return mesh;
            }

            private void Strip(Vector3[] path, Vector3 halfAcross, Vector3 volumeCenter, Vector3 volumeScale, float vScale)
            {
                int start = vertices.Count;
                for (int i = 0; i < path.Length; i++)
                {
                    float u = i / (float)(path.Length - 1);
                    // Narrower at the base, where the twig leaves the trunk.
                    var across = halfAcross * Mathf.Lerp(0.55f, 1f, Mathf.Min(1f, u * 2f));
                    AddFoliageVertex(path[i] - across, new Vector2(u, 0.5f - 0.5f * vScale), volumeCenter, volumeScale);
                    AddFoliageVertex(path[i] + across, new Vector2(u, 0.5f + 0.5f * vScale), volumeCenter, volumeScale);
                }
                for (int i = 0; i < path.Length - 1; i++)
                {
                    int a = start + i * 2;
                    foliage.AddRange(new[] { a, a + 1, a + 3, a, a + 3, a + 2 });
                }
            }

            private void AddFoliageVertex(Vector3 position, Vector2 uv, Vector3 volumeCenter, Vector3 volumeScale)
            {
                var fromCenter = new Vector3((position.x - volumeCenter.x) / volumeScale.x,
                    (position.y - volumeCenter.y) / volumeScale.y + 0.35f,
                    (position.z - volumeCenter.z) / volumeScale.z);
                vertices.Add(position);
                normals.Add(fromCenter.sqrMagnitude > 1e-6f ? fromCenter.normalized : Vector3.up);
                uvs.Add(uv);
            }
        }
    }
}
