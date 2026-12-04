using System.Collections.Generic;
using Game.Core.Simulation;

namespace Game.Core.Weapons
{
    /// <summary>
    /// Every weapon in the game. The list order is part of the network and replay format: append new
    /// weapons at the end, never reorder or remove.
    /// </summary>
    public static class WeaponCatalog
    {
        public const int PebbleId = 0;
        public const int ThumperId = 1;
        public const int SeedpodId = 2;
        public const int SkipperId = 3;
        public const int MolehillId = 4;
        public const int DrillId = 5;
        public const int EchoId = 6;
        public const int PaintBombId = 7;
        public const int LodestoneId = 8;
        public const int BlinkId = 9;
        public const int PopcornId = 10;

        private static readonly WeaponDefinition[] Weapons =
        {
            new WeaponDefinition(PebbleId, "Pebble", WeaponBehavior.Standard,
                blastRadius: 3, damage: 30, startingAmmo: WeaponDefinition.UnlimitedAmmo),

            new WeaponDefinition(ThumperId, "Thumper", WeaponBehavior.Standard,
                blastRadius: 6, damage: 55, startingAmmo: 5),

            new WeaponDefinition(SeedpodId, "Seedpod", WeaponBehavior.Cluster,
                blastRadius: Fix64.FromRatio(5, 2), damage: 22, startingAmmo: 4,
                fragmentCount: 5, fragmentSpread: 4),

            new WeaponDefinition(SkipperId, "Skipper", WeaponBehavior.Bouncer,
                blastRadius: Fix64.FromRatio(7, 2), damage: 40, startingAmmo: 5,
                bounceCount: 3),

            new WeaponDefinition(MolehillId, "Molehill", WeaponBehavior.Mound,
                blastRadius: 5, damage: 0, startingAmmo: 4),

            new WeaponDefinition(DrillId, "Drill", WeaponBehavior.Drill,
                blastRadius: 5, damage: 45, startingAmmo: 4),

            new WeaponDefinition(EchoId, "Echo", WeaponBehavior.Echo,
                blastRadius: 4, damage: 30, startingAmmo: 4),

            new WeaponDefinition(PaintBombId, "Paint Bomb", WeaponBehavior.Paint,
                blastRadius: Fix64.FromRatio(5, 2), damage: 12, startingAmmo: 4),

            new WeaponDefinition(LodestoneId, "Lodestone", WeaponBehavior.Homing,
                blastRadius: Fix64.FromRatio(7, 2), damage: 35, startingAmmo: 4),

            new WeaponDefinition(BlinkId, "Blink", WeaponBehavior.Teleport,
                blastRadius: 0, damage: 0, startingAmmo: 3),

            new WeaponDefinition(PopcornId, "Popcorn", WeaponBehavior.Burst,
                blastRadius: Fix64.FromRatio(5, 2), damage: 16, startingAmmo: 4,
                fragmentCount: 4, fragmentSpread: 5),
        };

        public static IReadOnlyList<WeaponDefinition> All => Weapons;

        public static int Count => Weapons.Length;

        public static bool IsValidId(int id) => id >= 0 && id < Weapons.Length;

        public static WeaponDefinition Get(int id) => Weapons[id];
    }
}
