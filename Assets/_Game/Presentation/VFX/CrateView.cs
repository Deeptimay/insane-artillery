using System.Collections.Generic;
using Game.Core.Simulation;
using Game.Presentation.Common;
using UnityEngine;

namespace Game.Presentation.VFX
{
    /// <summary>
    /// Draws the supply crates. In the simulation a crate is on the ground the moment it drops; here it floats down
    /// under a parachute first, which is only a show: it can already be collected while it's still "falling".
    /// </summary>
    public sealed class CrateView
    {
        private const float DropHeight = 45f;
        private const float FallSpeed = 9f;
        private const float CrateSize = 2f;

        private static readonly Color Wood = new Color(0.72f, 0.5f, 0.28f);
        private static readonly Color Band = new Color(0.98f, 0.8f, 0.25f);
        private static readonly Color KitBody = new Color(0.95f, 0.95f, 0.92f);
        private static readonly Color KitCross = new Color(0.9f, 0.2f, 0.2f);
        private static readonly Color Canopy = new Color(1f, 0.55f, 0.2f);

        private sealed class Visual
        {
            public Transform Root;
            public Transform Chute;
            public float Height; // above the ground, while falling
            public float Age;
        }

        private readonly Transform _parent;
        private readonly Dictionary<int, Visual> _visuals = new Dictionary<int, Visual>();
        private readonly List<int> _gone = new List<int>();

        public CrateView(Transform parent) => _parent = parent;

        public void Sync(IReadOnlyList<CrateState> crates, float deltaTime)
        {
            foreach (CrateState crate in crates)
            {
                if (!_visuals.TryGetValue(crate.Id, out Visual visual))
                {
                    visual = Create(crate);
                    _visuals.Add(crate.Id, visual);
                }

                visual.Age += deltaTime;
                visual.Height = Mathf.Max(0f, visual.Height - FallSpeed * deltaTime);
                bool falling = visual.Height > 0f;
                float sway = falling ? Mathf.Sin(visual.Age * 2.2f) * 8f : 0f;

                Vector2 ground = FixConvert.ToVector2(crate.Position);
                visual.Root.localPosition = new Vector3(ground.x, ground.y + visual.Height, 0f);
                visual.Root.localRotation = Quaternion.Euler(0f, 0f, sway);
                visual.Chute.gameObject.SetActive(falling);
            }

            // Anything the simulation no longer has was collected.
            _gone.Clear();
            foreach (KeyValuePair<int, Visual> pair in _visuals)
                if (!Contains(crates, pair.Key)) _gone.Add(pair.Key);
            foreach (int id in _gone)
            {
                Object.Destroy(_visuals[id].Root.gameObject);
                _visuals.Remove(id);
            }
        }

        public void Clear()
        {
            foreach (Visual visual in _visuals.Values) Object.Destroy(visual.Root.gameObject);
            _visuals.Clear();
        }

        private Visual Create(CrateState crate)
        {
            var root = new GameObject("Crate " + crate.Id).transform;
            root.SetParent(_parent, false);
            bool kit = crate.WeaponId == CrateState.RepairKit;

            SpriteRenderer body = SpriteFactory.CreateRenderer("Body", root, ProceduralSprites.ShadedBox, kit ? KitBody : Wood, 14);
            body.transform.localPosition = new Vector3(0f, CrateSize / 2f, 0f);
            body.transform.localScale = new Vector3(CrateSize, CrateSize, 1f);

            if (kit)
            {
                Bar(root, KitCross, new Vector2(0f, CrateSize / 2f), new Vector2(CrateSize * 0.7f, CrateSize * 0.22f));
                Bar(root, KitCross, new Vector2(0f, CrateSize / 2f), new Vector2(CrateSize * 0.22f, CrateSize * 0.7f));
            }
            else
            {
                Bar(root, Band, new Vector2(0f, CrateSize / 2f), new Vector2(CrateSize, CrateSize * 0.2f));
                Bar(root, Band, new Vector2(0f, CrateSize / 2f), new Vector2(CrateSize * 0.2f, CrateSize));
            }

            // Parachute: a squashed dome on four cords.
            var chute = new GameObject("Chute").transform;
            chute.SetParent(root, false);
            SpriteRenderer canopy = SpriteFactory.CreateRenderer("Canopy", chute, ProceduralSprites.ShadedBall, Canopy, 13);
            canopy.transform.localPosition = new Vector3(0f, CrateSize + 4f, 0f);
            canopy.transform.localScale = new Vector3(6f, 2.4f, 1f);
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                SpriteRenderer cord = SpriteFactory.CreateRenderer("Cord", chute, SpriteFactory.Square, new Color(1f, 1f, 1f, 0.7f), 13);
                // From the crate's top corner up to the canopy's rim.
                cord.transform.localPosition = new Vector3(side * 2f, CrateSize + 1.75f, 0f);
                cord.transform.localRotation = Quaternion.Euler(0f, 0f, side * -30f);
                cord.transform.localScale = new Vector3(0.08f, 4f, 1f);
            }

            return new Visual { Root = root, Chute = chute, Height = DropHeight };
        }

        private static void Bar(Transform parent, Color color, Vector2 at, Vector2 size)
        {
            SpriteRenderer bar = SpriteFactory.CreateRenderer("Band", parent, SpriteFactory.Square, color, 15);
            bar.transform.localPosition = at;
            bar.transform.localScale = new Vector3(size.x, size.y, 1f);
        }

        private static bool Contains(IReadOnlyList<CrateState> crates, int id)
        {
            foreach (CrateState crate in crates)
                if (crate.Id == id) return true;
            return false;
        }
    }
}
