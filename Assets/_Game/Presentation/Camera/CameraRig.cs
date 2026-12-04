using UnityEngine;

namespace Game.Presentation.CameraControl
{
    /// <summary>
    /// Owns the camera. By default it shows the whole battlefield (menus). During a match a director calls
    /// <see cref="Frame"/> every frame with the area worth showing, and the camera glides there: position and
    /// zoom are smoothed so cuts never feel jarring. It never shows past the map's sides or below the ground.
    /// </summary>
    public sealed class CameraRig
    {
        public static readonly Color SkyTop = new Color(0.36f, 0.58f, 0.86f);
        public static readonly Color SkyBottom = new Color(0.80f, 0.88f, 0.95f);

        private const float Margin = 1.04f;
        private const float ShakeDecayPerSecond = 3f;
        private const float PunchStrength = 0.07f;
        private const float PunchDecayPerSecond = 3.5f;
        private const float MoveSmoothSeconds = 0.35f;
        private const float ZoomSmoothSeconds = 0.45f;
        private const float GroundMargin = 2f;     // how far below y = 0 the view may reach
        private const float SkyHeadroom = 1.3f;    // the sky art covers up to 1.3x the map height

        private Vector2 _worldSize = new Vector2(160, 100);
        private float _shake;
        private float _punch;
        private Rect? _focus;
        private Vector2 _position;
        private float _size;
        private Vector2 _velocity;
        private float _zoomVelocity;
        private bool _snap = true;
        private float _coveredBottom;
        private float _coveredTop;

        private CameraRig(Camera camera)
        {
            Camera = camera;
        }

        public Camera Camera { get; }

        /// <summary>Raised at the end of each Update with the smoothed centre and the frame time (for parallax).</summary>
        public event System.Action<Vector2, float> Moved;

        /// <summary>The smoothed centre of the view, before shake: parallax layers follow this.</summary>
        public Vector2 Position => _position;

        /// <summary>Smallest view height (world units) the director may zoom to.</summary>
        public float MinViewHeight { get; set; } = 30f;

        public static CameraRig Create()
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                camera = go.AddComponent<Camera>();
            }

            if (Object.FindAnyObjectByType<AudioListener>() == null) camera.gameObject.AddComponent<AudioListener>();

            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = SkyTop;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 100f;
            return new CameraRig(camera);
        }

        /// <summary>New world: show all of it, immediately, until someone asks for a closer frame.</summary>
        public void FitWorld(Vector2 size)
        {
            _worldSize = size;
            _focus = null;
            _snap = true;
            Update(0f);
        }

        /// <summary>
        /// Fractions of the screen height hidden behind HUD at the bottom and top. Framed areas are fitted into
        /// the visible band between them, so nothing important ends up under the aim panel or player cards.
        /// </summary>
        public void SetCoveredScreen(float bottom, float top)
        {
            _coveredBottom = Mathf.Clamp(bottom, 0f, 0.4f);
            _coveredTop = Mathf.Clamp(top, 0f, 0.4f);
        }

        /// <summary>The area to show this frame. Call every frame; it stays in effect until the next call.</summary>
        public void Frame(Rect area) => _focus = area;

        /// <summary>Go back to showing the whole map (smoothly).</summary>
        public void ShowWholeWorld() => _focus = null;

        public void Shake(float amount) => _shake = Mathf.Max(_shake, amount);

        /// <summary>A quick zoom-in that springs back: makes a big hit land. 1 = strong (about 7% closer).</summary>
        public void Punch(float amount) => _punch = Mathf.Max(_punch, Mathf.Clamp01(amount));

        public void Update(float deltaTime)
        {
            float fullSize = FullSize();
            Vector2 targetPosition;
            float targetSize;

            if (_focus is Rect focus)
            {
                // Orthographic size is half the view height; the width follows from the window's aspect.
                // The focus must fit in the visible band, not the whole screen.
                float aspect = Mathf.Max(0.1f, Camera.aspect);
                float visible = 1f - _coveredBottom - _coveredTop;
                targetSize = Mathf.Max(focus.height / 2f / visible, focus.width / 2f / aspect, MinViewHeight / 2f) * Margin;
                targetSize = Mathf.Min(targetSize, fullSize / visible);
                // Shift the camera so the focus sits in the middle of the visible band: if more is covered at the
                // bottom, the band's middle is above the screen's middle, so the camera goes lower.
                targetPosition = focus.center - new Vector2(0f, (_coveredBottom - _coveredTop) * targetSize);
            }
            else
            {
                targetSize = fullSize;
                targetPosition = _worldSize / 2f;
            }

            if (_snap || deltaTime <= 0f)
            {
                _size = targetSize;
                _position = Clamp(targetPosition, targetSize);
                _velocity = Vector2.zero;
                _zoomVelocity = 0f;
                _snap = false;
            }
            else
            {
                // SmoothDamp eases in and out like a camera operator would, instead of a robotic linear slide.
                _size = Mathf.SmoothDamp(_size, targetSize, ref _zoomVelocity, ZoomSmoothSeconds, Mathf.Infinity, deltaTime);
                _position = Vector2.SmoothDamp(_position, Clamp(targetPosition, _size), ref _velocity, MoveSmoothSeconds,
                    Mathf.Infinity, deltaTime);
                _position = Clamp(_position, _size);
            }

            // The punch is applied on top of the smoothed zoom, so it's instant in and eases out on its own.
            _punch = Mathf.Max(0f, _punch - PunchDecayPerSecond * deltaTime);
            Camera.orthographicSize = _size * (1f - PunchStrength * _punch * _punch);

            _shake = Mathf.Max(0f, _shake - _shake * ShakeDecayPerSecond * deltaTime - 0.01f * deltaTime);
            // Shake is scaled by zoom so a close-up doesn't shake far more on screen than the wide view.
            float shakeScale = _size / Mathf.Max(1f, fullSize);
            Vector2 offset = _shake > 0.001f ? Random.insideUnitCircle * (_shake * Mathf.Lerp(0.6f, 1f, shakeScale)) : Vector2.zero;
            Camera.transform.position = new Vector3(_position.x + offset.x, _position.y + offset.y, -10f);
            Moved?.Invoke(_position, deltaTime);
        }

        /// <summary>Orthographic size that fits the whole world on screen at the current aspect.</summary>
        private float FullSize()
        {
            float halfHeightNeeded = _worldSize.y / 2f;
            float halfWidthNeeded = _worldSize.x / 2f / Mathf.Max(0.1f, Camera.aspect);
            return Mathf.Max(halfHeightNeeded, halfWidthNeeded) * Margin;
        }

        /// <summary>Keeps the view inside the map horizontally, above the ground's base and under the sky's top.</summary>
        private Vector2 Clamp(Vector2 centre, float size)
        {
            float halfWidth = size * Camera.aspect;
            float x = halfWidth * 2f >= _worldSize.x
                ? _worldSize.x / 2f
                : Mathf.Clamp(centre.x, halfWidth, _worldSize.x - halfWidth);

            // Low ground (everything blasted away) must still show above the bottom HUD: the view may reach
            // below y = 0 by the covered part of the screen. Bedrock is drawn there, so it's never empty.
            float bottom = -GroundMargin - _coveredBottom * size * 2f + size;
            float top = _worldSize.y * SkyHeadroom - size;
            float y = bottom >= top ? (bottom + top) / 2f : Mathf.Clamp(centre.y, bottom, top);
            return new Vector2(x, y);
        }
    }
}
