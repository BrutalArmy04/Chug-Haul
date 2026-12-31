using System.Collections.Generic;

namespace ChugHaul.Core
{
    /// <summary>What a train's load earns on arrival, wagon by wagon. Immutable.</summary>
    public sealed class DeliveryResult
    {
        /// <summary>One entry per wagon, in load order.</summary>
        public IReadOnlyList<WagonDelivery> Wagons { get; }

        /// <summary>Sum of all wagon coins, plus FirstDeliveryBonus.</summary>
        public int Total { get; }

        public int FirstDeliveryBonus { get; }

        internal DeliveryResult(List<WagonDelivery> wagons, int firstDeliveryBonus)
        {
            Wagons = wagons.AsReadOnly();
            FirstDeliveryBonus = firstDeliveryBonus;

            int total = firstDeliveryBonus;
            foreach (WagonDelivery wagon in wagons)
                total += wagon.Coins;
            Total = total;
        }
    }
}
