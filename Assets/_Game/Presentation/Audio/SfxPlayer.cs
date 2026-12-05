using Game.Presentation.Common;
using UnityEngine;

namespace Game.Presentation.Audio
{
    /// <summary>
    /// Plays the game's sounds. Gameplay code asks for a sound by meaning, not by clip, and says where it happened:
    /// sounds in the world are placed in stereo by where they are on screen, quieter once off screen or the
    /// further back they are (thunder over the mountains, birds in the distance). Menu sounds play centred.
    /// </summary>
    /// <remarks>
    /// Placement is worked out from the camera rather than with Unity's own 3D audio: the camera stands hundreds
    /// of units back, so to Unity's 3D sound everything would be nearly straight ahead and equally loud. Each
    /// world sound gets a voice from a small pool, because pan belongs to an AudioSource, not to a single sound
    /// played on it.
    ///
    /// Deliberately no filter components (low-pass, reverb): battle sounds started lagging when they were added,
    /// and they are the only audio processing the game had. Pan and volume are plain settings of a source with
    /// no processing behind them, so they cost nothing.
    /// Battle sounds have their own pool, so a bird call can never cut off an explosion.
    /// </remarks>
    public sealed class SfxPlayer
    {
        private const int BattleVoiceCount = 10;
        private const int AmbientVoiceCount = 8;

        private sealed class Voice
        {
            public AudioSource Source;

            // Where its sound comes from, so it stays put in the world while the camera moves (see Update).
            public bool Tracked;
            public Vector3 World;
            public float Volume;          // before placement
            public float ExtraDistance;
            public bool DepthCounts;
        }

        private sealed class Pool
        {
            public Voice[] Voices;
            public int Next;
        }

        private readonly Camera _camera;
        private readonly AudioSource _source;
        private readonly Pool _battle;
        private readonly Pool _ambient;
        private Pool _pool;                 // which pool PlayAt uses: battle while Battle() runs, ambient otherwise
        private readonly AudioClip _fire = SfxSynth.Fire();
        private readonly AudioClip _smallBoom = SfxSynth.Explosion(big: false);
        private readonly AudioClip _bigBoom = SfxSynth.Explosion(big: true);
        private readonly AudioClip _destroyed = SfxSynth.Destroyed();
        private readonly AudioClip _settle = SfxSynth.Settle();
        private readonly AudioClip[] _chimes = new AudioClip[5];
        private readonly AudioClip _bounce = SfxSynth.Bounce();
        private readonly AudioClip _split = SfxSynth.Split();
        private readonly AudioClip _mound = SfxSynth.Mound();
        private readonly AudioClip _turn = SfxSynth.TurnStart();
        private readonly AudioClip _click = SfxSynth.Click();
        private readonly AudioClip _confirm = SfxSynth.Confirm();
        private readonly AudioClip _thunder = SfxSynth.Thunder();
        private readonly AudioClip[] _calls = new AudioClip[SfxSynth.BirdCallKinds];
        private readonly AudioClip _bat = SfxSynth.BatSqueak();
        private readonly AudioClip _whistle = SfxSynth.FireworkWhistle();
        private readonly AudioClip _boom = SfxSynth.FireworkBoom(false);
        private readonly AudioClip _crackle = SfxSynth.FireworkBoom(true);
        private readonly AudioSource _rain;
        private readonly AudioSource _crickets;
        private readonly AudioSource _birdsong;

        /// <param name="host">The camera's GameObject: the listener, and where sounds are placed from.</param>
        public SfxPlayer(GameObject host)
        {
            _camera = host.GetComponent<Camera>();
            _source = host.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            for (int i = 0; i < _calls.Length; i++) _calls[i] = SfxSynth.BirdCall(i);
            for (int i = 0; i < _chimes.Length; i++) _chimes[i] = SfxSynth.Chime(i);

            _battle = CreatePool(host, BattleVoiceCount);
            _ambient = CreatePool(host, AmbientVoiceCount);
            _pool = _ambient;

            _rain = CreateLoop(host, SfxSynth.RainLoop());
            _crickets = CreateLoop(host, SfxSynth.CricketLoop());
            _birdsong = CreateLoop(host, SfxSynth.BirdsongLoop());
        }

        // Battle sounds: at their place on the battlefield, quieter when the feel is calm (see Battle).
        public void Fire(Vector2 at) => Battle(_fire, 0.8f, at);
        public void Explosion(float radius, Vector2 at) => Battle(radius > 4f ? _bigBoom : _smallBoom, Mathf.Clamp01(0.4f + radius * 0.1f), at);
        public void Destroyed(Vector2 at)
        {
            if (Feel.Lively) Battle(_destroyed, 1f, at);
            else Battle(_settle, 0.8f, at, calmQuieter: false); // already a gentle sound
        }

        public void Bounce(Vector2 at) => Battle(_bounce, 0.6f, at);
        public void Split(Vector2 at) => Battle(_split, 0.7f, at);
        public void Mound(Vector2 at) => Battle(_mound, 0.8f, at);
        public void Pickup(Vector2 at) => Battle(_confirm, 0.6f, at, calmQuieter: false);
        public void Respawn(Vector2 at) => Battle(_turn, 0.5f, at, calmQuieter: false);

        /// <summary>A lantern's chime on the results screen, at its place across the screen (-1 left .. 1 right).</summary>
        public void Chime(float pan) => Play(_ambient, _chimes[Random.Range(0, _chimes.Length)], 0.35f, pan * 0.7f, 0f);

        // Interface sounds: centred, they belong to the screen rather than the world.
        public void TurnStart() => _source.PlayOneShot(_turn, 0.45f);
        public void Click() => _source.PlayOneShot(_click, 0.5f);
        public void Confirm() => _source.PlayOneShot(_confirm, 0.55f);

        /// <param name="nearness">0 far away (a soft roll) .. 1 overhead (a loud crack).</param>
        /// <remarks>
        /// Panned to where it struck, but how far it sounds comes from <paramref name="nearness"/> alone: the bolt is
        /// drawn far back behind the mountains, and its depth would make every strike sound equally distant.
        /// </remarks>
        public void Thunder(float nearness, Vector3 at) =>
            PlayAt(_thunder, Mathf.Lerp(0.45f, 1f, nearness) * Feel.Impact, at, 0.05f,
                Feel.Lively ? 1f - nearness : Mathf.Max(0.55f, 1f - nearness), // calm: always a distant roll
                depthCounts: false);

        /// <summary>A bird calling from where it flies; a different call and pitch each time.</summary>
        public void Chirp(float volume, Vector3 at) => PlayAt(_calls[Random.Range(0, _calls.Length)], volume, at, 0.15f);

        /// <summary>A bat squeaking as it flits past.</summary>
        public void BatSqueak(float volume, Vector3 at) => PlayAt(_bat, volume, at, 0.12f);

        /// <summary>A firework sound, panned to where it is on screen (-1 left .. 1 right).</summary>
        public void Firework(FireworkSound sound, float pan)
        {
            AudioClip clip = sound == FireworkSound.Launch ? _whistle : sound == FireworkSound.Boom ? _boom : _crackle;
            float volume = sound == FireworkSound.Launch ? 0.3f : 0.75f;
            Play(_ambient, clip, volume, pan * 0.75f, 0.12f);
        }

        /// <summary>
        /// Background sounds of the weather and time of day, 0 silent .. 1 full: rain, birdsong by day, crickets
        /// by night. Set every frame; the loops start and stop themselves. Call with zeros when a match ends.
        /// </summary>
        public void SetAmbience(float rain, float birdsong, float crickets)
        {
            SetLoop(_rain, rain * 0.5f);
            SetLoop(_birdsong, birdsong * 0.5f);
            SetLoop(_crickets, crickets * 0.35f);
        }

        /// <summary>A battle sound on its own pool, quieter when the feel is calm so the fight doesn't jolt anyone.</summary>
        /// <param name="calmQuieter">False for sounds that are gentle already (pickups, the calm tank settling).</param>
        private void Battle(AudioClip clip, float volume, Vector2 at, bool calmQuieter = true)
        {
            _pool = _battle;
            PlayAt(clip, calmQuieter ? volume * Feel.Impact : volume, at);
            _pool = _ambient;
        }

        /// <summary>
        /// A sound placed by where <paramref name="world"/> appears on screen: panned left or right, quieter the
        /// further off screen or the further back it is (z is depth behind the battlefield).
        /// </summary>
        /// <param name="world">The real 3D point (for things drawn at depth, where they are drawn, not their design spot).</param>
        /// <param name="depthCounts">False when <paramref name="extraDistance"/> alone says how far away it sounds.</param>
        private void PlayAt(AudioClip clip, float volume, Vector3 world, float pitchSpread = 0.05f, float extraDistance = 0f,
            bool depthCounts = true)
        {
            Place(world, extraDistance, depthCounts, out float pan, out float gain);
            Voice voice = Play(_pool, clip, volume * gain, pan, pitchSpread);
            voice.Tracked = true;
            voice.World = world;
            voice.Volume = volume;
            voice.ExtraDistance = extraDistance;
            voice.DepthCounts = depthCounts;
        }

        /// <summary>
        /// Keeps every playing world sound where it happened while the camera pans and zooms: an explosion
        /// swings across the speakers as the camera follows the next shell, and fades as it leaves the screen.
        /// Call once a frame after the camera has moved.
        /// </summary>
        public void Update()
        {
            UpdatePool(_battle);
            UpdatePool(_ambient);
        }

        private void UpdatePool(Pool pool)
        {
            foreach (Voice voice in pool.Voices)
            {
                if (!voice.Tracked || !voice.Source.isPlaying) continue;
                Place(voice.World, voice.ExtraDistance, voice.DepthCounts, out float pan, out float gain);
                voice.Source.panStereo = pan;
                voice.Source.volume = voice.Volume * gain;
            }
        }

        /// <summary>Where a point is heard: pan from its place on screen; quieter off screen or deeper back.</summary>
        /// <param name="extraDistance">0 .. 1, added to the distance from depth and from being off screen.</param>
        private void Place(Vector3 world, float extraDistance, bool depthCounts, out float pan, out float gain)
        {
            pan = 0f;
            float distance = extraDistance;
            gain = 1f;
            if (_camera != null)
            {
                // The viewport point accounts for perspective, so a bird far back is placed where it is seen.
                Vector3 viewport = _camera.WorldToViewportPoint(world);
                pan = Mathf.Clamp((viewport.x - 0.5f) * 2f, -1f, 1f) * 0.8f;
                float outside = Mathf.Max(0f, Mathf.Abs(viewport.x - 0.5f) - 0.5f) + Mathf.Max(0f, Mathf.Abs(viewport.y - 0.5f) - 0.5f);
                gain = 1f / (1f + outside * 2.5f);
                float depth = depthCounts ? Mathf.Max(0f, world.z) / 400f : 0f;
                distance = Mathf.Clamp01(distance + depth + outside * 0.4f);
            }

            gain *= Mathf.Lerp(1f, 0.5f, distance);
        }

        private Voice Play(Pool pool, AudioClip clip, float volume, float pan, float pitchSpread)
        {
            Voice[] voices = pool.Voices;
            // A free voice if there is one; otherwise the one started longest ago (its sound is nearly over).
            Voice voice = voices[pool.Next];
            bool stolen = true;
            for (int i = 0; i < voices.Length; i++)
            {
                int index = (pool.Next + i) % voices.Length;
                if (voices[index].Source.isPlaying) continue;
                voice = voices[index];
                pool.Next = index;
                stolen = false;
                break;
            }

            pool.Next = (pool.Next + 1) % voices.Length;
            if (pool == _battle) ReportTrouble(clip, stolen);

            voice.Source.Stop();
            voice.Source.clip = clip;
            voice.Source.volume = volume;
            voice.Source.panStereo = pan;
            voice.Source.pitch = 1f + Random.Range(-pitchSpread, pitchSpread);
            voice.Tracked = false; // PlayAt marks world sounds after this
            voice.Source.Play();
            return voice;
        }

        /// <summary>
        /// Editor and development builds only: says in the Console when a sound was late because the frame before
        /// it was slow, or when a battle sound had to cut another short, so audio trouble can be traced. Battle
        /// sounds only: ambient ones are often first to play after a screen loads, which is always a long frame.
        /// </summary>
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private static void ReportTrouble(AudioClip clip, bool stoleVoice)
        {
            float frame = Time.unscaledDeltaTime;
            if (frame > 0.1f)
                Debug.LogWarning($"[Audio] '{clip.name}' started {frame * 1000f:0} ms late: the frame before it was slow (a frame hitch, not an audio problem).");
            if (stoleVoice)
                Debug.LogWarning($"[Audio] '{clip.name}' had to cut off another battle sound: all {BattleVoiceCount} battle voices were busy.");
        }

        private static Pool CreatePool(GameObject host, int count)
        {
            var pool = new Pool { Voices = new Voice[count] };
            for (int i = 0; i < count; i++)
            {
                AudioSource source = host.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                pool.Voices[i] = new Voice { Source = source };
            }

            return pool;
        }

        private static AudioSource CreateLoop(GameObject host, AudioClip clip)
        {
            AudioSource loop = host.AddComponent<AudioSource>();
            loop.playOnAwake = false;
            loop.spatialBlend = 0f;
            loop.loop = true;
            loop.clip = clip;
            loop.volume = 0f;
            return loop;
        }

        private static void SetLoop(AudioSource loop, float volume)
        {
            loop.volume = volume;
            if (volume > 0.001f && !loop.isPlaying) loop.Play();
            else if (volume <= 0.001f && loop.isPlaying) loop.Stop();
        }
    }
}
