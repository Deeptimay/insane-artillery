using System.Collections.Generic;
using UnityEngine;

namespace Game.Presentation.Common
{
    /// <summary>
    /// Destroys meshes, textures and materials made in code when the GameObject holding this is destroyed.
    /// </summary>
    /// <remarks>
    /// Assets created at runtime aren't freed with the objects that use them. Views that don't have a Dispose
    /// (the backdrop is rebuilt for every menu screen and match) attach this to their root instead, so nothing
    /// piles up in memory. OnDestroy is the Unity callback that runs when the GameObject is destroyed.
    /// </remarks>
    public sealed class OwnedAssets : MonoBehaviour
    {
        private readonly List<Object> _assets = new List<Object>();

        public static OwnedAssets On(GameObject owner) =>
            owner.TryGetComponent(out OwnedAssets existing) ? existing : owner.AddComponent<OwnedAssets>();

        public T Add<T>(T asset) where T : Object
        {
            _assets.Add(asset);
            return asset;
        }

        private void OnDestroy()
        {
            foreach (Object asset in _assets)
                if (asset != null) Destroy(asset);
            _assets.Clear();
        }
    }
}
