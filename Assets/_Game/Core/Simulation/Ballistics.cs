namespace Game.Core.Simulation
{
    /// <summary>
    /// The flight maths, shared by the simulation and the CPU player so CPU predictions use exactly the same
    /// steps as real shells.
    /// </summary>
    public static class Ballistics
    {
        public const int TicksPerSecond = 60;

        /// <summary>Downward acceleration, world units per second squared.</summary>
        public static readonly Fix64 Gravity = 20;

        /// <summary>
        /// Launch speed at power 100, world units per second. With gravity 20 the longest shot on flat ground
        /// is 50^2 / 20 = 125 units, most of the 160-unit map.
        /// </summary>
        public static readonly Fix64 MaxLaunchSpeed = 50;

        public static FixVector2 LaunchVelocity(int angleDegrees, int power)
        {
            Fix64 speed = MaxLaunchSpeed * Fix64.FromRatio(power, 100);
            return new FixVector2(FixTrig.Cos(angleDegrees) * speed, FixTrig.Sin(angleDegrees) * speed);
        }

        /// <summary>
        /// One 1/60 s step. Semi-implicit Euler: velocity first, then move with the new velocity. Stable for
        /// arcs, cheap, and the fixed order means every machine rounds identically.
        /// </summary>
        /// <param name="wind">Horizontal acceleration, world units per second squared.</param>
        public static void Step(ref FixVector2 position, ref FixVector2 velocity, Fix64 wind)
        {
            velocity += new FixVector2(wind / TicksPerSecond, -Gravity / TicksPerSecond);
            position += velocity / TicksPerSecond;
        }
    }
}
