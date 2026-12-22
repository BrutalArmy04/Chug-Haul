using System;

namespace ChugHaul.Core
{
    public sealed class TrainOrder
    {
        public Node Destination { get; }
        public Cargo Load { get; }

        public TrainOrder(Node destination, Cargo load = null)
        {
            Destination = destination ?? throw new ArgumentNullException(nameof(destination));
            Load = load ?? Cargo.Empty;
        }
    }
}
