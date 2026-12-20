using ChugHaul.Core;
using System;
using System.Collections.Generic;

namespace ChugHaul.Core.Tests
{
    internal class OpeningBot
    {
        private const float TickLength = 0.1f;
        private const int WaitTicks = 30;

        private static readonly int[] BuyOrder = { 6, 4, 3, 7, 5 };

        private readonly EconomyConfig config;
        private readonly GameState state;
        private readonly Network network;
        private readonly Economy economy;
        private readonly Dictionary<int, int> waitedTicks = new Dictionary<int, int>();
        private readonly Dictionary<int, int> tripTicksLeft = new Dictionary<int, int>();
        private readonly Dictionary<int, float> boughtAt = new Dictionary<int, float>();
        private int nextToBuy;
        private int ticks;

        public OpeningBot(EconomyConfig config)
        {
            this.config = config;
            state = new GameState(config.StartingCoins);
            network = TestMap.Create();
            economy = new Economy(state, network, config);
            economy.TrainRepossessed += train => Repossessions++;
        }

        public int Coins => state.Coins;

        public int Repossessions { get; private set; }

        public float? BoughtAt(int lineId)
        {
            return boughtAt.TryGetValue(lineId, out float time) ? time : (float?)null;
        }

        public void IdleUntil(float seconds) => Advance(seconds, false);

        public void PlayUntil(float seconds) => Advance(seconds, true);

        private void Advance(float seconds, bool play)
        {
            int end = (int)Math.Round(seconds / TickLength);
            while (ticks < end)
            {
                economy.Tick(TickLength);
                ticks++;
                if (!play) continue;

                BuyLines();
                foreach (Line line in network.Lines)
                {
                    Train train = economy.GetTrain(line.Id);
                    if (train != null) RunTrain(line, train);
                }
            }
        }

        private void BuyLines()
        {
            while (nextToBuy < BuyOrder.Length)
            {
                int lineId = BuyOrder[nextToBuy];
                if (state.Coins < economy.GetLinePrice(network.GetLine(lineId))) return;

                Require(economy.TryBuyLine(lineId) == BuyResult.Ok);
                Require(economy.TryBuyTrain(lineId) == BuyResult.Ok);
                boughtAt[lineId] = ticks * TickLength;
                waitedTicks[lineId] = 0;
                nextToBuy++;
            }
        }

        private void RunTrain(Line line, Train train)
        {
            if (train.State == TrainState.Travelling)
            {
                tripTicksLeft[line.Id]--;
                if (tripTicksLeft[line.Id] > 0) return;

                economy.CompleteTrip(line.Id);
                waitedTicks[line.Id] = 0;
                return;
            }

            waitedTicks[line.Id]++;
            bool waitedLongEnough = waitedTicks[line.Id] >= WaitTicks;

            Node destination = null;
            Cargo load = Cargo.Empty;
            int bestTotal = 0;
            foreach (Node stop in line.Stops)
            {
                if (ReferenceEquals(stop, train.CurrentStop)) continue;

                Cargo candidate = BestLoad(train, stop, out int total);
                if (total <= bestTotal) continue;

                destination = stop;
                load = candidate;
                bestTotal = total;
            }

            if (destination == null && waitedLongEnough)
                destination = StopWithStock(line, train.CurrentStop);

            if (destination != null && (waitedLongEnough || load.Count == train.Capacity))
                Dispatch(line, train, destination, load);
        }

        private Cargo BestLoad(Train train, Node destination, out int total)
        {
            IReadOnlyList<OfferItem> offer = economy.GetOffer(train.CurrentStop);
            var used = new int[offer.Count];
            var wagons = new List<CargoType>();
            total = 0;

            while (wagons.Count < train.Capacity)
            {
                int best = -1;
                for (int i = 0; i < offer.Count; i++)
                {
                    if (used[i] == offer[i].Count) continue;

                    var candidate = new List<CargoType>(wagons) { offer[i].Cargo };
                    int candidateTotal = economy.PreviewDelivery(train, destination, new Cargo(candidate)).Total;
                    if (candidateTotal <= total) continue;

                    total = candidateTotal;
                    best = i;
                }

                if (best < 0) break;
                used[best]++;
                wagons.Add(offer[best].Cargo);
            }

            return new Cargo(wagons);
        }

        private Node StopWithStock(Line line, Node current)
        {
            foreach (Node stop in line.Stops)
            {
                if (!ReferenceEquals(stop, current) && economy.GetOffer(stop).Count > 0)
                    return stop;
            }
            return null;
        }

        private void Dispatch(Line line, Train train, Node destination, Cargo load)
        {
            float tripTime = economy.EstimateTripTime(train, destination, load); // same model the trains drive by
            Require(economy.TryDispatch(line.Id, destination, load) == DispatchResult.Ok);
            tripTicksLeft[line.Id] = (int)Math.Ceiling(tripTime / TickLength);
        }

        private static void Require(bool condition)
        {
            if (!condition) throw new InvalidOperationException("The bot made an invalid move.");
        }
    }
}
