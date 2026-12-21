using System;

namespace ChugHaul.Core
{
    /// <summary>
    /// The momentum model for one trip. The train pulls away from its stop, runs as fast as its mass
    /// and the terrain allow, and brakes to stop exactly at the end of the trip with speed 0.
    /// Heavy trains are slow to start and slow to stop; middle stops are driven through without
    /// slowing (the trip is one stretch of track).
    ///
    /// Acceleration = TrainPower / mass and deceleration = TrainBrakeForce / mass; the speed never
    /// goes above TrainMaxSpeed × speed factor (Terrain.SpeedFactor of the segment the train is on).
    /// Pure: the caller gives it dt, the train's mass and that factor every step.
    /// </summary>
    public class TrainMotion
    {
        // Long steps are cut into short ones, so a trip takes (almost) the same time at any frame
        // rate and the braking point is never stepped far past.
        private const float MaxSubstep = 0.02f;
        private const float ArrivalTolerance = 0.0001f;

        private readonly EconomyConfig config;

        // Once braking starts it continues to the stop. Re-checking the braking point every step
        // would let rounding switch back to accelerating for a step, a visible stutter.
        private bool braking;

        public float TripLength { get; }
        public float Distance { get; private set; }
        public float Speed { get; private set; }

        /// <summary>Seconds driven so far; once arrived, exactly how long the trip took.</summary>
        public float Elapsed { get; private set; }

        public float DistanceLeft => Math.Max(0f, TripLength - Distance);
        public bool Arrived => Distance >= TripLength;

        public TrainMotion(float tripLength, EconomyConfig config)
        {
            this.config = config ?? throw new ArgumentNullException(nameof(config));

            if (tripLength < 0f) throw new ArgumentOutOfRangeException(nameof(tripLength));
            if (config.TrainMaxSpeed <= 0f || config.TrainPower <= 0f || config.TrainBrakeForce <= 0f)
                throw new ArgumentException("TrainMaxSpeed, TrainPower and TrainBrakeForce must be positive.", nameof(config));

            TripLength = tripLength;
        }

        /// <summary>How far a train of this mass needs to stop from its current speed.</summary>
        public float BrakingDistance(float totalMass)
        {
            if (totalMass <= 0f) throw new ArgumentOutOfRangeException(nameof(totalMass));
            float deceleration = config.TrainBrakeForce / totalMass;
            return Speed * Speed / (2f * deceleration);
        }

        /// <summary>
        /// Advances the train by dt seconds and returns how far it moved. Once the trip is over it
        /// stays at the end with speed 0, and further steps move it 0.
        /// </summary>
        public float Step(float dt, float totalMass, float speedFactor)
        {
            if (dt < 0f) throw new ArgumentOutOfRangeException(nameof(dt));
            if (totalMass <= 0f) throw new ArgumentOutOfRangeException(nameof(totalMass));
            if (speedFactor <= 0f) throw new ArgumentOutOfRangeException(nameof(speedFactor));

            float start = Distance;
            float cap = config.TrainMaxSpeed * speedFactor;
            float acceleration = config.TrainPower / totalMass;
            float deceleration = config.TrainBrakeForce / totalMass;

            while (dt > 0f && !Arrived)
            {
                float h = Math.Min(dt, MaxSubstep);
                dt -= h;
                Substep(h, cap, acceleration, deceleration);
            }

            return Distance - start;
        }

        private void Substep(float h, float cap, float acceleration, float deceleration)
        {
            float left = TripLength - Distance;
            if (left <= ArrivalTolerance)
            {
                Arrive(0f);
                return;
            }

            // Braking: from here on, full brakes are just enough to stop at the end.
            if (braking || (Speed > 0f && left <= Speed * Speed / (2f * deceleration)))
            {
                braking = true;
                if (Speed <= 0f)
                {
                    Arrive(0f); // rounding left a hair of track: the train is at the station
                    return;
                }

                // Exactly the deceleration that stops the train at the end: the braking rate, or a
                // hair more if this step started just past the braking point. Never overshoots.
                float needed = Speed * Speed / (2f * left);
                float timeToStop = Speed / needed;

                if (h >= timeToStop)
                {
                    Arrive(timeToStop);
                    return;
                }

                Distance += Speed * h - 0.5f * needed * h * h;
                Speed -= needed * h;
                Elapsed += h;
                return;
            }

            // Not braking yet: speed up towards the cap. A hill whose cap is below the current speed
            // brings the train down to it, so it's never faster than the terrain allows.
            if (Speed >= cap)
            {
                Speed = cap;
                Distance += Speed * h;
            }
            else
            {
                float timeToCap = (cap - Speed) / acceleration;
                if (h <= timeToCap)
                {
                    Distance += Speed * h + 0.5f * acceleration * h * h;
                    Speed += acceleration * h;
                }
                else
                {
                    Distance += Speed * timeToCap + 0.5f * acceleration * timeToCap * timeToCap + cap * (h - timeToCap);
                    Speed = cap;
                }
            }
            Elapsed += h;

            if (Distance >= TripLength)
                Arrive(0f); // only possible with a trip shorter than one step's worth of travel
        }

        private void Arrive(float extraTime)
        {
            Elapsed += extraTime;
            Distance = TripLength;
            Speed = 0f;
        }
    }
}
