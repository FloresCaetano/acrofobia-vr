using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Acrofobia.Editor.Build
{
    /// <summary>Import settings for downloaded textures and small textures generated from noise.</summary>
    public static class TextureUtility
    {
        public static Texture2D Color(string path, int maxSize = 2048) => Configure(path, false, maxSize);

        public static Texture2D Normal(string path, int maxSize = 2048) => Configure(path, true, maxSize);

        public static Cubemap Sky(string path)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer.textureShape != TextureImporterShape.TextureCube ||
                importer.generateCubemap != TextureImporterGenerateCubemap.AutoCubemap ||
                importer.maxTextureSize != 4096)
            {
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.textureShape = TextureImporterShape.TextureCube;
                settings.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
                settings.cubemapConvolution = TextureImporterCubemapConvolution.Specular;
                settings.mipmapEnabled = true;
                importer.SetTextureSettings(settings);
                importer.maxTextureSize = 4096;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Cubemap>(path);
        }

        /// <summary>
        /// Writes a tileable normal map for water: many wave trains with a decaying spectrum, sharpened
        /// so crests are narrow and troughs wide, as on real wind-driven ripples.
        /// </summary>
        public static Texture2D GenerateWaterNormalMap(string path, int size, int seed)
        {
            var random = new System.Random(seed);
            const int waves = 96;
            var kx = new int[waves];
            var ky = new int[waves];
            var phase = new float[waves];
            var amplitude = new float[waves];
            for (int i = 0; i < waves; i++)
            {
                // Integer wave vectors keep the pattern periodic on the unit square; a bias toward +U
                // gives the ripples a dominant direction, like water pushed by the current or the wind.
                float angle = ((float)random.NextDouble() - 0.5f) * Mathf.PI * 1.4f;
                float frequency = Mathf.Lerp(2f, 26f, Mathf.Pow((float)random.NextDouble(), 1.8f));
                kx[i] = Mathf.RoundToInt(Mathf.Cos(angle) * frequency);
                ky[i] = Mathf.RoundToInt(Mathf.Sin(angle) * frequency);
                if (kx[i] == 0 && ky[i] == 0) kx[i] = 2;
                phase[i] = (float)random.NextDouble() * Mathf.PI * 2f;
                amplitude[i] = 1f / Mathf.Pow(Mathf.Sqrt(kx[i] * kx[i] + ky[i] * ky[i]), 1.25f);
            }

            var heights = new float[size, size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size, v = y / (float)size, h = 0f;
                    for (int i = 0; i < waves; i++)
                    {
                        float s = Mathf.Sin(Mathf.PI * 2f * (kx[i] * u + ky[i] * v) + phase[i]) * 0.5f + 0.5f;
                        h += amplitude[i] * (s * s * s - 0.35f);
                    }
                    heights[x, y] = h;
                }
            }

            var texture = new Texture2D(size, size, TextureFormat.RGB24, false, true);
            float strength = size / 96f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = heights[(x + 1) % size, y] - heights[(x - 1 + size) % size, y];
                    float dy = heights[x, (y + 1) % size] - heights[x, (y - 1 + size) % size];
                    var normal = new Vector3(-dx * strength, -dy * strength, 1f).normalized;
                    texture.SetPixel(x, y, new UnityEngine.Color(normal.x * 0.5f + 0.5f, normal.y * 0.5f + 0.5f, normal.z * 0.5f + 0.5f));
                }
            }

            WritePng(path, texture);
            return Normal(path, size);
        }

        /// <summary>Writes a tileable foam mask (R): clustered bubbles from periodic cellular noise.</summary>
        public static Texture2D GenerateFoamMap(string path, int size, int seed)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGB24, false, true);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size, v = y / (float)size;
                    float large = 1f - PeriodicWorley(u, v, 5, seed);
                    float bubbles = 1f - PeriodicWorley(u, v, 23, seed + 1);
                    float fine = 1f - PeriodicWorley(u, v, 61, seed + 2);
                    float patches = Mathf.Clamp01(TileableNoise(u, v, 4f) * 6f + 0.5f);
                    float foam = Mathf.Clamp01(Mathf.Pow(large, 1.6f) * 0.55f + Mathf.Pow(bubbles, 2.5f) * 0.45f + Mathf.Pow(fine, 3f) * 0.25f);
                    foam *= Mathf.Lerp(0.35f, 1f, patches);
                    texture.SetPixel(x, y, new UnityEngine.Color(foam, foam, foam));
                }
            }

            WritePng(path, texture);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer.sRGBTexture || importer.maxTextureSize != size || importer.wrapMode != TextureWrapMode.Repeat)
            {
                importer.sRGBTexture = false;
                importer.maxTextureSize = size;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Writes a twisted-strand pattern: diagonal fibers that read as rope once tiled along a tube.</summary>
        public static Texture2D GenerateRopeAlbedo(string path, int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGB24, false);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size, v = y / (float)size;
                    float strand = 0.5f + 0.5f * Mathf.Sin((u + v) * Mathf.PI * 2f * 3f);
                    float fiber = 0.5f + 0.5f * Mathf.Sin((u * 3f - v) * Mathf.PI * 2f * 9f);
                    float shade = Mathf.Lerp(0.55f, 1f, Mathf.Pow(strand, 0.6f)) * Mathf.Lerp(0.88f, 1f, fiber);
                    texture.SetPixel(x, y, new UnityEngine.Color(shade, shade * 0.97f, shade * 0.92f));
                }
            }

            WritePng(path, texture);
            return Color(path, size);
        }

        /// <summary>Writes a tuft of thin, curved grass blades (or a few flowers) with alpha, for terrain details.</summary>
        public static Texture2D GenerateGrassTuft(string path, int size, int seed, bool flowers)
        {
            var random = new System.Random(seed);
            var canvas = new Canvas(size, new UnityEngine.Color(0.45f, 0.55f, 0.25f, 0f));

            int blades = flowers ? 10 : 46;
            for (int b = 0; b < blades; b++)
            {
                float baseX = size * (0.5f + ((float)random.NextDouble() + (float)random.NextDouble() - 1f) * 0.42f);
                float height = size * (flowers ? 0.55f + 0.3f * (float)random.NextDouble() : 0.4f + 0.55f * (float)random.NextDouble());
                float lean = ((float)random.NextDouble() - 0.5f) * size * 0.45f;
                float width = size * (flowers ? 0.006f : 0.010f + 0.010f * (float)random.NextDouble());
                float brightness = 0.72f + 0.45f * (float)random.NextDouble();
                float yellow = (float)random.NextDouble() * 0.25f;
                for (float y = 0; y < height; y += 0.5f)
                {
                    float t = y / height;
                    float x = baseX + lean * t * t;
                    float half = Mathf.Max(0.55f, width * Mathf.Pow(1f - t, 0.7f));
                    float shade = Mathf.Lerp(0.38f, 1f, Mathf.Pow(t, 0.8f)) * brightness;
                    var color = new UnityEngine.Color(shade * (0.62f + yellow), shade, shade * (0.55f - yellow * 0.5f), 1f);
                    canvas.FillSpan(x - half, x + half, Mathf.RoundToInt(y), color);
                }

                if (!flowers) continue;
                // Five round petals around a yellow center.
                float headX = baseX + lean, headY = height;
                float petal = size * 0.022f;
                for (int k = 0; k < 5; k++)
                {
                    float angle = k / 5f * Mathf.PI * 2f + b;
                    canvas.FillDisc(headX + Mathf.Cos(angle) * petal * 1.1f, headY + Mathf.Sin(angle) * petal * 1.1f, petal, UnityEngine.Color.white);
                }
                canvas.FillDisc(headX, headY, petal * 0.7f, new UnityEngine.Color(1f, 0.82f, 0.25f, 1f));
            }

            return WriteCutout(path, canvas);
        }

        /// <summary>Writes a cluster of leaves on thin twigs (RGBA, cutout) for broadleaf tree cards.</summary>
        public static Texture2D GenerateLeafCluster(string path, int size, int seed)
        {
            var random = new System.Random(seed);
            var canvas = new Canvas(size, new UnityEngine.Color(0.22f, 0.30f, 0.10f, 0f));
            var twigColor = new UnityEngine.Color(0.24f, 0.18f, 0.12f, 1f);
            var root = new Vector2(size * 0.5f, size * 0.04f);

            var anchors = new List<Vector2>();
            for (int t = 0; t < 6; t++)
            {
                var end = new Vector2(size * (0.2f + 0.6f * (float)random.NextDouble()), size * (0.45f + 0.45f * (float)random.NextDouble()));
                canvas.Line(root, end, size * 0.006f, twigColor);
                for (int k = 1; k <= 4; k++) anchors.Add(Vector2.Lerp(root, end, 0.35f + k * 0.16f));
            }

            const int leaves = 90;
            for (int i = 0; i < leaves; i++)
            {
                // Leaves near the anchors on the twigs, drawn back to front: later leaves are lighter.
                var anchor = anchors[random.Next(anchors.Count)];
                var center = anchor + new Vector2((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f) * size * 0.16f;
                float length = size * (0.09f + 0.06f * (float)random.NextDouble());
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float depth = Mathf.Lerp(0.55f, 1.05f, i / (float)leaves);
                float tone = depth * (0.8f + 0.35f * (float)random.NextDouble());
                float warm = (float)random.NextDouble() * 0.12f;
                var color = new UnityEngine.Color((0.26f + warm) * tone, 0.42f * tone, (0.10f - warm * 0.3f) * tone, 1f);
                canvas.Leaf(center, angle, length, length * 0.42f, color);
            }

            return WriteCutout(path, canvas);
        }

        /// <summary>Writes a conifer twig with side shoots covered in needles. The base is at U = 0, the tip at U = 1.</summary>
        public static Texture2D GenerateNeedleBranch(string path, int size, int seed)
        {
            var random = new System.Random(seed);
            var canvas = new Canvas(size, new UnityEngine.Color(0.10f, 0.20f, 0.10f, 0f));
            var twig = new UnityEngine.Color(0.26f, 0.19f, 0.13f, 1f);

            void Shoot(Vector2 from, Vector2 to, float needleLength)
            {
                canvas.Line(from, to, size * 0.004f, twig);
                float length = Vector2.Distance(from, to);
                var along = (to - from) / length;
                var normal = new Vector2(-along.y, along.x);
                for (float d = 0; d < length; d += 2.2f)
                {
                    float t = d / length;
                    var p = from + along * d;
                    float n = needleLength * Mathf.Lerp(1f, 0.55f, t) * (0.8f + 0.4f * (float)random.NextDouble());
                    float tone = 0.75f + 0.5f * (float)random.NextDouble();
                    var color = new UnityEngine.Color(0.09f * tone, 0.20f * tone, 0.10f * tone, 1f);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        float spread = 0.9f + 0.35f * (float)random.NextDouble();
                        var direction = (along * 0.75f + normal * side * spread).normalized;
                        canvas.Line(p, p + direction * n, 0.75f, color);
                    }
                }
            }

            var start = new Vector2(0f, size * 0.5f);
            var tip = new Vector2(size * 0.98f, size * 0.5f);
            Shoot(start, tip, size * 0.06f);
            for (float x = size * 0.1f; x < size * 0.85f; x += size * (0.07f + 0.05f * (float)random.NextDouble()))
            {
                float reach = size * 0.36f * (1f - x / size);
                foreach (float side in new[] { -1f, 1f })
                {
                    var from = new Vector2(x, size * 0.5f);
                    var to = from + new Vector2(reach * 0.8f, side * reach * (0.7f + 0.3f * (float)random.NextDouble()));
                    Shoot(from, to, size * 0.045f);
                }
            }

            return WriteCutout(path, canvas);
        }

        /// <summary>Writes tileable bark: vertical ridges and fissures. Returns the albedo; the normal map is written beside it.</summary>
        public static (Texture2D albedo, Texture2D normal) GenerateBark(string albedoPath, string normalPath, int size, int seed)
        {
            var random = new System.Random(seed);
            const int waves = 40;
            var kx = new int[waves];
            var ky = new int[waves];
            var phase = new float[waves];
            for (int i = 0; i < waves; i++)
            {
                kx[i] = random.Next(3, 22);
                ky[i] = random.Next(0, 3) * (random.Next(2) == 0 ? -1 : 1);
                phase[i] = (float)random.NextDouble() * Mathf.PI * 2f;
            }

            var heights = new float[size, size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size, v = y / (float)size, h = 0f;
                    for (int i = 0; i < waves; i++)
                    {
                        h += Mathf.Abs(Mathf.Sin(Mathf.PI * 2f * (kx[i] * u + ky[i] * v) + phase[i])) / Mathf.Sqrt(kx[i]);
                    }
                    heights[x, y] = h;
                }
            }

            float min = float.MaxValue, max = float.MinValue;
            foreach (float h in heights) { min = Mathf.Min(min, h); max = Mathf.Max(max, h); }

            var albedo = new Texture2D(size, size, TextureFormat.RGB24, false);
            var normal = new Texture2D(size, size, TextureFormat.RGB24, false, true);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float h = (heights[x, y] - min) / (max - min);
                    float shade = Mathf.Lerp(0.35f, 1.05f, Mathf.SmoothStep(0f, 1f, h));
                    albedo.SetPixel(x, y, new UnityEngine.Color(0.42f * shade, 0.36f * shade, 0.30f * shade));

                    float dx = (heights[(x + 1) % size, y] - heights[(x - 1 + size) % size, y]) / (max - min);
                    float dy = (heights[x, (y + 1) % size] - heights[x, (y - 1 + size) % size]) / (max - min);
                    var n = new Vector3(-dx * 6f, -dy * 6f, 1f).normalized;
                    normal.SetPixel(x, y, new UnityEngine.Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f));
                }
            }

            WritePng(albedoPath, albedo);
            WritePng(normalPath, normal);
            return (Color(albedoPath, size), Normal(normalPath, size));
        }

        /// <summary>Writes a soft round sprite with alpha falloff (used for wind dust).</summary>
        public static Texture2D GenerateSoftDot(string path, int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float radius = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(radius, radius)) / radius;
                    float alpha = Mathf.Pow(Mathf.Clamp01(1f - distance), 2f);
                    texture.SetPixel(x, y, new UnityEngine.Color(1f, 1f, 1f, alpha));
                }
            }

            WritePng(path, texture);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Writes an RGBA cutout texture whose mipmaps keep the alpha-tested coverage of the full size.</summary>
        private static Texture2D WriteCutout(string path, Canvas canvas)
        {
            var texture = new Texture2D(canvas.Size, canvas.Size, TextureFormat.RGBA32, false);
            texture.SetPixels(canvas.Pixels);
            WritePng(path, texture);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (!importer.alphaIsTransparency || !importer.mipMapsPreserveCoverage || importer.wrapMode != TextureWrapMode.Clamp)
            {
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = true;
                importer.mipMapsPreserveCoverage = true;
                importer.alphaTestReferenceValue = 0.5f;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Minimal software rasterizer for the generated sprites (y grows upward, like texture rows).</summary>
        private sealed class Canvas
        {
            public readonly int Size;
            public readonly UnityEngine.Color[] Pixels;

            public Canvas(int size, UnityEngine.Color background)
            {
                Size = size;
                Pixels = new UnityEngine.Color[size * size];
                // Transparent pixels keep a color close to the drawing, so mipmaps do not bleed dark edges.
                for (int i = 0; i < Pixels.Length; i++) Pixels[i] = background;
            }

            public void Plot(int x, int y, UnityEngine.Color color)
            {
                if (x < 0 || y < 0 || x >= Size || y >= Size) return;
                Pixels[y * Size + x] = color;
            }

            public void FillSpan(float fromX, float toX, int y, UnityEngine.Color color)
            {
                for (int x = Mathf.FloorToInt(fromX); x <= Mathf.CeilToInt(toX); x++) Plot(x, y, color);
            }

            public void FillDisc(float cx, float cy, float radius, UnityEngine.Color color)
            {
                for (int y = Mathf.FloorToInt(cy - radius); y <= Mathf.CeilToInt(cy + radius); y++)
                {
                    for (int x = Mathf.FloorToInt(cx - radius); x <= Mathf.CeilToInt(cx + radius); x++)
                    {
                        if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= radius * radius) Plot(x, y, color);
                    }
                }
            }

            public void Line(Vector2 from, Vector2 to, float halfWidth, UnityEngine.Color color)
            {
                float length = Vector2.Distance(from, to);
                int steps = Mathf.Max(1, Mathf.CeilToInt(length * 2f));
                for (int i = 0; i <= steps; i++)
                {
                    var p = Vector2.Lerp(from, to, i / (float)steps);
                    if (halfWidth <= 0.8f) Plot(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.y), color);
                    else FillDisc(p.x, p.y, halfWidth, color);
                }
            }

            /// <summary>Pointed oval leaf with a lighter midrib and darker edges.</summary>
            public void Leaf(Vector2 center, float angle, float length, float width, UnityEngine.Color color)
            {
                var along = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var across = new Vector2(-along.y, along.x);
                float reach = length * 0.5f + 1f;
                for (int y = Mathf.FloorToInt(center.y - reach); y <= Mathf.CeilToInt(center.y + reach); y++)
                {
                    for (int x = Mathf.FloorToInt(center.x - reach); x <= Mathf.CeilToInt(center.x + reach); x++)
                    {
                        var d = new Vector2(x, y) - center;
                        float t = Vector2.Dot(d, along) / length + 0.5f;
                        if (t < 0f || t > 1f) continue;
                        float half = width * 0.5f * Mathf.Pow(Mathf.Sin(Mathf.PI * t), 0.75f);
                        float side = Mathf.Abs(Vector2.Dot(d, across));
                        if (side > half) continue;
                        float edge = side / Mathf.Max(0.001f, half);
                        float shade = Mathf.Lerp(1.08f, 0.78f, edge * edge) * (side < 0.9f ? 1.15f : 1f);
                        Plot(x, y, new UnityEngine.Color(color.r * shade, color.g * shade, color.b * shade, 1f));
                    }
                }
            }
        }

        private static Texture2D Configure(string path, bool normalMap, int maxSize)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer == null) throw new FileNotFoundException($"Texture not found: {path}");

            var expectedType = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (importer.textureType != expectedType || importer.maxTextureSize != maxSize || importer.anisoLevel != 4)
            {
                importer.textureType = expectedType;
                importer.maxTextureSize = maxSize;
                importer.anisoLevel = 4;
                importer.mipmapEnabled = true;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Sum of plane waves with integer wave vectors: periodic on [0,1]², so it tiles seamlessly.</summary>
        private static float TileableNoise(float u, float v, float frequency)
        {
            var random = new System.Random(42);
            float sum = 0f;
            int waves = 24;
            for (int i = 0; i < waves; i++)
            {
                int kx = random.Next(-(int)frequency, (int)frequency + 1);
                int ky = random.Next(-(int)frequency, (int)frequency + 1);
                float phase = (float)random.NextDouble() * Mathf.PI * 2f;
                float amplitude = 1f / (1f + Mathf.Sqrt(kx * kx + ky * ky));
                sum += amplitude * Mathf.Sin(Mathf.PI * 2f * (kx * u + ky * v) + phase);
            }
            return sum / waves;
        }

        /// <summary>Distance to the nearest feature point on a wrapping grid of cells (0..~1), so it tiles.</summary>
        private static float PeriodicWorley(float u, float v, int cells, int seed)
        {
            float px = u * cells, py = v * cells;
            int cx = Mathf.FloorToInt(px), cy = Mathf.FloorToInt(py);
            float nearest = float.MaxValue;
            for (int oy = -1; oy <= 1; oy++)
            {
                for (int ox = -1; ox <= 1; ox++)
                {
                    int gx = cx + ox, gy = cy + oy;
                    int wx = ((gx % cells) + cells) % cells, wy = ((gy % cells) + cells) % cells;
                    int hash = (wx * 73856093) ^ (wy * 19349663) ^ (seed * 83492791);
                    var cellRandom = new System.Random(hash);
                    float fx = gx + (float)cellRandom.NextDouble(), fy = gy + (float)cellRandom.NextDouble();
                    float d = (fx - px) * (fx - px) + (fy - py) * (fy - py);
                    if (d < nearest) nearest = d;
                }
            }
            return Mathf.Clamp01(Mathf.Sqrt(nearest));
        }

        private static void WritePng(string path, Texture2D texture)
        {
            AssetUtility.EnsureFolder(Path.GetDirectoryName(path)?.Replace('\\', '/'));
            byte[] png = texture.EncodeToPNG();
            Object.DestroyImmediate(texture);
            string fullPath = Path.GetFullPath(path);
            if (!File.Exists(fullPath) || !System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(fullPath), png))
            {
                File.WriteAllBytes(fullPath, png);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }
        }
    }
}
