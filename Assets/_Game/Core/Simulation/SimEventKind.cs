namespace Game.Core.Simulation
{
    public enum SimEventKind
    {
        ShotFired,
        Exploded,
        MoundRaised,
        Bounced,
        Split,
        ShellLeftMap,
        TankDamaged,
        TankDestroyed,
        TurnStarted,
        MatchEnded,

        /// <summary>Practice: a destroyed dummy came back at full health, at a new position.</summary>
        TankRespawned,

        /// <summary>A tank drove. Amount: columns moved, negative = left. Position: the tank's new centre.</summary>
        TankMoved,

        /// <summary>A supply crate was dropped. Position: where it lands. Amount: the crate's id.</summary>
        CrateDropped,

        /// <summary>
        /// A crate was collected. PlayerIndex: who got it. Amount: weapon id, or CrateState.RepairKit.
        /// Radius: how many shots (or health) it gave, as a whole number.
        /// </summary>
        CrateCollected,

        /// <summary>A Drill shell went underground. Position: where it entered.</summary>
        Burrowed,

        /// <summary>An Echo blast was armed. Position: where it will go off again. PlayerIndex: owner.</summary>
        EchoArmed,

        /// <summary>Ground was painted. Position: centre. Radius: half-width. PlayerIndex: the paint's owner.</summary>
        Painted,

        /// <summary>A Blink moved its shooter. Position: the new centre. Radius: the old x position.</summary>
        Teleported,

        /// <summary>A tank dropped far enough to be hurt. Position: where it landed. Radius: how far it fell.</summary>
        TankFell,

        /// <summary>A tank's fuel topped up at the start of its turn. Position: the tank. Amount: fuel gained.</summary>
        FuelRefilled,
    }
}
