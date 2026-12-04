using Game.Core.Weapons;

namespace Game.Core.Simulation
{
    /// <summary>
    /// One player's tank. Presentation can read everything; setters are `internal`, so only code inside
    /// Game.Core (the simulation) can change a tank.
    /// </summary>
    public sealed class TankState
    {
        private readonly int[] _ammo;

        internal TankState(int playerIndex, FixVector2 position, int health, bool unlimitedAmmo = false, bool isDummy = false,
            int fuel = 0)
        {
            PlayerIndex = playerIndex;
            Fuel = fuel;
            IsDummy = isDummy;
            Position = position;
            Health = health;
            MaxHealth = health;

            _ammo = new int[WeaponCatalog.Count];
            for (int i = 0; i < _ammo.Length; i++)
                _ammo[i] = unlimitedAmmo ? WeaponDefinition.UnlimitedAmmo : WeaponCatalog.Get(i).StartingAmmo;
        }

        public int PlayerIndex { get; }

        /// <summary>Centre of the tank's base, standing on the ground.</summary>
        public FixVector2 Position { get; internal set; }

        public int Health { get; internal set; }
        public int MaxHealth { get; }
        public bool IsAlive => Health > 0;

        /// <summary>Damage done to other tanks; used for scoring.</summary>
        public int DamageDealt { get; internal set; }

        /// <summary>Practice only: the tick from which this tank may fire again.</summary>
        public int ReadyAtTick { get; internal set; }

        /// <summary>Practice opponent: driven by Presentation's bot, can be destroyed, and respawns.</summary>
        public bool IsDummy { get; }

        /// <summary>Practice only: when a destroyed dummy comes back.</summary>
        public int RespawnAtTick { get; internal set; }
        public int Kills { get; internal set; }

        /// <summary>Terrain columns this tank can still drive this match (not used up in practice).</summary>
        public int Fuel { get; internal set; }

        /// <summary>Practice only: the tick from which a hurt player starts healing back to full.</summary>
        public int HealAtTick { get; internal set; }

        /// <summary>Shots left for a weapon, or WeaponDefinition.UnlimitedAmmo.</summary>
        public int GetAmmo(int weaponId) => _ammo[weaponId];

        public bool HasAmmo(int weaponId) =>
            WeaponCatalog.IsValidId(weaponId) &&
            (_ammo[weaponId] == WeaponDefinition.UnlimitedAmmo || _ammo[weaponId] > 0);

        internal void AddAmmo(int weaponId, int amount)
        {
            if (_ammo[weaponId] != WeaponDefinition.UnlimitedAmmo) _ammo[weaponId] += amount;
        }

        internal void UseAmmo(int weaponId)
        {
            if (_ammo[weaponId] != WeaponDefinition.UnlimitedAmmo) _ammo[weaponId]--;
        }
    }
}
