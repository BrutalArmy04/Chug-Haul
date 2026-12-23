using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace ChugHaul.Core.Tests
{
    public class AutoRepeatTests
    {
        private const float Tick = 0.1f;

        private GameState state;
        private EconomyConfig config;
        private Economy economy;
        private Node a;
        private Node b;
        private Node c;
        private Node d;
        private Node mine;
        private CargoType food;
        private CargoType ore;

        [SetUp]
        public void SetUp()
        {
            state = new GameState(1000);
            config = new EconomyConfig { LineMaintenancePerUnit = 1f };
            var catalog = new CargoCatalog(config.Cargos);
            food = catalog.GetByName("Food");
            ore = catalog.GetByName("Ore");

            a = new Node(1, "A", 0f, 0f);
            b = new Node(2, "B", 10f, 0f);
            c = new Node(3, "C", 20f, 0f);
            d = new Node(4, "D", 10f, 10f);
            mine = new Node(5, "Mine", 0f, 10f, produces: new[] { ore }, kind: NodeKind.Industry);

            var network = new Network(
                new[] { a, b, c, d, mine },
                new[]
                {
                    new Line(3, new[] { a, d }, 10),
                    new Line(1, new[] { a, b, c }, 10),
                    new Line(2, new[] { b, d }, 10),
                    new Line(4, new[] { mine, a }, 10)
                });

            economy = new Economy(state, network, config);
        }

        private Train Buy(int lineId)
        {
            Assert.That(economy.TryBuyLine(lineId), Is.EqualTo(BuyResult.Ok));
            Assert.That(economy.TryBuyTrain(lineId), Is.EqualTo(BuyResult.Ok));
            return economy.GetTrain(lineId);
        }

        private void Stock(Node node, CargoType cargo, int count)
        {
            for (int i = 0; i < count; i++)
                Assert.That(economy.Depot.Add(node, cargo), Is.True);
        }

        private void Run(int lineId, Node destination, params CargoType[] wagons)
        {
            Node origin = economy.GetTrain(lineId).CurrentStop;
            foreach (CargoType wagon in wagons)
                Stock(origin, wagon, 1);

            Assert.That(economy.TryDispatch(lineId, destination, new Cargo(wagons)), Is.EqualTo(DispatchResult.Ok));
            economy.CompleteTrip(lineId);
        }

        private Train AutoTrainWithOrder(int lineId, Node away, params CargoType[] wagons)
        {
            Train train = Buy(lineId);
            Node home = train.CurrentStop;
            Run(lineId, away, wagons);
            Run(lineId, home);
            Assert.That(economy.SetAutoRepeat(lineId, true), Is.True);
            return train;
        }

        [Test]
        public void NewTrain_IsNotAuto_AndDoesNotLeaveByItself()
        {
            Train train = Buy(1);
            Run(1, b);
            Run(1, a);

            economy.Tick(Tick);

            Assert.That(train.AutoRepeat, Is.False);
            Assert.That(train.State, Is.EqualTo(TrainState.AtStop));
        }

        [Test]
        public void SetAutoRepeat_RaisesTheEventOnlyOnAChange()
        {
            Train train = Buy(1);
            var seen = new List<bool>();
            economy.AutoRepeatChanged += changed =>
            {
                Assert.That(changed, Is.SameAs(train));
                seen.Add(changed.AutoRepeat);
            };

            Assert.That(economy.SetAutoRepeat(1, false), Is.True);
            Assert.That(economy.SetAutoRepeat(1, true), Is.True);
            Assert.That(economy.SetAutoRepeat(1, true), Is.True);
            Assert.That(economy.SetAutoRepeat(1, false), Is.True);

            Assert.That(seen, Is.EqualTo(new[] { true, false }));
        }

        [Test]
        public void SetAutoRepeat_UnknownLine_Throws()
        {
            Assert.Throws<ArgumentException>(() => economy.SetAutoRepeat(-1, true));
        }

        [Test]
        public void SetAutoRepeat_NoTrain_ReturnsFalse_AndRaisesNothing()
        {
            Assert.That(economy.TryBuyLine(1), Is.EqualTo(BuyResult.Ok));
            int raised = 0;
            economy.AutoRepeatChanged += _ => raised++;

            Assert.That(economy.SetAutoRepeat(1, true), Is.False);
            Assert.That(raised, Is.Zero);

            Assert.That(economy.TryBuyTrain(1), Is.EqualTo(BuyResult.Ok));
            Assert.That(economy.GetTrain(1).AutoRepeat, Is.False);
        }

        [Test]
        public void NoStock_Waits_AndLeavesWhenStockArrives()
        {
            Train train = AutoTrainWithOrder(1, b, food);
            Stock(a, ore, 1);

            economy.Tick(Tick);
            economy.Tick(Tick);
            Assert.That(train.State, Is.EqualTo(TrainState.AtStop));
            Assert.That(train.AutoRepeat, Is.True);

            Stock(a, food, 1);
            economy.Tick(Tick);

            Assert.That(train.State, Is.EqualTo(TrainState.Travelling));
            Assert.That(train.Destination, Is.SameAs(b));
            Assert.That(train.Cargo.Wagons, Is.EqualTo(new[] { food }));
            Assert.That(economy.Depot.Count(a, food), Is.Zero);
            Assert.That(economy.Depot.Count(a, ore), Is.EqualTo(1));
        }

        [Test]
        public void StockProducedInATick_IsLoadedInTheSameTick()
        {
            Train train = AutoTrainWithOrder(4, a, ore);
            Assert.That(economy.Depot.Count(mine, ore), Is.Zero);

            economy.Tick(config.IndustryInterval);

            Assert.That(train.State, Is.EqualTo(TrainState.Travelling));
            Assert.That(train.Cargo.Wagons, Is.EqualTo(new[] { ore }));
        }

        [Test]
        public void PartialStock_Leaves_AndKeepsTheSavedOrder()
        {
            Train train = AutoTrainWithOrder(1, b, food, food, food);
            Stock(a, food, 1);

            economy.Tick(Tick);

            Assert.That(train.State, Is.EqualTo(TrainState.Travelling));
            Assert.That(train.Cargo.Wagons, Is.EqualTo(new[] { food }));
            Assert.That(train.LastOrder.Load.Wagons, Is.EqualTo(new[] { food, food, food }));
        }

        [Test]
        public void OrderSavedEmpty_LeavesEmpty()
        {
            Train train = AutoTrainWithOrder(1, b);
            Stock(a, food, 2);

            economy.Tick(Tick);

            Assert.That(train.State, Is.EqualTo(TrainState.Travelling));
            Assert.That(train.Destination, Is.SameAs(b));
            Assert.That(train.Cargo.Count, Is.Zero);
            Assert.That(economy.Depot.Count(a, food), Is.EqualTo(2));
        }

        [Test]
        public void NoOrderAtAStop_Waits_StaysOn_AndContinuesAfterAManualOrder()
        {
            Train train = Buy(1);
            economy.SetAutoRepeat(1, true);

            economy.Tick(Tick);
            Assert.That(train.State, Is.EqualTo(TrainState.AtStop));
            Assert.That(train.AutoRepeat, Is.True);

            Run(1, b);
            economy.Tick(Tick);
            Assert.That(train.State, Is.EqualTo(TrainState.AtStop));
            Assert.That(train.AutoRepeat, Is.True);

            Run(1, a);
            economy.Tick(Tick);
            Assert.That(train.Destination, Is.SameAs(b));
            economy.CompleteTrip(1);
            economy.Tick(Tick);
            Assert.That(train.Destination, Is.SameAs(a));
        }

        [Test]
        public void ManualOrderWhileOn_IsRecorded_AndRepeated()
        {
            Train train = AutoTrainWithOrder(1, b, food);
            economy.Tick(Tick);
            Assert.That(train.State, Is.EqualTo(TrainState.AtStop));

            Run(1, c, ore);
            Assert.That(train.AutoRepeat, Is.True);
            Run(1, a);

            Stock(a, ore, 1);
            economy.Tick(Tick);

            Assert.That(train.Destination, Is.SameAs(c));
            Assert.That(train.Cargo.Wagons, Is.EqualTo(new[] { ore }));
        }

        [Test]
        public void Move_ClearsOrders_AndTurnsAutoOff_BeforeBothEvents()
        {
            Train train = Buy(1);
            Assert.That(economy.TryBuyLine(2), Is.EqualTo(BuyResult.Ok));
            Run(1, b);
            economy.SetAutoRepeat(1, true);

            var events = new List<string>();
            economy.TrainMoved += (moved, from) =>
                events.Add($"moved {moved.Line.Id} {moved.AutoRepeat} {moved.LastOrder == null}");
            economy.AutoRepeatChanged += changed =>
                events.Add($"auto {changed.Line.Id} {changed.AutoRepeat} {changed.LastOrder == null}");

            Assert.That(economy.TryMoveTrain(1, 2), Is.EqualTo(MoveResult.Ok));

            Assert.That(events, Is.EqualTo(new[] { "moved 2 False True", "auto 2 False True" }));
            economy.Tick(Tick);
            Assert.That(train.State, Is.EqualTo(TrainState.AtStop));

            Assert.That(economy.TryMoveTrain(2, 1), Is.EqualTo(MoveResult.Ok));
            Assert.That(events.Count, Is.EqualTo(3));
        }

        [Test]
        public void RefusedMove_KeepsAutoOn()
        {
            Train train = Buy(1);
            Run(1, b);
            economy.SetAutoRepeat(1, true);

            Assert.That(economy.TryMoveTrain(1, 2), Is.EqualTo(MoveResult.TargetNotActive));
            Assert.That(train.AutoRepeat, Is.True);
        }

        [Test]
        public void RepossessedTrain_DoesNotLeave_AndItsReplacementStartsOff()
        {
            Train original = AutoTrainWithOrder(1, b, food);
            state.Charge(5000);
            for (int month = 0; month < config.RepossessAfterMonths - 1; month++)
                economy.Tick(config.MonthLength);

            Assert.That(economy.GetTrain(1), Is.SameAs(original));
            int departed = 0;
            economy.TrainDeparted += _ => departed++;
            Stock(a, food, 1);
            economy.Tick(config.MonthLength);

            Assert.That(economy.GetTrain(1), Is.Null);
            Assert.That(departed, Is.Zero);
            Assert.That(original.AutoRepeat, Is.True);

            state.Earn(10000);
            Assert.That(economy.TryBuyTrain(1), Is.EqualTo(BuyResult.Ok));
            Assert.That(economy.GetTrain(1).AutoRepeat, Is.False);
        }

        [Test]
        public void SeveralAutoTrains_LeaveInOneTick_InLineIdOrder()
        {
            AutoTrainWithOrder(4, a);
            AutoTrainWithOrder(3, d);
            AutoTrainWithOrder(1, b);
            var departed = new List<int>();
            economy.TrainDeparted += train => departed.Add(train.Line.Id);

            economy.Tick(Tick);

            Assert.That(departed, Is.EqualTo(new[] { 1, 3, 4 }));
        }

        [Test]
        public void SharedStock_GoesToTheLowestLineId_AndTheOtherWaits()
        {
            Train third = AutoTrainWithOrder(3, d, food);
            Train first = AutoTrainWithOrder(1, b, food);
            Stock(a, food, 1);

            economy.Tick(Tick);
            Assert.That(first.State, Is.EqualTo(TrainState.Travelling));
            Assert.That(third.State, Is.EqualTo(TrainState.AtStop));

            Stock(a, food, 1);
            economy.Tick(Tick);
            Assert.That(third.State, Is.EqualTo(TrainState.Travelling));
        }

        [Test]
        public void Departure_IsNeverRaisedInsideCompleteTrip()
        {
            Train train = AutoTrainWithOrder(1, b);
            economy.Tick(Tick);

            bool completing = false;
            int departed = 0;
            economy.TrainDeparted += _ =>
            {
                Assert.That(completing, Is.False);
                departed++;
            };

            for (int trip = 0; trip < 4; trip++)
            {
                completing = true;
                economy.CompleteTrip(1);
                completing = false;
                Assert.That(train.State, Is.EqualTo(TrainState.AtStop));
                Assert.That(departed, Is.EqualTo(trip));

                economy.Tick(Tick);
                Assert.That(departed, Is.EqualTo(trip + 1));
            }
        }

        [Test]
        public void TurnedOffWhileTravelling_ArrivesAndStays()
        {
            Train train = AutoTrainWithOrder(1, b);
            economy.Tick(Tick);
            Assert.That(train.State, Is.EqualTo(TrainState.Travelling));

            economy.SetAutoRepeat(1, false);
            economy.CompleteTrip(1);
            economy.Tick(Tick);

            Assert.That(train.State, Is.EqualTo(TrainState.AtStop));
            Assert.That(train.CurrentStop, Is.SameAs(b));
        }

        [Test]
        public void MomentumTrips_KeepRepeating_FromAFreshStandstill()
        {
            Train train = AutoTrainWithOrder(1, b, ore);
            Stock(a, ore, 3);

            TrainMotion motion = null;
            var masses = new List<int>();
            economy.TrainDeparted += departed =>
            {
                Assert.That(motion, Is.Null);
                float length = departed.Line.DistanceBetween(departed.CurrentStop, departed.Destination);
                motion = new TrainMotion(length, config);
                masses.Add(departed.TotalMass);
            };

            const float frame = 1f / 60f;
            int arrivals = 0;
            for (int i = 0; i < 60 * 300 && arrivals < 6; i++)
            {
                economy.Tick(frame);
                if (motion == null) continue;

                motion.Step(frame, train.TotalMass, 1f);
                if (!motion.Arrived) continue;

                motion = null;
                economy.CompleteTrip(1);
                arrivals++;
            }

            int empty = config.LocomotiveMass;
            int loaded = empty + ore.WagonMass;
            Assert.That(arrivals, Is.EqualTo(6));
            Assert.That(masses, Is.EqualTo(new[] { loaded, empty, loaded, empty, loaded, empty }));
            Assert.That(train.CurrentStop, Is.SameAs(a));
        }
    }
}
