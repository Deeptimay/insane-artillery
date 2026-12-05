namespace Game.Platform
{
    /// <summary>
    /// Where a player is aiming right now, sent several times a second so everyone sees the barrel move and the
    /// weapon change live. Display only: the simulation never reads it. The shot itself still arrives as a
    /// ShotCommand, which is what every peer applies, so a lost or late preview can't desync a match.
    /// </summary>
    public readonly struct AimPreview
    {
        public AimPreview(int seat, int turnNumber, int angleDegrees, int power, int weaponId)
        {
            Seat = seat;
            TurnNumber = turnNumber;
            AngleDegrees = angleDegrees;
            Power = power;
            WeaponId = weaponId;
        }

        public int Seat { get; }

        /// <summary>Previews from an earlier turn are ignored.</summary>
        public int TurnNumber { get; }

        public int AngleDegrees { get; }
        public int Power { get; }
        public int WeaponId { get; }
    }
}
