using Game.Core.Simulation;
using UnityEngine;

namespace Game.Presentation.Common
{
    /// <summary>
    /// The one place fixed-point turns into float. Floats are fine here: they only decide where things are
    /// drawn, never what happens in the match.
    /// </summary>
    public static class FixConvert
    {
        public static float ToFloat(Fix64 value) => value.RawValue / (float)Fix64.OneRaw;

        public static Vector2 ToVector2(FixVector2 value) => new Vector2(ToFloat(value.X), ToFloat(value.Y));
    }
}
