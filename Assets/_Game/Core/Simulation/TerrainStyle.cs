namespace Game.Core.Simulation
{
    /// <summary>
    /// The shape of a battlefield. Values are sent over the network and stored in settings, so append new
    /// styles at the end and never reorder.
    /// </summary>
    public enum TerrainStyle
    {
        /// <summary>Let the match's seeded RNG pick one of the varied styles (never Flat).</summary>
        Random,

        /// <summary>Gentle rolling hills with small bumps.</summary>
        Hills,

        /// <summary>Tall peaks and deep dips: shots must lob over high ground.</summary>
        Highlands,

        /// <summary>High ground at both edges falling to a deep canyon in the middle.</summary>
        Canyon,

        /// <summary>Flat-topped terraces with sheer cliffs between them.</summary>
        Mesas,

        /// <summary>Low, sandy ground of many small rolling dunes.</summary>
        Dunes,

        /// <summary>One great ridge in the middle that splits the field in two.</summary>
        Ridge,

        /// <summary>Perfectly flat: good for practice and learning angles.</summary>
        Flat,
    }
}
