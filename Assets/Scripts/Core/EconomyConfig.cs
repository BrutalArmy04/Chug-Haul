namespace ChugHaul.Core
{
    /// <summary>
    /// Every economy number lives here. Plain class with public fields and defaults,
    /// so tests can build their own: new EconomyConfig { DepotCapacity = 2 }.
    /// Pass one instance to everything that needs numbers.
    /// Values are first guesses; they get tuned in the balance task.
    /// Later Core tasks add their numbers here too.
    /// </summary>
    public class EconomyConfig
    {
        // ---- Money ----
        public int StartingCoins = 75;
        public int TrainPrice = 40;
        /// <summary>Multiplies Line.Cost when buying a line.</summary>
        public float LinePriceFactor = 1f;

        // ---- Cargo / trains ----
        /// <summary>Every cargo kind: id, name, base value, wagon mass, tier. First guesses.</summary>
        public CargoType[] Cargos =
        {
            // Basic goods
            new CargoType(1, "Passengers", 5, 1, isPassengers: true),
            new CargoType(2, "Mail", 8, 1),
            // Raw goods (made by industries)
            new CargoType(3, "Grain", 6, 3, tier: 1),
            new CargoType(4, "Logs", 6, 3, tier: 1),
            new CargoType(5, "Ore", 7, 4, tier: 1),
            // Processed goods (made by city factories)
            new CargoType(6, "Food", 10, 2, tier: 2),   // Grain -> Food
            new CargoType(7, "Lumber", 12, 3, tier: 2), // Logs -> Lumber
        };

        public int LocomotiveMass = 5;
        public int TrainCapacity = 4;

        // ---- Train motion (TrainMotion) ----
        /// <summary>Top speed on the flat, in map units per second. Hills lower it (Terrain.SpeedFactor).</summary>
        public float TrainMaxSpeed = 1.2f;
        /// <summary>Pulling power: acceleration = TrainPower / total mass, so heavy trains start slowly.</summary>
        public float TrainPower = 4f;
        /// <summary>Braking force: deceleration = TrainBrakeForce / total mass, so heavy trains need longer to stop.</summary>
        public float TrainBrakeForce = 4f;

        // ---- Demand ----
        public int DemandSlots = 5;
        /// <summary>Price multiplier, indexed by number of free slots (0..DemandSlots).</summary>
        public float[] PriceBySlots = { 0f, 0.85f, 1.00f, 1.15f, 1.30f, 1.50f };
        /// <summary>Seconds between a level-1 city consuming goods.</summary>
        public float CityConsumeInterval = 20f;

        // ---- Delivery bonuses ----
        public float VarietyBonusPerCargo = 0.10f;
        public float VarietyBonusMax = 0.20f;
        public int FirstDeliveryBonus = 5;

        // ---- City growth ----
        public int[] CityLevelPoints = { 0, 40, 120 };
        public float[] CityConsumeIntervalFactor = { 1f, 0.75f, 0.5f };
        public int CityWantsFromTier = 2;

        // ---- Supply ----
        public float IndustryInterval = 10f;
        public int DepotCapacity = 8;
        public float FactoryInterval = 15f;

        // ---- Passengers ----
        public int WaitingRoomSize = 6;
        public float PassengerInterval = 25f;
        public float PassengerRatePerUnit = 1f;

        // ---- Time and costs ----
        /// <summary>Seconds per in-game month.</summary>
        public float MonthLength = 60f;
        public int TrainMaintenance = 5;
        public float LineMaintenancePerUnit = 0.25f;
        public int RepossessAfterMonths = 3;
        /// <summary>Fraction of the price refunded when a train is repossessed.</summary>
        public float RepossessRefund = 0.5f;

        // ---- Terrain ----
        public float UphillPenalty = 0.1f;
        public float MinSpeedFactor = 0.3f;
        public float GradientCostFactor = 0.5f;
        public float WaterCostFactor = 0.5f;
    }
}
