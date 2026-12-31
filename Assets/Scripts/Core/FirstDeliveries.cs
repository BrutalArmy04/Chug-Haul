using System;
using System.Collections.Generic;

namespace ChugHaul.Core
{
    public class FirstDeliveries
    {
        private readonly HashSet<(int nodeId, int cargoId)> used = new HashSet<(int nodeId, int cargoId)>();

        public bool IsUsed(Node node, CargoType cargo)
        {
            if (node == null) throw new ArgumentNullException(nameof(node));
            if (cargo == null) throw new ArgumentNullException(nameof(cargo));

            return used.Contains((node.Id, cargo.Id));
        }

        internal void MarkUsed(Node node, CargoType cargo)
        {
            if (node == null) throw new ArgumentNullException(nameof(node));
            if (cargo == null) throw new ArgumentNullException(nameof(cargo));

            used.Add((node.Id, cargo.Id));
        }
    }
}
