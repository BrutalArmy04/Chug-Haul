using System;
using System.Collections.Generic;

namespace ChugHaul.Core
{
    /// <summary>
    /// Charges trains and active lines every month, even into debt. After RepossessAfterMonths
    /// months in debt and at a loss, the train that earned least is sold back.
    /// </summary>
    public class MaintenanceSystem
    {
        private readonly GameState gameState;
        private readonly Network network;
        private readonly Terrain terrain;
        private readonly EconomyConfig config;
        private readonly Dictionary<int, Train> trains; // owned by Economy, keyed by line id

        private readonly Dictionary<Train, int> streakIncome = new Dictionary<Train, int>();
        private float elapsed;
        private int monthIncome;
        private int badMonths;

        /// <summary>Raised at the end of every month with the amount charged.</summary>
        public event Action<int> MaintenanceCharged;

        /// <summary>Raised after a train has been sold off and removed. Its line stays active.</summary>
        public event Action<Train> TrainRepossessed;

        internal MaintenanceSystem(
            GameState gameState,
            Network network,
            Terrain terrain,
            EconomyConfig config,
            Dictionary<int, Train> trains)
        {
            this.gameState = gameState ?? throw new ArgumentNullException(nameof(gameState));
            this.network = network ?? throw new ArgumentNullException(nameof(network));
            this.terrain = terrain ?? throw new ArgumentNullException(nameof(terrain));
            this.config = config ?? throw new ArgumentNullException(nameof(config));
            this.trains = trains ?? throw new ArgumentNullException(nameof(trains));

            if (config.MonthLength <= 0f)
                throw new ArgumentException("MonthLength must be positive.", nameof(config));
        }

        /// <summary>What the next month end will charge with the current trains and lines.</summary>
        public int GetMonthlyMaintenance()
        {
            float total = config.TrainMaintenance * trains.Count;

            foreach (Line line in network.Lines)
            {
                if (line.IsActive)
                    total += (int)Math.Round(LineCost(line)); // rounds per line, not total, to match the buy prompt maintenance display
            }

            return (int)Math.Round(total);
        }

        /// <summary>
        /// What this one line costs a month, terrain included, whether it is bought yet or not
        /// (the buy prompt shows it before buying). Rounded like the monthly bill.
        /// </summary>
        public int GetLineMaintenance(Line line)
        {
            if (line == null) throw new ArgumentNullException(nameof(line));
            return (int)Math.Round(LineCost(line));
        }

        // The one formula for a line's monthly cost, used by both of the above.
        private float LineCost(Line line)
        {
            return config.LineMaintenancePerUnit * line.Length * terrain.CostFactor(line);
        }

        /// <summary>Advances by dt seconds. A large dt ends every month it crosses, in order.</summary>
        public void Tick(float dt)
        {
            if (dt < 0f) throw new ArgumentOutOfRangeException(nameof(dt));
            if (dt == 0f) return;

            elapsed += dt;
            while (elapsed >= config.MonthLength)
            {
                elapsed -= config.MonthLength;
                EndMonth();
            }
        }

        internal void RecordIncome(Train train, int amount)
        {
            monthIncome += amount;
            streakIncome.TryGetValue(train, out int sum);
            streakIncome[train] = sum + amount;
        }

        private void EndMonth()
        {
            int cost = GetMonthlyMaintenance();
            gameState.Charge(cost);
            MaintenanceCharged?.Invoke(cost);

            int profit = monthIncome - cost;
            monthIncome = 0;

            if (gameState.Coins < 0 && profit < 0)
            {
                badMonths++;
            }
            else
            {
                ResetStreak();
                return;
            }

            if (badMonths >= config.RepossessAfterMonths)
            {
                Repossess();
                ResetStreak();
            }
        }

        private void Repossess()
        {
            var lineIds = new List<int>(trains.Keys);
            lineIds.Sort();

            Train weakest = null;
            int lowest = 0;
            foreach (int lineId in lineIds)
            {
                Train train = trains[lineId];
                streakIncome.TryGetValue(train, out int income);
                if (weakest == null || income < lowest)
                {
                    weakest = train;
                    lowest = income;
                }
            }

            if (weakest == null) return;

            trains.Remove(weakest.Line.Id);
            gameState.Earn((int)Math.Round(config.TrainPrice * config.RepossessRefund));
            TrainRepossessed?.Invoke(weakest);
        }

        private void ResetStreak()
        {
            badMonths = 0;
            streakIncome.Clear();
        }
    }
}
