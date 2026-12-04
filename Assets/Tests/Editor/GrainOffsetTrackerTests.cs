using Brian.Dithering;
using NUnit.Framework;
using UnityEngine;

namespace Brian.Dithering.Tests
{
    public class GrainOffsetTrackerTests
    {
        private const float FovDegrees = 46f;
        private const float PixelHeight = 1080f;
        private const float Tolerance = 0.01f;

        [Test]
        public void Advance_FirstPose_AddsNothing()
        {
            // The first pose only sets the baseline the next frame is measured against.
            GrainOffsetTracker tracker = new GrainOffsetTracker();

            tracker.Advance(new Vector3(1f, 2f, 3f), AxisAngle(Vector3.up, 30f), FovDegrees, PixelHeight);

            AssertOffset(Vector2.zero, tracker.rotationOffset);
            AssertOffset(Vector2.zero, tracker.positionOffsetAtOneMeter);
        }

        [Test]
        public void Advance_TurnRight_MovesImageLeft()
        {
            // A 1 degree turn at a 46 degree lens moves the image -tan(1) * 540 / tan(23) pixels.
            GrainOffsetTracker tracker = new GrainOffsetTracker();

            tracker.Advance(Vector3.zero, Quaternion.identity, FovDegrees, PixelHeight);
            tracker.Advance(Vector3.zero, AxisAngle(Vector3.up, 1f), FovDegrees, PixelHeight);

            AssertOffset(new Vector2(-22.206f, 0f), tracker.rotationOffset);
            AssertOffset(Vector2.zero, tracker.positionOffsetAtOneMeter);
        }

        [Test]
        public void Advance_TiltUp_MovesImageDown()
        {
            // Tilting up half a degree moves the image -tan(0.5) * 540 / tan(23) pixels vertically.
            GrainOffsetTracker tracker = new GrainOffsetTracker();

            tracker.Advance(Vector3.zero, Quaternion.identity, FovDegrees, PixelHeight);
            tracker.Advance(Vector3.zero, AxisAngle(Vector3.right, -0.5f), FovDegrees, PixelHeight);

            AssertOffset(new Vector2(0f, -11.102f), tracker.rotationOffset);
        }

        [Test]
        public void Advance_Roll_MovesNothing()
        {
            // Roll leaves the screen center in place, so the grain stays put.
            GrainOffsetTracker tracker = new GrainOffsetTracker();

            tracker.Advance(Vector3.zero, Quaternion.identity, FovDegrees, PixelHeight);
            tracker.Advance(Vector3.zero, AxisAngle(Vector3.forward, 10f), FovDegrees, PixelHeight);

            AssertOffset(Vector2.zero, tracker.rotationOffset);
        }

        [Test]
        public void Advance_StrafeRight_MovesPointsLeft()
        {
            // A 3 cm strafe moves a point 1 m away by -0.03 * 540 / tan(23) pixels.
            GrainOffsetTracker tracker = new GrainOffsetTracker();

            tracker.Advance(Vector3.zero, Quaternion.identity, FovDegrees, PixelHeight);
            tracker.Advance(new Vector3(0.03f, 0f, 0f), Quaternion.identity, FovDegrees, PixelHeight);

            AssertOffset(new Vector2(-38.165f, 0f), tracker.positionOffsetAtOneMeter);
            AssertOffset(Vector2.zero, tracker.rotationOffset);
        }

        [Test]
        public void Advance_CraneUp_MovesPointsDown()
        {
            // A 2 cm crane moves a point 1 m away by -0.02 * 540 / tan(23) pixels vertically.
            GrainOffsetTracker tracker = new GrainOffsetTracker();

            tracker.Advance(Vector3.zero, Quaternion.identity, FovDegrees, PixelHeight);
            tracker.Advance(new Vector3(0f, 0.02f, 0f), Quaternion.identity, FovDegrees, PixelHeight);

            AssertOffset(new Vector2(0f, -25.443f), tracker.positionOffsetAtOneMeter);
        }

        [Test]
        public void Advance_PositionChange_UsesTheCameraAxes()
        {
            // A camera turned 90 degrees right has world +z on its left, so moving along +z moves points right.
            GrainOffsetTracker tracker = new GrainOffsetTracker();
            Quaternion facingPlusX = AxisAngle(Vector3.up, 90f);

            tracker.Advance(Vector3.zero, facingPlusX, FovDegrees, PixelHeight);
            tracker.Advance(new Vector3(0f, 0f, 0.03f), facingPlusX, FovDegrees, PixelHeight);

            AssertOffset(new Vector2(38.165f, 0f), tracker.positionOffsetAtOneMeter);
        }

        [Test]
        public void Advance_DollyForward_MovesNothing()
        {
            // Moving straight ahead keeps the grain still.
            GrainOffsetTracker tracker = new GrainOffsetTracker();

            tracker.Advance(Vector3.zero, Quaternion.identity, FovDegrees, PixelHeight);
            tracker.Advance(new Vector3(0f, 0f, 0.05f), Quaternion.identity, FovDegrees, PixelHeight);

            AssertOffset(Vector2.zero, tracker.rotationOffset);
            AssertOffset(Vector2.zero, tracker.positionOffsetAtOneMeter);
        }

        [Test]
        public void Advance_Zoom_MovesNothing()
        {
            // Changing the lens alone keeps the grain still.
            GrainOffsetTracker tracker = new GrainOffsetTracker();

            tracker.Advance(Vector3.zero, Quaternion.identity, FovDegrees, PixelHeight);
            tracker.Advance(Vector3.zero, Quaternion.identity, 30f, PixelHeight);

            AssertOffset(Vector2.zero, tracker.rotationOffset);
            AssertOffset(Vector2.zero, tracker.positionOffsetAtOneMeter);
        }

        [Test]
        public void Advance_SamePoseTwice_AddsNothing()
        {
            // A camera rendered twice in one frame adds its motion once.
            GrainOffsetTracker tracker = new GrainOffsetTracker();
            Vector3 strafed = new Vector3(0.03f, 0f, 0f);

            tracker.Advance(Vector3.zero, Quaternion.identity, FovDegrees, PixelHeight);
            tracker.Advance(strafed, Quaternion.identity, FovDegrees, PixelHeight);
            tracker.Advance(strafed, Quaternion.identity, FovDegrees, PixelHeight);

            AssertOffset(new Vector2(-38.165f, 0f), tracker.positionOffsetAtOneMeter);
        }

        [Test]
        public void Advance_ConsecutiveTurns_AddUp()
        {
            // Two 1 degree turns move the image twice as far as one.
            GrainOffsetTracker tracker = new GrainOffsetTracker();

            tracker.Advance(Vector3.zero, Quaternion.identity, FovDegrees, PixelHeight);
            tracker.Advance(Vector3.zero, AxisAngle(Vector3.up, 1f), FovDegrees, PixelHeight);
            tracker.Advance(Vector3.zero, AxisAngle(Vector3.up, 2f), FovDegrees, PixelHeight);

            AssertOffset(new Vector2(-44.411f, 0f), tracker.rotationOffset);
        }

        [Test]
        public void Advance_Cut_ClearsThePositionOffset()
        {
            // A 2 m jump between frames is a cut: the position offset starts over and the jump adds no rotation offset.
            GrainOffsetTracker tracker = new GrainOffsetTracker();

            tracker.Advance(Vector3.zero, Quaternion.identity, FovDegrees, PixelHeight);
            tracker.Advance(new Vector3(0.03f, 0f, 0f), Quaternion.identity, FovDegrees, PixelHeight);
            tracker.Advance(new Vector3(2.03f, 0f, 0f), AxisAngle(Vector3.up, 1f), FovDegrees, PixelHeight);

            AssertOffset(Vector2.zero, tracker.positionOffsetAtOneMeter);
            AssertOffset(Vector2.zero, tracker.rotationOffset);
        }

        [Test]
        public void Forget_StartsANewBaseline()
        {
            // After Forget, the next pose only sets a new baseline, however far the camera moved.
            GrainOffsetTracker tracker = new GrainOffsetTracker();

            tracker.Advance(Vector3.zero, Quaternion.identity, FovDegrees, PixelHeight);
            tracker.Advance(new Vector3(0.03f, 0f, 0f), Quaternion.identity, FovDegrees, PixelHeight);
            tracker.Forget();
            tracker.Advance(new Vector3(0.05f, 0f, 0f), Quaternion.identity, FovDegrees, PixelHeight);

            AssertOffset(new Vector2(-38.165f, 0f), tracker.positionOffsetAtOneMeter);
        }

        private static Quaternion AxisAngle(Vector3 axis, float degrees)
        {
            // Quaternion.AngleAxis and Quaternion.Euler call native code, which the standalone suite cannot run.
            float halfRadians = degrees * 0.5f * Mathf.Deg2Rad;
            Vector3 scaledAxis = axis * Mathf.Sin(halfRadians);

            return new Quaternion(scaledAxis.x, scaledAxis.y, scaledAxis.z, Mathf.Cos(halfRadians));
        }

        private static void AssertOffset(Vector2 expected, Vector2 actual)
        {
            Assert.AreEqual(expected.x, actual.x, Tolerance, "x");
            Assert.AreEqual(expected.y, actual.y, Tolerance, "y");
        }
    }
}
