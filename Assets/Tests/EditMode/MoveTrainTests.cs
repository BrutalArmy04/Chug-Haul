using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace ChugHaul.Core.Tests
{
    public class MoveTrainTests
    {
        private GameState state;
        private EconomyConfig config;
        private Network network;
        private Economy economy;
        private Node a;
        private Node b;
        private Node c;
        private Node d;
        private CargoType food;
        private List<(Train train, Line from)> moves;

        [SetUp]
        public void SetUp()
        {
            state = new GameState(1000);
            config = new EconomyConfig
            {
                MonthLength = 60f,
                TrainPrice = 40,
                TrainMaintenance = 50,
                LineMaintenancePerUnit = 1f,
                RepossessAfterMonths = 3
            };
            food = new CargoCatalog(config.Cargos).GetByName("Food");

            a = new Node(1, "A", 0f, 0f);
            b = new Node(2, "B", 10f, 0f, demands: new[] { food });
            c = new Node(3, "C", 20f, 0f, demands: new[] { food });
            d = new Node(4, "D", 20f, 10f, demands: new[] { food });

            network = new Network(
                new[] { a, b, c, d },
                new[]
                {
                    new Line(1, new[] { a, b }, 10),
                    new Line(2, new[] { b, c }, 10),
                    new Line(3, new[] { c, d }, 10),
                    new Line(4, new[] { b, d }, 10)
                });

            economy = new Economy(state, network, config);
            moves = new List<(Train, Line)>();
            economy.TrainMoved += (train, from) => moves.Add((train, from));
        }

        private void BuyLine(int lineId) =>
            Assert.That(economy.TryBuyLine(lineId), Is.EqualTo(BuyResult.Ok));

        private Train BuyTrain(int lineId)
        {
            Assert.That(economy.TryBuyTrain(lineId), Is.EqualTo(BuyResult.Ok));
            return economy.GetTrain(lineId);
        }

        private int Run(int lineId, Node destination, int wagons = 0)
        {
            Node from = economy.GetTrain(lineId).CurrentStop;
            for (int i = 0; i < wagons; i++)
                Assert.That(economy.Depot.Add(from, food), Is.True);

            var load = new Cargo(Enumerable.Repeat(food, wagons).ToArray());
            Assert.That(economy.TryDispatch(lineId, destination, load), Is.EqualTo(DispatchResult.Ok));
            return economy.CompleteTrip(lineId).Total;
        }

        private Train TrainOnLine1AtB()
        {
            BuyLine(1);
            Train train = BuyTrain(1);
            Run(1, b);
            return train;
        }

        private void AssertRefused(int fromLineId, int toLineId, MoveResult expected)
        {
            Train source = economy.GetTrain(fromLineId);
            Train target = economy.GetTrain(toLineId);
            Line sourceLine = source?.Line;
            int coins = state.Coins;

            Assert.That(economy.TryMoveTrain(fromLineId, toLineId), Is.EqualTo(expected));

            Assert.That(economy.GetTrain(fromLineId), Is.SameAs(source));
            Assert.That(economy.GetTrain(toLineId), Is.SameAs(target));
            Assert.That(source?.Line, Is.SameAs(sourceLine));
            Assert.That(state.Coins, Is.EqualTo(coins));
            Assert.That(moves, Is.Empty);
        }

        // ---------- Refusals ----------

        [Test]
        public void TryMoveTrain_NoTrain_IsRefused()
        {
            BuyLine(1);
            BuyLine(2);

            AssertRefused(1, 2, MoveResult.NoTrain);
        }

        [Test]
        public void TryMoveTrain_SameLine_IsRefused()
        {
            TrainOnLine1AtB();

            AssertRefused(1, 1, MoveResult.SameLine);
        }

        [Test]
        public void TryMoveTrain_WhileTravelling_IsRefused()
        {
            TrainOnLine1AtB();
            BuyLine(2);
            Assert.That(economy.TryDispatch(1, a), Is.EqualTo(DispatchResult.Ok));

            AssertRefused(1, 2, MoveResult.NotAtStop);
        }

        [Test]
        public void TryMoveTrain_WithCargo_IsRefused()
        {
            Train train = TrainOnLine1AtB();
            BuyLine(2);
            typeof(Train).GetProperty(nameof(Train.Cargo)).SetValue(train, new Cargo(new[] { food }));

            AssertRefused(1, 2, MoveResult.NotEmpty);
        }

        [Test]
        public void TryMoveTrain_StopNotShared_IsRefused()
        {
            TrainOnLine1AtB();
            BuyLine(3);

            AssertRefused(1, 3, MoveResult.NotOnTargetLine);
        }

        [Test]
        public void TryMoveTrain_TargetNotBought_IsRefused()
        {
            TrainOnLine1AtB();

            AssertRefused(1, 2, MoveResult.TargetNotActive);
        }

        [Test]
        public void TryMoveTrain_TargetHasTrain_IsRefused()
        {
            TrainOnLine1AtB();
            BuyLine(2);
            BuyTrain(2);

            AssertRefused(1, 2, MoveResult.TargetHasTrain);
        }

        [Test]
        public void TryMoveTrain_UnknownLine_Throws()
        {
            TrainOnLine1AtB();

            Assert.Throws<ArgumentException>(() => economy.TryMoveTrain(-1, 1));
            Assert.Throws<ArgumentException>(() => economy.TryMoveTrain(1, -1));
        }

        // ---------- Moving ----------

        [Test]
        public void TryMoveTrain_Ok_MovesTheTrainAndRaisesTrainMovedOnce()
        {
            Train train = TrainOnLine1AtB();
            BuyLine(2);
            int coins = state.Coins;
            bool consistentInEvent = false;
            economy.TrainMoved += (moved, from) =>
                consistentInEvent = economy.GetTrain(1) == null
                    && economy.GetTrain(2) == moved
                    && moved.Line.Id == 2;

            Assert.That(economy.TryMoveTrain(1, 2), Is.EqualTo(MoveResult.Ok));

            Assert.That(economy.GetTrain(1), Is.Null);
            Assert.That(economy.GetTrain(2), Is.SameAs(train));
            Assert.That(train.Line, Is.SameAs(network.GetLine(2)));
            Assert.That(train.CurrentStop, Is.SameAs(b));
            Assert.That(train.State, Is.EqualTo(TrainState.AtStop));
            Assert.That(network.GetLine(1).IsActive, Is.True);
            Assert.That(state.Coins, Is.EqualTo(coins));
            Assert.That(moves, Is.EqualTo(new[] { (train, network.GetLine(1)) }));
            Assert.That(consistentInEvent, Is.True);
        }

        [Test]
        public void AfterMove_OldLineCanBuyATrain_TargetCannot()
        {
            Train moved = TrainOnLine1AtB();
            BuyLine(2);
            economy.TryMoveTrain(1, 2);

            Assert.That(economy.TryBuyTrain(2), Is.EqualTo(BuyResult.AlreadyHasTrain));
            Assert.That(economy.TryBuyTrain(1), Is.EqualTo(BuyResult.Ok));
            Assert.That(economy.GetTrain(1), Is.Not.SameAs(moved));
            Assert.That(economy.GetTrain(2), Is.SameAs(moved));
        }

        [Test]
        public void AfterMove_DispatchUsesTheNewLinesStops()
        {
            Train train = TrainOnLine1AtB();
            BuyLine(2);
            economy.TryMoveTrain(1, 2);

            Assert.That(economy.TryDispatch(2, a), Is.EqualTo(DispatchResult.NotOnLine));
            Assert.That(economy.TryDispatch(2, c), Is.EqualTo(DispatchResult.Ok));
            economy.CompleteTrip(2);
            Assert.That(train.CurrentStop, Is.SameAs(c));
        }

        [Test]
        public void GetMoveTargets_ListsOnlyLinesTheTrainCanMoveTo()
        {
            TrainOnLine1AtB();
            BuyLine(2);
            BuyLine(3);
            Assert.That(economy.GetMoveTargets(1), Is.EqualTo(new[] { network.GetLine(2) }));

            BuyLine(4);
            BuyTrain(2);
            Assert.That(economy.GetMoveTargets(1), Is.EqualTo(new[] { network.GetLine(4) }));
            Assert.That(economy.GetMoveTargets(3), Is.Empty);

            economy.TryDispatch(1, a);
            Assert.That(economy.GetMoveTargets(1), Is.Empty);
        }

        // ---------- Maintenance ----------

        [Test]
        public void Move_DoesNotChangeTheMonthlyCost()
        {
            TrainOnLine1AtB();
            BuyLine(2);
            int before = economy.GetMonthlyMaintenance();

            economy.TryMoveTrain(1, 2);

            Assert.That(before, Is.EqualTo(70));
            Assert.That(economy.GetMonthlyMaintenance(), Is.EqualTo(before));
        }

        [Test]
        public void IncomeBeforeAndAfterMove_CountsForTheSameTrain()
        {
            BuyLine(1);
            BuyLine(2);
            BuyLine(3);
            Train moved = BuyTrain(1);
            Train other = BuyTrain(3);
            var sold = new List<Train>();
            economy.TrainRepossessed += sold.Add;
            state.Charge(5000);

            int before = Run(1, b, wagons: 1);
            Assert.That(economy.TryMoveTrain(1, 2), Is.EqualTo(MoveResult.Ok));
            int after = Run(2, c, wagons: 1);
            int others = Run(3, d, wagons: 2);

            Assert.That(others, Is.GreaterThan(before).And.GreaterThan(after));
            Assert.That(others, Is.LessThan(before + after));

            for (int month = 0; month < 3; month++)
                economy.Tick(config.MonthLength);

            Assert.That(sold, Is.EqualTo(new[] { other }));
            Assert.That(economy.GetTrain(2), Is.SameAs(moved));
        }

        [Test]
        public void AutoSaleOfAMovedTrain_RemovesItFromItsNewLine()
        {
            Train moved = TrainOnLine1AtB();
            BuyLine(2);
            BuyLine(3);
            Train other = BuyTrain(3);
            var sold = new List<Train>();
            economy.TrainRepossessed += sold.Add;
            economy.TryMoveTrain(1, 2);
            state.Charge(5000);
            Run(3, d, wagons: 1);

            for (int month = 0; month < 3; month++)
                economy.Tick(config.MonthLength);

            Assert.That(sold, Is.EqualTo(new[] { moved }));
            Assert.That(economy.GetTrain(1), Is.Null);
            Assert.That(economy.GetTrain(2), Is.Null);
            Assert.That(economy.GetTrain(3), Is.SameAs(other));
        }
    }
}
