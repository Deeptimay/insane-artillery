using System;
using System.Collections.Generic;
using Game.Core.Simulation;
using Game.Presentation.Common;
using UnityEngine;

namespace Game.Presentation.VFX
{
    /// <summary>
    /// Draws every shell in flight in its weapon's style (colour, glow, shape, spin, pulse, ribbon trail). Views are
    /// matched to shells by id, so when one fragment explodes the others keep their own trails. Objects are pooled.
    /// </summary>
    /// <remarks>
    /// The shell itself is a lit 3D body (it catches the sun and casts a shadow); its glow, hot core and trail are
    /// sprites. The core sits just in front of the body so it isn't hidden inside it.
    /// </remarks>
    public sealed class ProjectileView
    {
        private sealed class ShellView
        {
            public Transform Root;
            public Transform Body;
            public MeshRenderer BodyRenderer;
            public SpriteRenderer Glow;
            public SpriteRenderer Core;
            public TrailRenderer Trail;
            public SpriteRenderer Indicator;
            public WeaponStyle Style;
            public float Spin;
            public float Age;
        }

        private readonly Transform _parent;
        private readonly Func<int, Color> _ownerColor;
        private readonly Camera _camera;
        private readonly float _coveredTop;
        private readonly Dictionary<int, ShellView> _active = new Dictionary<int, ShellView>();
        private readonly Stack<ShellView> _free = new Stack<ShellView>();
        private readonly HashSet<int> _alive = new HashSet<int>();
        private readonly List<int> _expired = new List<int>();

        /// <param name="ownerColor">Seat colour, for weapons drawn in their shooter's colour.</param>
        /// <param name="coveredTop">Fraction of the screen hidden by the top HUD; off-screen markers sit below it.</param>
        public ProjectileView(Transform parent, Func<int, Color> ownerColor, Camera camera, float coveredTop)
        {
            _parent = parent;
            _ownerColor = ownerColor;
            _camera = camera;
            _coveredTop = coveredTop;
        }

        public void Sync(IReadOnlyList<ProjectileState> shells, float deltaTime)
        {
            _alive.Clear();
            foreach (ProjectileState state in shells)
            {
                _alive.Add(state.Id);
                Vector2 position = FixConvert.ToVector2(state.Position);

                if (!_active.TryGetValue(state.Id, out ShellView view))
                {
                    view = _free.Count > 0 ? _free.Pop() : CreateShell();
                    Dress(view, state);
                    view.Root.localPosition = position;
                    view.Trail.Clear(); // wipe the trail left over from the pooled object's previous shell
                    view.Root.gameObject.SetActive(true);
                    _active.Add(state.Id, view);
                }

                Animate(view, state, position, deltaTime);
                ShowIndicator(view, position);
            }

            _expired.Clear();
            foreach (int id in _active.Keys)
                if (!_alive.Contains(id)) _expired.Add(id);

            foreach (int id in _expired)
            {
                ShellView view = _active[id];
                view.Root.gameObject.SetActive(false);
                view.Indicator.gameObject.SetActive(false);
                _active.Remove(id);
                _free.Push(view);
            }
        }

        private void Dress(ShellView view, ProjectileState state)
        {
            WeaponStyle style = WeaponLook.For(state.WeaponId);
            view.Style = style;
            view.Age = 0f;
            view.Spin = 0f;

            Color shell = style.Shell, glow = style.Glow, trail = style.Trail;
            if (style.OwnerColoured)
            {
                Color owner = _ownerColor(state.OwnerIndex);
                shell = Color.Lerp(owner, Color.black, 0.15f);
                glow = new Color(owner.r, owner.g, owner.b, glow.a);
                trail = new Color(owner.r, owner.g, owner.b, trail.a);
            }

            // Fragments (Seedpod pieces, Popcorn kernels) are smaller than the shell they came from.
            float size = style.Size * (state.IsFragment ? 0.65f : 1f);
            MeshFactory.SetColor(view.BodyRenderer, shell);
            view.Body.localScale = BodyScale(style, size, 1f);
            view.Glow.color = glow;
            view.Glow.transform.localScale = Vector3.one * size * 3.2f;
            view.Core.color = Color.Lerp(glow, Color.white, 0.6f);
            view.Core.transform.localScale = Vector3.one * size * 0.45f;
            view.Core.transform.localPosition = new Vector3(0f, 0f, -size * 0.6f);
            view.Trail.startColor = trail;
            view.Trail.endColor = new Color(trail.r, trail.g, trail.b, 0f);
            view.Trail.widthMultiplier = 0.35f * size / 0.8f;
            view.Indicator.color = new Color(glow.r, glow.g, glow.b, 1f);
        }

        /// <summary>
        /// A shell above the top of the view gets an arrow at the top of the visible area, right above it, so the
        /// player never loses track of a high lob. It shrinks the higher the shell is.
        /// </summary>
        private void ShowIndicator(ShellView view, Vector2 position)
        {
            if (_camera == null) return;
            // Worked out in viewport space (0..1 across the screen) because the tilted perspective view shows a
            // little less above its centre than below it.
            float visibleTop = 1f - _coveredTop;
            Vector3 viewport = _camera.WorldToViewportPoint(position);
            bool above = viewport.z > 0f && viewport.y > visibleTop;
            view.Indicator.gameObject.SetActive(above);
            if (!above) return;

            float size = CameraControl.CameraRig.HalfHeightAt(_camera);
            Vector2 edge = CameraControl.CameraRig.PointAt(_camera, new Vector2(Mathf.Clamp(viewport.x, 0.02f, 0.98f), visibleTop));
            float scale = size * 0.05f * Mathf.Lerp(1f, 0.55f, Mathf.Clamp01((position.y - edge.y) / 40f));
            Transform arrow = view.Indicator.transform;
            arrow.localPosition = new Vector3(edge.x, edge.y - scale * 0.8f, 0f);
            arrow.localScale = new Vector3(scale, scale, 1f);
        }

        private static void Animate(ShellView view, ProjectileState state, Vector2 position, float deltaTime)
        {
            WeaponStyle style = view.Style;
            view.Age += deltaTime;
            view.Root.localPosition = position;

            // Point along the flight path; spinners also turn about their own axis on top of that.
            Vector2 velocity = FixConvert.ToVector2(state.Velocity);
            float heading = velocity.sqrMagnitude > 0.01f ? Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg : 0f;
            view.Spin += style.Spin * deltaTime;
            bool round = style.Stretch == Vector2.one;
            // In 3D a spinner can tumble end over end too, not just turn flat on the screen.
            view.Body.localRotation = round
                ? Quaternion.Euler(view.Spin * 0.6f, 0f, view.Spin)
                : Quaternion.Euler(0f, 0f, heading) * Quaternion.Euler(view.Spin, 0f, 0f);

            // A drill bit's spin reads as its body flickering thinner and fatter.
            if (state.WeaponId == Game.Core.Weapons.WeaponCatalog.DrillId)
            {
                float size = style.Size * (state.IsFragment ? 0.65f : 1f);
                float twist = 0.75f + 0.25f * Mathf.Abs(Mathf.Sin(view.Age * 40f));
                view.Body.localScale = BodyScale(style, size, twist);
            }

            float pulse = style.Pulse ? 1f + 0.3f * Mathf.Sin(view.Age * 14f) : 1f;
            float glowSize = style.Size * (state.IsFragment ? 0.65f : 1f) * 3.2f * pulse;
            view.Glow.transform.localScale = new Vector3(glowSize, glowSize, 1f);

            // Underground the shell is only a dim glow under the surface: the dirt it throws up tells the story.
            bool under = state.IsBurrowing;
            view.BodyRenderer.enabled = !under;
            view.Core.enabled = !under;
            view.Trail.emitting = !under;
        }

        /// <summary>Length along the flight path, height, and depth (as thick as the thinner of the two).</summary>
        private static Vector3 BodyScale(WeaponStyle style, float size, float squeeze)
        {
            float height = size * style.Stretch.y * squeeze;
            return new Vector3(size * style.Stretch.x, height, Mathf.Min(size * style.Stretch.x, height));
        }

        private ShellView CreateShell()
        {
            var root = new GameObject("Shell").transform;
            root.SetParent(_parent, false);

            SpriteRenderer glow = SpriteFactory.CreateRenderer("Glow", root, ProceduralSprites.SoftDot, Color.white, 19);
            MeshRenderer body = MeshFactory.CreatePart("Body", root, PrimitiveType.Sphere, Color.white);
            // A hot bright centre makes the shell pop against both sky and ground.
            SpriteRenderer core = SpriteFactory.CreateRenderer("Core", root, ProceduralSprites.SoftDot, Color.white, 21);

            var trail = root.gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = SpriteFactory.SpriteMaterial;
            trail.time = 0.5f;
            trail.minVertexDistance = 0.2f;
            trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            trail.sortingOrder = 19;
            root.gameObject.SetActive(false);

            // Separate from the shell (which is off-screen when this shows). The chevron sprite points down, so
            // it's turned over to point up at the shell.
            SpriteRenderer indicator = SpriteFactory.CreateRenderer("OffscreenMarker", _parent, ProceduralSprites.Chevron, Color.white, 40);
            indicator.transform.localRotation = Quaternion.Euler(0f, 0f, 180f);
            indicator.gameObject.SetActive(false);

            return new ShellView
            {
                Root = root, Body = body.transform, BodyRenderer = body, Glow = glow, Core = core, Trail = trail,
                Indicator = indicator,
            };
        }
    }
}
