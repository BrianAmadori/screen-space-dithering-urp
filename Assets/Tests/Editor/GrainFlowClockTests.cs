using Brian.Dithering;
using NUnit.Framework;

namespace Brian.Dithering.Tests
{
    public class GrainFlowClockTests
    {
        private const float LifeSeconds = 2f;
        private const float EvolveSpeed = 0.1f;
        private const float Tolerance = 0.0001f;

        [Test]
        public void Advance_FirstCall_AddsNothing()
        {
            // The first call only sets the baseline the next frame is measured against.
            GrainFlowClock clock = new GrainFlowClock();

            clock.Advance(10f, LifeSeconds, EvolveSpeed);

            AssertClock(clock, 0f, 0u, 0u, 0f);
        }

        [Test]
        public void Advance_HalfALife_JumpsCopyB()
        {
            // One second of a two-second life moves the phase to 0.5, where copy B, half a life ahead, jumps.
            GrainFlowClock clock = new GrainFlowClock();

            clock.Advance(10f, LifeSeconds, EvolveSpeed);
            clock.Advance(11f, LifeSeconds, EvolveSpeed);

            AssertClock(clock, 0.5f, 0u, 1u, 0.1f);
        }

        [Test]
        public void Advance_LifeChanged_ChangesOnlyTheRate()
        {
            // A longer life slows the phase from that frame on: it moves on from 0.5 instead of jumping to 12 / 4.
            GrainFlowClock clock = new GrainFlowClock();

            clock.Advance(10f, LifeSeconds, EvolveSpeed);
            clock.Advance(11f, LifeSeconds, EvolveSpeed);
            clock.Advance(12f, 4f, EvolveSpeed);

            AssertClock(clock, 0.75f, 0u, 1u, 0.2f);
        }

        [Test]
        public void Advance_SameTimeTwice_AddsNothing()
        {
            // A camera rendered twice in one frame advances its flow once.
            GrainFlowClock clock = new GrainFlowClock();

            clock.Advance(10f, LifeSeconds, EvolveSpeed);
            clock.Advance(11f, LifeSeconds, EvolveSpeed);
            clock.Advance(12f, 4f, EvolveSpeed);
            clock.Advance(12f, 4f, EvolveSpeed);

            AssertClock(clock, 0.75f, 0u, 1u, 0.2f);
        }

        [Test]
        public void Advance_PhaseWrapsPastOne_JumpsCopyA()
        {
            // The phase reaching 1 wraps back to 0, and copy A jumps to fresh grain.
            GrainFlowClock clock = new GrainFlowClock();

            clock.Advance(10f, LifeSeconds, EvolveSpeed);
            clock.Advance(11f, LifeSeconds, EvolveSpeed);
            clock.Advance(12f, 4f, EvolveSpeed);
            clock.Advance(13f, 4f, EvolveSpeed);

            AssertClock(clock, 0f, 1u, 1u, 0.3f);
        }

        [Test]
        public void Advance_PastNoisePeriod_WrapsNoiseTime()
        {
            // From noise time 4095.95, one second at evolve speed 0.1 wraps past 4096 to about 0.05.
            GrainFlowClock clock = new GrainFlowClock();

            clock.Advance(0f, LifeSeconds, EvolveSpeed);
            clock.Advance(1f, LifeSeconds, 4095.95f);
            Assert.AreEqual(4095.95f, clock.noiseTime, 0.001f, "noise time before the wrap");

            clock.Advance(2f, LifeSeconds, EvolveSpeed);

            Assert.AreEqual(0.05f, clock.noiseTime, 0.001f, "noise time after the wrap");
        }

        [Test]
        public void Forget_StartsANewBaseline()
        {
            // After Forget, the next call only sets a new baseline, however much time passed.
            GrainFlowClock clock = new GrainFlowClock();

            clock.Advance(10f, LifeSeconds, EvolveSpeed);
            clock.Advance(11f, LifeSeconds, EvolveSpeed);
            clock.Forget();
            clock.Advance(500f, LifeSeconds, EvolveSpeed);

            AssertClock(clock, 0.5f, 0u, 1u, 0.1f);
        }

        private static void AssertClock(GrainFlowClock clock, float phase, uint jumpCountA, uint jumpCountB, float noiseTime)
        {
            Assert.AreEqual(phase, clock.phase, Tolerance, "phase");
            Assert.AreEqual(jumpCountA, clock.jumpCountA, "jumpCountA");
            Assert.AreEqual(jumpCountB, clock.jumpCountB, "jumpCountB");
            Assert.AreEqual(noiseTime, clock.noiseTime, Tolerance, "noiseTime");
        }
    }
}
