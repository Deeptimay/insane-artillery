using Game.Core.Weapons;
using UnityEngine;

namespace Game.Presentation.VFX
{
    /// <summary>
    /// Maps each weapon id to its look. Every weapon gets its own colour family, so players can tell at a glance
    /// what's in the air (and the HUD shows the weapon name in the same colour).
    /// </summary>
    public static class WeaponLook
    {
        private static readonly Color FireHot = new Color(1f, 0.85f, 0.4f);
        private static readonly Color FireCool = new Color(0.6f, 0.12f, 0.04f);

        private static readonly WeaponStyle Default = new WeaponStyle
        {
            Shell = new Color(0.15f, 0.15f, 0.15f), Glow = new Color(1f, 0.75f, 0.35f, 0.55f),
            Trail = new Color(0.92f, 0.92f, 0.92f, 0.45f), Hot = FireHot, Cool = FireCool,
        };

        private static WeaponStyle[] _styles;

        public static WeaponStyle For(int weaponId)
        {
            _styles ??= Build();
            return weaponId >= 0 && weaponId < _styles.Length ? _styles[weaponId] : Default;
        }

        /// <summary>Bright version of the weapon's colour for text and icons.</summary>
        public static Color Accent(int weaponId)
        {
            WeaponStyle style = For(weaponId);
            Color glow = style.Glow;
            return Color.Lerp(new Color(glow.r, glow.g, glow.b, 1f), Color.white, 0.25f);
        }

        private static WeaponStyle[] Build()
        {
            var styles = new WeaponStyle[WeaponCatalog.Count];
            for (int i = 0; i < styles.Length; i++) styles[i] = Default;

            styles[WeaponCatalog.ThumperId] = new WeaponStyle
            {
                Shell = new Color(0.35f, 0.08f, 0.06f), Glow = new Color(1f, 0.45f, 0.15f, 0.65f),
                Trail = new Color(0.35f, 0.3f, 0.28f, 0.55f), Hot = new Color(1f, 0.7f, 0.25f), Cool = new Color(0.45f, 0.05f, 0.02f),
                Size = 1.1f, TrailKind = TrailKind.Embers,
            };
            styles[WeaponCatalog.SeedpodId] = new WeaponStyle
            {
                Shell = new Color(0.25f, 0.45f, 0.12f), Glow = new Color(0.6f, 1f, 0.3f, 0.55f),
                Trail = new Color(0.75f, 1f, 0.55f, 0.45f), Hot = new Color(0.95f, 1f, 0.5f), Cool = new Color(0.2f, 0.45f, 0.08f),
                Stretch = new Vector2(1.35f, 0.85f), Spin = 240f,
            };
            styles[WeaponCatalog.SkipperId] = new WeaponStyle
            {
                Shell = new Color(0.1f, 0.25f, 0.5f), Glow = new Color(0.35f, 0.8f, 1f, 0.6f),
                Trail = new Color(0.6f, 0.9f, 1f, 0.5f), Hot = new Color(0.7f, 0.95f, 1f), Cool = new Color(0.1f, 0.25f, 0.6f),
                Stretch = new Vector2(1.2f, 0.75f),
            };
            styles[WeaponCatalog.MolehillId] = new WeaponStyle
            {
                Shell = new Color(0.4f, 0.27f, 0.15f), Glow = new Color(0.95f, 0.8f, 0.5f, 0.5f),
                Trail = new Color(0.8f, 0.68f, 0.5f, 0.5f), Hot = new Color(0.9f, 0.75f, 0.5f), Cool = new Color(0.4f, 0.3f, 0.2f),
                Size = 0.95f,
            };
            styles[WeaponCatalog.DrillId] = new WeaponStyle
            {
                Shell = new Color(0.75f, 0.62f, 0.25f), Glow = new Color(1f, 0.65f, 0.2f, 0.55f),
                Trail = new Color(0.85f, 0.8f, 0.75f, 0.45f), Hot = new Color(1f, 0.8f, 0.35f), Cool = new Color(0.4f, 0.2f, 0.08f),
                Stretch = new Vector2(1.8f, 0.6f), Spin = 0f, TrailKind = TrailKind.Embers,
            };
            styles[WeaponCatalog.EchoId] = new WeaponStyle
            {
                Shell = new Color(0.3f, 0.1f, 0.45f), Glow = new Color(0.75f, 0.45f, 1f, 0.7f),
                Trail = new Color(0.8f, 0.6f, 1f, 0.5f), Hot = new Color(0.9f, 0.75f, 1f), Cool = new Color(0.3f, 0.05f, 0.5f),
                Pulse = true, TrailKind = TrailKind.Rings,
            };
            styles[WeaponCatalog.PaintBombId] = new WeaponStyle
            {
                Shell = new Color(0.9f, 0.2f, 0.6f), Glow = new Color(1f, 0.5f, 0.85f, 0.6f),
                Trail = new Color(1f, 0.5f, 0.85f, 0.8f), Hot = new Color(1f, 0.8f, 0.95f), Cool = new Color(0.6f, 0.1f, 0.4f),
                Size = 0.9f, Spin = 180f, TrailKind = TrailKind.Drips, OwnerColoured = true,
            };
            styles[WeaponCatalog.LodestoneId] = new WeaponStyle
            {
                Shell = new Color(0.55f, 0.1f, 0.12f), Glow = new Color(0.3f, 0.85f, 1f, 0.65f),
                Trail = new Color(0.6f, 0.95f, 1f, 0.9f), Hot = new Color(0.8f, 0.95f, 1f), Cool = new Color(0.1f, 0.2f, 0.55f),
                Stretch = new Vector2(1.3f, 0.7f), Pulse = true, TrailKind = TrailKind.Sparkle,
            };
            styles[WeaponCatalog.BlinkId] = new WeaponStyle
            {
                Shell = new Color(0.85f, 1f, 1f), Glow = new Color(0.4f, 1f, 0.95f, 0.75f),
                Trail = new Color(0.7f, 1f, 1f, 0.9f), Hot = Color.white, Cool = new Color(0.2f, 0.8f, 0.9f),
                Size = 0.7f, Pulse = true, TrailKind = TrailKind.Sparkle,
            };
            styles[WeaponCatalog.PopcornId] = new WeaponStyle
            {
                Shell = new Color(1f, 0.92f, 0.65f), Glow = new Color(1f, 0.85f, 0.3f, 0.6f),
                Trail = new Color(1f, 0.95f, 0.8f, 0.5f), Hot = new Color(1f, 0.95f, 0.6f), Cool = new Color(0.8f, 0.4f, 0.1f),
                Size = 0.9f, Spin = 400f,
            };
            return styles;
        }
    }
}
