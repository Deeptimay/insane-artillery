using Game.Presentation.Common;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Presentation.UI
{
    /// <summary>
    /// Pause as a place to rest: the HUD steps aside and only a quiet line of controls remains (it fades further
    /// once left alone). An optional breathing guide, a softly glowing orb that grows as you breathe in, holds,
    /// and shrinks as you breathe out, can be switched on and off.
    /// </summary>
    /// <remarks>
    /// The rhythm is in for 4 seconds, hold for 2, out for 6: a longer out-breath is the part that settles you.
    /// </remarks>
    public sealed class ScenicPause
    {
        private const float In = 4f, Hold = 2f, Out = 6f;
        private const float HintRestSeconds = 6f;

        private readonly RectTransform _root;
        private readonly CanvasGroup _group;
        private readonly Text _hint;
        private readonly RectTransform _orb;
        private readonly Image _orbGlow;
        private readonly Image _orbCore;
        private readonly Text _breathLabel;
        private readonly CanvasGroup _breathGroup;
        private float _visible;
        private float _target;
        private float _quiet;
        private float _breath;
        private float _breathShown;

        public ScenicPause(RectTransform parent)
        {
            _root = UiFactory.CreateRect(parent, "ScenicPause", Vector2.zero, Vector2.one);
            _group = _root.gameObject.AddComponent<CanvasGroup>();
            _group.blocksRaycasts = false;
            _group.alpha = 0f;

            _hint = UiFactory.CreateText(_root, "Hint", 20, TextAnchor.MiddleCenter, new Vector2(0.05f, 0.03f), new Vector2(0.95f, 0.08f));
            var shadow = _hint.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);

            RectTransform breath = UiFactory.CreateRect(_root, "Breathing", new Vector2(0.5f, 0.24f), new Vector2(0.5f, 0.24f));
            _breathGroup = breath.gameObject.AddComponent<CanvasGroup>();
            _breathGroup.alpha = 0f;
            _orbGlow = UiFactory.CreatePanel(breath, "Glow", new Color(0.75f, 0.9f, 1f, 0.35f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            _orbGlow.sprite = ProceduralSprites.SoftDot;
            _orbCore = UiFactory.CreatePanel(breath, "Orb", new Color(0.85f, 0.95f, 1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            _orbCore.sprite = ProceduralSprites.SoftDot;
            _orb = _orbCore.rectTransform;
            _breathLabel = UiFactory.CreateText(breath, "Label", 24, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            _breathLabel.rectTransform.sizeDelta = new Vector2(400f, 40f);
            _breathLabel.rectTransform.anchoredPosition = new Vector2(0f, -110f);
            _breathLabel.color = new Color(1f, 1f, 1f, 0.8f);
            _breathLabel.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.5f);
            _root.gameObject.SetActive(false);
        }

        public bool Breathing { get; private set; }

        public void Dispose() => Object.Destroy(_root.gameObject);

        public void Show(string hint)
        {
            UiFactory.SetText(_hint, hint);
            _target = 1f;
            _quiet = 0f;
            _root.gameObject.SetActive(true);
        }

        public void Hide() => _target = 0f;

        public void ToggleBreathing()
        {
            Breathing = !Breathing;
            _breath = 0f; // always begin with a breath in
            _quiet = 0f;
        }

        /// <summary>Any button wakes the hint back up.</summary>
        public void Touch() => _quiet = 0f;

        public void Update(float deltaTime)
        {
            _visible = Mathf.MoveTowards(_visible, _target, deltaTime / 0.6f);
            _group.alpha = Mathf.SmoothStep(0f, 1f, _visible);
            if (_visible <= 0f && _target <= 0f)
            {
                _root.gameObject.SetActive(false);
                return;
            }

            // Left alone, the hint settles to a whisper so only the landscape remains.
            _quiet += deltaTime;
            float hintAlpha = Mathf.Lerp(0.85f, 0.25f, Mathf.Clamp01((_quiet - HintRestSeconds) / 3f));
            _hint.color = new Color(1f, 1f, 1f, hintAlpha);

            _breathShown = Mathf.MoveTowards(_breathShown, Breathing ? 1f : 0f, deltaTime / 0.8f);
            _breathGroup.alpha = _breathShown;
            if (_breathShown <= 0f) return;

            _breath = Mathf.Repeat(_breath + deltaTime, In + Hold + Out);
            float size;
            string label;
            if (_breath < In)
            {
                size = Ease(_breath / In);
                label = "Breathe in";
            }
            else if (_breath < In + Hold)
            {
                size = 1f;
                label = "Hold";
            }
            else
            {
                size = 1f - Ease((_breath - In - Hold) / Out);
                label = "Breathe out";
            }

            float diameter = Mathf.Lerp(60f, 160f, size);
            _orb.sizeDelta = new Vector2(diameter, diameter);
            _orbGlow.rectTransform.sizeDelta = new Vector2(diameter * 2.2f, diameter * 2.2f);
            _orbGlow.color = new Color(0.75f, 0.9f, 1f, Mathf.Lerp(0.2f, 0.45f, size));
            UiFactory.SetText(_breathLabel, label);
        }

        private static float Ease(float x) => 0.5f - 0.5f * Mathf.Cos(Mathf.PI * Mathf.Clamp01(x));
    }
}
