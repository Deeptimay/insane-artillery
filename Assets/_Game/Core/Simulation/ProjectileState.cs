namespace Game.Core.Simulation
{
    /// <summary>Snapshot of a shell in flight, for Presentation to read and draw.</summary>
    public readonly struct ProjectileState
    {
        /// <summary>
        /// Unique within a match and stable while the shell flies, so Presentation can keep each shell's trail
        /// attached to the right shell when others in the list disappear.
        /// </summary>
        public readonly int Id;

        public readonly FixVector2 Position;

        /// <summary>World units per second.</summary>
        public readonly FixVector2 Velocity;

        public readonly int WeaponId;
        public readonly int OwnerIndex;
        public readonly int BouncesLeft;

        /// <summary>True for the pieces of a Cluster weapon, which must not split again.</summary>
        public readonly bool IsFragment;

        public readonly int AgeTicks;

        /// <summary>Drill only: ticks left tunnelling underground, or 0 while it's flying.</summary>
        public readonly int BurrowTicks;

        public bool IsBurrowing => BurrowTicks > 0;

        public ProjectileState(int id, FixVector2 position, FixVector2 velocity, int weaponId, int ownerIndex,
            int bouncesLeft, bool isFragment, int ageTicks, int burrowTicks = 0)
        {
            BurrowTicks = burrowTicks;
            Id = id;
            Position = position;
            Velocity = velocity;
            WeaponId = weaponId;
            OwnerIndex = ownerIndex;
            BouncesLeft = bouncesLeft;
            IsFragment = isFragment;
            AgeTicks = ageTicks;
        }

        public ProjectileState With(FixVector2 position, FixVector2 velocity, int bouncesLeft) =>
            new ProjectileState(Id, position, velocity, WeaponId, OwnerIndex, bouncesLeft, IsFragment, AgeTicks + 1, BurrowTicks);

        public ProjectileState Burrowing(FixVector2 position, FixVector2 velocity, int burrowTicks) =>
            new ProjectileState(Id, position, velocity, WeaponId, OwnerIndex, BouncesLeft, IsFragment, AgeTicks + 1, burrowTicks);

        public override string ToString() => $"shell {Id} weapon {WeaponId} pos {Position}, vel {Velocity}";
    }
}
