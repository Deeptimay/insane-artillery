using System;

namespace Game.Presentation.UI
{
    /// <summary>One line in a controller-driven menu: a label, and what Left/Right or Confirm does.</summary>
    public sealed class MenuRow
    {
        public MenuRow(Func<string> label, Action<int> change = null, Action activate = null, Func<bool> visible = null)
        {
            Label = label;
            Change = change;
            Activate = activate;
            Visible = visible ?? (() => true);
        }

        public Func<string> Label { get; }

        /// <summary>Called with -1 or +1 for Left/Right; null for rows that are only buttons.</summary>
        public Action<int> Change { get; }

        public Action Activate { get; }
        public Func<bool> Visible { get; }
    }
}
