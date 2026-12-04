using System;

namespace Brian.Dithering
{
    /// <summary>
    /// Advances one camera's grain flow: how far each grain copy is through its life, how many times each copy has
    /// jumped to fresh grain, and how far the noise field has changed shape.
    /// Call <see cref="Advance"/> once per rendered frame. It adds time deltas, so changing a flow setting changes only
    /// the rate from that moment on, and the phase and the noise field never jump.
    /// </summary>
    public sealed class GrainFlowClock
    {
        /// <summary>Noise time wraps at this value. The noise lattice is periodic in time with the same period, so the wrap never shows.</summary>
        public const float NoiseTimePeriod = 4096f;

        /// <summary>How far copy A is through its life, from 0 to 1. Copy B is half a life ahead.</summary>
        public float phase { get; private set; }

        /// <summary>How many times copy A has jumped to fresh grain.</summary>
        public uint jumpCountA { get; private set; }

        /// <summary>How many times copy B has jumped to fresh grain.</summary>
        public uint jumpCountB { get; private set; }

        /// <summary>Time coordinate of the noise field.</summary>
        public float noiseTime { get; private set; }

        private bool hasPreviousTime;
        private float previousTime;

        /// <summary>
        /// Adds the flow since the previous call. The first call after construction or <see cref="Forget"/> only
        /// remembers the time. Calling twice with the same time adds nothing.
        /// </summary>
        /// <param name="time">The current time, in seconds.</param>
        /// <param name="lifeSeconds">Seconds a grain copy travels before it jumps to fresh grain.</param>
        /// <param name="evolveSpeed">How fast the noise field changes shape, in noise time per second.</param>
        public void Advance(float time, float lifeSeconds, float evolveSpeed)
        {
            if (!hasPreviousTime)
            {
                hasPreviousTime = true;
                previousTime = time;
                return;
            }

            float deltaTime = time - previousTime;
            previousTime = time;

            if (deltaTime <= 0f)
                return;

            // A zero life would make the phase infinite, and the clock would keep that until Forget.
            if (lifeSeconds > 0f)
                AddLife(deltaTime / lifeSeconds);

            noiseTime = (noiseTime + deltaTime * evolveSpeed) % NoiseTimePeriod;
        }

        /// <summary>Drops the remembered time. The next <see cref="Advance"/> starts a new baseline and adds nothing.</summary>
        public void Forget()
        {
            hasPreviousTime = false;
        }

        private void AddLife(float lives)
        {
            float before = phase;
            float after = before + lives;

            // Copy A jumps each time the phase wraps past 1. Copy B, half a life ahead, jumps each time it crosses 0.5.
            double jumpsA = Math.Floor(after);
            double jumpsB = Math.Floor(after + 0.5) - Math.Floor(before + 0.5);

            unchecked
            {
                jumpCountA += (uint)jumpsA;
                jumpCountB += (uint)jumpsB;
            }

            phase = (float)(after - jumpsA);
        }
    }
}
