using UnityEngine;

namespace Game.Presentation.UI
{
    /// <summary>A fun title on the results screen, such as TOP DAMAGE, and who earned it.</summary>
    public struct ResultAward
    {
        public string Title;
        public string Winner;
        public Color Color;

        /// <summary>The score that earned it, already worded ("62 in one hit").</summary>
        public string Value;
    }
}
