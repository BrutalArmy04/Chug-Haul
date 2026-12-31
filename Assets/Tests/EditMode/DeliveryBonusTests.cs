using NUnit.Framework;
using ChugHaul.Core;
using System.Collections.Generic;
using System.Linq;

namespace ChugHaul.Core.Tests
{
    public class DeliveryBonusTests
    {
        private const int HubToTown = 1;
        private const int HubToVillage = 2;
        private const int HubToMine = 3;
        private const int VillageToTown = 4;

        private EconomyConfig config;
        private GameState state;
        private Economy economy;
        private Node hub;
        private Node town;
        private Node village;
        private Node mine;
        private CargoType grain;
        private CargoType logs;
        private CargoType ore;
        private CargoType food;
        private CargoType lumber;

        private static EconomyConfig FlatPrices() => new EconomyConfig
        {
            PriceBySlots = new[] { 0f, 1f, 1f, 1f, 1f, 1f },
            VarietyBonusPerCargo = 0.10f,
            VarietyBonusMax = 0.20f
        };

        private void Build(EconomyConfig cfg)
        {
            config = cfg;
            var catalog = new CargoCatalog(cfg.Cargos);
            grain = catalog.GetByName("Grain");
            logs = catalog.GetByName("Logs");
            ore = catalog.GetByName("Ore");
            food = catalog.GetByName("Food");
            lumber = catalog.GetByName("Lumber");

            hub = new Node(1, "Hub", 0f, 0f);
            town = new Node(2, "Town", 10f, 0f, demands: new[] { food, grain, logs, ore });
            village = new Node(3, "Village", 0f, 10f, demands: new[] { food });
            mine = new Node(4, "Mine", -10f, 0f, produces: new[] { ore }, kind: NodeKind.Industry);

            var network = new Network(
                new[] { hub, town, village, mine },
                new[]
                {
                    new Line(HubToTown, new[] { hub, town }, 10),
                    new Line(HubToVillage, new[] { hub, village }, 10),
                    new Line(HubToMine, new[] { hub, mine }, 10),
                    new Line(VillageToTown, new[] { village, town }, 10)
                });

            state = new GameState(1000);
            economy = new Economy(state, network, cfg);
        }

        private Train Train(int lineId)
        {
            if (economy.GetTrain(lineId) == null)
            {
                Assert.That(economy.TryBuyLine(lineId), Is.EqualTo(BuyResult.Ok));
                Assert.That(economy.TryBuyTrain(lineId), Is.EqualTo(BuyResult.Ok));
            }
            return economy.GetTrain(lineId);
        }

        private DeliveryResult Deliver(int lineId, Node to, params CargoType[] wagons)
        {
            Train train = Train(lineId);
            if (ReferenceEquals(train.CurrentStop, to))
            {
                Node other = train.Line.Stops.First(stop => !ReferenceEquals(stop, to));
                Assert.That(economy.TryDispatch(lineId, other), Is.EqualTo(DispatchResult.Ok));
                economy.CompleteTrip(lineId);
            }

            foreach (CargoType wagon in wagons)
                Assert.That(economy.Depot.Add(train.CurrentStop, wagon), Is.True);

            Assert.That(economy.TryDispatch(lineId, to, new Cargo(wagons)), Is.EqualTo(DispatchResult.Ok));
            return economy.CompleteTrip(lineId);
        }

        private DeliveryResult Preview(int lineId, Node to, params CargoType[] wagons) =>
            economy.PreviewDelivery(Train(lineId), to, new Cargo(wagons));

        private void FillStock(Node node, CargoType cargo, int count)
        {
            for (int i = 0; i < count; i++)
                Assert.That(economy.Demand.TryAccept(node, cargo), Is.GreaterThan(0));
        }

        private void DrainStocks() =>
            economy.Demand.Tick(config.CityConsumeInterval * config.DemandSlots);

        private static int WagonCoins(DeliveryResult result) => result.Wagons.Sum(w => w.Coins);

        private static int CoinsFor(DeliveryResult result, CargoType cargo) =>
            result.Wagons.Where(w => w.Cargo == cargo).Sum(w => w.Coins);

        private static void AssertSame(DeliveryResult expected, DeliveryResult actual)
        {
            Assert.That(actual.Total, Is.EqualTo(expected.Total));
            Assert.That(actual.FirstDeliveryBonus, Is.EqualTo(expected.FirstDeliveryBonus));
            Assert.That(
                actual.Wagons.Select(w => (w.Cargo, w.Coins, w.Outcome, w.FreeSlotsBefore)),
                Is.EqualTo(expected.Wagons.Select(w => (w.Cargo, w.Coins, w.Outcome, w.FreeSlotsBefore))));
        }

        private static IEnumerable<CargoType[]> Permutations(CargoType[] items)
        {
            if (items.Length <= 1)
            {
                yield return items;
                yield break;
            }

            for (int i = 0; i < items.Length; i++)
            {
                CargoType[] rest = items.Where((_, index) => index != i).ToArray();
                foreach (CargoType[] tail in Permutations(rest))
                    yield return new[] { items[i] }.Concat(tail).ToArray();
            }
        }

        // ---------- Variety ----------

        [Test]
        public void Variety_OneCargoAlone_GetsNoBonus()
        {
            Build(FlatPrices());

            DeliveryResult result = Preview(HubToTown, town, food, food, food);

            Assert.That(result.Wagons.Select(w => w.Coins), Is.EqualTo(new[] { 10, 10, 10 }));
        }

        [Test]
        public void Variety_AnotherWantedCargoInStock_AddsTenPercent()
        {
            Build(FlatPrices());
            FillStock(town, grain, 1);

            Assert.That(CoinsFor(Preview(HubToTown, town, food), food), Is.EqualTo(11));
        }

        [Test]
        public void Variety_AnotherCargoSoldInTheSameDelivery_AddsTenPercentToBoth()
        {
            Build(FlatPrices());

            DeliveryResult result = Preview(HubToTown, town, food, grain);

            Assert.That(CoinsFor(result, food), Is.EqualTo(11));
            Assert.That(CoinsFor(result, grain), Is.EqualTo(7));
        }

        [Test]
        public void Variety_IsCapped()
        {
            Build(FlatPrices());
            FillStock(town, grain, 1);
            FillStock(town, logs, 1);
            Assert.That(CoinsFor(Preview(HubToTown, town, food), food), Is.EqualTo(12));

            FillStock(town, ore, 1);
            Assert.That(CoinsFor(Preview(HubToTown, town, food), food), Is.EqualTo(12));
        }

        [Test]
        public void Variety_ACargoInStockAndInTheLoad_CountsOnce()
        {
            Build(FlatPrices());
            FillStock(town, grain, 2);

            Assert.That(CoinsFor(Preview(HubToTown, town, food, grain, grain), food), Is.EqualTo(11));
        }

        [Test]
        public void Variety_UnpaidGoods_DoNotCount()
        {
            Build(FlatPrices());
            Assert.That(economy.Depot.Add(town, grain), Is.True);
            Assert.That(economy.Depot.Add(town, lumber), Is.True);

            DeliveryResult result = Preview(HubToTown, town, food, lumber);

            Assert.That(result.Wagons[1].Outcome, Is.EqualTo(WagonOutcome.StoredInDepot));
            Assert.That(CoinsFor(result, food), Is.EqualTo(10));
        }

        [Test]
        public void Variety_UsesTheConfiguredNumbers()
        {
            EconomyConfig cfg = FlatPrices();
            cfg.VarietyBonusPerCargo = 0.5f;
            cfg.VarietyBonusMax = 0.75f;
            Build(cfg);

            FillStock(town, grain, 1);
            Assert.That(CoinsFor(Preview(HubToTown, town, food), food), Is.EqualTo(15));

            FillStock(town, logs, 1);
            Assert.That(CoinsFor(Preview(HubToTown, town, food, food), food), Is.EqualTo(2 * 18));
        }

        [TestCase(0)]
        [TestCase(4)]
        [TestCase(5)]
        public void Delivery_DoesNotDependOnWagonOrder(int foodInStock)
        {
            Build(new EconomyConfig());
            FillStock(town, food, foodInStock);
            var load = new[] { food, food, grain, ore, lumber };
            DeliveryResult expected = Preview(HubToTown, town, load);

            foreach (CargoType[] order in Permutations(load))
            {
                string name = string.Join(",", order.Select(c => c.Name));
                DeliveryResult actual = Preview(HubToTown, town, order);

                Assert.That(actual.Total, Is.EqualTo(expected.Total), name);
                Assert.That(actual.FirstDeliveryBonus, Is.EqualTo(expected.FirstDeliveryBonus), name);
                foreach (CargoType cargo in load)
                    Assert.That(CoinsFor(actual, cargo), Is.EqualTo(CoinsFor(expected, cargo)), name);
            }
        }

        // ---------- Rounding ----------

        [Test]
        public void Rounding_FoodAtTheTopRateWithOneOtherCargo_Pays16()
        {
            Build(new EconomyConfig
            {
                PriceBySlots = new[] { 0f, 0.85f, 1f, 1.15f, 1.3f, 1.5f },
                VarietyBonusPerCargo = 0.10f,
                VarietyBonusMax = 0.20f
            });
            FillStock(town, grain, 1);

            Assert.That(CoinsFor(Preview(HubToTown, town, food), food), Is.EqualTo(16));
        }

        [Test]
        public void Rounding_HappensOnce_AfterTheBonus()
        {
            Build(new EconomyConfig
            {
                PriceBySlots = new[] { 0f, 0.85f, 1f, 1.15f, 1.3f, 1.5f },
                VarietyBonusPerCargo = 0.10f,
                VarietyBonusMax = 0.20f
            });
            FillStock(town, grain, 1);

            Assert.That(CoinsFor(Preview(HubToTown, town, ore), ore), Is.EqualTo(12));
        }

        // ---------- First delivery ----------

        [Test]
        public void FirstDelivery_SeveralWagonsOfOneCargo_PayItOnce()
        {
            Build(new EconomyConfig());

            DeliveryResult result = Deliver(HubToTown, town, food, food, food);

            Assert.That(result.FirstDeliveryBonus, Is.EqualTo(config.FirstDeliveryBonus));
            Assert.That(result.Total, Is.EqualTo(WagonCoins(result) + config.FirstDeliveryBonus));
        }

        [Test]
        public void FirstDelivery_TwoNewCargos_PayItTwice()
        {
            Build(new EconomyConfig());

            DeliveryResult result = Deliver(HubToTown, town, food, grain, food);

            Assert.That(result.FirstDeliveryBonus, Is.EqualTo(2 * config.FirstDeliveryBonus));
        }

        [Test]
        public void FirstDelivery_IsPaidOncePerGame_EvenAfterTheStockDrains()
        {
            Build(new EconomyConfig());
            Deliver(HubToTown, town, food);

            Assert.That(Deliver(HubToTown, town, food).FirstDeliveryBonus, Is.Zero);

            DrainStocks();
            Assert.That(economy.Demand.FreeSlots(town, food), Is.EqualTo(config.DemandSlots));
            Assert.That(Deliver(HubToTown, town, food).FirstDeliveryBonus, Is.Zero);
            Assert.That(Deliver(HubToTown, town, food, grain).FirstDeliveryBonus,
                Is.EqualTo(config.FirstDeliveryBonus));
        }

        [Test]
        public void FirstDelivery_IsSeparateForEachCity()
        {
            Build(new EconomyConfig());
            Deliver(HubToTown, town, food);

            Assert.That(economy.FirstDeliveries.IsUsed(village, food), Is.False);
            Assert.That(Deliver(HubToVillage, village, food).FirstDeliveryBonus,
                Is.EqualTo(config.FirstDeliveryBonus));
        }

        [Test]
        public void FirstDelivery_DropIntoAFullCity_DoesNotUseItUp()
        {
            Build(new EconomyConfig());
            FillStock(town, food, config.DemandSlots);

            DeliveryResult drop = Deliver(HubToTown, town, food);

            Assert.That(drop.Wagons[0].Outcome, Is.EqualTo(WagonOutcome.StoredInDepot));
            Assert.That(drop.Total, Is.Zero);
            Assert.That(drop.FirstDeliveryBonus, Is.Zero);
            Assert.That(economy.FirstDeliveries.IsUsed(town, food), Is.False);

            DrainStocks();
            Assert.That(Deliver(HubToTown, town, food).FirstDeliveryBonus, Is.EqualTo(config.FirstDeliveryBonus));
        }

        [Test]
        public void FirstDelivery_DropOfACargoNotWantedYet_DoesNotUseItUp()
        {
            Build(new EconomyConfig());

            Assert.That(Deliver(HubToTown, town, lumber).FirstDeliveryBonus, Is.Zero);

            economy.Growth.AddPoints(town, config.CityLevelPoints[1]);
            Assert.That(economy.Demand.Wants(town, lumber), Is.True);
            Assert.That(Deliver(HubToTown, town, lumber).FirstDeliveryBonus, Is.EqualTo(config.FirstDeliveryBonus));
        }

        [Test]
        public void FirstDelivery_UsesTheConfiguredAmount()
        {
            Build(new EconomyConfig { FirstDeliveryBonus = 33 });

            Assert.That(Deliver(HubToTown, town, food).FirstDeliveryBonus, Is.EqualTo(33));
        }

        [Test]
        public void Industries_PayNoBonus()
        {
            Build(new EconomyConfig());

            DeliveryResult result = Deliver(HubToMine, mine, food, grain);

            Assert.That(result.Total, Is.Zero);
            Assert.That(result.FirstDeliveryBonus, Is.Zero);
            Assert.That(economy.FirstDeliveries.IsUsed(mine, food), Is.False);
            Assert.That(economy.FirstDeliveries.IsUsed(mine, grain), Is.False);
        }

        // ---------- Preview and payout ----------

        [Test]
        public void Preview_EqualsThePayout_WithBothBonuses_AndUsesNothingUp()
        {
            Build(new EconomyConfig());
            FillStock(town, logs, 1);
            FillStock(town, food, config.DemandSlots - 1);
            var load = new[] { food, grain, lumber, food };

            DeliveryResult first = Preview(HubToTown, town, load);
            DeliveryResult second = Preview(HubToTown, town, load);

            Assert.That(first.FirstDeliveryBonus, Is.EqualTo(2 * config.FirstDeliveryBonus));
            AssertSame(first, second);
            Assert.That(economy.FirstDeliveries.IsUsed(town, food), Is.False);

            int coinsBefore = state.Coins;
            DeliveryResult real = Deliver(HubToTown, town, load);

            AssertSame(first, real);
            Assert.That(state.Coins, Is.EqualTo(coinsBefore + first.Total));
            Assert.That(economy.FirstDeliveries.IsUsed(town, food), Is.True);
            Assert.That(economy.FirstDeliveries.IsUsed(town, grain), Is.True);
            Assert.That(economy.FirstDeliveries.IsUsed(town, lumber), Is.False);
        }

        [Test]
        public void TrainIncome_IncludesTheFirstDeliveryBonus()
        {
            EconomyConfig cfg = FlatPrices();
            cfg.FirstDeliveryBonus = 100;
            cfg.TrainMaintenance = 500;
            Build(cfg);
            Train withBonus = Train(HubToTown);
            Train withoutBonus = Train(VillageToTown);
            var sold = new List<Train>();
            economy.TrainRepossessed += sold.Add;
            state.Charge(5000);

            DeliveryResult small = Deliver(HubToTown, town, food);
            DeliveryResult large = Deliver(VillageToTown, town, food, food, food);
            Assert.That(WagonCoins(small), Is.LessThan(large.Total));
            Assert.That(small.Total, Is.GreaterThan(large.Total));

            for (int month = 0; month < config.RepossessAfterMonths; month++)
                economy.Tick(config.MonthLength);

            Assert.That(sold, Is.EqualTo(new[] { withoutBonus }));
            Assert.That(economy.GetTrain(HubToTown), Is.SameAs(withBonus));
        }
    }
}
