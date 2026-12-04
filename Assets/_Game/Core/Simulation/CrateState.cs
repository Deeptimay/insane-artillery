namespace Game.Core.Simulation
{
    /// <summary>
    /// A supply crate sitting on the battlefield. Whoever shoots it (blast reaches it) or drives into it gets the
    /// contents. It lands the moment it's dropped; Presentation animates the parachute on the way down.
    /// </summary>
    public sealed class CrateState
    {
        /// <summary>Contents marker for a repair kit instead of ammo.</summary>
        public const int RepairKit = -1;

        internal CrateState(int id, FixVector2 position, int weaponId, int amount)
        {
            Id = id;
            Position = position;
            WeaponId = weaponId;
            Amount = amount;
        }

        public int Id { get; }

        /// <summary>Centre of the crate's base, on the ground.</summary>
        public FixVector2 Position { get; internal set; }

        /// <summary>The weapon inside, or <see cref="RepairKit"/>.</summary>
        public int WeaponId { get; }

        /// <summary>Shots of that weapon, or health restored for a repair kit.</summary>
        public int Amount { get; }
    }
}
