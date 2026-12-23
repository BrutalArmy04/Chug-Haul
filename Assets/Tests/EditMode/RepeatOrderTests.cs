using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace ChugHaul.Core.Tests
{
    public class RepeatOrderTests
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
        private CargoType ore;
        private CargoType grain;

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
            var catalog = new CargoCatalog(config.Cargos);
            food = catalog.GetByName("Food");
            ore = catalog.GetByName("Ore");
            grain = catalog.GetByName("Grain");

            a = new Node(1, "A", 0f, 0f);
            b = new Node(2, "B", 10f, 0f);
            c = new Node(3, "C", 20f, 0f);
            d = new Node(4, "D", 10f, 10f);

            network = new Network(
                new[] { a, b, c, d },
                new[]
                {
                    new Line(1, new[] { a, b, c }, 10),
                    new Line(2, new[] { b, d }, 10)
                });

            economy = new Economy(state, network, config);
        }

        private void BuyLine(int lineId) =>
            Assert.That(economy.TryBuyLine(lineId), Is.EqualTo(BuyResult.Ok));

        private Train BuyTrain(int lineId)
        {
            Assert.That(economy.TryBuyTrain(lineId), Is.EqualTo(BuyResult.Ok));
            return economy.GetTrain(lineId);
        }

        private void Stock(Node node, CargoType cargo, int count)
        {
            for (int i = 0; i < count; i++)
                Assert.That(economy.Depot.Add(node, cargo), Is.True);
        }

        private static Cargo Load(params CargoType[] wagons) => new Cargo(wagons);

        private void Run(int lineId, Node destination, params CargoType[] wagons)
        {
            Node origin = economy.GetTrain(lineId).CurrentStop;
            foreach (CargoType wagon in wagons)
                Assert.That(economy.Depot.Add(origin, wagon), Is.True);

            Assert.That(economy.TryDispatch(lineId, destination, Load(wagons)), Is.EqualTo(DispatchResult.Ok));
            economy.CompleteTrip(lineId);
        }

        [Test]
        public void TrainOrder_NullDestination_Throws_AndNullLoadDefaultsToEmpty()
        {
            Assert.Throws<ArgumentNullException>(() => new TrainOrder(null, Cargo.Empty));

            var order = new TrainOrder(b, null);
            Assert.That(order.Destination, Is.SameAs(b));
            Assert.That(order.Load.Count, Is.EqualTo(0));
        }

        [Test]
        public void NewTrain_HasNoLastOrder_AndRepeatIsRefused()
        {
            BuyLine(1);
            Train train = BuyTrain(1);
            int departed = 0;
            economy.TrainDeparted += _ => departed++;

            Assert.That(train.LastOrder, Is.Null);
            Assert.That(economy.PreviewRepeatOrder(1), Is.Null);
            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.NoLastOrder));
            Assert.That(train.State, Is.EqualTo(TrainState.AtStop));
            Assert.That(departed, Is.EqualTo(0));
        }

        [Test]
        public void RoundTrip_AB_RemembersOneOrderPerStop()
        {
            BuyLine(1);
            Train train = BuyTrain(1);

            Run(1, b, food);
            Assert.That(train.CurrentStop, Is.SameAs(b));
            Assert.That(train.LastOrder, Is.Null);
            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.NoLastOrder));

            Run(1, a, ore);
            Assert.That(train.CurrentStop, Is.SameAs(a));
            Assert.That(train.LastOrder, Is.Not.Null);
            Assert.That(train.LastOrder.Destination, Is.SameAs(b));
            Assert.That(train.LastOrder.Load.Wagons, Is.EqualTo(new[] { food }));

            Stock(a, food, 1);
            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.Ok));
            Assert.That(train.Destination, Is.SameAs(b));
            Assert.That(train.Cargo.Wagons, Is.EqualTo(new[] { food }));
            economy.CompleteTrip(1);

            Assert.That(train.LastOrder, Is.Not.Null);
            Assert.That(train.LastOrder.Destination, Is.SameAs(a));
            Assert.That(train.LastOrder.Load.Wagons, Is.EqualTo(new[] { ore }));

            Stock(b, ore, 1);
            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.Ok));
            Assert.That(train.Destination, Is.SameAs(a));
            Assert.That(train.Cargo.Wagons, Is.EqualTo(new[] { ore }));
            economy.CompleteTrip(1);
            Assert.That(train.CurrentStop, Is.SameAs(a));
        }

        [Test]
        public void ThreeStopLoop_RepeatsEachLeg()
        {
            BuyLine(1);
            Train train = BuyTrain(1);

            Run(1, b, food);
            Run(1, c, ore);
            Run(1, a, grain);

            Stock(a, food, 1);
            Stock(b, ore, 1);
            Stock(c, grain, 1);

            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.Ok));
            Assert.That(train.Destination, Is.SameAs(b));
            Assert.That(train.Cargo.Wagons, Is.EqualTo(new[] { food }));
            economy.CompleteTrip(1);

            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.Ok));
            Assert.That(train.Destination, Is.SameAs(c));
            Assert.That(train.Cargo.Wagons, Is.EqualTo(new[] { ore }));
            economy.CompleteTrip(1);

            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.Ok));
            Assert.That(train.Destination, Is.SameAs(a));
            Assert.That(train.Cargo.Wagons, Is.EqualTo(new[] { grain }));
            economy.CompleteTrip(1);

            Assert.That(train.CurrentStop, Is.SameAs(a));
        }

        [Test]
        public void RefusedDispatch_RecordsNothing()
        {
            BuyLine(1);
            Train train = BuyTrain(1);

            Assert.That(economy.TryDispatch(1, d), Is.EqualTo(DispatchResult.NotOnLine));
            Assert.That(economy.TryDispatch(1, a), Is.EqualTo(DispatchResult.SameStop));
            Assert.That(economy.TryDispatch(1, b, Load(food, food, food, food, food)), Is.EqualTo(DispatchResult.OverCapacity));
            Assert.That(economy.TryDispatch(1, b, Load(food)), Is.EqualTo(DispatchResult.NotInStock));
            Assert.That(train.LastOrder, Is.Null);

            Run(1, b, food);
            Run(1, a);
            TrainOrder savedAtA = train.LastOrder;

            Assert.That(economy.TryDispatch(1, d), Is.EqualTo(DispatchResult.NotOnLine));
            Assert.That(economy.TryDispatch(1, a), Is.EqualTo(DispatchResult.SameStop));
            Assert.That(economy.TryDispatch(1, c, Load(ore)), Is.EqualTo(DispatchResult.NotInStock));
            Assert.That(economy.TryDispatch(1, c, Load(food, food, food, food, food)), Is.EqualTo(DispatchResult.OverCapacity));

            Assert.That(train.LastOrder, Is.SameAs(savedAtA));
            Assert.That(train.LastOrder.Destination, Is.SameAs(b));
            Assert.That(train.LastOrder.Load.Wagons, Is.EqualTo(new[] { food }));
        }

        [Test]
        public void ManualDispatch_OverwritesOnlyCurrentStopsOrder()
        {
            BuyLine(1);
            Train train = BuyTrain(1);

            Run(1, b, food);
            Run(1, c, ore);
            Run(1, a);

            Run(1, b, grain);

            Assert.That(train.CurrentStop, Is.SameAs(b));
            Assert.That(train.LastOrder.Destination, Is.SameAs(c));
            Assert.That(train.LastOrder.Load.Wagons, Is.EqualTo(new[] { ore }));

            Stock(b, ore, 1);
            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.Ok));
            economy.CompleteTrip(1);
            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.Ok));
            economy.CompleteTrip(1);

            Assert.That(train.CurrentStop, Is.SameAs(a));
            Assert.That(train.LastOrder.Destination, Is.SameAs(b));
            Assert.That(train.LastOrder.Load.Wagons, Is.EqualTo(new[] { grain }));
        }

        [Test]
        public void Repeat_FullStock_LoadsAllWagonsInOrder()
        {
            BuyLine(1);
            Train train = BuyTrain(1);

            Run(1, b, food, ore, food);
            Run(1, a);

            Stock(a, food, 3);
            Stock(a, ore, 2);

            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.Ok));
            Assert.That(train.Destination, Is.SameAs(b));
            Assert.That(train.Cargo.Wagons, Is.EqualTo(new[] { food, ore, food }));
            Assert.That(economy.Depot.Count(a, food), Is.EqualTo(1));
            Assert.That(economy.Depot.Count(a, ore), Is.EqualTo(1));
        }

        [Test]
        public void Repeat_PartialStock_LoadsWhatFits_AndLeavesSavedOrderUnchanged()
        {
            BuyLine(1);
            Train train = BuyTrain(1);

            Run(1, b, food, food, food);
            Run(1, a);

            Stock(a, food, 2);
            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.Ok));
            Assert.That(train.Cargo.Wagons, Is.EqualTo(new[] { food, food }));
            Assert.That(economy.Depot.Count(a, food), Is.EqualTo(0));
            Assert.That(train.LastOrder.Load.Wagons, Is.EqualTo(new[] { food, food, food }));

            economy.CompleteTrip(1);
            Run(1, a);

            Stock(a, food, 3);
            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.Ok));
            Assert.That(train.Cargo.Wagons, Is.EqualTo(new[] { food, food, food }));
            Assert.That(economy.Depot.Count(a, food), Is.EqualTo(0));
        }

        [Test]
        public void Repeat_MixedPartialStock_PreservesOriginalWagonOrder()
        {
            BuyLine(1);
            Train train = BuyTrain(1);

            Run(1, b, ore, food, ore, grain);
            Run(1, a);

            Stock(a, ore, 1);
            Stock(a, food, 1);
            Stock(a, grain, 1);

            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.Ok));
            Assert.That(train.Cargo.Wagons, Is.EqualTo(new[] { ore, food, grain }));
            Assert.That(economy.Depot.Count(a, ore), Is.EqualTo(0));
            Assert.That(economy.Depot.Count(a, food), Is.EqualTo(0));
            Assert.That(economy.Depot.Count(a, grain), Is.EqualTo(0));
            Assert.That(train.LastOrder.Load.Wagons, Is.EqualTo(new[] { ore, food, ore, grain }));
        }

        [Test]
        public void Repeat_ZeroMatchingStock_RefusesWithNotInStock()
        {
            BuyLine(1);
            Train train = BuyTrain(1);

            Run(1, b, food, ore);
            Run(1, a);

            Stock(a, grain, 2);
            int departed = 0;
            economy.TrainDeparted += _ => departed++;

            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.NotInStock));
            Assert.That(train.State, Is.EqualTo(TrainState.AtStop));
            Assert.That(train.Cargo.Count, Is.EqualTo(0));
            Assert.That(economy.Depot.Count(a, grain), Is.EqualTo(2));
            Assert.That(departed, Is.EqualTo(0));
        }

        [Test]
        public void Repeat_OrderSavedEmpty_DispatchesEmptyEvenWithStockPresent()
        {
            BuyLine(1);
            Train train = BuyTrain(1);

            Run(1, b);
            Run(1, a);

            Stock(a, food, 3);
            Stock(a, ore, 2);

            TrainOrder preview = economy.PreviewRepeatOrder(1);
            Assert.That(preview, Is.Not.Null);
            Assert.That(preview.Destination, Is.SameAs(b));
            Assert.That(preview.Load.Count, Is.EqualTo(0));

            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.Ok));
            Assert.That(train.Destination, Is.SameAs(b));
            Assert.That(train.Cargo.Count, Is.EqualTo(0));
            Assert.That(economy.Depot.Count(a, food), Is.EqualTo(3));
            Assert.That(economy.Depot.Count(a, ore), Is.EqualTo(2));
        }

        [Test]
        public void Repeat_WhileTravelling_ReturnsNotAtStop()
        {
            BuyLine(1);
            BuyTrain(1);
            Assert.That(economy.TryDispatch(1, b), Is.EqualTo(DispatchResult.Ok));

            Assert.That(economy.PreviewRepeatOrder(1), Is.Null);
            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.NotAtStop));
        }

        [Test]
        public void Repeat_NoTrain_ReturnsNoTrain()
        {
            BuyLine(1);

            Assert.That(economy.PreviewRepeatOrder(1), Is.Null);
            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.NoTrain));
        }

        [Test]
        public void RepeatAndPreview_UnknownLine_Throw()
        {
            Assert.Throws<ArgumentException>(() => economy.TryRepeatLastOrder(-1));
            Assert.Throws<ArgumentException>(() => economy.PreviewRepeatOrder(-1));
        }

        [Test]
        public void MoveTrain_ClearsOrdersBeforeRaisingTrainMoved()
        {
            BuyLine(1);
            BuyLine(2);
            Train train = BuyTrain(1);

            Run(1, b, food);
            Run(1, a, ore);
            Run(1, b);
            Assert.That(train.LastOrder, Is.Not.Null);

            bool clearedInListener = false;
            economy.TrainMoved += (moved, from) =>
                clearedInListener = moved.LastOrder == null
                    && economy.PreviewRepeatOrder(2) == null;

            Assert.That(economy.TryMoveTrain(1, 2), Is.EqualTo(MoveResult.Ok));
            Assert.That(clearedInListener, Is.True);
            Assert.That(train.LastOrder, Is.Null);
            Assert.That(economy.TryRepeatLastOrder(2), Is.EqualTo(DispatchResult.NoLastOrder));

            Assert.That(economy.TryMoveTrain(2, 1), Is.EqualTo(MoveResult.Ok));
            Run(1, a);
            Assert.That(train.LastOrder, Is.Null);
            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.NoLastOrder));
        }

        [Test]
        public void RefusedMove_DoesNotClearSavedOrders()
        {
            BuyLine(1);
            Train train = BuyTrain(1);

            Run(1, b);
            Run(1, a);
            Run(1, b);

            Assert.That(economy.TryMoveTrain(1, 2), Is.EqualTo(MoveResult.TargetNotActive));
            Assert.That(train.LastOrder, Is.Not.Null);
            Assert.That(train.LastOrder.Destination, Is.SameAs(a));
        }

        [Test]
        public void AfterRepossession_NewTrainStartsWithNoOrders()
        {
            BuyLine(1);
            Train original = BuyTrain(1);

            Run(1, b);
            Run(1, a);
            Assert.That(original.LastOrder, Is.Not.Null);

            state.Charge(5000);
            for (int month = 0; month < config.RepossessAfterMonths; month++)
                economy.Tick(config.MonthLength);

            Assert.That(economy.GetTrain(1), Is.Null);

            state.Earn(10000);
            Train replacement = BuyTrain(1);

            Assert.That(replacement, Is.Not.SameAs(original));
            Assert.That(replacement.LastOrder, Is.Null);
            Assert.That(economy.PreviewRepeatOrder(1), Is.Null);
            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.NoLastOrder));
        }

        [Test]
        public void PreviewRepeatOrder_MatchesRepeat_ChangesNothing_AndIsNullIffRefused()
        {
            BuyLine(1);
            Assert.That(economy.PreviewRepeatOrder(1), Is.Null);
            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.NoTrain));

            Train train = BuyTrain(1);
            Assert.That(economy.PreviewRepeatOrder(1), Is.Null);
            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.NoLastOrder));

            Run(1, b, ore, food, ore);
            Run(1, a);

            Assert.That(economy.PreviewRepeatOrder(1), Is.Null);
            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.NotInStock));

            Stock(a, ore, 1);
            Stock(a, food, 1);
            int departed = 0;
            int depotEvents = 0;
            economy.TrainDeparted += _ => departed++;
            economy.Depot.DepotChanged += (_, _, _) => depotEvents++;

            TrainOrder preview = economy.PreviewRepeatOrder(1);

            Assert.That(preview, Is.Not.Null);
            Assert.That(preview.Destination, Is.SameAs(b));
            Assert.That(preview.Load.Wagons, Is.EqualTo(new[] { ore, food }));
            Assert.That(train.State, Is.EqualTo(TrainState.AtStop));
            Assert.That(train.Cargo.Count, Is.EqualTo(0));
            Assert.That(economy.Depot.Count(a, ore), Is.EqualTo(1));
            Assert.That(economy.Depot.Count(a, food), Is.EqualTo(1));
            Assert.That(departed, Is.EqualTo(0));
            Assert.That(depotEvents, Is.EqualTo(0));

            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.Ok));
            Assert.That(train.Destination, Is.SameAs(preview.Destination));
            Assert.That(train.Cargo.Wagons, Is.EqualTo(preview.Load.Wagons));

            Assert.That(economy.PreviewRepeatOrder(1), Is.Null);
            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.NotAtStop));
        }

        [Test]
        public void Listeners_SeeConsistentTrainAndDepotState()
        {
            BuyLine(1);
            Train train = BuyTrain(1);
            Stock(a, food, 2);
            Stock(a, ore, 1);

            var manualDepotSnapshots = new List<(TrainState state, Node dest, int cargoCount, Node orderDest, int orderCount, int foodLeft, int oreLeft)>();
            var manualDepartedSnapshots = new List<(TrainState state, Node dest, int cargoCount, Node orderDest, int orderCount, int foodLeft, int oreLeft)>();

            Action<Node, CargoType, int> onManualDepot = (node, cargo, count) =>
                manualDepotSnapshots.Add((
                    train.State,
                    train.Destination,
                    train.Cargo.Count,
                    train.LastOrder?.Destination,
                    train.LastOrder?.Load.Count ?? -1,
                    economy.Depot.Count(a, food),
                    economy.Depot.Count(a, ore)));

            Action<Train> onManualDeparted = t =>
                manualDepartedSnapshots.Add((
                    t.State,
                    t.Destination,
                    t.Cargo.Count,
                    t.LastOrder?.Destination,
                    t.LastOrder?.Load.Count ?? -1,
                    economy.Depot.Count(a, food),
                    economy.Depot.Count(a, ore)));

            economy.Depot.DepotChanged += onManualDepot;
            economy.TrainDeparted += onManualDeparted;

            Assert.That(economy.TryDispatch(1, b, Load(food, ore, food)), Is.EqualTo(DispatchResult.Ok));

            economy.Depot.DepotChanged -= onManualDepot;
            economy.TrainDeparted -= onManualDeparted;

            Assert.That(manualDepotSnapshots.Count, Is.EqualTo(2));
            foreach (var snap in manualDepotSnapshots.Concat(manualDepartedSnapshots))
            {
                Assert.That(snap.state, Is.EqualTo(TrainState.Travelling));
                Assert.That(snap.dest, Is.SameAs(b));
                Assert.That(snap.cargoCount, Is.EqualTo(3));
                Assert.That(snap.orderDest, Is.SameAs(b));
                Assert.That(snap.orderCount, Is.EqualTo(3));
                Assert.That(snap.foodLeft, Is.EqualTo(0));
                Assert.That(snap.oreLeft, Is.EqualTo(0));
            }
            Assert.That(manualDepartedSnapshots.Count, Is.EqualTo(1));

            economy.CompleteTrip(1);
            Run(1, a);

            Stock(a, food, 1);

            var repeatDepotSnapshots = new List<(TrainState state, Node dest, int cargoCount, int orderCount, int foodLeft)>();
            var repeatDepartedSnapshots = new List<(TrainState state, Node dest, int cargoCount, int orderCount, int foodLeft)>();

            economy.Depot.DepotChanged += (node, cargo, count) =>
                repeatDepotSnapshots.Add((
                    train.State,
                    train.Destination,
                    train.Cargo.Count,
                    train.LastOrder?.Load.Count ?? -1,
                    economy.Depot.Count(a, food)));

            economy.TrainDeparted += t =>
                repeatDepartedSnapshots.Add((
                    t.State,
                    t.Destination,
                    t.Cargo.Count,
                    t.LastOrder?.Load.Count ?? -1,
                    economy.Depot.Count(a, food)));

            Assert.That(economy.TryRepeatLastOrder(1), Is.EqualTo(DispatchResult.Ok));

            Assert.That(repeatDepotSnapshots.Count, Is.EqualTo(1));
            Assert.That(repeatDepartedSnapshots.Count, Is.EqualTo(1));
            foreach (var snap in repeatDepotSnapshots.Concat(repeatDepartedSnapshots))
            {
                Assert.That(snap.state, Is.EqualTo(TrainState.Travelling));
                Assert.That(snap.dest, Is.SameAs(b));
                Assert.That(snap.cargoCount, Is.EqualTo(1));
                Assert.That(snap.orderCount, Is.EqualTo(3));
                Assert.That(snap.foodLeft, Is.EqualTo(0));
            }
        }
    }
}
