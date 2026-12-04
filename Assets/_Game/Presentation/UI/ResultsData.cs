using System.Collections.Generic;
using UnityEngine;

namespace Game.Presentation.UI
{
    /// <summary>Everything the end-of-match screen shows.</summary>
    public sealed class ResultsData
    {
        /// <summary>Big headline, e.g. "PLAYER 2 WINS" or "DRAW".</summary>
        public string Headline;

        /// <summary>Line under the headline, e.g. "Blue · CPU"; empty for none.</summary>
        public string Subtitle;

        /// <summary>The winner's colour (a neutral colour for a draw); tints the headline and the glow.</summary>
        public Color Color;

        /// <summary>Fireworks for a winner; none for a draw.</summary>
        public bool Celebrate;

        public readonly List<ResultRow> Rows = new List<ResultRow>();
        public readonly List<ResultAward> Awards = new List<ResultAward>();

        /// <summary>Button prompts along the bottom: (button, action), e.g. ("A", "Rematch").</summary>
        public readonly List<(string Button, string Action)> Prompts = new List<(string, string)>();
    }
}
