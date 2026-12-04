namespace Brian.Dithering
{
    /// <summary>How the dithering grain moves over time.</summary>
    public enum GrainMotion
    {
        /// <summary>The grain stays put.</summary>
        Still = 0,

        /// <summary>The grain is carried along slowly changing swirling currents.</summary>
        Flow = 1,

        /// <summary>The grain jumps to a random offset every frame.</summary>
        Jitter = 2
    }
}
