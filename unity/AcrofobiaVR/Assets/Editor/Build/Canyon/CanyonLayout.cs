using Acrofobia.Rendering;
using UnityEngine;

namespace Acrofobia.Editor.Build.Canyon
{
    /// <summary>
    /// Shape of the canyon in world space. The gorge runs along X; the bridge crosses it along Z at x = 0.
    /// The terrain generator, the river and the scene layout all read from here so they stay consistent.
    /// </summary>
    public static class CanyonLayout
    {
        public const float TerrainSize = 1600f;
        public const float TerrainHeight = 700f;
        public const int HeightmapResolution = 2049;
        public const int AlphamapResolution = 1024;

        public const float PlateauHeight = 320f;
        public const float FloorHeight = 118f;
        public const float RimDrop = 2.5f;
        public const float RimLipWidth = 8f;

        public const float BridgeSpan = 90f;
        public const float DeckHeight = PlateauHeight + 0.35f;

        public static Vector3 TerrainOrigin => new(-TerrainSize * 0.5f, 0f, -TerrainSize * 0.5f);

        /// <summary>0 near the bridge and 1 far from it: the canyon is kept regular where the player is.</summary>
        public static float Wildness(float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(45f, 230f, Mathf.Abs(x)));

        public static float CenterZ(float x)
        {
            float w = Wildness(x);
            return (32f * Mathf.Sin(x / 190f + 0.6f) + 12f * Mathf.Sin(x / 83f)) * w;
        }

        public static float HalfWidthTop(float x) => 40f + 9f * Noise.Fbm2(x / 260f, 3.1f, 3) * Wildness(x);

        public static float HalfWidthBottom(float x) => 12f + 4f * Noise.Fbm2(x / 170f, 7.7f, 2) * Wildness(x);

        public static float Height(float x, float z)
        {
            float radial = Mathf.Sqrt(x * x + z * z);
            float flatness = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(70f, 200f, radial));

            // Never below the plateau height, so the movable canyon floor can never poke through the ground.
            float plateau = PlateauHeight + (Noise.Fbm2(x / 260f + 50f, z / 260f + 50f, 4) * 0.5f + 0.5f) * 16f * flatness;
            float mountains = Noise.Ridged2(x / 520f + 3f, z / 520f + 9f, 5) * 330f
                              * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(330f, 760f, radial));
            float hills = Mathf.Max(0f, Noise.Fbm2(x / 140f, z / 140f, 3)) * 18f * flatness;
            float surface = plateau + mountains + hills;

            // Layered noise on the distance to the river carves buttresses and alcoves into the walls.
            float distance = Mathf.Abs(z - CenterZ(x))
                             + Noise.Fbm2(x * 0.012f + 4f, z * 0.012f, 3) * 7f
                             + Noise.Fbm2(x * 0.05f, z * 0.05f, 3) * 3f
                             + Noise.Fbm2(x * 0.15f, z * 0.15f, 2) * 1.2f;
            float top = HalfWidthTop(x);

            if (distance >= top + RimLipWidth) return surface;

            float rim = surface - RimDrop;
            if (distance >= top)
            {
                // Rounded lip: the ground dips toward the edge, which also clears room under the bridge ends.
                float lip = 1f - (distance - top) / RimLipWidth;
                return surface - RimDrop * lip * lip;
            }

            float bottom = HalfWidthBottom(x);
            float floor = FloorHeight + Noise.Fbm2(x / 60f, z / 60f, 2) * 3f;
            if (distance <= bottom) return floor;

            float t = (distance - bottom) / (top - bottom);
            return Mathf.Lerp(floor, rim, WallProfile(t, x));
        }

        /// <summary>Cliff profile with strata: steep risers separated by narrow ledges.</summary>
        private static float WallProfile(float t, float x)
        {
            const int strata = 6;
            float smooth = Mathf.Pow(Mathf.Clamp01(t), 0.6f);
            float level = smooth * strata + Noise.Signed2(x / 90f, 1.7f) * 0.3f;
            float step = Mathf.Floor(level);
            float riser = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, level - step));
            float terraced = Mathf.Clamp01((step + riser) / strata);
            return Mathf.Clamp01(Mathf.Lerp(smooth, terraced, 0.55f));
        }
    }
}
