namespace Game.Core.Simulation
{
    /// <summary>An Echo blast waiting to go off again at the same spot.</summary>
    public readonly struct EchoState
    {
        public readonly FixVector2 Position;
        public readonly int OwnerIndex;

        /// <summary>Turn-based: goes off when this turn ends. Practice: unused.</summary>
        public readonly int FireAfterTurn;

        /// <summary>Practice: goes off at this tick. Turn-based: unused.</summary>
        public readonly int FireAtTick;

        public EchoState(FixVector2 position, int ownerIndex, int fireAfterTurn, int fireAtTick)
        {
            Position = position;
            OwnerIndex = ownerIndex;
            FireAfterTurn = fireAfterTurn;
            FireAtTick = fireAtTick;
        }
    }
}
