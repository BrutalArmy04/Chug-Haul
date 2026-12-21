using System.Collections.Generic;

namespace ChugHaul.Core
{
    public class Train
    {
        private readonly int locomotiveMass;
        private readonly Dictionary<Node, TrainOrder> lastOrders = new Dictionary<Node, TrainOrder>();

        public Line Line { get; internal set; }

        /// <summary>Where the train is, or last was. Updated on arrival.</summary>
        public Node CurrentStop { get; internal set; }

        /// <summary>Target of the current trip. Null while AtStop.</summary>
        public Node Destination { get; internal set; }

        public TrainState State { get; internal set; }

        public Cargo Cargo { get; internal set; }

        public int Capacity { get; }

        public bool AutoRepeat { get; internal set; }

        public TrainOrder LastOrder =>
            CurrentStop != null && lastOrders.TryGetValue(CurrentStop, out TrainOrder order)
                ? order
                : null;

        /// <summary>Locomotive mass plus the mass of every wagon currently loaded.</summary>
        public int TotalMass => MassWith(Cargo);

        /// <summary>
        /// What the train would weigh with this load on board: locomotive plus every wagon.
        /// For a load not loaded yet (the station panel shows it while the player picks wagons).
        /// </summary>
        public int MassWith(Cargo load)
        {
            int mass = locomotiveMass;
            foreach (CargoType wagon in load ?? Cargo.Empty)
                mass += wagon.WagonMass;
            return mass;
        }

        internal Train(Line line, int capacity, int locomotiveMass)
        {
            Line = line;
            Capacity = capacity;
            this.locomotiveMass = locomotiveMass;
            CurrentStop = line.Stops[0];
            Destination = null;
            State = TrainState.AtStop;
            Cargo = new Cargo();
        }

        internal void RecordOrder(Node origin, TrainOrder order)
        {
            lastOrders[origin] = order;
        }

        internal void ClearLastOrders()
        {
            lastOrders.Clear();
        }
    }
}
