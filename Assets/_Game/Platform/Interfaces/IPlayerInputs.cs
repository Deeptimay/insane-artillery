namespace Game.Platform
{
    /// <summary>
    /// All local input devices, so couch players can each have their own controller.
    /// </summary>
    /// <remarks>
    /// Device indices are stable while the devices stay connected: gamepads in connection order, then
    /// the keyboard. Consoles would map this onto their own user/controller pairing.
    /// </remarks>
    public interface IPlayerInputs
    {
        /// <summary>Reads every device at once: for menus, and for players who share a controller.</summary>
        IInputSource Shared { get; }

        /// <summary>Rumble and light colour on every connected controller.</summary>
        IControllerFeedback SharedFeedback { get; }

        int DeviceCount { get; }

        /// <summary>Number of gamepads among the devices (the keyboard isn't counted).</summary>
        int GamepadCount { get; }

        IInputSource GetSource(int deviceIndex);

        /// <summary>Feedback for just this device (nothing happens for a keyboard).</summary>
        IControllerFeedback GetFeedback(int deviceIndex);

        /// <summary>Player-facing name such as "Controller 1" or "Keyboard".</summary>
        string GetName(int deviceIndex);

        /// <summary>False once the device behind a source has been unplugged or switched off.</summary>
        bool IsConnected(IInputSource source);

        /// <summary>Call once per frame before any input is read.</summary>
        void Tick(float deltaTime);
    }
}
