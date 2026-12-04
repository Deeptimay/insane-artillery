namespace Game.Presentation.App
{
    /// <summary>Who decides the shots for a seat, from this machine's point of view.</summary>
    public enum SeatKind
    {
        /// <summary>A person at this machine (couch players share the controllers).</summary>
        LocalHuman,

        /// <summary>Computer player. Planned locally offline, or by the host online.</summary>
        Cpu,

        /// <summary>A person on another machine; their shots arrive over the network.</summary>
        Remote,

        /// <summary>Practice target: never shoots, can be destroyed, respawns.</summary>
        Dummy,
    }
}
