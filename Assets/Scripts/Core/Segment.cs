using System;

namespace ChugHaul.Core
{
    /// <summary>One straight leg between two consecutive stops. Immutable.</summary>
    public sealed class Segment
    {
        public Node From { get; }
        public Node To { get; }
        public float Length { get; }
        public bool CrossesWater { get; }

        public float Gradient { get; }

        public Segment(Node from, Node to, bool crossesWater = false)
        {
            if (from == null) throw new ArgumentNullException(nameof(from));
            if (to == null) throw new ArgumentNullException(nameof(to));

            From = from;
            To = to;
            CrossesWater = crossesWater;

            double dx = to.X - from.X;
            double dz = to.Z - from.Z;
            Length = (float)Math.Sqrt(dx * dx + dz * dz);

            Gradient = Length > 0f ? Math.Abs(to.Altitude - from.Altitude) / Length : 0f;
        }

        public int Climb(Node from)
        {
            if (from == null) throw new ArgumentNullException(nameof(from));
            if (ReferenceEquals(from, From)) return To.Altitude - From.Altitude;
            if (ReferenceEquals(from, To)) return From.Altitude - To.Altitude;
            throw new ArgumentException("Node is not an end of this segment.", nameof(from));
        }

        /// <summary>The same leg walked the other way (From/To swapped).</summary>
        public Segment Reversed() => new Segment(To, From, CrossesWater);
    }
}
