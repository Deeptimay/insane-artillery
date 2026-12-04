using UnityEngine;

namespace Game.Presentation.VFX
{
    /// <summary>The look of one weapon: shell, glow, trail and blast colours. Pure art; the rules live in Core.</summary>
    public sealed class WeaponStyle
    {
        public Color Shell;
        public Color Glow;
        public Color Trail;

        /// <summary>Fireball colours, from the hot centre to the cooled edge.</summary>
        public Color Hot;
        public Color Cool;

        public float Size = 0.8f;

        /// <summary>Stretched along its flight path (x is the length) rather than round.</summary>
        public Vector2 Stretch = Vector2.one;

        /// <summary>Degrees per second the shell turns about its own axis (a drill bit, a tumbling pod).</summary>
        public float Spin;

        /// <summary>Glow throbs in and out.</summary>
        public bool Pulse;

        public TrailKind TrailKind = TrailKind.Smoke;

        /// <summary>Use the shooter's colour for shell, glow and trail (paint is personal).</summary>
        public bool OwnerColoured;
    }
}
