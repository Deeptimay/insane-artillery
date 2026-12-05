using System;
using Game.Core.Rules;
using Game.Core.Simulation;
using Game.Platform;
using UnityEngine;

namespace Game.Presentation.App
{
    /// <summary>The last menu choices, saved so the next session starts where the player left off.</summary>
    [Serializable]
    public sealed class MenuPreferences
    {
        private const string SaveKey = "menu";

        // Public fields because JsonUtility only serialises fields, not properties.
        public int playerCount = 2;
        public int cpuSeatMask = 0b10; // player 2 is a CPU by default, so one person can play immediately
        public int cpuDifficulty = (int)CpuDifficulty.Normal;
        public int terrain = (int)TerrainStyle.Random;
        public bool wind = true;
        public int onlineCpuPlayers;
        public bool vibration = true;
        public bool lively; // false = Calm, the default feel (see Feel)

        /// <summary>The name shown to other players online; asked for when hosting or joining.</summary>
        public string playerName = "";

        // Quick modes (see MenuMode). Custom uses playerCount and cpuSeatMask above.
        public int mode = (int)MenuMode.VsCpu;
        public int cpuOpponents = 1;
        public int friendCount = 2;
        public bool shareController;
        public int practicePlayers = 1;
        public int practiceDummies = 3;

        public MenuMode Mode => (MenuMode)mode;
        public TerrainStyle Terrain => (TerrainStyle)terrain;

        public CpuDifficulty Difficulty => (CpuDifficulty)cpuDifficulty;

        public bool IsCpu(int seat) => (cpuSeatMask & (1 << seat)) != 0;

        public void SetCpu(int seat, bool cpu)
        {
            if (cpu) cpuSeatMask |= 1 << seat;
            else cpuSeatMask &= ~(1 << seat);
        }

        public static MenuPreferences Load(ISaveService save)
        {
            if (save.TryLoad(SaveKey, out string json))
            {
                try
                {
                    MenuPreferences loaded = JsonUtility.FromJson<MenuPreferences>(json);
                    if (loaded != null)
                    {
                        loaded.playerCount = Mathf.Clamp(loaded.playerCount, MatchSettings.MinPlayers, MatchSettings.MaxPlayers);
                        loaded.cpuDifficulty = Mathf.Clamp(loaded.cpuDifficulty, 0, 2);
                        loaded.mode = Mathf.Clamp(loaded.mode, 0, 3);
                        loaded.terrain = Mathf.Clamp(loaded.terrain, 0, (int)TerrainStyle.Flat);
                        loaded.practicePlayers = Mathf.Clamp(loaded.practicePlayers, 1, 4);
                        loaded.practiceDummies = Mathf.Clamp(loaded.practiceDummies, 1, MatchSettings.MaxPlayers - loaded.practicePlayers);
                        loaded.cpuOpponents = Mathf.Clamp(loaded.cpuOpponents, 1, MatchSettings.MaxPlayers - 1);
                        loaded.friendCount = Mathf.Clamp(loaded.friendCount, MatchSettings.MinPlayers, MatchSettings.MaxPlayers);
                        return loaded;
                    }
                }
                catch (ArgumentException)
                {
                    // A corrupt preferences file shouldn't stop the game starting; fall back to defaults.
                }
            }

            return new MenuPreferences();
        }

        public void Save(ISaveService save) => save.Save(SaveKey, JsonUtility.ToJson(this));
    }
}
