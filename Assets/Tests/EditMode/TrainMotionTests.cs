using System;
using NUnit.Framework;
using ChugHaul.Core;

namespace ChugHaul.Core.Tests
{
    public class TrainMotionTests
    {
        private EconomyConfig config;

        [SetUp]
        public void SetUp()
        {
            config = new EconomyConfig { TrainMaxSpeed = 2f, TrainPower = 10f, TrainBrakeForce = 10f };
        }

        // Seconds until the train reaches `target` speed, pulling away on a long flat trip.
        private float TimeToReach(float target, float mass)
        {
            var motion = new TrainMotion(10_000f, config);
            float t = 0f;
            while (motion.Speed < target - 0.0001f)
            {
                motion.Step(0.01f, mass, 1f);
                t += 0.01f;
                if (t > 1000f) Assert.Fail("Never reached that speed.");
            }
            return t;
        }

        private float TripTime(float length, float dt, float mass)
        {
            var motion = new TrainMotion(length, config);
            while (!motion.Arrived)
                motion.Step(dt, mass, 1f);
            return motion.Elapsed;
        }

        // ---------- Mass ----------

        [Test]
        public void HeavierTrain_NeedsLongerToReachMaxSpeed()
        {
            float light = TimeToReach(config.TrainMaxSpeed, 5f);
            float heavy = TimeToReach(config.TrainMaxSpeed, 20f);

            Assert.That(heavy, Is.GreaterThan(light));
            Assert.That(light, Is.EqualTo(config.TrainMaxSpeed * 5f / config.TrainPower).Within(0.02f)); // v = (P / m) · t
        }

        [Test]
        public void HeavierTrain_NeedsLongerToStop()
        {
            var motion = new TrainMotion(10_000f, config);
            motion.Step(5f, 5f, 1f); // up to full speed

            Assert.That(motion.BrakingDistance(20f), Is.GreaterThan(motion.BrakingDistance(5f)));
        }

        // ---------- Speed limit ----------

        [Test]
        public void Speed_NeverGoesAboveMaxSpeedTimesFactor()
        {
            foreach (float factor in new[] { 1f, 0.6f, 0.3f })
            {
                var motion = new TrainMotion(200f, config);
                while (!motion.Arrived)
                {
                    motion.Step(0.05f, 5f, factor);
                    Assert.That(motion.Speed, Is.LessThanOrEqualTo(config.TrainMaxSpeed * factor + 0.00001f));
                }
            }
        }

        [Test]
        public void UphillSegment_LowersTheTopSpeed()
        {
            var low = new Node(1, "Low", 0f, 0f, altitude: 0);
            var high = new Node(2, "High", 10f, 0f, altitude: 3);
            var hill = new Segment(low, high);
            var terrain = new Terrain(new EconomyConfig());
            const float mass = 15f;

            float up = terrain.SpeedFactor(hill, low, mass);
            float down = terrain.SpeedFactor(hill, high, mass);
            Assert.That(up, Is.LessThan(1f));
            Assert.That(down, Is.EqualTo(1f));

            float TopSpeed(float factor)
            {
                var motion = new TrainMotion(500f, config);
                float top = 0f;
                while (!motion.Arrived)
                {
                    motion.Step(0.05f, mass, factor);
                    top = Math.Max(top, motion.Speed);
                }
                return top;
            }

            Assert.That(TopSpeed(up), Is.EqualTo(config.TrainMaxSpeed * up).Within(0.0001f));
            Assert.That(TopSpeed(down), Is.EqualTo(config.TrainMaxSpeed).Within(0.0001f));
        }

        [Test]
        public void ReachingAHill_SlowsTheTrainToItsCap_WithoutStopping()
        {
            var motion = new TrainMotion(500f, config);
            for (int i = 0; i < 200; i++)
                motion.Step(0.05f, 5f, 1f); // full speed on the flat
            Assert.That(motion.Speed, Is.EqualTo(config.TrainMaxSpeed).Within(0.0001f));

            motion.Step(0.05f, 5f, 0.5f);   // onto a hill that halves the top speed

            Assert.That(motion.Speed, Is.EqualTo(config.TrainMaxSpeed * 0.5f).Within(0.0001f));
        }

        // ---------- Arrival ----------

        [Test]
        public void Arrives_AtTheExactDistance_WithSpeedZero_NeverPastIt()
        {
            foreach (float dt in new[] { 0.005f, 0.1f, 0.5f })
            foreach (float mass in new[] { 5f, 21f })
            {
                var motion = new TrainMotion(17.3f, config);
                float before = 0f;

                while (!motion.Arrived)
                {
                    motion.Step(dt, mass, 1f);
                    Assert.That(motion.Distance, Is.LessThanOrEqualTo(motion.TripLength));
                    Assert.That(motion.Distance, Is.GreaterThanOrEqualTo(before)); // never backwards
                    before = motion.Distance;
                }

                Assert.That(motion.Distance, Is.EqualTo(17.3f));
                Assert.That(motion.Speed, Is.Zero);
                Assert.That(motion.Step(0.1f, mass, 1f), Is.Zero); // stays at the station afterwards
            }
        }

        [Test]
        public void Brakes_IntoTheStation_WithoutStoppingShort()
        {
            var motion = new TrainMotion(30f, config);
            float last = 0f;
            bool braking = false;

            while (true)
            {
                motion.Step(0.02f, 10f, 1f);
                if (motion.Arrived) break;

                if (motion.Speed < last - 0.000001f) braking = true;
                if (braking)
                {
                    Assert.That(motion.Speed, Is.LessThanOrEqualTo(last + 0.000001f)); // only slows down
                    Assert.That(motion.Speed, Is.GreaterThan(0f));                     // and keeps rolling until the end
                }
                last = motion.Speed;
            }

            Assert.That(braking, Is.True);
        }

        [Test]
        public void SameTrip_TakesAlmostTheSameTime_WithSmallOrLargeSteps()
        {
            float fine = TripTime(25f, 0.001f, 12f);

            Assert.That(TripTime(25f, 1f / 144f, 12f), Is.EqualTo(fine).Within(0.05f));
            Assert.That(TripTime(25f, 1f / 30f, 12f), Is.EqualTo(fine).Within(0.05f));
            Assert.That(TripTime(25f, 0.5f, 12f), Is.EqualTo(fine).Within(0.05f));
        }

        [Test]
        public void EmptyTrip_HasArrivedAlready()
        {
            var motion = new TrainMotion(0f, config);

            Assert.That(motion.Arrived, Is.True);
            Assert.That(motion.Step(1f, 5f, 1f), Is.Zero);
        }

        [Test]
        public void InvalidInput_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new TrainMotion(-1f, config));
            Assert.Throws<ArgumentException>(() => new TrainMotion(10f, new EconomyConfig { TrainPower = 0f }));

            var motion = new TrainMotion(10f, config);
            Assert.Throws<ArgumentOutOfRangeException>(() => motion.Step(-0.1f, 5f, 1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => motion.Step(0.1f, 0f, 1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => motion.Step(0.1f, 5f, 0f));
        }

        // ---------- Economy.EstimateTripTime ----------

        // A one-line map, every stop 10 apart along X. Returns the economy with the line and its train bought.
        private Economy OneLine(out Node[] stops, params int[] altitudes)
        {
            stops = new Node[altitudes.Length];
            for (int i = 0; i < altitudes.Length; i++)
                stops[i] = new Node(i + 1, $"S{i + 1}", i * 10f, 0f, altitude: altitudes[i]);

            var line = new Line(1, stops, 10);
            var economy = new Economy(new GameState(1000), new Network(stops, new[] { line }), config);
            Assert.That(economy.TryBuyLine(1), Is.EqualTo(BuyResult.Ok));
            Assert.That(economy.TryBuyTrain(1), Is.EqualTo(BuyResult.Ok));
            return economy;
        }

        [Test]
        public void EstimateTripTime_IsTheModelDrivenAlongTheTrack()
        {
            Economy economy = OneLine(out Node[] stops, 0, 0);
            Train train = economy.GetTrain(1);

            float estimate = economy.EstimateTripTime(train, stops[1], Cargo.Empty);

            Assert.That(estimate, Is.EqualTo(TripTime(10f, 0.02f, config.LocomotiveMass)).Within(0.001f));
        }

        [Test]
        public void EstimateTripTime_HeavierLoad_TakesLonger()
        {
            Economy economy = OneLine(out Node[] stops, 0, 0);
            Train train = economy.GetTrain(1);
            CargoType ore = economy.Cargos.GetByName("Ore");

            float empty = economy.EstimateTripTime(train, stops[1], Cargo.Empty);
            float full = economy.EstimateTripTime(train, stops[1], new Cargo(new[] { ore, ore, ore, ore }));

            Assert.That(full, Is.GreaterThan(empty));
        }

        [Test]
        public void EstimateTripTime_DrivesThroughMiddleStops_WithoutStopping()
        {
            Economy economy = OneLine(out Node[] stops, 0, 0, 0);
            Train train = economy.GetTrain(1);

            float through = economy.EstimateTripTime(train, stops[2], Cargo.Empty);
            float stopping = 2f * TripTime(10f, 0.02f, config.LocomotiveMass); // two separate 10-unit trips

            Assert.That(through, Is.LessThan(stopping));
        }

        [Test]
        public void EstimateTripTime_Uphill_TakesLongerThanTheFlat()
        {
            Economy hilly = OneLine(out Node[] up, 0, 3);
            Economy flat = OneLine(out Node[] level, 0, 0);
            CargoType ore = hilly.Cargos.GetByName("Ore");
            var load = new Cargo(new[] { ore, ore, ore, ore });

            float uphill = hilly.EstimateTripTime(hilly.GetTrain(1), up[1], load);
            float onTheFlat = flat.EstimateTripTime(flat.GetTrain(1), level[1], load);

            Assert.That(uphill, Is.GreaterThan(onTheFlat));
        }

        [Test]
        public void EstimateTripTime_ToItsOwnStop_IsZero()
        {
            Economy economy = OneLine(out Node[] stops, 0, 0);

            Assert.That(economy.EstimateTripTime(economy.GetTrain(1), stops[0], Cargo.Empty), Is.Zero);
        }
    }
}
