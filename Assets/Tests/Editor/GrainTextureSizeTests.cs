using Brian.Dithering;
using NUnit.Framework;

namespace Brian.Dithering.Tests
{
    public class GrainTextureSizeTests
    {
        [Test]
        public void GetSide_FullHd_Gives2048()
        {
            // 1920 grain cells across round up to the next power of two.
            Assert.AreEqual(2048, GrainTextureSize.GetSide(1920, 1080, 1f));
        }

        [Test]
        public void GetSide_720p_Gives2048()
        {
            // 1280 cells is past 1024, so the side rounds up to 2048.
            Assert.AreEqual(2048, GrainTextureSize.GetSide(1280, 720, 1f));
        }

        [Test]
        public void GetSide_ExactPowerOfTwo_KeepsIt()
        {
            // A 1024-wide target fits a 1024 texture exactly.
            Assert.AreEqual(1024, GrainTextureSize.GetSide(1024, 768, 1f));
        }

        [Test]
        public void GetSide_LargeGrain_NeedsFewerCells()
        {
            // At grain size 3, 1920 pixels hold 640 cells, which round up to 1024.
            Assert.AreEqual(1024, GrainTextureSize.GetSide(1920, 1080, 3f));
        }

        [Test]
        public void GetSide_SmallGrain_CapsAtMax()
        {
            // At grain size 0.3, 1920 pixels hold 6400 cells, which would need 8192, so the side stops at the cap.
            Assert.AreEqual(4096, GrainTextureSize.GetSide(1920, 1080, 0.3f));
        }
    }
}
