using NUnit.Framework;
using ChugHaul.Core;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ChugHaul.Core.Tests
{
    public class GrowthSystemTests
    {
        private sealed class Scene
        {
            public Economy Eco;
            public EconomyConfig Config;
            public Node Farm;
            public Node Town;
            public Node Mine;
            public CargoType Food;
            public CargoType Ore;
            public CargoType Passengers;
        }

        private static Scene BuildScene(EconomyConfig cfg = null)
        {
            cfg = cfg ?? new EconomyConfig();
            var catalog = new CargoCatalog(cfg.Cargos);
            CargoType food = catalog.GetByName("Food");
            CargoType ore = catalog.GetByName("Ore");
            CargoType mail = catalog.GetByName("Mail");
            CargoType passengers = catalog.GetByName("Passengers");

            var farm = new Node(1, "Farm", 0f, 0f,
                produces: new[] { food, ore, passengers },
                demands: new[] { mail });
            var town = new Node(2, "Town", 3f, 4f,
                produces: new[] { mail },
                demands: new[] { food, passengers });
            var mine = new Node(3, "Mine", -3f, 4f,
                produces: new[] { ore }, kind: NodeKind.Industry);

            var toTown = new Line(1, new[] { farm, town }, 50);
            var toMine = new Line(2, new[] { farm, mine }, 50);
            var net = new Network(new[] { farm, town, mine }, new[] { toTown, toMine });
            var eco = new Economy(new GameState(1000), net, cfg);

            Assert.That(eco.TryBuyLine(1), Is.EqualTo(BuyResult.Ok));
            Assert.That(eco.TryBuyTrain(1), Is.EqualTo(BuyResult.Ok));
            Assert.That(eco.TryBuyLine(2), Is.EqualTo(BuyResult.Ok));
            Assert.That(eco.TryBuyTrain(2), Is.EqualTo(BuyResult.Ok));

            return new Scene
            {
                Eco = eco, Config = cfg, Farm = farm, Town = town, Mine = mine,
                Food = food, Ore = ore, Passengers = passengers
            };
        }

        private static DeliveryResult Deliver(Scene s, int lineId, Node to, params CargoType[] wagons)
        {
            foreach (CargoType wagon in wagons)
                Assert.That(s.Eco.Depot.Add(s.Farm, wagon), Is.True);

            Assert.That(s.Eco.TryDispatch(lineId, to, new Cargo(wagons)), Is.EqualTo(DispatchResult.Ok));
            DeliveryResult result = s.Eco.CompleteTrip(lineId);

            Assert.That(s.Eco.TryDispatch(lineId, s.Farm), Is.EqualTo(DispatchResult.Ok));
            s.Eco.CompleteTrip(lineId);

            return result;
        }

        private static Economy TestMapEconomy(out Network map)
        {
            map = TestMap.Create();
            return new Economy(new GameState(1000), map, new EconomyConfig());
        }

        private static Node City(Network map, string name) => map.Nodes.Single(n => n.Name == name);

        private static int PointsFor(EconomyConfig cfg, int level) => cfg.CityLevelPoints[level - 1];

        [Test]
        public void SoldWagons_GiveTheCityOnePointEach()
        {
            Scene s = BuildScene();

            DeliveryResult result = Deliver(s, 1, s.Town, s.Food, s.Food, s.Food);

            Assert.That(result.Wagons.All(w => w.Outcome == WagonOutcome.Sold), Is.True);
            Assert.That(s.Eco.Growth.Points(s.Town), Is.EqualTo(3));
        }

        [Test]
        public void UnpaidWagons_GiveNoPoints()
        {
            Scene s = BuildScene();

            DeliveryResult result = Deliver(s, 1, s.Town, s.Food, s.Ore, s.Ore, s.Passengers);

            Assert.That(result.Wagons.Select(w => w.Outcome), Is.EqualTo(new[]
            {
                WagonOutcome.Sold, WagonOutcome.StoredInDepot, WagonOutcome.StoredInDepot, WagonOutcome.Lost
            }));
            Assert.That(s.Eco.Growth.Points(s.Town), Is.EqualTo(1));
        }

        [Test]
        public void WantedCargo_DroppedBecauseTheStockIsFull_GivesNoPoints()
        {
            Scene s = BuildScene();
            for (int i = 0; i < s.Config.DemandSlots; i++)
                s.Eco.Demand.TryAccept(s.Town, s.Food);

            DeliveryResult result = Deliver(s, 1, s.Town, s.Food, s.Food);

            Assert.That(result.Wagons.All(w => w.Outcome == WagonOutcome.StoredInDepot), Is.True);
            Assert.That(s.Eco.Growth.Points(s.Town), Is.EqualTo(0));
        }

        [Test]
        public void Industries_NeverGrow()
        {
            Scene s = BuildScene();

            Deliver(s, 2, s.Mine, s.Food, s.Food);

            Assert.Throws<ArgumentException>(() => s.Eco.Growth.Level(s.Mine));
            Assert.Throws<ArgumentException>(() => s.Eco.Growth.Points(s.Mine));
            Assert.Throws<ArgumentException>(() => s.Eco.Growth.AddPoints(s.Mine, 100));
            Assert.That(s.Eco.Demand.WantedBy(s.Mine), Is.Empty);
        }

        [Test]
        public void EveryCity_StartsAtLevelOne_WithNoPoints()
        {
            Economy eco = TestMapEconomy(out Network map);

            foreach (Node city in map.Nodes.Where(n => n.Kind == NodeKind.City))
            {
                Assert.That(eco.Growth.Level(city), Is.EqualTo(1), city.Name);
                Assert.That(eco.Growth.Points(city), Is.EqualTo(0), city.Name);
                Assert.That(eco.Growth.NextLevelAt(city), Is.EqualTo(PointsFor(eco.Config, 2)), city.Name);
            }
            Assert.That(eco.Growth.MaxLevel, Is.EqualTo(3));
        }

        [Test]
        public void Thresholds_LevelUpExactlyAtTheConfiguredPoints()
        {
            Scene s = BuildScene();
            GrowthSystem growth = s.Eco.Growth;
            int two = PointsFor(s.Config, 2);
            int three = PointsFor(s.Config, 3);

            growth.AddPoints(s.Town, two - 1);
            Assert.That(growth.Level(s.Town), Is.EqualTo(1));

            growth.AddPoints(s.Town, 1);
            Assert.That(growth.Level(s.Town), Is.EqualTo(2));
            Assert.That(growth.NextLevelAt(s.Town), Is.EqualTo(three));

            growth.AddPoints(s.Town, three - two - 1);
            Assert.That(growth.Level(s.Town), Is.EqualTo(2));

            growth.AddPoints(s.Town, 1);
            Assert.That(growth.Level(s.Town), Is.EqualTo(3));
            Assert.That(growth.NextLevelAt(s.Town), Is.Null);

            growth.AddPoints(s.Town, 500);
            Assert.That(growth.Level(s.Town), Is.EqualTo(3));
            Assert.That(growth.Points(s.Town), Is.EqualTo(three + 500));
        }

        [Test]
        public void OneDelivery_CanCrossTwoThresholds_RaisingOneEventPerLevel()
        {
            Scene s = BuildScene(new EconomyConfig { CityLevelPoints = new[] { 0, 1, 3 } });
            var levels = new List<(Node, int)>();
            s.Eco.Growth.CityLeveledUp += (n, level) => levels.Add((n, level));

            Deliver(s, 1, s.Town, s.Food, s.Food, s.Food, s.Food);

            Assert.That(s.Eco.Growth.Level(s.Town), Is.EqualTo(3));
            Assert.That(levels, Is.EqualTo(new[] { (s.Town, 2), (s.Town, 3) }));
        }

        [Test]
        public void OneDelivery_GoesUpOnlyAsFarAsItsPointsAllow()
        {
            Scene s = BuildScene(new EconomyConfig { CityLevelPoints = new[] { 0, 2, 10 } });
            var levels = new List<int>();
            s.Eco.Growth.CityLeveledUp += (n, level) => levels.Add(level);

            Deliver(s, 1, s.Town, s.Food, s.Food, s.Food, s.Food);

            Assert.That(s.Eco.Growth.Level(s.Town), Is.EqualTo(2));
            Assert.That(levels, Is.EqualTo(new[] { 2 }));
        }

        [Test]
        public void Level_NeverDecreases_WhenStocksDrain()
        {
            Scene s = BuildScene(new EconomyConfig { CityLevelPoints = new[] { 0, 1, 3 } });
            Deliver(s, 1, s.Town, s.Food, s.Food);
            Assert.That(s.Eco.Growth.Level(s.Town), Is.EqualTo(2));

            s.Eco.Tick(100 * s.Config.CityConsumeInterval);

            Assert.That(s.Eco.Demand.FreeSlots(s.Town, s.Food), Is.EqualTo(s.Config.DemandSlots));
            Assert.That(s.Eco.Growth.Level(s.Town), Is.EqualTo(2));
            Assert.That(s.Eco.Growth.Points(s.Town), Is.EqualTo(2));
        }

        [Test]
        public void AddPoints_RejectsNegative_AndIgnoresZero()
        {
            Scene s = BuildScene();
            int events = 0;
            s.Eco.Growth.PointsChanged += (n, p) => events++;

            Assert.Throws<ArgumentOutOfRangeException>(() => s.Eco.Growth.AddPoints(s.Town, -1));
            s.Eco.Growth.AddPoints(s.Town, 0);

            Assert.That(events, Is.EqualTo(0));
        }

        [Test]
        public void PointsChanged_ReportsTheNewTotal()
        {
            Scene s = BuildScene();
            var seen = new List<(Node, int)>();
            s.Eco.Growth.PointsChanged += (n, p) => seen.Add((n, p));

            Deliver(s, 1, s.Town, s.Food, s.Food);
            Deliver(s, 1, s.Town, s.Food);

            Assert.That(seen, Is.EqualTo(new[] { (s.Town, 2), (s.Town, 3) }));
        }

        [TestCase(1, 20f)]
        [TestCase(2, 15f)]
        [TestCase(3, 10f)]
        public void Consumption_GetsFasterWithLevel(int level, float interval)
        {
            Scene s = BuildScene();
            s.Eco.Growth.AddPoints(s.Town, PointsFor(s.Config, level));
            Assert.That(s.Eco.Growth.Level(s.Town), Is.EqualTo(level));
            s.Eco.Demand.TryAccept(s.Town, s.Food);

            s.Eco.Demand.Tick(interval - 1f);
            Assert.That(s.Eco.Demand.FreeSlots(s.Town, s.Food), Is.EqualTo(s.Config.DemandSlots - 1));

            s.Eco.Demand.Tick(1f);
            Assert.That(s.Eco.Demand.FreeSlots(s.Town, s.Food), Is.EqualTo(s.Config.DemandSlots));
            Assert.That(s.Eco.Demand.ConsumeInterval(s.Town), Is.EqualTo(interval).Within(1e-4f));
        }

        [Test]
        public void ConsumeInterval_IsDerivedFromCityConsumeInterval()
        {
            Scene s = BuildScene(new EconomyConfig { CityConsumeInterval = 40f });

            s.Eco.Growth.AddPoints(s.Town, PointsFor(s.Config, 2));

            Assert.That(s.Eco.Demand.ConsumeInterval(s.Town), Is.EqualTo(30f).Within(1e-4f));
        }

        [TestCase("Bucharest", 1, "Lumber,Ore")]
        [TestCase("Bucharest", 2, "Lumber,Ore,Food")]
        [TestCase("Bucharest", 3, "Lumber,Ore,Food")]
        [TestCase("Brasov", 1, "Grain,Lumber")]
        [TestCase("Brasov", 2, "Grain,Lumber")]
        [TestCase("Brasov", 3, "Grain,Lumber")]
        [TestCase("Sibiu", 1, "Food,Grain")]
        [TestCase("Sibiu", 2, "Food,Grain,Lumber")]
        [TestCase("Sibiu", 3, "Food,Grain,Lumber")]
        [TestCase("Cluj", 1, "Logs,Food")]
        [TestCase("Cluj", 2, "Logs,Food")]
        [TestCase("Cluj", 3, "Logs,Food")]
        public void TierRule_OnTheTestMap(string cityName, int level, string expected)
        {
            Economy eco = TestMapEconomy(out Network map);
            Node city = City(map, cityName);
            int[] thresholds = eco.Config.CityLevelPoints;

            eco.Growth.AddPoints(city, thresholds[level - 1]);

            Assert.That(eco.Growth.Level(city), Is.EqualTo(level));
            Assert.That(string.Join(",", eco.Demand.WantedBy(city).Select(c => c.Name)), Is.EqualTo(expected));
        }

        [Test]
        public void TierRule_LeavesNodeDemandsAsTheyWere()
        {
            Economy eco = TestMapEconomy(out Network map);
            Node bucharest = City(map, "Bucharest");

            eco.Growth.AddPoints(bucharest, PointsFor(eco.Config, 3));

            Assert.That(bucharest.Demands.Select(c => c.Name), Is.EqualTo(new[] { "Lumber", "Ore" }));
        }

        [Test]
        public void NewStock_StartsEmpty_AndIsPricedAtTheTopRate()
        {
            Economy eco = TestMapEconomy(out Network map);
            Node bucharest = City(map, "Bucharest");
            CargoType food = eco.Cargos.GetByName("Food");
            Assert.That(eco.TryBuyLine(4), Is.EqualTo(BuyResult.Ok));
            Assert.That(eco.TryBuyTrain(4), Is.EqualTo(BuyResult.Ok));
            Train train = eco.GetTrain(4);

            DeliveryResult before = eco.PreviewDelivery(train, bucharest, new Cargo(new[] { food }));
            Assert.That(before.Wagons[0].Outcome, Is.Not.EqualTo(WagonOutcome.Sold));
            Assert.That(before.Total, Is.EqualTo(0));

            eco.Growth.AddPoints(bucharest, PointsFor(eco.Config, 2));

            Assert.That(eco.Demand.FreeSlots(bucharest, food), Is.EqualTo(eco.Config.DemandSlots));
            DeliveryResult after = eco.PreviewDelivery(train, bucharest, new Cargo(new[] { food }));
            Assert.That(after.Wagons[0].Outcome, Is.EqualTo(WagonOutcome.Sold));
            Assert.That(after.Wagons[0].FreeSlotsBefore, Is.EqualTo(5));
            Assert.That(after.Total, Is.EqualTo(15 + eco.Config.FirstDeliveryBonus));
        }

        [Test]
        public void CityLeveledUp_ComesAfterThePointsAndTheNewDemand()
        {
            Economy eco = TestMapEconomy(out Network map);
            Node bucharest = City(map, "Bucharest");
            var order = new List<string>();
            eco.Growth.PointsChanged += (n, p) => order.Add($"points {n.Name} {p}");
            eco.Demand.DemandChanged += (n, c, free) => order.Add($"demand {n.Name} {c.Name} {free}");
            eco.Growth.CityLeveledUp += (n, level) =>
            {
                order.Add($"level {n.Name} {level}");
                Assert.That(eco.Growth.Level(n), Is.EqualTo(level));
                Assert.That(eco.Demand.Wants(n, eco.Cargos.GetByName("Food")), Is.True);
            };

            int top = PointsFor(eco.Config, 3);
            eco.Growth.AddPoints(bucharest, top);

            Assert.That(order, Is.EqualTo(new[]
            {
                $"points Bucharest {top}",
                "demand Bucharest Food 5",
                "level Bucharest 2",
                "level Bucharest 3"
            }));
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void FactoryInput_IsNeverConsumedByTheCity(int level)
        {
            Economy eco = TestMapEconomy(out Network map);
            Node brasov = City(map, "Brasov");
            Node cluj = City(map, "Cluj");
            CargoType grain = eco.Cargos.GetByName("Grain");
            CargoType logs = eco.Cargos.GetByName("Logs");
            eco.Growth.AddPoints(brasov, PointsFor(eco.Config, level));
            eco.Growth.AddPoints(cluj, PointsFor(eco.Config, level));
            eco.Demand.TryAccept(brasov, grain);
            eco.Demand.TryAccept(cluj, logs);

            eco.Demand.Tick(100 * eco.Config.CityConsumeInterval);

            Assert.That(eco.Demand.FreeSlots(brasov, grain), Is.EqualTo(eco.Config.DemandSlots - 1));
            Assert.That(eco.Demand.FreeSlots(cluj, logs), Is.EqualTo(eco.Config.DemandSlots - 1));
        }

        [Test]
        public void Tiers_AreSetInTheConfig()
        {
            var catalog = new CargoCatalog(new EconomyConfig().Cargos);

            Assert.That(catalog.GetByName("Passengers").Tier, Is.EqualTo(0));
            Assert.That(catalog.GetByName("Mail").Tier, Is.EqualTo(0));
            Assert.That(catalog.GetByName("Grain").Tier, Is.EqualTo(1));
            Assert.That(catalog.GetByName("Logs").Tier, Is.EqualTo(1));
            Assert.That(catalog.GetByName("Ore").Tier, Is.EqualTo(1));
            Assert.That(catalog.GetByName("Food").Tier, Is.EqualTo(2));
            Assert.That(catalog.GetByName("Lumber").Tier, Is.EqualTo(2));
        }

        [Test]
        public void CargoType_RejectsNegativeTier_AndDefaultsToNone()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new CargoType(1, "X", 1, 1, tier: -1));
            Assert.That(new CargoType(1, "X", 1, 1).Tier, Is.EqualTo(0));
        }

        [Test]
        public void BadGrowthConfig_IsRejected()
        {
            Network map = TestMap.Create();

            Assert.Throws<ArgumentException>(() => new Economy(new GameState(0), map,
                new EconomyConfig { CityLevelPoints = new[] { 5, 20, 60 } }));
            Assert.Throws<ArgumentException>(() => new Economy(new GameState(0), map,
                new EconomyConfig { CityLevelPoints = new[] { 0, 20, 20 } }));
            Assert.Throws<ArgumentException>(() => new Economy(new GameState(0), map,
                new EconomyConfig { CityLevelPoints = new int[0] }));
            Assert.Throws<ArgumentException>(() => new Economy(new GameState(0), map,
                new EconomyConfig { CityConsumeIntervalFactor = new[] { 1f, 0.5f } }));
            Assert.Throws<ArgumentException>(() => new Economy(new GameState(0), map,
                new EconomyConfig { CityConsumeIntervalFactor = new[] { 1f, 0f, 0.5f } }));
        }
    }
}
