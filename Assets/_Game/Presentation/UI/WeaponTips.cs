using Game.Core.Weapons;

namespace Game.Presentation.UI
{
    /// <summary>One-line, player-facing explanation of each weapon, shown when it's selected.</summary>
    public static class WeaponTips
    {
        public static string For(int weaponId)
        {
            switch (weaponId)
            {
                case WeaponCatalog.PebbleId: return "Basic shell. Never runs out.";
                case WeaponCatalog.ThumperId: return "Huge blast. Dig out the ground and they fall too.";
                case WeaponCatalog.SeedpodId: return "Splits into five at the top of its arc.";
                case WeaponCatalog.SkipperId: return "Bounces up to three times before it blows.";
                case WeaponCatalog.MolehillId: return "Raises a hill: build yourself a wall.";
                case WeaponCatalog.DrillId: return "Tunnels on underground and erupts beneath a tank.";
                case WeaponCatalog.EchoId: return "Explodes, then again when the next turn ends. Move or get hit!";
                case WeaponCatalog.PaintBombId: return "Paints the ground. Enemies ending a turn on it get hurt.";
                case WeaponCatalog.LodestoneId: return "Curves toward any tank it passes near.";
                case WeaponCatalog.BlinkId: return "No damage: teleports you to where it lands.";
                case WeaponCatalog.PopcornId: return "Pops into four mini-shells on impact.";
                default: return "";
            }
        }
    }
}
