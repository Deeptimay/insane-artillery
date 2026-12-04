using Game.Platform;

namespace Game.Presentation.App
{
    /// <summary>The controller a local human player uses, and how to describe it on screen.</summary>
    public sealed class SeatInput
    {
        public SeatInput(IInputSource source, IControllerFeedback feedback, string deviceName, bool isShared)
        {
            Source = source;
            Feedback = feedback;
            DeviceName = deviceName;
            IsShared = isShared;
        }

        public IInputSource Source { get; }
        public IControllerFeedback Feedback { get; }
        public string DeviceName { get; }

        /// <summary>True when any connected device can play this seat (single player or pass-the-pad).</summary>
        public bool IsShared { get; }
    }
}
