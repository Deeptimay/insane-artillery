using UnityEngine;

namespace Game.Platform
{
    /// <summary>
    /// Output to controllers: rumble, and the DualSense light bar. Implementations ignore what a device
    /// can't do, so gameplay can call these freely on any platform.
    /// </summary>
    public interface IControllerFeedback
    {
        /// <summary>Player setting; when false, Rumble does nothing.</summary>
        bool RumbleEnabled { get; set; }

        /// <param name="low">Heavy, low-frequency motor strength, 0-1.</param>
        /// <param name="high">Light, high-frequency motor strength, 0-1.</param>
        void Rumble(float low, float high, float seconds);

        /// <summary>Sets the light bar on PlayStation controllers (e.g. to the active player's colour).</summary>
        void SetLightColor(Color color);

        /// <summary>Stops all rumble immediately (pause, quitting).</summary>
        void StopRumble();
    }
}
