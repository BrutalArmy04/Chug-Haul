using System;
using NUnit.Framework;

namespace ChugHaul.Core.Tests
{
    public class SegmentTests
    {
        private static Node N(int id, float x, float z, int altitude = 0) =>
            new Node(id, "N" + id, x, z, altitude: altitude);

        [Test]
        public void Climb_IsOppositeInTheOtherDirection()
        {
            var a = N(1, 0, 0, 0);
            var b = N(2, 3, 4, 2);
            var seg = new Segment(a, b);

            Assert.AreEqual(2, seg.Climb(a));
            Assert.AreEqual(-2, seg.Climb(b));
            Assert.AreEqual(-seg.Climb(b), seg.Climb(a));
        }

        [Test]
        public void FlatSegment_HasZeroGradient()
        {
            var seg = new Segment(N(1, 0, 0, 1), N(2, 3, 4, 1));

            Assert.AreEqual(0f, seg.Gradient, 1e-6f);
        }

        [Test]
        public void SameClimbOnALongerSegment_IsLessSteep()
        {
            var shortSeg = new Segment(N(1, 0, 0, 0), N(2, 5, 0, 2));
            var longSeg = new Segment(N(3, 0, 0, 0), N(4, 20, 0, 2));

            Assert.Less(longSeg.Gradient, shortSeg.Gradient);
        }

        [Test]
        public void Gradient_IsAltitudeChangeOverLength()
        {
            var seg = new Segment(N(1, 0, 0, 3), N(2, 3, 4, 0));

            Assert.AreEqual(5f, seg.Length, 1e-4f);
            Assert.AreEqual(3f / 5f, seg.Gradient, 1e-6f);
        }

        [Test]
        public void ZeroLengthSegment_HasZeroGradient()
        {
            var seg = new Segment(N(1, 0, 0, 0), N(2, 0, 0, 2));

            Assert.AreEqual(0f, seg.Gradient);
        }

        [Test]
        public void Reversed_KeepsWaterAndGradient()
        {
            var seg = new Segment(N(1, 0, 0, 0), N(2, 3, 4, 2), crossesWater: true);

            var back = seg.Reversed();

            Assert.IsTrue(back.CrossesWater);
            Assert.AreEqual(seg.Gradient, back.Gradient, 1e-6f);
            Assert.AreEqual(seg.Climb(seg.From), back.Climb(back.To));
        }

        [Test]
        public void Climb_FromANodeThatIsNotAnEnd_Throws()
        {
            var seg = new Segment(N(1, 0, 0), N(2, 3, 4));
            var stranger = N(3, 3, 4);

            Assert.Throws<ArgumentException>(() => seg.Climb(stranger));
        }

        [Test]
        public void Climb_FromNull_Throws()
        {
            var seg = new Segment(N(1, 0, 0), N(2, 3, 4));

            Assert.Throws<ArgumentNullException>(() => seg.Climb(null));
        }

        [Test]
        public void NegativeAltitude_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => N(1, 0, 0, -1));
        }

        [Test]
        public void Defaults_AreAltitudeZeroAndNoWater()
        {
            var a = new Node(1, "A", 0, 0);
            var b = new Node(2, "B", 3, 4);
            var seg = new Segment(a, b);

            Assert.AreEqual(0, a.Altitude);
            Assert.IsFalse(seg.CrossesWater);
            Assert.AreEqual(0f, seg.Gradient);
        }
    }
}
