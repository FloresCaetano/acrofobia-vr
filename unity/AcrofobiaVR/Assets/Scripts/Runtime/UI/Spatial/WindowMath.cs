using UnityEngine;

namespace Acrofobia.UI.Spatial
{
    /// <summary>
    /// Pure geometry behind the floating windows. A window lives on a sphere around the head and is
    /// described by two world angles: yaw (around the vertical axis, 0 = +Z) and elevation (up is positive).
    /// </summary>
    public static class WindowMath
    {
        public const float MinElevation = -70f;
        public const float MaxElevation = 60f;

        /// <summary>Unit direction for a yaw and an elevation in degrees.</summary>
        public static Vector3 Direction(float yaw, float elevation)
        {
            float yawRad = yaw * Mathf.Deg2Rad;
            float elevationRad = elevation * Mathf.Deg2Rad;
            float horizontal = Mathf.Cos(elevationRad);
            return new Vector3(Mathf.Sin(yawRad) * horizontal, Mathf.Sin(elevationRad), Mathf.Cos(yawRad) * horizontal);
        }

        /// <summary>Yaw and elevation in degrees of a direction (it does not need to be normalized).</summary>
        public static Vector2 Angles(Vector3 direction)
        {
            direction.Normalize();
            float yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            float elevation = Mathf.Asin(Mathf.Clamp(direction.y, -1f, 1f)) * Mathf.Rad2Deg;
            return new Vector2(yaw, elevation);
        }

        /// <summary>World pose of a window: on the sphere around the head, upright and facing the head.</summary>
        public static Pose WindowPose(Vector3 head, float yaw, float elevation, float distance)
        {
            Vector3 direction = Direction(yaw, elevation);
            // A world-space canvas is read from behind its forward axis, so forward points away from the viewer.
            return new Pose(head + direction * distance, Quaternion.LookRotation(direction, Vector3.up));
        }

        /// <summary>
        /// Where a pointer ray leaves the sphere of the given radius around the head. The ray starts at
        /// the eye or at a hand, so it is almost always inside the sphere: the far intersection is the one we want.
        /// </summary>
        public static bool RayExitPoint(Ray ray, Vector3 center, float radius, out Vector3 point)
        {
            Vector3 offset = ray.origin - center;
            float b = Vector3.Dot(offset, ray.direction);
            float c = offset.sqrMagnitude - radius * radius;
            float discriminant = b * b - c;
            if (discriminant < 0f)
            {
                point = default;
                return false;
            }

            float t = -b + Mathf.Sqrt(discriminant);
            if (t < 0f)
            {
                point = default;
                return false;
            }
            point = ray.origin + ray.direction * t;
            return true;
        }

        /// <summary>Signed difference between two angles, in (-180, 180].</summary>
        public static float Delta(float from, float to) => Mathf.DeltaAngle(from, to);

        public static float ClampElevation(float elevation) => Mathf.Clamp(elevation, MinElevation, MaxElevation);
    }
}
