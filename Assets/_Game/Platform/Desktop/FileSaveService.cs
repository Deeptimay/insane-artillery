using System.IO;
using UnityEngine;

namespace Game.Platform.Desktop
{
    /// <summary>Saves each key as a text file in the OS's per-user app data folder.</summary>
    public sealed class FileSaveService : ISaveService
    {
        private readonly string _folder;

        public FileSaveService() : this(Path.Combine(Application.persistentDataPath, "saves"))
        {
        }

        public FileSaveService(string folder)
        {
            _folder = folder;
            Directory.CreateDirectory(_folder);
        }

        public bool TryLoad(string key, out string data)
        {
            string path = PathFor(key);
            if (!File.Exists(path))
            {
                data = null;
                return false;
            }

            data = File.ReadAllText(path);
            return true;
        }

        public void Save(string key, string data)
        {
            // Write to a temp file and swap it in, so a crash mid-write can't leave a half-written save.
            string path = PathFor(key);
            string temp = path + ".tmp";
            File.WriteAllText(temp, data);
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
        }

        private string PathFor(string key) => Path.Combine(_folder, key + ".json");
    }
}
