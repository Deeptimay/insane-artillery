using Game.Core.Simulation;

namespace Game.Core.Weapons
{
    /// <summary>
    /// Pure gameplay data for one weapon. Art and sound for it live in Presentation and look it up by Id,
    /// so the simulation never depends on assets.
    /// </summary>
    public sealed class WeaponDefinition
    {
        public const int UnlimitedAmmo = -1;

        public WeaponDefinition(
            int id, string name, WeaponBehavior behavior, Fix64 blastRadius, int damage, int startingAmmo,
            int fragmentCount = 0, Fix64 fragmentSpread = default, int bounceCount = 0)
        {
            Id = id;
            Name = name;
            Behavior = behavior;
            BlastRadius = blastRadius;
            Damage = damage;
            StartingAmmo = startingAmmo;
            FragmentCount = fragmentCount;
            FragmentSpread = fragmentSpread;
            BounceCount = bounceCount;
        }

        /// <summary>Index in <see cref="WeaponCatalog.All"/>; also what ShotCommand.WeaponId refers to.</summary>
        public int Id { get; }

        /// <summary>Display name. Kept in Core so every machine agrees; localisation can map Id later.</summary>
        public string Name { get; }

        public WeaponBehavior Behavior { get; }

        /// <summary>World units. For Cluster weapons this is each fragment's radius.</summary>
        public Fix64 BlastRadius { get; }

        /// <summary>Damage at the centre of the blast; falls off linearly to 0 at the edge.</summary>
        public int Damage { get; }

        /// <summary>Shots per tank per match, or <see cref="UnlimitedAmmo"/>.</summary>
        public int StartingAmmo { get; }

        public int FragmentCount { get; }

        /// <summary>Horizontal speed difference between neighbouring fragments, world units per second.</summary>
        public Fix64 FragmentSpread { get; }

        public int BounceCount { get; }

        public bool HasUnlimitedAmmo => StartingAmmo == UnlimitedAmmo;
    }
}
