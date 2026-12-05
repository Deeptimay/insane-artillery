using Game.Presentation.Common;
using Game.Presentation.Terrain;
using UnityEngine;

namespace Game.Presentation.VFX
{
    /// <summary>
    /// Weather in the air: snow over the highlands, leaves over green land, dust over deserts and canyons. Purely
    /// visual. Particles live around the camera's view and wrap from one edge to the other, so the screen always
    /// has the same amount whatever the zoom. Some drift in front of the tanks and some behind the ground for depth.
    /// </summary>
    public sealed class AmbientView
    {
        private sealed class Mote
        {
            public Transform Transform;
            public SpriteRenderer Renderer;
            public Vector2 Position;
            public float Fall;     // view heights per second, downwards
            public float Drift;    // view heights per second, sideways
            public float Size;     // in view heights
            public float Phase;
            public float Spin;
            public float Angle;
            public bool Front;
            public Color Base;
        }

        private static readonly Color[] LeafColors =
        {
            new Color(0.92f, 0.52f, 0.16f), new Color(0.82f, 0.27f, 0.16f),
            new Color(0.95f, 0.80f, 0.26f), new Color(0.48f, 0.66f, 0.22f),
        };

        private readonly AmbientKind _kind;
        private readonly Mote[] _motes;
        private bool _placed;

        /// <param name="density">More (or fewer) motes than usual: a snowstorm is about twice a normal snowfall.</param>
        public AmbientView(Transform parent, AmbientKind kind, Color dirt, float density = 1f)
        {
            _kind = kind;
            int count = Mathf.RoundToInt((kind == AmbientKind.Snow ? 150 : kind == AmbientKind.Dust ? 90 : 40) * density);
            _motes = new Mote[count];
            var root = new GameObject("Ambient").transform;
            root.SetParent(parent, false);

            Color dust = Color.Lerp(dirt, Color.white, 0.45f);
            for (int i = 0; i < count; i++)
            {
                // About a third drift in front of everything (bigger, faster, fainter); the rest behind the ground.
                bool front = i % 3 == 0;
                Sprite sprite = kind == AmbientKind.Leaves ? ProceduralSprites.Leaf : ProceduralSprites.SoftDot;
                Color color;
                switch (kind)
                {
                    case AmbientKind.Snow:
                        color = new Color(1f, 1f, 1f, front ? 0.75f : 0.9f);
                        break;
                    case AmbientKind.Dust:
                        // A few bright glints among the dull specks catch the light.
                        color = i % 7 == 0 ? new Color(1f, 0.95f, 0.8f, 0.7f) : new Color(dust.r, dust.g, dust.b, front ? 0.3f : 0.45f);
                        break;
                    default:
                        color = LeafColors[i % LeafColors.Length];
                        break;
                }

                SpriteRenderer renderer = SpriteFactory.CreateRenderer("Mote", root, sprite, color, front ? 45 : -20);
                float depth = front ? 1.6f : 1f;
                _motes[i] = new Mote
                {
                    Transform = renderer.transform,
                    Renderer = renderer,
                    Front = front,
                    Phase = Random.Range(0f, 100f),
                    Spin = Random.Range(-200f, 200f),
                    Angle = Random.Range(0f, 360f),
                    Size = depth * SizeFor(kind),
                    Fall = depth * FallFor(kind),
                    Drift = depth * Random.Range(-0.01f, 0.01f),
                    Base = color,
                };
            }
        }

        /// <summary>The light of the moment: motes are flat sprites, so they're dimmed by hand at night.</summary>
        public Color Tint { get; set; } = Color.white;

        /// <param name="windFraction">Wind as a fraction of the maximum, -1..1: everything leans with it.</param>
        public void Update(Camera camera, float windFraction, float deltaTime)
        {
            float viewHeight = CameraControl.CameraRig.HalfHeightAt(camera) * 2f;
            float viewWidth = viewHeight * camera.aspect;
            Vector2 centre = CameraControl.CameraRig.CentreAt(camera);
            float halfW = viewWidth * 0.55f, halfH = viewHeight * 0.55f;

            if (!_placed)
            {
                foreach (Mote mote in _motes)
                    mote.Position = centre + new Vector2(Random.Range(-halfW, halfW), Random.Range(-halfH, halfH));
                _placed = true;
            }

            float windPush = windFraction * (_kind == AmbientKind.Snow ? 0.08f : _kind == AmbientKind.Leaves ? 0.12f : 0.16f);
            // Dust never hangs still: with no wind it creeps along slowly anyway.
            if (_kind == AmbientKind.Dust && Mathf.Abs(windPush) < 0.03f) windPush = 0.03f;
            float time = Time.time;

            foreach (Mote mote in _motes)
            {
                float sway = _kind == AmbientKind.Leaves ? Mathf.Sin(time * 1.7f + mote.Phase) * 0.06f
                    : _kind == AmbientKind.Snow ? Mathf.Sin(time * 1.1f + mote.Phase) * 0.02f
                    : Mathf.Sin(time * 0.6f + mote.Phase) * 0.01f;
                float bob = _kind == AmbientKind.Dust ? Mathf.Cos(time * 0.9f + mote.Phase) * 0.01f : 0f;
                var velocity = new Vector2(mote.Drift + windPush * (mote.Front ? 1.3f : 1f) + sway, -mote.Fall + bob);
                mote.Position += velocity * viewHeight * deltaTime;

                // Wrap around the view so the screen stays evenly filled as the camera pans and zooms.
                if (mote.Position.x < centre.x - halfW) mote.Position.x += halfW * 2f;
                else if (mote.Position.x > centre.x + halfW) mote.Position.x -= halfW * 2f;
                if (mote.Position.y < centre.y - halfH) mote.Position.y += halfH * 2f;
                else if (mote.Position.y > centre.y + halfH) mote.Position.y -= halfH * 2f;

                Color tint = Tint;
                mote.Renderer.color = new Color(mote.Base.r * tint.r, mote.Base.g * tint.g, mote.Base.b * tint.b, mote.Base.a);
                float size = mote.Size * viewHeight;
                mote.Transform.localPosition = mote.Position;
                if (_kind == AmbientKind.Leaves)
                {
                    // Tumbling: spin plus a flutter that squashes the leaf as it turns edge-on.
                    mote.Angle += mote.Spin * deltaTime;
                    float flutter = Mathf.Lerp(0.25f, 1f, Mathf.Abs(Mathf.Cos(time * 3f + mote.Phase)));
                    mote.Transform.localRotation = Quaternion.Euler(0f, 0f, mote.Angle);
                    mote.Transform.localScale = new Vector3(size, size * flutter, 1f);
                }
                else
                {
                    mote.Transform.localScale = new Vector3(size, size, 1f);
                }
            }
        }

        private static float SizeFor(AmbientKind kind) => kind switch
        {
            AmbientKind.Snow => Random.Range(0.004f, 0.009f),
            AmbientKind.Dust => Random.Range(0.002f, 0.005f),
            _ => Random.Range(0.012f, 0.02f),
        };

        private static float FallFor(AmbientKind kind) => kind switch
        {
            AmbientKind.Snow => Random.Range(0.03f, 0.06f),
            AmbientKind.Dust => Random.Range(-0.004f, 0.006f),
            _ => Random.Range(0.035f, 0.07f),
        };
    }
}
