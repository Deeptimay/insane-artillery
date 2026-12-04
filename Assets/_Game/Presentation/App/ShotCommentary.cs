using Game.Core.Simulation;
using Game.Core.Weapons;
using Game.Presentation.Common;
using UnityEngine;

namespace Game.Presentation.App
{
    /// <summary>
    /// The commentator: follows each shot from launch to its last explosion, then names anything special about
    /// it ("BULLSEYE!", "RICOCHET KILL!", "SO CLOSE!"). Purely presentation: it reads simulation events only.
    /// </summary>
    public sealed class ShotCommentary
    {
        private const float LongShotDistance = 70f;
        private const float SoCloseDistance = 2.5f;

        private sealed class Report
        {
            public bool Active;
            public Vector2 From;
            public int WeaponId;
            public int Victims;
            public int VictimMask;
            public int BestHit;
            public float FarthestVictim;
            public bool SelfHit;
            public int Kills;
            public int Bounces;
            public float ClosestMiss;
        }

        private readonly Report[] _reports;

        public ShotCommentary(int seats)
        {
            _reports = new Report[seats];
            for (int i = 0; i < seats; i++) _reports[i] = new Report();
        }

        public void Handle(SimEvent e, MatchSimulation sim)
        {
            switch (e.Kind)
            {
                case SimEventKind.ShotFired when Valid(e.PlayerIndex):
                {
                    Report report = _reports[e.PlayerIndex];
                    report.Active = true;
                    report.From = FixConvert.ToVector2(e.Position);
                    report.WeaponId = e.Amount;
                    report.Victims = 0;
                    report.VictimMask = 0;
                    report.BestHit = 0;
                    report.FarthestVictim = 0f;
                    report.SelfHit = false;
                    report.Kills = 0;
                    report.Bounces = 0;
                    report.ClosestMiss = float.MaxValue;
                    break;
                }

                case SimEventKind.Bounced when Valid(e.PlayerIndex):
                    _reports[e.PlayerIndex].Bounces++;
                    break;

                case SimEventKind.Exploded when Valid(e.PlayerIndex):
                    NoteMiss(_reports[e.PlayerIndex], e, sim);
                    break;

                case SimEventKind.TankDamaged when Valid(e.SourceIndex):
                {
                    Report report = _reports[e.SourceIndex];
                    if (e.PlayerIndex == e.SourceIndex)
                    {
                        report.SelfHit = true;
                        break;
                    }

                    int bit = 1 << e.PlayerIndex;
                    if ((report.VictimMask & bit) == 0) report.Victims++;
                    report.VictimMask |= bit;
                    report.BestHit = Mathf.Max(report.BestHit, e.Amount);
                    report.FarthestVictim = Mathf.Max(report.FarthestVictim,
                        Mathf.Abs(FixConvert.ToVector2(e.Position).x - report.From.x));
                    break;
                }

                case SimEventKind.TankDestroyed when Valid(e.Amount) && e.Amount != e.PlayerIndex:
                    _reports[e.Amount].Kills++;
                    break;
            }
        }

        /// <summary>
        /// A finished shot's line, if it earned one. Call each frame after handling events; a shot is finished
        /// once none of its owner's shells are still flying.
        /// </summary>
        public bool TryResolve(MatchSimulation sim, out int owner, out string line)
        {
            for (int seat = 0; seat < _reports.Length; seat++)
            {
                Report report = _reports[seat];
                if (!report.Active || HasShellsInFlight(sim, seat)) continue;

                report.Active = false;
                line = Judge(report);
                if (line == null) continue;
                owner = seat;
                return true;
            }

            owner = -1;
            line = null;
            return false;
        }

        private static string Judge(Report r)
        {
            int weaponDamage = WeaponCatalog.Get(r.WeaponId).Damage;
            if (r.Kills >= 3) return "TRIPLE KILL!";
            if (r.Kills == 2) return "DOUBLE KILL!";
            if (r.Kills == 1 && r.Bounces > 0) return "RICOCHET KILL!";
            if (r.Kills == 1 && r.FarthestVictim >= LongShotDistance) return "SNIPER KILL!";
            if (r.Victims >= 2) return "MULTI-HIT!";
            if (r.Victims == 0 && r.SelfHit) return "OOPS! HIT YOURSELF";
            if (r.Victims >= 1 && weaponDamage > 0 && r.BestHit >= weaponDamage * 0.9f) return "BULLSEYE!";
            if (r.Victims >= 1 && r.FarthestVictim >= LongShotDistance) return "LONG SHOT!";
            if (r.Victims == 0 && r.ClosestMiss < SoCloseDistance) return "SO CLOSE!";
            return null;
        }

        /// <summary>How far outside the blast the nearest enemy was (0 or less means it was in the blast).</summary>
        private void NoteMiss(Report report, SimEvent e, MatchSimulation sim)
        {
            Vector2 at = FixConvert.ToVector2(e.Position);
            float reach = FixConvert.ToFloat(e.Radius) + FixConvert.ToFloat(MatchSimulation.TankHitRadius);
            for (int i = 0; i < sim.Tanks.Count; i++)
            {
                if (i == e.PlayerIndex || !sim.Tanks[i].IsAlive) continue;
                float gap = Vector2.Distance(at, FixConvert.ToVector2(MatchSimulation.CentreOf(sim.Tanks[i]))) - reach;
                report.ClosestMiss = Mathf.Min(report.ClosestMiss, gap);
            }
        }

        private static bool HasShellsInFlight(MatchSimulation sim, int owner)
        {
            foreach (ProjectileState shell in sim.Projectiles)
                if (shell.OwnerIndex == owner) return true;
            return false;
        }

        private bool Valid(int seat) => seat >= 0 && seat < _reports.Length;
    }
}
