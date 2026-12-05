using UnityEngine;

namespace Game.Platform
{
    /// <summary>
    /// Everything gameplay and menus need from the player's hands. Gameplay never asks which device was
    /// used, so a DualSense, an Xbox pad, a Switch controller or a keyboard all work the same.
    /// </summary>
    public interface IInputSource
    {
        /// <summary>-1 (lower the barrel) to +1 (raise it towards straight up). Pushed up/down.</summary>
        float AimAxis { get; }

        /// <summary>-1 (less power) to +1 (more power). Pushed left/right, like the horizontal power bar.</summary>
        float PowerAxis { get; }

        /// <summary>Mirror the aim to face the other way.</summary>
        bool FlipAimPressed { get; }

        /// <summary>-1 (drive left) to +1 (drive right), held.</summary>
        float DriveAxis { get; }

        /// <summary>True when aim and power should change slowly and precisely (button held, or the fine stick).</summary>
        bool FineAdjustHeld { get; }

        bool FirePressed { get; }
        bool NextWeaponPressed { get; }
        bool PreviousWeaponPressed { get; }

        /// <summary>One step per press in menus, repeating while held. x: left/right, y: up/down.</summary>
        Vector2Int NavigatePressed { get; }

        bool ConfirmPressed { get; }
        bool BackPressed { get; }
        bool PausePressed { get; }

        /// <summary>
        /// Delete a typed character: Backspace, or the left face button on a controller. Backspace also counts as
        /// Back elsewhere, so text screens check this first and treat Back as "leave" only when it's not set.
        /// </summary>
        bool DeletePressed { get; }

        /// <summary>Paste shortcut (Ctrl+V, or Cmd+V on a Mac) pressed this frame, for pasting a join code.</summary>
        bool PastePressed { get; }

        /// <summary>The kind of device used most recently, for button prompts.</summary>
        ControllerFamily ActiveFamily { get; }

        /// <summary>
        /// Characters typed since the last call (for join codes). Empty on devices without a keyboard;
        /// console implementations can return text from the system on-screen keyboard instead.
        /// </summary>
        string ConsumeTypedText();

        /// <summary>Call once per frame before reading, so held-direction repeats are timed correctly.</summary>
        void Tick(float deltaTime);
    }
}
