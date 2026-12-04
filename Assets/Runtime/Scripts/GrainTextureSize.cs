using System;

namespace Brian.Dithering
{
    /// <summary>Picks the side of the square grain texture, so the grain covers a camera's target without repeating.</summary>
    public static class GrainTextureSize
    {
        /// <summary>Largest side, in texels, the grain texture grows to.</summary>
        public const int Max = 4096;

        /// <summary>
        /// Side, in texels, of a square grain texture that covers a target of this size without repeating:
        /// the smallest power of two that holds the target's longer side in grain cells, capped at <see cref="Max"/>.
        /// </summary>
        /// <param name="width">The target's width, in pixels.</param>
        /// <param name="height">The target's height, in pixels.</param>
        /// <param name="grainSize">Screen pixels per grain cell.</param>
        public static int GetSide(int width, int height, float grainSize)
        {
            double cells = Math.Ceiling(Math.Max(width, height) / (double)grainSize);
            bool coversAnyTarget = grainSize <= 0f || double.IsNaN(cells) || double.IsInfinity(cells);

            if (coversAnyTarget)
                return Max;

            int side = 1;

            while (side < cells && side < Max)
            {
                side *= 2;
            }

            return side;
        }
    }
}
