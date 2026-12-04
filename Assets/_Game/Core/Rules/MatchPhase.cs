namespace Game.Core.Rules
{
    public enum MatchPhase
    {
        /// <summary>Waiting for the active player's ShotCommand.</summary>
        AwaitingShot,

        /// <summary>Shells are flying; no commands are accepted until they all resolve.</summary>
        ShotInFlight,

        MatchOver,
    }
}
