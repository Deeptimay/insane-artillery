namespace Game.Presentation.App
{
    /// <summary>
    /// A player's current aim while choosing a shot. Presentation-only: floats are fine because nothing here
    /// reaches the simulation until it is rounded into a ShotCommand.
    /// </summary>
    public sealed class AimState
    {
        public float Angle;
        public float Power;
        public int WeaponId;

        /// <summary>
        /// +1 if the barrel faces right (angle below 90), -1 if left. Remembered so that lowering the barrel from
        /// straight up goes back down the side it came from.
        /// </summary>
        public int Facing = 1;

        /// <summary>
        /// While "up" is held: the way the angle is moving (+1 towards 180, -1 towards 0), chosen when the press
        /// starts so the barrel keeps going over the top instead of stopping at 90. 0 when up isn't held.
        /// </summary>
        public int RaiseSweep;

        /// <summary>Brief hold at straight up during a sweep, so 90 degrees is easy to hit (seconds left).</summary>
        public float TopPause;

        /// <summary>The top pause has happened during the current press (only once per press).</summary>
        public bool TopPauseDone;

        public int AngleDegrees => (int)System.Math.Round(Angle);
        public int PowerPercent => (int)System.Math.Round(Power);
    }
}
