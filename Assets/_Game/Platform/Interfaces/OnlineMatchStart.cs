using Game.Core.Rules;
using Game.Core.Simulation;

namespace Game.Platform
{
    /// <summary>
    /// What the host tells each peer when a match begins. With these values and the same command stream,
    /// every peer builds an identical simulation.
    /// </summary>
    public sealed class OnlineMatchStart
    {
        public OnlineMatchStart(ulong seed, int playerCount, TerrainStyle terrain, bool windEnabled,
            int cpuSeatMask, CpuDifficulty cpuDifficulty, int localSeat, string[] names = null)
        {
            Names = names ?? new string[0];
            Seed = seed;
            PlayerCount = playerCount;
            Terrain = terrain;
            WindEnabled = windEnabled;
            CpuSeatMask = cpuSeatMask;
            CpuDifficulty = cpuDifficulty;
            LocalSeat = localSeat;
        }

        public ulong Seed { get; }
        public int PlayerCount { get; }
        /// <summary>May be Random: every peer resolves it from the same seed, so they get the same map.</summary>
        public TerrainStyle Terrain { get; }
        public bool WindEnabled { get; }

        /// <summary>Bit n set = seat n is a CPU, planned by the host.</summary>
        public int CpuSeatMask { get; }

        public CpuDifficulty CpuDifficulty { get; }

        /// <summary>The seat this machine's player controls. Differs per peer.</summary>
        public int LocalSeat { get; }

        /// <summary>Players' chosen names by seat. Missing or empty entries mean "use the default name".</summary>
        public string[] Names { get; }

        public bool IsCpuSeat(int seat) => (CpuSeatMask & (1 << seat)) != 0;

        public string NameOf(int seat) => seat >= 0 && seat < Names.Length ? Names[seat] ?? "" : "";

        public MatchSettings ToMatchSettings() => new MatchSettings(Seed, PlayerCount, Terrain, WindEnabled);

        public OnlineMatchStart ForSeat(int seat) =>
            new OnlineMatchStart(Seed, PlayerCount, Terrain, WindEnabled, CpuSeatMask, CpuDifficulty, seat, Names);

        /// <summary>The same start with the players' names filled in by seat.</summary>
        public OnlineMatchStart WithNames(string[] names) =>
            new OnlineMatchStart(Seed, PlayerCount, Terrain, WindEnabled, CpuSeatMask, CpuDifficulty, LocalSeat, names);
    }
}
