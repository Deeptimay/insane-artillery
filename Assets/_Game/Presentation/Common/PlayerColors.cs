using UnityEngine;

namespace Game.Presentation.Common
{
    /// <summary>
    /// One colour per seat, chosen to stay distinguishable from each other and from the terrain. Names go
    /// with them so colour isn't the only cue.
    /// </summary>
    public static class PlayerColors
    {
        private static readonly Color[] Colors =
        {
            new Color(0.93f, 0.30f, 0.27f), // red
            new Color(0.25f, 0.55f, 0.95f), // blue
            new Color(0.98f, 0.80f, 0.20f), // yellow
            new Color(0.65f, 0.40f, 0.90f), // purple
            new Color(0.20f, 0.85f, 0.80f), // teal
            new Color(1.00f, 0.55f, 0.15f), // orange
            new Color(0.95f, 0.45f, 0.75f), // pink
            new Color(0.90f, 0.90f, 0.90f), // white
        };

        private static readonly string[] Names = { "Red", "Blue", "Yellow", "Purple", "Teal", "Orange", "Pink", "White" };

        public static Color Get(int seat) => Colors[seat % Colors.Length];

        public static string NameOf(int seat) => Names[seat % Names.Length];
    }
}
