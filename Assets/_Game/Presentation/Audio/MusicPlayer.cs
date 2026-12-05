using System.Threading.Tasks;
using UnityEngine;

namespace Game.Presentation.Audio
{
    /// <summary>
    /// Plays the calm score everywhere: fuller on the menus, softer under a match. Its day and night versions
    /// play in step and crossfade as the sky changes, so dusk in the game also darkens the music.
    /// </summary>
    /// <remarks>
    /// A MonoBehaviour so it can fade on its own every frame (Update). Both versions are composed on background
    /// threads (Tasks) at start-up; Unity objects such as AudioClip may only be made on the main thread, so
    /// Update turns the finished samples into clips and starts them together.
    /// </remarks>
    public sealed class MusicPlayer : MonoBehaviour
    {
        private const float MenuLevel = 0.5f;
        private const float MatchLevel = 0.28f;
        private const float LevelPerSecond = 0.25f; // volume changes take a couple of seconds: nothing sudden

        private AudioSource _day;
        private AudioSource _night;
        private Task<float[]> _composingDay;
        private Task<float[]> _composingNight;
        private float _level;
        private float _target;
        private float _nightMix;

        public static MusicPlayer Create(GameObject host)
        {
            MusicPlayer player = host.AddComponent<MusicPlayer>();
            player._day = player.CreateSource(host);
            player._night = player.CreateSource(host);
            player._composingDay = Task.Run(() => MusicSynth.CalmScore(night: false));
            player._composingNight = Task.Run(() => MusicSynth.CalmScore(night: true));
            return player;
        }

        /// <summary>0 day .. 1 night: which version of the score is heard. Set by the sky.</summary>
        public float Night { get; set; }

        public void PlayMenu() => _target = MenuLevel;

        public void PlayMatch() => _target = MatchLevel;

        private AudioSource CreateSource(GameObject host)
        {
            AudioSource source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.volume = 0f;
            return source;
        }

        private void Update()
        {
            if (_composingDay != null && _composingDay.IsCompleted && _composingNight.IsCompleted)
            {
                if (_composingDay.Status == TaskStatus.RanToCompletion && _composingNight.Status == TaskStatus.RanToCompletion)
                {
                    _day.clip = ToClip("CalmDay", _composingDay.Result);
                    _night.clip = ToClip("CalmNight", _composingNight.Result);
                    // Same length and started on the same DSP tick, so the two stay perfectly in step.
                    double start = AudioSettings.dspTime + 0.1;
                    _day.PlayScheduled(start);
                    _night.PlayScheduled(start);
                }
                else
                {
                    Debug.LogWarning("Music could not be composed: " +
                                     (_composingDay.Exception ?? _composingNight.Exception)?.GetBaseException().Message);
                }

                _composingDay = _composingNight = null;
            }

            float deltaTime = Time.unscaledDeltaTime;
            _level = Mathf.MoveTowards(_level, _target, LevelPerSecond * deltaTime);
            _nightMix = Mathf.MoveTowards(_nightMix, Mathf.Clamp01(Night), 0.1f * deltaTime);
            // Equal-power crossfade: the total loudness stays the same through dusk and dawn.
            _day.volume = _level * Mathf.Cos(_nightMix * Mathf.PI / 2f);
            _night.volume = _level * Mathf.Sin(_nightMix * Mathf.PI / 2f);
        }

        private static AudioClip ToClip(string name, float[] samples)
        {
            AudioClip clip = AudioClip.Create(name, samples.Length, 1, MusicSynth.SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void OnDestroy()
        {
            if (_day != null && _day.clip != null) Destroy(_day.clip);
            if (_night != null && _night.clip != null) Destroy(_night.clip);
        }
    }
}
