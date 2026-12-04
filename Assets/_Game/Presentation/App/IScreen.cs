using System;

namespace Game.Presentation.App
{
    /// <summary>One full-screen state of the app (menu, lobby, match). Exactly one is active at a time.</summary>
    public interface IScreen : IDisposable
    {
        void Update(float deltaTime);
    }
}
