using System;
using System.Collections.Generic;

namespace ChugHaul.Core
{
    public class Economy
    {
        private readonly GameState gameState;
        private readonly Network network;
        private readonly EconomyConfig config;
        private readonly Dictionary<int, Train> trains = new Dictionary<int, Train>();

        public event Action<Line> LineActivated;
        public event Action<Train> TrainBought;
        public event Action<Train> TrainDeparted;
        public event Action<Train, DeliveryResult> TrainArrived;
        public event Action<int> MaintenanceCharged;
        public event Action<Train> TrainRepossessed;
        public event Action<Train, Line> TrainMoved;
        public event Action<Train> AutoRepeatChanged;

        public Economy(GameState gameState, Network network, EconomyConfig config = null)
        {
            this.gameState = gameState
                ?? throw new ArgumentNullException(nameof(gameState));

            this.network = network
                ?? throw new ArgumentNullException(nameof(network));

            this.config = config ?? new EconomyConfig();

            Cargos = new CargoCatalog(this.config.Cargos);
            Demand = new DemandSystem(this.network, this.config);
            Depot = new DepotSystem(this.network, Cargos, this.config);
            Production = new ProductionSystem(this.network, Depot, this.config);
            Factories = new FactorySystem(this.network, Demand, Depot, this.config);
            Growth = new GrowthSystem(this.network, Demand, Cargos, this.config);
            Terrain = new Terrain(this.config);
            Maintenance = new MaintenanceSystem(this.gameState, this.network, Terrain, this.config, trains);

            Maintenance.MaintenanceCharged += amount => MaintenanceCharged?.Invoke(amount);
            Maintenance.TrainRepossessed += train => TrainRepossessed?.Invoke(train);
        }

        public EconomyConfig Config => config;

        /// <summary>Every cargo kind in the game.</summary>
        public CargoCatalog Cargos { get; }

        /// <summary>What each node has in stock for trains to load.</summary>
        public DepotSystem Depot { get; }

        /// <summary>Industries making cargo into their depots.</summary>
        public ProductionSystem Production { get; }

        /// <summary>City factories turning raw material into products.</summary>
        public FactorySystem Factories { get; }

        public GrowthSystem Growth { get; }

        public FirstDeliveries FirstDeliveries { get; } = new FirstDeliveries();

        public Terrain Terrain { get; }

        public MaintenanceSystem Maintenance { get; }

        public int GetMonthlyMaintenance()
        {
            return Maintenance.GetMonthlyMaintenance();
        }

        /// <summary>What this line costs a month, terrain included, whether it is bought yet or not.</summary>
        public int GetLineMaintenance(Line line)
        {
            return Maintenance.GetLineMaintenance(line);
        }

        /// <summary>
        /// How many seconds a trip would take with this load: the momentum model driven along the
        /// real track, with the load's mass and each segment's hills. Changes nothing.
        /// </summary>
        public float EstimateTripTime(Train train, Node destination, Cargo load)
        {
            if (train == null) throw new ArgumentNullException(nameof(train));
            if (destination == null) throw new ArgumentNullException(nameof(destination));

            IReadOnlyList<Segment> path = train.Line.PathBetween(train.CurrentStop, destination);
            float mass = train.MassWith(load);

            float length = 0f;
            foreach (Segment seg in path)
                length += seg.Length;

            var motion = new TrainMotion(length, config);
            int segment = 0;
            float segmentEnd = path.Count > 0 ? path[0].Length : 0f;

            const float step = 0.02f;
            for (int guard = 0; !motion.Arrived && guard < 10_000_000; guard++)
            {
                // The hill factor of the segment the train is on, as TrainView uses it.
                while (segment < path.Count - 1 && motion.Distance >= segmentEnd)
                {
                    segment++;
                    segmentEnd += path[segment].Length;
                }

                Segment on = path[segment];
                motion.Step(step, mass, Terrain.SpeedFactor(on, on.From, mass));
            }

            return motion.Elapsed;
        }

        /// <summary>What a train could load at this node right now.</summary>
        public IReadOnlyList<OfferItem> GetOffer(Node node)
        {
            return Depot.GetOffer(node);
        }

        /// <summary>What cities want and how much room they have left for it.</summary>
        public DemandSystem Demand { get; }

        /// <summary>Advances all time-based systems by dt seconds.</summary>
        public void Tick(float dt)
        {
            Demand.Tick(dt);
            Production.Tick(dt);
            Factories.Tick(dt);
            Maintenance.Tick(dt);
            DispatchAutoTrains();
        }

        private void DispatchAutoTrains()
        {
            var lineIds = new List<int>(trains.Keys);
            lineIds.Sort();

            foreach (int lineId in lineIds)
            {
                if (trains.TryGetValue(lineId, out Train train) && train.AutoRepeat)
                    TryRepeatLastOrder(lineId);
            }
        }

        public int GetLinePrice(Line line)
        {
            if (line == null) throw new ArgumentNullException(nameof(line));

            return (int)Math.Round(line.Cost * config.LinePriceFactor * Terrain.CostFactor(line));
        }

        public BuyResult TryBuyLine(int lineId)
        {
            Line line = network.GetLine(lineId);

            if (line == null)
                throw new ArgumentException(
                    $"Unknown line ID: {lineId}",
                    nameof(lineId)
                );

            if (line.IsActive)
                return BuyResult.AlreadyActive;

            if (gameState.Coins < 0)
                return BuyResult.InDebt;

            int price = GetLinePrice(line);

            if (gameState.Coins < price)
                return BuyResult.NotEnoughCoins;

            // All checks have passed. Now perform the purchase.
            bool spent = gameState.TrySpend(price);

            if (!spent)
                return BuyResult.NotEnoughCoins;

            line.Activate();

            LineActivated?.Invoke(line);

            return BuyResult.Ok;
        }

        /// <summary>The train on this line, or null if none has been bought.</summary>
        public Train GetTrain(int lineId)
        {
            RequireLine(lineId);
            trains.TryGetValue(lineId, out Train train);
            return train;
        }

        public BuyResult TryBuyTrain(int lineId)
        {
            Line line = RequireLine(lineId);

            if (!line.IsActive)
                return BuyResult.LineNotActive;

            if (trains.ContainsKey(lineId))
                return BuyResult.AlreadyHasTrain;

            if (gameState.Coins < 0)
                return BuyResult.InDebt;

            // A train may be bought on debt, but only while the balance is not already negative.
            gameState.Charge(config.TrainPrice);

            var train = new Train(line, config.TrainCapacity, config.LocomotiveMass);
            trains.Add(lineId, train);

            TrainBought?.Invoke(train);

            return BuyResult.Ok;
        }

        public IReadOnlyList<Line> GetMoveTargets(int fromLineId)
        {
            Line from = RequireLine(fromLineId);
            var targets = new List<Line>();

            foreach (Line line in network.Lines)
            {
                if (CheckMove(from, line) == MoveResult.Ok)
                    targets.Add(line);
            }

            return targets.AsReadOnly();
        }

        public MoveResult TryMoveTrain(int fromLineId, int toLineId)
        {
            Line from = RequireLine(fromLineId);
            Line to = RequireLine(toLineId);

            MoveResult result = CheckMove(from, to);
            if (result != MoveResult.Ok)
                return result;

            Train train = trains[fromLineId];
            trains.Remove(fromLineId);
            trains.Add(toLineId, train);
            train.Line = to;
            train.ClearLastOrders();
            bool wasAuto = train.AutoRepeat;
            train.AutoRepeat = false;

            TrainMoved?.Invoke(train, from);
            if (wasAuto)
                AutoRepeatChanged?.Invoke(train);

            return MoveResult.Ok;
        }

        private MoveResult CheckMove(Line from, Line to)
        {
            if (!trains.TryGetValue(from.Id, out Train train))
                return MoveResult.NoTrain;

            if (ReferenceEquals(from, to))
                return MoveResult.SameLine;

            if (train.State != TrainState.AtStop)
                return MoveResult.NotAtStop;

            if (train.Cargo.Count > 0)
                return MoveResult.NotEmpty;

            if (!to.Contains(train.CurrentStop))
                return MoveResult.NotOnTargetLine;

            if (!to.IsActive)
                return MoveResult.TargetNotActive;

            if (trains.ContainsKey(to.Id))
                return MoveResult.TargetHasTrain;

            return MoveResult.Ok;
        }

        /// <summary>
        /// Sends the line's train to a stop on its line, non-stop.
        /// Checks run in order: NoTrain, NotAtStop, NotOnLine, SameStop, OverCapacity, NotInStock.
        /// The load is taken from the depot at the train's current stop. Everything is
        /// checked before anything is taken, so a train is never left half-loaded.
        /// </summary>
        public DispatchResult TryDispatch(int lineId, Node destination, Cargo load = null)
        {
            RequireLine(lineId);

            if (!trains.TryGetValue(lineId, out Train train))
                return DispatchResult.NoTrain;

            if (train.State != TrainState.AtStop)
                return DispatchResult.NotAtStop;

            if (train.Line.IndexOf(destination) < 0)
                return DispatchResult.NotOnLine;

            if (ReferenceEquals(destination, train.CurrentStop))
                return DispatchResult.SameStop;

            Cargo wagons = load ?? Cargo.Empty;

            if (wagons.Count > train.Capacity)
                return DispatchResult.OverCapacity;

            // One item per wagon; the depot sums repeats of the same cargo.
            var items = new List<OfferItem>(wagons.Count);
            foreach (CargoType wagon in wagons)
                items.Add(new OfferItem(wagon, 1));

            if (items.Count > 0 && !Depot.CanTake(train.CurrentStop, items))
                return DispatchResult.NotInStock;

            // Everything is checked. Update the train first, then take from the depot,
            // so DepotChanged listeners see a consistent state.
            train.RecordOrder(train.CurrentStop, new TrainOrder(destination, wagons));
            Dispatch(train, destination, wagons, items);

            return DispatchResult.Ok;
        }

        public DispatchResult TryRepeatLastOrder(int lineId)
        {
            DispatchResult result = CheckRepeat(lineId, out Train train, out TrainOrder order);
            if (result != DispatchResult.Ok)
                return result;

            var items = new List<OfferItem>(order.Load.Count);
            foreach (CargoType wagon in order.Load)
                items.Add(new OfferItem(wagon, 1));

            Dispatch(train, order.Destination, order.Load, items);

            return DispatchResult.Ok;
        }

        public bool SetAutoRepeat(int lineId, bool on)
        {
            RequireLine(lineId);

            if (!trains.TryGetValue(lineId, out Train train))
                return false;

            if (train.AutoRepeat == on)
                return true;

            train.AutoRepeat = on;
            AutoRepeatChanged?.Invoke(train);

            return true;
        }

        public TrainOrder PreviewRepeatOrder(int lineId)
        {
            return CheckRepeat(lineId, out _, out TrainOrder order) == DispatchResult.Ok
                ? order
                : null;
        }

        private DispatchResult CheckRepeat(int lineId, out Train train, out TrainOrder order)
        {
            RequireLine(lineId);
            order = null;

            if (!trains.TryGetValue(lineId, out train))
                return DispatchResult.NoTrain;

            if (train.State != TrainState.AtStop)
                return DispatchResult.NotAtStop;

            TrainOrder lastOrder = train.LastOrder;
            if (lastOrder == null)
                return DispatchResult.NoLastOrder;

            if (train.Line.IndexOf(lastOrder.Destination) < 0)
                return DispatchResult.NotOnLine;

            if (ReferenceEquals(lastOrder.Destination, train.CurrentStop))
                return DispatchResult.SameStop;

            Cargo load = FitLoadToStock(train.CurrentStop, lastOrder.Load);
            if (lastOrder.Load.Count > 0 && load.Count == 0)
                return DispatchResult.NotInStock;

            order = new TrainOrder(lastOrder.Destination, load);
            return DispatchResult.Ok;
        }

        private Cargo FitLoadToStock(Node stop, Cargo savedLoad)
        {
            if (savedLoad.Count == 0)
                return Cargo.Empty;

            var fitted = new List<CargoType>(savedLoad.Count);
            var used = new Dictionary<int, int>();

            foreach (CargoType wagon in savedLoad)
            {
                used.TryGetValue(wagon.Id, out int count);
                if (Depot.Count(stop, wagon) > count)
                {
                    fitted.Add(wagon);
                    used[wagon.Id] = count + 1;
                }
            }

            return new Cargo(fitted);
        }

        private void Dispatch(Train train, Node destination, Cargo wagons, IReadOnlyList<OfferItem> items)
        {
            train.Cargo = wagons;
            train.Destination = destination;
            train.State = TrainState.Travelling;

            if (items.Count > 0)
                Depot.TryTakeMany(train.CurrentStop, items);

            TrainDeparted?.Invoke(train);
        }

        /// <summary>
        /// Called by the View when the train reaches its destination.
        /// Throws if the line has no train or it is not Travelling (a View bug).
        /// </summary>
        public DeliveryResult CompleteTrip(int lineId)
        {
            RequireLine(lineId);

            if (!trains.TryGetValue(lineId, out Train train))
                throw new InvalidOperationException($"Line {lineId} has no train.");

            if (train.State != TrainState.Travelling)
                throw new InvalidOperationException(
                    $"Train on line {lineId} is not travelling.");

            Node destination = train.Destination;
            DeliveryResult result = ComputeDelivery(destination, train.Cargo);

            // Move the train first, so every listener below sees it at its destination.
            train.Cargo = Cargo.Empty;
            train.CurrentStop = destination;
            train.Destination = null;
            train.State = TrainState.AtStop;

            ApplyDelivery(destination, result);

            if (result.Total > 0)
                gameState.Earn(result.Total);

            Maintenance.RecordIncome(train, result.Total);

            if (destination.Kind == NodeKind.City)
            {
                int sold = 0;
                foreach (WagonDelivery wagon in result.Wagons)
                {
                    if (wagon.Outcome == WagonOutcome.Sold) sold++;
                }
                Growth.AddPoints(destination, sold);
            }

            TrainArrived?.Invoke(train, result);

            return result;
        }

        /// <summary>
        /// What delivering this load at this destination would earn, without changing anything.
        /// Returns exactly what CompleteTrip would produce for the same state.
        /// </summary>
        public DeliveryResult PreviewDelivery(Train train, Node destination, Cargo load)
        {
            if (train == null) throw new ArgumentNullException(nameof(train));
            if (destination == null) throw new ArgumentNullException(nameof(destination));

            return ComputeDelivery(destination, load ?? Cargo.Empty);
        }

        /// <summary>
        /// The single place that decides every wagon's outcome. Pure: it reads demand and
        /// depot state, tracks the effect of earlier wagons in local counters, and changes
        /// nothing. Both CompleteTrip and PreviewDelivery use it.
        /// </summary>
        private DeliveryResult ComputeDelivery(Node destination, Cargo load)
        {
            var wagons = new List<WagonDelivery>(load.Count);
            var accepted = new Dictionary<int, int>(); // cargo id -> wagons sold so far
            var stored = new Dictionary<int, int>();   // cargo id -> wagons stored so far
            int otherCargos = CountPresent(destination, load) - 1;
            int firstDeliveryBonus = 0;

            foreach (CargoType cargo in load)
            {
                if (cargo.IsPassengers)
                {
                    // The passengers task fills this in (paid only at their own destination).
                    wagons.Add(new WagonDelivery(cargo, 0, WagonOutcome.Lost, 0));
                    continue;
                }

                accepted.TryGetValue(cargo.Id, out int soldSoFar);
                stored.TryGetValue(cargo.Id, out int storedSoFar);

                if (Demand.Wants(destination, cargo))
                {
                    int free = Demand.FreeSlots(destination, cargo) - soldSoFar;
                    if (free > 0)
                    {
                        float price = ApplyMultipliers(
                            cargo.BaseValue * config.PriceBySlots[free],
                            otherCargos);

                        if (soldSoFar == 0 && !FirstDeliveries.IsUsed(destination, cargo))
                            firstDeliveryBonus += config.FirstDeliveryBonus;

                        wagons.Add(new WagonDelivery(
                            cargo, (int)Math.Round(price), WagonOutcome.Sold, free));
                        accepted[cargo.Id] = soldSoFar + 1;
                        continue;
                    }
                }

                // Not wanted, or no free slots: unpaid. Depot if there is room, else lost.
                if (Depot.Count(destination, cargo) + storedSoFar < config.DepotCapacity)
                {
                    wagons.Add(new WagonDelivery(cargo, 0, WagonOutcome.StoredInDepot, 0));
                    stored[cargo.Id] = storedSoFar + 1;
                }
                else
                {
                    wagons.Add(new WagonDelivery(cargo, 0, WagonOutcome.Lost, 0));
                }
            }

            return new DeliveryResult(wagons, firstDeliveryBonus);
        }

        private int CountPresent(Node destination, Cargo load)
        {
            int present = 0;
            foreach (CargoType wanted in Demand.WantedBy(destination))
            {
                int free = Demand.FreeSlots(destination, wanted);
                if (free < config.DemandSlots || (free > 0 && Carries(load, wanted)))
                    present++;
            }
            return present;
        }

        private static bool Carries(Cargo load, CargoType cargo)
        {
            foreach (CargoType wagon in load)
            {
                if (wagon.Id == cargo.Id) return true;
            }
            return false;
        }

        /// <summary>
        /// The one place to add price multipliers (variety bonus, ...).
        /// Must stay pure: it is also called by PreviewDelivery.
        /// </summary>
        private float ApplyMultipliers(float price, int otherCargos)
        {
            float bonus = Math.Min(config.VarietyBonusMax, otherCargos * config.VarietyBonusPerCargo);
            return (float)(price * (1f + bonus));
        }

        /// <summary>Makes a computed delivery real: fills demand slots and depots.</summary>
        private void ApplyDelivery(Node destination, DeliveryResult result)
        {
            foreach (WagonDelivery wagon in result.Wagons)
            {
                switch (wagon.Outcome)
                {
                    case WagonOutcome.Sold:
                    {
                        int freeBefore = Demand.TryAccept(destination, wagon.Cargo);
                        if (freeBefore != wagon.FreeSlotsBefore)
                            throw new InvalidOperationException(
                                "Delivery computation and demand state disagree.");
                        FirstDeliveries.MarkUsed(destination, wagon.Cargo);
                        break;
                    }
                    case WagonOutcome.StoredInDepot:
                    {
                        if (!Depot.Add(destination, wagon.Cargo))
                            throw new InvalidOperationException(
                                "Delivery computation and depot state disagree.");
                        break;
                    }
                }
            }
        }

        private Line RequireLine(int lineId)
        {
            Line line = network.GetLine(lineId);

            if (line == null)
                throw new ArgumentException(
                    $"Unknown line ID: {lineId}",
                    nameof(lineId)
                );

            return line;
        }
    }
}
