namespace Game.Core.Weapons
{
    /// <summary>What a shell does when it flies and lands. Each value is handled in MatchSimulation.</summary>
    public enum WeaponBehavior
    {
        /// <summary>Explodes on impact, carving a crater and damaging nearby tanks.</summary>
        Standard,

        /// <summary>Splits into several smaller shells at the top of its arc.</summary>
        Cluster,

        /// <summary>Bounces off terrain a few times before exploding.</summary>
        Bouncer,

        /// <summary>Builds a dome of earth instead of carving one. Does no damage.</summary>
        Mound,

        /// <summary>On hitting the ground, tunnels onward just below the surface, then erupts (early under a tank).</summary>
        Drill,

        /// <summary>Explodes, then explodes again at the same spot when the next turn ends.</summary>
        Echo,

        /// <summary>Small blast that paints the ground. A tank ending its turn on someone else's paint is hurt.</summary>
        Paint,

        /// <summary>Curves toward the nearest other tank once it's close.</summary>
        Homing,

        /// <summary>No blast: the shooter teleports to where it lands.</summary>
        Teleport,

        /// <summary>Small blast that throws up a handful of mini-shells, which explode where they fall.</summary>
        Burst,
    }
}
