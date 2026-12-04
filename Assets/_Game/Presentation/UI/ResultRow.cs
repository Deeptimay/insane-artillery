using UnityEngine;

namespace Game.Presentation.UI
{
    /// <summary>One player's line in the results standings, already in finishing order.</summary>
    public struct ResultRow
    {
        public string Name;

        /// <summary>Short label such as "CPU" or "YOU"; empty for none.</summary>
        public string Tag;
        public Color Color;
        public int Damage;
        public int Kills;
        public int Health;
        public int MaxHealth;
        public bool Alive;
    }
}
