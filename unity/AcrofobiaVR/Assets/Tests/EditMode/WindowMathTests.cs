using Acrofobia.UI.Spatial;
using NUnit.Framework;
using UnityEngine;

namespace Acrofobia.Tests
{
    public sealed class WindowMathTests
    {
        [TestCase(0f, 0f)]
        [TestCase(90f, 0f)]
        [TestCase(-135f, 20f)]
        [TestCase(30f, -45f)]
        public void Angles_InvertDirection(float yaw, float elevation)
        {
            Vector2 angles = WindowMath.Angles(WindowMath.Direction(yaw, elevation));
            Assert.That(Mathf.DeltaAngle(angles.x, yaw), Is.EqualTo(0f).Within(0.01f));
            Assert.That(angles.y, Is.EqualTo(elevation).Within(0.01f));
        }

        [Test]
        public void WindowPose_IsAtTheDistanceAndFacesTheHead()
        {
            var head = new Vector3(3f, 1.6f, -2f);
            Pose pose = WindowMath.WindowPose(head, 40f, -10f, 1.25f);

            Vector3 toWindow = pose.position - head;
            Assert.That(toWindow.magnitude, Is.EqualTo(1.25f).Within(1e-4f));
            Assert.That(Vector3.Dot(pose.forward, toWindow.normalized), Is.EqualTo(1f).Within(1e-4f), "a world canvas is read from behind its forward axis");
            Assert.That(Vector3.Dot(pose.right, Vector3.up), Is.EqualTo(0f).Within(1e-4f), "windows never roll");
        }

        [Test]
        public void RayExitPoint_FromInsideTheSphere_LandsOnItAlongTheRay()
        {
            var center = new Vector3(0f, 1.6f, 0f);
            var ray = new Ray(new Vector3(0.2f, 1.2f, 0.1f), new Vector3(0.3f, 0.2f, 1f).normalized);

            Assert.That(WindowMath.RayExitPoint(ray, center, 1.25f, out Vector3 point), Is.True);
            Assert.That(Vector3.Distance(point, center), Is.EqualTo(1.25f).Within(1e-4f));
            Assert.That(Vector3.Dot(point - ray.origin, ray.direction), Is.GreaterThan(0f));
        }

        [Test]
        public void RayExitPoint_MissingTheSphere_ReturnsFalse()
        {
            var ray = new Ray(new Vector3(0f, 10f, -5f), Vector3.forward);
            Assert.That(WindowMath.RayExitPoint(ray, Vector3.zero, 1.25f, out _), Is.False);
        }

        [Test]
        public void ClampElevation_KeepsWindowsAwayFromStraightUpAndDown()
        {
            Assert.That(WindowMath.ClampElevation(-90f), Is.EqualTo(WindowMath.MinElevation));
            Assert.That(WindowMath.ClampElevation(85f), Is.EqualTo(WindowMath.MaxElevation));
        }
    }
}
