using System;
using System.Collections.Generic;

namespace ChugHaul.Core
{
    public class GrowthSystem
    {
        private sealed class City
        {
            public readonly Node Node;
            public int Points;
            public int Level = 1;

            public City(Node node)
            {
                Node = node;
            }
        }

        private readonly DemandSystem demand;
        private readonly CargoCatalog cargos;
        private readonly EconomyConfig config;
        private readonly Dictionary<int, City> cities = new Dictionary<int, City>();

        public event Action<Node, int> CityLeveledUp;

        public event Action<Node, int> PointsChanged;

        public GrowthSystem(Network network, DemandSystem demand, CargoCatalog cargos, EconomyConfig config)
        {
            if (network == null) throw new ArgumentNullException(nameof(network));
            this.demand = demand ?? throw new ArgumentNullException(nameof(demand));
            this.cargos = cargos ?? throw new ArgumentNullException(nameof(cargos));
            this.config = config ?? throw new ArgumentNullException(nameof(config));

            Validate(config);

            foreach (Node node in network.Nodes)
            {
                if (node.Kind != NodeKind.City) continue;

                var city = new City(node);
                cities.Add(node.Id, city);
                ApplyLevel(city);
            }
        }

        public int MaxLevel => config.CityLevelPoints.Length;

        public int Level(Node node) => RequireCity(node).Level;

        public int Points(Node node) => RequireCity(node).Points;

        public int? NextLevelAt(Node node)
        {
            City city = RequireCity(node);
            return city.Level < MaxLevel ? config.CityLevelPoints[city.Level] : (int?)null;
        }

        public void AddPoints(Node node, int points)
        {
            if (points < 0) throw new ArgumentOutOfRangeException(nameof(points));

            City city = RequireCity(node);
            if (points == 0) return;

            city.Points = checked(city.Points + points);
            PointsChanged?.Invoke(city.Node, city.Points);

            while (city.Level < MaxLevel && city.Points >= config.CityLevelPoints[city.Level])
            {
                city.Level++;
                ApplyLevel(city);
                CityLeveledUp?.Invoke(city.Node, city.Level);
            }
        }

        private void ApplyLevel(City city)
        {
            demand.SetConsumeInterval(
                city.Node,
                config.CityConsumeInterval * config.CityConsumeIntervalFactor[city.Level - 1]);

            foreach (CargoType cargo in cargos.Cargos)
            {
                if (cargo.IsPassengers) continue;
                if (cargo.Tier < config.CityWantsFromTier || cargo.Tier > city.Level) continue;
                if (Makes(city.Node, cargo) || demand.Wants(city.Node, cargo)) continue;

                demand.AddDemand(city.Node, cargo);
            }
        }

        private static bool Makes(Node node, CargoType cargo)
        {
            foreach (CargoType made in node.Produces)
            {
                if (made.Id == cargo.Id) return true;
            }
            return node.Factory != null && node.Factory.Output.Id == cargo.Id;
        }

        private City RequireCity(Node node)
        {
            if (node == null) throw new ArgumentNullException(nameof(node));
            if (!cities.TryGetValue(node.Id, out City city))
                throw new ArgumentException($"Node {node.Id} is not a city on this map.", nameof(node));
            return city;
        }

        private static void Validate(EconomyConfig config)
        {
            int[] points = config.CityLevelPoints;
            if (points == null || points.Length == 0 || points[0] != 0)
                throw new ArgumentException(
                    "CityLevelPoints needs at least one entry, starting at 0.", nameof(config));
            for (int i = 1; i < points.Length; i++)
            {
                if (points[i] <= points[i - 1])
                    throw new ArgumentException(
                        "CityLevelPoints must go strictly up.", nameof(config));
            }

            float[] factors = config.CityConsumeIntervalFactor;
            if (factors == null || factors.Length != points.Length)
                throw new ArgumentException(
                    "CityConsumeIntervalFactor needs one entry per level.", nameof(config));
            foreach (float factor in factors)
            {
                if (factor <= 0f)
                    throw new ArgumentException(
                        "CityConsumeIntervalFactor entries must be positive.", nameof(config));
            }
        }
    }
}
