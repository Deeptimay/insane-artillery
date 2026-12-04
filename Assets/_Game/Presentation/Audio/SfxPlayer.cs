using UnityEngine;

namespace Game.Presentation.Audio
{
    /// <summary>Plays one-shot sound effects. Gameplay code asks for a sound by meaning, not by clip.</summary>
    public sealed class SfxPlayer
    {
        private readonly AudioSource _source;
        private readonly AudioClip _fire = SfxSynth.Fire();
        private readonly AudioClip _smallBoom = SfxSynth.Explosion(0.5f);
        private readonly AudioClip _bigBoom = SfxSynth.Explosion(0.9f);
        private readonly AudioClip _destroyed = SfxSynth.Destroyed();
        private readonly AudioClip _bounce = SfxSynth.Bounce();
        private readonly AudioClip _split = SfxSynth.Split();
        private readonly AudioClip _mound = SfxSynth.Mound();
        private readonly AudioClip _turn = SfxSynth.TurnStart();
        private readonly AudioClip _click = SfxSynth.Click();
        private readonly AudioClip _confirm = SfxSynth.Confirm();

        public SfxPlayer(GameObject host)
        {
            _source = host.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
        }

        public void Fire() => _source.PlayOneShot(_fire, 0.8f);
        public void Explosion(float radius) => _source.PlayOneShot(radius > 4f ? _bigBoom : _smallBoom, Mathf.Clamp01(0.4f + radius * 0.1f));
        public void Destroyed() => _source.PlayOneShot(_destroyed, 1f);
        public void Bounce() => _source.PlayOneShot(_bounce, 0.6f);
        public void Split() => _source.PlayOneShot(_split, 0.7f);
        public void Mound() => _source.PlayOneShot(_mound, 0.8f);
        public void TurnStart() => _source.PlayOneShot(_turn, 0.5f);
        public void Click() => _source.PlayOneShot(_click, 0.6f);
        public void Confirm() => _source.PlayOneShot(_confirm, 0.7f);
    }
}
