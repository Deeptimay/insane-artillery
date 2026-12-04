using System;
using Game.Core.Simulation;

namespace Game.Core.Rules
{
    /// <summary>
    /// Everything needed to start an identical match on every machine. Online, the host sends these values
    /// once at the start; after that only ShotCommands travel.
    /// </summary>
    public sealed class MatchSettings
    {
        public const int MinPlayers = 2;
        public const int MaxPlayers = 8;
        public const int DefaultStartingHealth = 100;

        public MatchSettings(ulong seed, int playerCount, TerrainStyle terrain = TerrainStyle.Random, bool windEnabled = true,
            int startingHealth = DefaultStartingHealth, bool practice = false, int dummyCount = 0)
        {
            if (playerCount < MinPlayers || playerCount > MaxPlayers)
                throw new ArgumentOutOfRangeException(nameof(playerCount), $"Must be {MinPlayers}-{MaxPlayers}.");
            if (startingHealth <= 0)
                throw new ArgumentOutOfRangeException(nameof(startingHealth), "Must be positive.");
            if (dummyCount < 0 || dummyCount >= playerCount || (dummyCount > 0 && !practice))
                throw new ArgumentOutOfRangeException(nameof(dummyCount), "Dummies need practice mode and at least one player.");

            Seed = seed;
            PlayerCount = playerCount;
            Terrain = terrain;
            WindEnabled = windEnabled;
            StartingHealth = startingHealth;
            Practice = practice;
            DummyCount = dummyCount;
        }

        public ulong Seed { get; }
        public int PlayerCount { get; }
        /// <summary>Requested terrain; Random lets the match's seed pick (see MatchSimulation.TerrainStyle).</summary>
        public TerrainStyle Terrain { get; }
        public bool WindEnabled { get; }
        public int StartingHealth { get; }

        /// <summary>
        /// Practice rules: no turns (anyone fires whenever their reload is ready), unlimited ammo, and damage
        /// is reported but never taken, so health stays full and the match never ends.
        /// </summary>
        public bool Practice { get; }

        /// <summary>
        /// Practice only: the last this-many tanks are target dummies. They never shoot, they take damage
        /// and get destroyed, then respawn somewhere new. Players' own tanks stay at full health.
        /// </summary>
        public int DummyCount { get; }

        public bool IsDummy(int playerIndex) => playerIndex >= PlayerCount - DummyCount;

        /// <summary>Same settings on a new seed, for rematches and restarts (fresh terrain).</summary>
        public MatchSettings WithSeed(ulong seed) =>
            new MatchSettings(seed, PlayerCount, Terrain, WindEnabled, StartingHealth, Practice, DummyCount);
    }
}
