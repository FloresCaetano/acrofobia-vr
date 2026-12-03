using System;
using UnityEngine;

namespace Acrofobia.UI.Spatial
{
    /// <summary>Where a window floats relative to the head and how it follows it.</summary>
    [Serializable]
    public struct WindowPlacement
    {
        [Tooltip("Distance from the eyes, in meters.")]
        public float distance;
        [Tooltip("Horizontal offset from where the user looks, in degrees (negative = left).")]
        public float yaw;
        [Tooltip("Vertical offset from where the user looks, in degrees (negative = below the line of sight).")]
        public float elevation;
        [Tooltip("The window starts following once the gaze moves this many degrees away from it.")]
        public float followAngle;

        public WindowPlacement(float distance, float yaw, float elevation, float followAngle = 30f)
        {
            this.distance = distance;
            this.yaw = yaw;
            this.elevation = elevation;
            this.followAngle = followAngle;
        }

        /// <summary>A window in front of the user, a little below the line of sight.</summary>
        public static WindowPlacement Front(float elevation = -2f) => new(WindowLayout.Distance, 0f, elevation);
    }

    /// <summary>Scale and distances shared by every window, chosen for reading in a headset.</summary>
    public static class WindowLayout
    {
        /// <summary>Meters per canvas unit: body text (30 units) is 3.3 cm tall.</summary>
        public const float MetersPerUnit = 0.0011f;

        /// <summary>
        /// At 1.25 m body text subtends about 1.5°, inside the comfortable reading range for headsets,
        /// and windows stay well beyond arm's reach of the bridge ropes.
        /// </summary>
        public const float Distance = 1.25f;
    }

    /// <summary>
    /// A world-space window that floats in front of the user, as VR interfaces must: screen overlays
    /// do not exist inside a headset. It keeps its distance while the user walks, stays upright, and
    /// follows the gaze lazily: it only moves once the user looks clearly elsewhere, so reading never
    /// becomes a chase. A window the user dragged stays where it was left until it is closed.
    /// </summary>
    [RequireComponent(typeof(Canvas))]
    [DefaultExecutionOrder(1000)] // after PlayerRig.LateUpdate moves the camera, so windows never lag a frame behind
    public sealed class FloatingWindow : MonoBehaviour
    {
        private const float FollowSmoothTime = 0.35f;
        private const float SettleAngle = 1.5f;

        [Tooltip("The eyes: the main camera (or the XR camera once the headset drives it).")]
        [SerializeField] private Transform head;
        [SerializeField] private WindowPlacement placement = WindowPlacement.Front();

        private float yaw;
        private float elevation;
        private float yawVelocity;
        private float elevationVelocity;
        private bool following;
        private bool pinned;
        private bool placed;
        private bool snapAgain;
        private Vector2 grabOffset;

        public WindowPlacement Placement
        {
            get => placement;
            set => placement = value;
        }

        public Transform Head => head;

        /// <summary>True after the user moved the window by hand.</summary>
        public bool IsPinned => pinned;

        private void Awake()
        {
            transform.localScale = Vector3.one * WindowLayout.MetersPerUnit;
        }

        /// <summary>
        /// Snaps the window to its place in front of the current gaze and forgets any manual position.
        /// It snaps once more in this frame's LateUpdate, in case the camera moves later in the frame
        /// (a level change places the rig and only then the camera follows).
        /// </summary>
        public void Recenter()
        {
            snapAgain = true;
            Snap();
        }

        private void Snap()
        {
            if (head == null) return;
            Vector2 target = TargetAngles();
            yaw = target.x;
            elevation = target.y;
            yawVelocity = elevationVelocity = 0f;
            following = false;
            pinned = false;
            placed = true;
            ApplyPose();
        }

        /// <summary>Starts a manual move with a pointer ray (mouse through the camera, or a controller).</summary>
        public void BeginMove(Ray ray)
        {
            if (!PointOnSphere(ray, out Vector2 angles)) return;
            grabOffset = new Vector2(WindowMath.Delta(yaw, angles.x), angles.y - elevation);
        }

        /// <summary>Moves the window along the sphere around the head so it stays under the pointer.</summary>
        public void Move(Ray ray)
        {
            if (!PointOnSphere(ray, out Vector2 angles)) return;
            yaw = angles.x - grabOffset.x;
            elevation = WindowMath.ClampElevation(angles.y - grabOffset.y);
            pinned = true;
            following = false;
            ApplyPose();
        }

        // LateUpdate: the rig and the camera have already moved this frame.
        private void LateUpdate()
        {
            if (head == null) return;
            if (!placed || snapAgain)
            {
                snapAgain = false;
                Snap();
            }

            if (!pinned)
            {
                Vector2 target = TargetAngles();
                float yawError = Mathf.Abs(WindowMath.Delta(yaw, target.x));
                float elevationError = Mathf.Abs(target.y - elevation);
                if (yawError > placement.followAngle || elevationError > placement.followAngle) following = true;

                if (following)
                {
                    yaw = Mathf.SmoothDampAngle(yaw, target.x, ref yawVelocity, FollowSmoothTime, Mathf.Infinity, Time.unscaledDeltaTime);
                    elevation = Mathf.SmoothDamp(elevation, target.y, ref elevationVelocity, FollowSmoothTime, Mathf.Infinity, Time.unscaledDeltaTime);
                    if (yawError < SettleAngle && elevationError < SettleAngle) following = false;
                }
            }
            ApplyPose();
        }

        private Vector2 TargetAngles()
        {
            // Relative to the gaze, so a window opens where the user is looking, even down from the bridge.
            Vector2 gaze = WindowMath.Angles(head.forward);
            return new Vector2(gaze.x + placement.yaw, WindowMath.ClampElevation(gaze.y + placement.elevation));
        }

        private bool PointOnSphere(Ray ray, out Vector2 angles)
        {
            angles = default;
            if (head == null || !WindowMath.RayExitPoint(ray, head.position, placement.distance, out Vector3 point)) return false;
            angles = WindowMath.Angles(point - head.position);
            return true;
        }

        private void ApplyPose()
        {
            Pose pose = WindowMath.WindowPose(head.position, yaw, elevation, placement.distance);
            transform.SetPositionAndRotation(pose.position, pose.rotation);
        }
    }
}
