using UnityEngine;

namespace Game.Presentation.UI
{
    /// <summary>One player's card in the top bar.</summary>
    public struct PlayerCardData
    {
        public string Name;
        public Color Color;
        public int Health;
        public int MaxHealth;
        public bool Alive;
        public bool Active;

        /// <summary>Short label such as "CPU" or "YOU"; empty for none.</summary>
        public string Tag;
    }

    /// <summary>What one aiming player sees in the bottom panel.</summary>
    public struct AimPanelData
    {
        public string Title;
        public Color Color;
        public int Angle;
        public int Power;
        public string Weapon;

        /// <summary>The weapon's own colour, so the name matches what flies.</summary>
        public Color WeaponColor;
        public string Ammo;

        /// <summary>0..1, or negative to hide the fuel gauge (unlimited in practice).</summary>
        public float Fuel;

        public bool Reloading;

        /// <summary>
        /// The player whose turn it is (or everyone, in practice). Other players' panels stay on screen but dimmed,
        /// so everyone can see each other's aim, weapon and fuel at a glance.
        /// </summary>
        public bool Active;

        /// <summary>False once destroyed: the panel stays, faded, like the player's card.</summary>
        public bool Alive;
    }
}
