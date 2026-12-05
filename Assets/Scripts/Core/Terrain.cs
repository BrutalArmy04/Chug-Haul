using System;

namespace ChugHaul.Core
{
    /// <summary>
    /// How altitude and water affect trains and lines: uphill slows heavy trains,
    /// steep and water segments make a line cost more. Pure: reads segments and config only.
    /// </summary>
    public class Terrain
    {
        private readonly EconomyConfig config;

        public Terrain(EconomyConfig config)
        {
            this.config = config ?? throw new ArgumentNullException(nameof(config));
        }

        /// <summary>Speed multiplier for a train of this mass driving the segment away from <paramref name="from"/>.</summary>
        public float SpeedFactor(Segment seg, Node from, float totalMass)
        {
            if (seg == null) throw new ArgumentNullException(nameof(seg));

            if (seg.Climb(from) <= 0)
                return 1f;

            float factor = 1f - config.UphillPenalty * seg.Gradient * totalMass;
            return Math.Max(config.MinSpeedFactor, factor);
        }

        /// <summary>Multiplier on a line's price and maintenance: 1 for a flat line with no water.</summary>
        public float CostFactor(Line line)
        {
            if (line == null) throw new ArgumentNullException(nameof(line));

            float gradients = 0f;
            int water = 0;
            foreach (Segment seg in line.Segments)
            {
                gradients += seg.Gradient;
                if (seg.CrossesWater) water++;
            }

            return 1f + config.GradientCostFactor * gradients + config.WaterCostFactor * water;
        }
    }
}
