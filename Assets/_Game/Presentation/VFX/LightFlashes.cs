using UnityEngine;

namespace Game.Presentation.VFX
{
    /// <summary>
    /// Brief point lights for blasts and muzzle flashes: the ground, tanks and debris around them light up in the
    /// blast's colour for a moment. A few pooled lights are reused; the oldest is taken when all are busy.
    /// </summary>
    /// <remarks>
    /// Only the 3D parts (ground top, tanks, shells, debris) are lit; sprites aren't, so the flash shows where the
    /// blast meets the world. The lights sit a little in front of the battlefield plane so they reach the faces
    /// that look at the camera.
    /// </remarks>
    public sealed class LightFlashes
    {
        private const int Count = 6;
        private const float InFront = -1.5f;

        private readonly Light[] _lights = new Light[Count];
        private readonly float[] _age = new float[Count];
        private readonly float[] _life = new float[Count];
        private readonly float[] _peak = new float[Count];
        private int _next;

        public LightFlashes(Transform parent)
        {
            for (int i = 0; i < Count; i++)
            {
                var go = new GameObject("BlastLight");
                go.transform.SetParent(parent, false);
                Light light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.shadows = LightShadows.None; // short and many: shadows from these would cost more than they show
                light.enabled = false;
                _lights[i] = light;
            }
        }

        /// <param name="reach">How far the light reaches, world units.</param>
        /// <param name="brightness">Peak intensity; about 4 for a muzzle flash, 10-20 for blasts.</param>
        public void Flash(Vector2 at, float reach, float brightness, Color color, float seconds)
        {
            brightness *= Common.Feel.Flash;
            int index = _next;
            for (int i = 0; i < Count; i++)
            {
                if (_lights[i].enabled) continue;
                index = i;
                break;
            }

            _next = (index + 1) % Count;
            Light light = _lights[index];
            light.transform.localPosition = new Vector3(at.x, at.y, InFront);
            light.range = reach;
            light.color = color;
            light.intensity = brightness;
            light.enabled = true;
            _age[index] = 0f;
            _life[index] = Mathf.Max(0.05f, seconds);
            _peak[index] = brightness;
        }

        public void Update(float deltaTime)
        {
            for (int i = 0; i < Count; i++)
            {
                if (!_lights[i].enabled) continue;
                _age[i] += deltaTime;
                float t = _age[i] / _life[i];
                if (t >= 1f)
                {
                    _lights[i].enabled = false;
                    continue;
                }

                // Instant on, quick fall-off: a flash, not a lamp fading.
                float k = 1f - t;
                _lights[i].intensity = _peak[i] * k * k;
            }
        }
    }
}
