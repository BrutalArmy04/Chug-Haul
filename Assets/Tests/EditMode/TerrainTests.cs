using NUnit.Framework;
using ChugHaul.Core;
using System;

namespace ChugHaul.Core.Tests
{
    public class TerrainTests
    {
        private EconomyConfig config;
        private Terrain terrain;

        // 10 units long, climbing 2 levels: gradient 0.2.
        private Node low;
        private Node high;
        private Segment uphill;

        [SetUp]
        public void SetUp()
        {
            config = new EconomyConfig();
            terrain = new Terrain(config);

            low = new Node(1, "Low", 0f, 0f, altitude: 0);
            high = new Node(2, "High", 10f, 0f, altitude: 2);
            uphill = new Segment(low, high);
        }

        // ---------- Speed ----------

        [Test]
        public void SpeedFactor_HeavierTrainClimbsSlower()
        {
            float light = terrain.SpeedFactor(uphill, low, 5f);
            float heavy = terrain.SpeedFactor(uphill, low, 20f);

            Assert.That(light, Is.LessThan(1f));
            Assert.That(heavy, Is.LessThan(light));
            Assert.That(light, Is.EqualTo(1f - config.UphillPenalty * 0.2f * 5f).Within(1e-5f));
        }

        [Test]
        public void SpeedFactor_DownhillIsOne()
        {
            Assert.That(terrain.SpeedFactor(uphill, high, 20f), Is.EqualTo(1f));
            Assert.That(terrain.SpeedFactor(uphill.Reversed(), high, 20f), Is.EqualTo(1f));
        }

        [Test]
        public void SpeedFactor_FlatIsOne()
        {
            var flat = new Segment(new Node(3, "A", 0f, 0f, altitude: 1), new Node(4, "B", 10f, 0f, altitude: 1));

            Assert.That(terrain.SpeedFactor(flat, flat.From, 1000f), Is.EqualTo(1f));
        }

        [Test]
        public void SpeedFactor_NeverBelowMinimum()
        {
            Assert.That(terrain.SpeedFactor(uphill, low, 1e6f), Is.EqualTo(config.MinSpeedFactor));
        }

        [Test]
        public void SpeedFactor_FromANodeThatIsNotAnEnd_Throws()
        {
            var stranger = new Node(9, "Stranger", 50f, 50f);

            Assert.Throws<ArgumentException>(() => terrain.SpeedFactor(uphill, stranger, 5f));
        }

        // ---------- Cost ----------

        private static Line TwoStopLine(int altA, int altB, bool water = false, int cost = 50)
        {
            var a = new Node(1, "A", 0f, 0f, altitude: altA);
            var b = new Node(2, "B", 10f, 0f, altitude: altB);
            return new Line(1, new[] { a, b }, cost, new[] { water });
        }

        [Test]
        public void CostFactor_FlatDryLineIsOne()
        {
            Assert.That(terrain.CostFactor(TwoStopLine(1, 1)), Is.EqualTo(1f));
        }

        [Test]
        public void CostFactor_MountainLineCostsMoreThanFlatLineOfTheSameLength()
        {
            Line flat = TwoStopLine(0, 0);
            Line mountain = TwoStopLine(0, 3);

            Assert.That(mountain.Length, Is.EqualTo(flat.Length));
            Assert.That(terrain.CostFactor(mountain), Is.GreaterThan(terrain.CostFactor(flat)));
            Assert.That(terrain.CostFactor(mountain),
                Is.EqualTo(1f + config.GradientCostFactor * 0.3f).Within(1e-5f));
        }

        [Test]
        public void CostFactor_WaterSegmentAddsCost()
        {
            Line dry = TwoStopLine(0, 0);
            Line wet = TwoStopLine(0, 0, water: true);

            Assert.That(terrain.CostFactor(wet),
                Is.EqualTo(terrain.CostFactor(dry) + config.WaterCostFactor).Within(1e-5f));
        }

        // ---------- Line price ----------

        [Test]
        public void GetLinePrice_ScalesCostByTerrain()
        {
            Line mountain = TwoStopLine(0, 2, water: true);
            var economy = new Economy(new GameState(100), new Network(mountain.Stops, new[] { mountain }), config);

            // 50 x (1 + 0.5 x 0.2 + 0.5 x 1) = 80
            Assert.That(economy.GetLinePrice(mountain), Is.EqualTo(80));
        }

        [Test]
        public void TryBuyLine_ChargesGetLinePriceNotCost()
        {
            Line mountain = TwoStopLine(0, 2);
            var state = new GameState(100);
            var economy = new Economy(state, new Network(mountain.Stops, new[] { mountain }), config);
            int price = economy.GetLinePrice(mountain);

            Assert.That(economy.TryBuyLine(1), Is.EqualTo(BuyResult.Ok));

            Assert.That(price, Is.Not.EqualTo(mountain.Cost));
            Assert.That(state.Coins, Is.EqualTo(100 - price));
        }

        [Test]
        public void TryBuyLine_TerrainCanMakeALineUnaffordable()
        {
            Line wet = TwoStopLine(0, 0, water: true, cost: 80);
            var state = new GameState(100);
            var economy = new Economy(state, new Network(wet.Stops, new[] { wet }), config);

            // 80 x 1.5 = 120 > 100, though the raw cost would fit.
            Assert.That(economy.TryBuyLine(1), Is.EqualTo(BuyResult.NotEnoughCoins));
            Assert.That(state.Coins, Is.EqualTo(100));
            Assert.That(wet.IsActive, Is.False);
        }
    }
}
