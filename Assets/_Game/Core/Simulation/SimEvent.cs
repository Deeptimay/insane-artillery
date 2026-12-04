namespace Game.Core.Simulation
{
    /// <summary>
    /// Something that happened during a tick, for Presentation to turn into effects and sound.
    /// Events are output only: nothing in the simulation reads them back.
    /// </summary>
    public readonly struct SimEvent
    {
        public readonly SimEventKind Kind;
        public readonly FixVector2 Position;

        /// <summary>Blast radius for Exploded and MoundRaised; zero otherwise.</summary>
        public readonly Fix64 Radius;

        /// <summary>The tank affected, the shooter, or the new active player, depending on Kind. -1 if none.</summary>
        public readonly int PlayerIndex;

        /// <summary>Damage for TankDamaged; weapon id for ShotFired and Exploded; the shooter for TankDestroyed.</summary>
        public readonly int Amount;

        /// <summary>TankDamaged: whose shell did it (for "bullseye"-style feedback). -1 when not applicable.</summary>
        public readonly int SourceIndex;

        public SimEvent(SimEventKind kind, FixVector2 position, Fix64 radius, int playerIndex, int amount, int sourceIndex = -1)
        {
            SourceIndex = sourceIndex;
            Kind = kind;
            Position = position;
            Radius = radius;
            PlayerIndex = playerIndex;
            Amount = amount;
        }

        public override string ToString() => $"{Kind} p{PlayerIndex} at {Position} r{Radius} n{Amount}";
    }
}
