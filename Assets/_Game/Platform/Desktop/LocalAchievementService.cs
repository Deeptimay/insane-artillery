using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Platform.Desktop
{
    /// <summary>
    /// Records achievements in a local save. A stand-in until the Steam implementation exists; it lets
    /// the unlock logic be played and tested now.
    /// </summary>
    public sealed class LocalAchievementService : IAchievementService
    {
        private const string SaveKey = "achievements";

        private readonly ISaveService _save;
        private readonly HashSet<string> _unlocked = new HashSet<string>();

        [Serializable]
        private class SaveData
        {
            public List<string> unlocked = new List<string>();
        }

        public LocalAchievementService(ISaveService save)
        {
            _save = save;
            if (_save.TryLoad(SaveKey, out string json))
            {
                SaveData data = JsonUtility.FromJson<SaveData>(json);
                if (data?.unlocked != null) _unlocked.UnionWith(data.unlocked);
            }
        }

        public bool IsUnlocked(string achievementId) => _unlocked.Contains(achievementId);

        public void Unlock(string achievementId)
        {
            if (!_unlocked.Add(achievementId)) return;

            Debug.Log($"Achievement unlocked: {achievementId}");
            _save.Save(SaveKey, JsonUtility.ToJson(new SaveData { unlocked = new List<string>(_unlocked) }));
        }
    }
}
