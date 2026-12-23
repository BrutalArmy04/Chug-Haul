using NUnit.Framework;
using ChugHaul.Core;
using System.Collections.Generic;

namespace ChugHaul.Core.Tests
{
    public class MaintenanceSystemTests
    {
        private GameState state;
        private EconomyConfig config;
        private Economy economy;
        private Network network;
        private Node c;
        private Node d;
        private CargoType food;
        private readonly List<int> charges = new List<int>();
        private readonly List<Train> repossessed = new List<Train>();

        // Three flat lines, 10 units each. Line 2 runs from C, which has Food, to D, which wants it.
        // With these numbers a month costs 10 per active line plus 5 per train.
        private void Build(int startCoins)
        {
            state = new GameState(startCoins);
            config = new EconomyConfig
            {
                MonthLength = 60f,
                TrainPrice = 40,
                TrainMaintenance = 5,
                LineMaintenancePerUnit = 1f,
                RepossessAfterMonths = 3,
                RepossessRefund = 0.5f,
                FirstDeliveryBonus = 0
            };

            food = new CargoCatalog(config.Cargos).GetByName("Food");

            var a = new Node(1, "A", 0f, 0f);
            var b = new Node(2, "B", 10f, 0f);
            c = new Node(3, "C", 0f, 20f, produces: new[] { food });
            d = new Node(4, "D", 10f, 20f, demands: new[] { food });
            var e = new Node(5, "E", 0f, 40f);
            var f = new Node(6, "F", 10f, 40f);

            network = new Network(
                new[] { a, b, c, d, e, f },
                new[]
                {
                    new Line(1, new[] { a, b }, 10),
                    new Line(2, new[] { c, d }, 10),
                    new Line(3, new[] { e, f }, 10)
                });

            economy = new Economy(state, network, config);

            charges.Clear();
            repossessed.Clear();
            economy.MaintenanceCharged += amount => charges.Add(amount);
            economy.TrainRepossessed += train => repossessed.Add(train);
        }

        // Lines 1 and 2 with a train each: 20 for lines and 40 + 40 for trains.
        private void BuyTwoLinesAndTrains()
        {
            Assert.That(economy.TryBuyLine(1), Is.EqualTo(BuyResult.Ok));
            Assert.That(economy.TryBuyLine(2), Is.EqualTo(BuyResult.Ok));
            Assert.That(economy.TryBuyTrain(1), Is.EqualTo(BuyResult.Ok));
            Assert.That(economy.TryBuyTrain(2), Is.EqualTo(BuyResult.Ok));
        }

        private void DeliverFoodOnLine2()
        {
            if (economy.GetTrain(2).CurrentStop == d)
            {
                Assert.That(economy.TryDispatch(2, c), Is.EqualTo(DispatchResult.Ok));
                economy.CompleteTrip(2);
            }

            Assert.That(economy.Depot.Add(c, food), Is.True);
            Assert.That(economy.TryDispatch(2, d, new Cargo(new[] { food })), Is.EqualTo(DispatchResult.Ok));
            Assert.That(economy.CompleteTrip(2).Total, Is.GreaterThan(0));
        }

        private void EndMonth() => economy.Tick(config.MonthLength);

        // ---------- Buying on debt ----------

        [Test]
        public void TryBuyTrain_With10Coins_GoesInDebt()
        {
            Build(30);
            economy.TryBuyLine(1);
            economy.TryBuyLine(2); // leaves 10

            BuyResult result = economy.TryBuyTrain(1);

            Assert.That(result, Is.EqualTo(BuyResult.Ok));
            Assert.That(state.Coins, Is.EqualTo(-30));
            Assert.That(economy.GetTrain(1), Is.Not.Null);
        }

        [Test]
        public void TryBuyTrain_WhileInDebt_ReturnsInDebt()
        {
            Build(30);
            economy.TryBuyLine(1);
            economy.TryBuyLine(2);
            economy.TryBuyTrain(1); // -30

            BuyResult result = economy.TryBuyTrain(2);

            Assert.That(result, Is.EqualTo(BuyResult.InDebt));
            Assert.That(state.Coins, Is.EqualTo(-30));
            Assert.That(economy.GetTrain(2), Is.Null);
        }

        [Test]
        public void TryBuyLine_WhileInDebt_ReturnsInDebtAndChangesNothing()
        {
            Build(30);
            economy.TryBuyLine(1);
            economy.TryBuyLine(2);
            economy.TryBuyTrain(1); // -30
            int activations = 0;
            economy.LineActivated += _ => activations++;

            BuyResult result = economy.TryBuyLine(3);

            Assert.That(result, Is.EqualTo(BuyResult.InDebt));
            Assert.That(state.Coins, Is.EqualTo(-30));
            Assert.That(network.GetLine(3).IsActive, Is.False);
            Assert.That(activations, Is.Zero);
        }

        // ---------- Monthly maintenance ----------

        [Test]
        public void GetMonthlyMaintenance_CountsActiveLinesAndTrainsOnly()
        {
            Build(1000);
            Assert.That(economy.GetMonthlyMaintenance(), Is.Zero);

            economy.TryBuyLine(1);
            Assert.That(economy.GetMonthlyMaintenance(), Is.EqualTo(10));

            economy.TryBuyTrain(1);
            Assert.That(economy.GetMonthlyMaintenance(), Is.EqualTo(15));
        }

        [Test]
        public void GetLineMaintenance_IsKnownBeforeTheLineIsBought()
        {
            Build(1000);
            Line line = network.GetLine(1);

            Assert.That(line.IsActive, Is.False);
            Assert.That(economy.GetLineMaintenance(line), Is.EqualTo(10));
            Assert.That(economy.GetMonthlyMaintenance(), Is.Zero); // only bought lines are charged
        }

        [Test]
        public void GetLineMaintenance_IsWhatBuyingTheLineAddsToTheMonth()
        {
            Build(1000);
            Line line = network.GetLine(1);
            int before = economy.GetMonthlyMaintenance();

            economy.TryBuyLine(1);

            Assert.That(economy.GetMonthlyMaintenance() - before, Is.EqualTo(economy.GetLineMaintenance(line)));
        }

        [Test]
        public void MonthlyBill_IsTheSumOfTheLinesMaintenance_EvenWithFractions()
        {
            // Two 10-unit lines at 1.04 per unit: 10.4 each before rounding. The buy prompt shows 10
            // for each, so the month must charge 20, not Round(20.8) = 21.
            var a = new Node(1, "A", 0f, 0f);
            var b = new Node(2, "B", 10f, 0f);
            var e = new Node(3, "E", 0f, 20f);
            var f = new Node(4, "F", 10f, 20f);
            var first = new Line(1, new[] { a, b }, 10);
            var second = new Line(2, new[] { e, f }, 10);
            var eco = new Economy(new GameState(1000),
                new Network(new[] { a, b, e, f }, new[] { first, second }),
                new EconomyConfig { LineMaintenancePerUnit = 1.04f });

            eco.TryBuyLine(1);
            int afterFirst = eco.GetMonthlyMaintenance();
            eco.TryBuyLine(2);

            Assert.That(eco.GetLineMaintenance(first), Is.EqualTo(10));
            Assert.That(afterFirst, Is.EqualTo(eco.GetLineMaintenance(first)));
            Assert.That(eco.GetMonthlyMaintenance() - afterFirst, Is.EqualTo(eco.GetLineMaintenance(second)));
            Assert.That(eco.GetMonthlyMaintenance(), Is.EqualTo(20));
        }

        [Test]
        public void GetLineMaintenance_NullLine_Throws()
        {
            Build(1000);

            Assert.Throws<System.ArgumentNullException>(() => economy.GetLineMaintenance(null));
        }

        [Test]
        public void Maintenance_IsChargedEveryMonth_EvenInDebt()
        {
            Build(100);
            config.RepossessAfterMonths = 99;
            BuyTwoLinesAndTrains(); // 0 left, 30 a month

            for (int month = 1; month <= 4; month++)
            {
                economy.Tick(config.MonthLength - 1f);
                Assert.That(charges.Count, Is.EqualTo(month - 1), $"before month {month} ends");
                economy.Tick(1f);
                Assert.That(state.Coins, Is.EqualTo(-30 * month), $"month {month}");
            }

            Assert.That(charges, Is.EqualTo(new[] { 30, 30, 30, 30 }));
        }

        [Test]
        public void Maintenance_InactiveLinesAreNotCharged()
        {
            Build(100);
            economy.TryBuyLine(1); // 90

            EndMonth();

            Assert.That(charges, Is.EqualTo(new[] { 10 }));
            Assert.That(state.Coins, Is.EqualTo(80));
        }

        [Test]
        public void Maintenance_MountainOrWaterLineCostsMoreThanAFlatLineOfTheSameLength()
        {
            int flat = MonthlyCostOfOneLine(0, 0, false);
            int mountain = MonthlyCostOfOneLine(0, 3, false);
            int water = MonthlyCostOfOneLine(0, 0, true);

            Assert.That(flat, Is.EqualTo(10));
            Assert.That(mountain, Is.GreaterThan(flat));
            Assert.That(water, Is.GreaterThan(flat));
        }

        private static int MonthlyCostOfOneLine(int altA, int altB, bool water)
        {
            var a = new Node(1, "A", 0f, 0f, altitude: altA);
            var b = new Node(2, "B", 10f, 0f, altitude: altB);
            var line = new Line(1, new[] { a, b }, 10, new[] { water });
            var eco = new Economy(new GameState(1000), new Network(new[] { a, b }, new[] { line }),
                new EconomyConfig { LineMaintenancePerUnit = 1f });
            eco.TryBuyLine(1);
            return eco.GetMonthlyMaintenance();
        }

        [Test]
        public void GetLineMaintenance_IncludesTheTerrain_LikeTheMonthlyBill()
        {
            Assert.That(LineMaintenanceOf(0, 0, false), Is.EqualTo(MonthlyCostOfOneLine(0, 0, false)));
            Assert.That(LineMaintenanceOf(0, 3, false), Is.EqualTo(MonthlyCostOfOneLine(0, 3, false)));
            Assert.That(LineMaintenanceOf(0, 0, true), Is.EqualTo(MonthlyCostOfOneLine(0, 0, true)));
            Assert.That(LineMaintenanceOf(0, 3, false), Is.GreaterThan(LineMaintenanceOf(0, 0, false)));
        }

        // The same line as MonthlyCostOfOneLine, but asked before it is bought.
        private static int LineMaintenanceOf(int altA, int altB, bool water)
        {
            var a = new Node(1, "A", 0f, 0f, altitude: altA);
            var b = new Node(2, "B", 10f, 0f, altitude: altB);
            var line = new Line(1, new[] { a, b }, 10, new[] { water });
            var eco = new Economy(new GameState(1000), new Network(new[] { a, b }, new[] { line }),
                new EconomyConfig { LineMaintenancePerUnit = 1f });
            return eco.GetLineMaintenance(line);
        }

        [Test]
        public void Tick_SpanningTwoMonths_ChargesTwice()
        {
            Build(100);
            BuyTwoLinesAndTrains();

            economy.Tick(config.MonthLength * 2.5f);

            Assert.That(charges, Is.EqualTo(new[] { 30, 30 }));
            Assert.That(state.Coins, Is.EqualTo(-60));

            economy.Tick(config.MonthLength * 0.5f);

            Assert.That(charges.Count, Is.EqualTo(3));
        }

        // ---------- Repossession ----------

        [Test]
        public void TwoBadMonths_RepossessNothing()
        {
            Build(100);
            BuyTwoLinesAndTrains();

            EndMonth();
            EndMonth();

            Assert.That(repossessed, Is.Empty);
            Assert.That(economy.GetTrain(1), Is.Not.Null);
            Assert.That(economy.GetTrain(2), Is.Not.Null);
        }

        [Test]
        public void ThirdBadMonth_SellsTheWeakestTrain()
        {
            Build(100);
            BuyTwoLinesAndTrains();
            Train weakest = economy.GetTrain(1);

            DeliverFoodOnLine2(); // line 2 earns, line 1 does not
            EndMonth();
            EndMonth();
            int coinsBefore = state.Coins;
            economy.Tick(config.MonthLength);

            Assert.That(repossessed, Is.EqualTo(new[] { weakest }));
            Assert.That(economy.GetTrain(1), Is.Null);
            Assert.That(economy.GetTrain(2), Is.Not.Null);
            Assert.That(weakest.Line.IsActive, Is.True);
            // Month 3 maintenance (30), then the refund (40 x 0.5).
            Assert.That(state.Coins, Is.EqualTo(coinsBefore - 30 + 20));
            Assert.That(economy.GetMonthlyMaintenance(), Is.EqualTo(25));
        }

        [Test]
        public void AfterRepossession_ANewTrainCanBeBoughtOnceOutOfDebt()
        {
            Build(100);
            BuyTwoLinesAndTrains();
            EndMonth();
            EndMonth();
            EndMonth();
            Assert.That(repossessed.Count, Is.EqualTo(1));
            int lineId = repossessed[0].Line.Id;

            Assert.That(economy.TryBuyTrain(lineId), Is.EqualTo(BuyResult.InDebt));
            state.Earn(1000);

            Assert.That(economy.TryBuyTrain(lineId), Is.EqualTo(BuyResult.Ok));
        }

        [Test]
        public void AGoodMonth_ResetsTheCounter()
        {
            Build(100);
            BuyTwoLinesAndTrains();

            EndMonth();
            EndMonth();
            state.Earn(500);
            EndMonth(); // ends above zero: good
            state.Charge(1000);
            EndMonth();
            EndMonth();

            Assert.That(repossessed, Is.Empty);

            EndMonth();

            Assert.That(repossessed.Count, Is.EqualTo(1));
        }

        [Test]
        public void AProfitableMonthInDebt_IsNotABadMonth()
        {
            Build(100);
            BuyTwoLinesAndTrains();
            state.Charge(1000);

            EndMonth();
            EndMonth();
            DeliverFoodOnLine2();
            DeliverFoodOnLine2();
            DeliverFoodOnLine2();
            EndMonth(); // income above 30: profitable, though still in debt
            EndMonth();

            Assert.That(state.Coins, Is.LessThan(0));
            Assert.That(repossessed, Is.Empty);
        }
    }
}
