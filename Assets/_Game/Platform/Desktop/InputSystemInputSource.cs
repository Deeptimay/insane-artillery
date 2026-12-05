using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.Utilities;

namespace Game.Platform.Desktop
{
    /// <summary>
    /// IInputSource and IControllerFeedback built on Input System actions, for either one device (a player's
    /// own controller) or every device at once (menus and pass-the-pad play). Controller-first: a DualSense
    /// or any gamepad works out of the box, with the keyboard as a fallback.
    /// </summary>
    /// <remarks>
    /// Gamepad layout (DualSense names; other pads use the same physical positions):
    ///   Left stick: angle (up-down) and power (left-right, like the power bar)   Right stick: the same, finely
    ///   D-pad up-down: angle   D-pad left-right: drive   Triangle: flip aim to the other side
    ///   Cross or R2: fire / confirm   Circle: back   Square or L2 (hold): fine adjust
    ///   L1 / R1: previous / next weapon   Options: pause
    /// Keyboard (arrows and WASD are interchangeable, so either hand position works):
    ///   Up/Down or W/S: angle   Left/Right or A/D: power   Z/C: drive   F: flip aim   Shift (hold): fine adjust
    ///   Space: fire   Q/E or Tab: weapon   Enter: confirm   Esc: pause   Backspace: back
    /// The actions are defined in code rather than an .inputactions asset so the game runs without Editor
    /// setup. Moving them into an asset later (for a rebinding menu) won't change this class's interfaces.
    /// </remarks>
    public sealed class InputSystemInputSource : IInputSource, IControllerFeedback, IDisposable
    {
        private const float RepeatDelay = 0.4f;
        private const float RepeatInterval = 0.12f;
        private const float NavigateThreshold = 0.5f;

        private readonly InputActionMap _map;
        private readonly InputAction _aimPower;
        private readonly InputAction _fineAimPower;
        private readonly InputAction _fine;
        private readonly InputAction _drive;
        private readonly InputAction _fire;
        private readonly InputAction _flipAim;
        private readonly InputAction _paste;
        private readonly InputAction _delete;
        private readonly InputAction _nextWeapon;
        private readonly InputAction _previousWeapon;
        private readonly InputAction _navigate;
        private readonly InputAction _confirm;
        private readonly InputAction _back;
        private readonly InputAction _pause;
        private readonly StringBuilder _typed = new StringBuilder();
        private readonly InputDevice _device;
        private readonly FeedbackSettings _settings;

        private Keyboard _keyboard;
        private Vector2Int _heldDirection;
        private float _repeatTimer;
        private Color _lightColor = Color.white;

        /// <param name="device">The only device this source listens to, or null for every device.</param>
        public InputSystemInputSource(InputDevice device, FeedbackSettings settings)
        {
            _device = device;
            _settings = settings;
            _map = new InputActionMap(device == null ? "Shared" : "Device " + device.deviceId);

            // Aim and power share one 2D action so we can pick the dominant direction (see Tick).
            _aimPower = _map.AddAction("AimPower", InputActionType.Value, expectedControlLayout: "Vector2");
            _aimPower.AddBinding("<Gamepad>/leftStick");
            // D-pad up/down also sets the angle; D-pad left/right is kept for driving.
            _aimPower.AddCompositeBinding("2DVector")
                .With("Up", "<Gamepad>/dpad/up").With("Down", "<Gamepad>/dpad/down");
            // Arrows and WASD work the same: up/down is the angle, left/right is power (like the power bar).
            AddKeyboardVector(_aimPower);

            // A 1D axis composite turns two buttons into one -1..+1 value.
            _drive = _map.AddAction("Drive", InputActionType.Value, expectedControlLayout: "Axis");
            _drive.AddCompositeBinding("1DAxis").With("Negative", "<Gamepad>/dpad/left").With("Positive", "<Gamepad>/dpad/right");
            _drive.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/z").With("Positive", "<Keyboard>/c");

            _fineAimPower = _map.AddAction("FineAimPower", InputActionType.Value, expectedControlLayout: "Vector2");
            _fineAimPower.AddBinding("<Gamepad>/rightStick");

            _fine = _map.AddAction("FineAdjust", InputActionType.Button);
            _fine.AddBinding("<Gamepad>/buttonWest");
            _fine.AddBinding("<Gamepad>/leftTrigger");
            _fine.AddBinding("<Keyboard>/leftShift");
            _fine.AddBinding("<Keyboard>/rightShift");

            _fire = _map.AddAction("Fire", InputActionType.Button);
            _fire.AddBinding("<Gamepad>/buttonSouth");
            _fire.AddBinding("<Gamepad>/rightTrigger");
            _fire.AddBinding("<Keyboard>/space");

            _flipAim = _map.AddAction("FlipAim", InputActionType.Button);
            _flipAim.AddBinding("<Gamepad>/buttonNorth");
            _flipAim.AddBinding("<Keyboard>/f");

            _nextWeapon = _map.AddAction("NextWeapon", InputActionType.Button);
            _nextWeapon.AddBinding("<Gamepad>/rightShoulder");
            _nextWeapon.AddBinding("<Keyboard>/e");
            _nextWeapon.AddBinding("<Keyboard>/tab");

            _previousWeapon = _map.AddAction("PreviousWeapon", InputActionType.Button);
            _previousWeapon.AddBinding("<Gamepad>/leftShoulder");
            _previousWeapon.AddBinding("<Keyboard>/q");

            _navigate = _map.AddAction("Navigate", InputActionType.Value, expectedControlLayout: "Vector2");
            _navigate.AddBinding("<Gamepad>/leftStick");
            _navigate.AddBinding("<Gamepad>/dpad");
            AddKeyboardVector(_navigate);

            _confirm = _map.AddAction("Confirm", InputActionType.Button);
            _confirm.AddBinding("<Gamepad>/buttonSouth");
            _confirm.AddBinding("<Keyboard>/enter");
            _confirm.AddBinding("<Keyboard>/numpadEnter");
            _confirm.AddBinding("<Keyboard>/space");

            _back = _map.AddAction("Back", InputActionType.Button);
            _back.AddBinding("<Gamepad>/buttonEast");
            _back.AddBinding("<Keyboard>/escape");
            _back.AddBinding("<Keyboard>/backspace");

            // "OneModifier" composite: fires only while the modifier is held when V goes down.
            _paste = _map.AddAction("Paste", InputActionType.Button);
            _paste.AddCompositeBinding("OneModifier").With("Modifier", "<Keyboard>/ctrl").With("Binding", "<Keyboard>/v");
            _paste.AddCompositeBinding("OneModifier").With("Modifier", "<Keyboard>/leftMeta").With("Binding", "<Keyboard>/v");
            _paste.AddCompositeBinding("OneModifier").With("Modifier", "<Keyboard>/rightMeta").With("Binding", "<Keyboard>/v");

            _delete = _map.AddAction("Delete", InputActionType.Button);
            _delete.AddBinding("<Keyboard>/backspace");
            _delete.AddBinding("<Gamepad>/buttonWest");

            _pause = _map.AddAction("Pause", InputActionType.Button);
            _pause.AddBinding("<Gamepad>/start");
            _pause.AddBinding("<Keyboard>/escape");

            // Restricting the map to one device is what stops Player 2's controller firing on Player 1's turn.
            if (device != null) _map.devices = new ReadOnlyArray<InputDevice>(new[] { device });

            _map.actionTriggered += OnActionTriggered;
            _map.Enable();

            if (device == null)
            {
                InputSystem.onDeviceChange += OnDeviceChange;
                HookKeyboard(Keyboard.current);
                ActiveFamily = Gamepad.current != null ? Classify(Gamepad.current) : ControllerFamily.Keyboard;
            }
            else
            {
                ActiveFamily = device is Gamepad pad ? Classify(pad) : ControllerFamily.Keyboard;
            }
        }

        /// <summary>The device this source is limited to, or null if it reads every device.</summary>
        public InputDevice Device => _device;

        public float AimAxis { get; private set; }
        public float PowerAxis { get; private set; }
        public bool FineAdjustHeld { get; private set; }
        public float DriveAxis => _drive.ReadValue<float>();
        public bool FirePressed => _fire.WasPressedThisFrame();
        public bool FlipAimPressed => _flipAim.WasPressedThisFrame();
        public bool PastePressed => _paste.WasPressedThisFrame();
        public bool DeletePressed => _delete.WasPressedThisFrame();
        public bool NextWeaponPressed => _nextWeapon.WasPressedThisFrame();
        public bool PreviousWeaponPressed => _previousWeapon.WasPressedThisFrame();
        public bool ConfirmPressed => _confirm.WasPressedThisFrame();
        public bool BackPressed => _back.WasPressedThisFrame();
        public bool PausePressed => _pause.WasPressedThisFrame();
        public Vector2Int NavigatePressed { get; private set; }
        public ControllerFamily ActiveFamily { get; private set; }
        public bool RumbleEnabled
        {
            get => _settings.RumbleEnabled;
            set => _settings.RumbleEnabled = value;
        }

        public string ConsumeTypedText()
        {
            if (_typed.Length == 0) return "";
            string text = _typed.ToString();
            _typed.Clear();
            return text;
        }

        public void Tick(float deltaTime)
        {
            UpdateAim();
            UpdateNavigate(deltaTime);
        }

        public void Rumble(float low, float high, float seconds)
        {
            if (!RumbleEnabled) return;
            foreach (Gamepad pad in Pads()) _settings.Mixer.Add(pad, low, high, seconds);
        }

        public void StopRumble()
        {
            foreach (Gamepad pad in Pads()) _settings.Mixer.Stop(pad);
        }

        public void SetLightColor(Color color)
        {
            _lightColor = color;
            foreach (Gamepad pad in Pads())
                if (pad is DualShockGamepad playStation) playStation.SetLightBarColor(color);
        }

        /// <summary>The gamepads this source's feedback goes to: its own, or all of them when shared.</summary>
        private IEnumerable<Gamepad> Pads()
        {
            if (_device == null)
            {
                foreach (Gamepad pad in Gamepad.all) yield return pad;
            }
            else if (_device is Gamepad own && own.added)
            {
                yield return own;
            }
        }

        public void Dispose()
        {
            if (_device == null || _device.added) StopRumble();
            _map.actionTriggered -= OnActionTriggered;
            InputSystem.onDeviceChange -= OnDeviceChange;
            HookKeyboard(null);
            _map.Disable();
            _map.Dispose();
        }

        private static void AddKeyboardVector(InputAction action)
        {
            action.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            action.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
        }

        private void UpdateAim()
        {
            Vector2 coarse = _aimPower.ReadValue<Vector2>();
            Vector2 fine = _fineAimPower.ReadValue<Vector2>();
            bool usingFineStick = fine.sqrMagnitude > coarse.sqrMagnitude;
            Vector2 input = usingFineStick ? fine : coarse;

            // Only the stronger direction counts. Thumbs are never perfectly straight, so without this,
            // pushing the stick sideways to aim would also nudge power (and vice versa).
            bool horizontal = Mathf.Abs(input.x) > Mathf.Abs(input.y);
            PowerAxis = horizontal ? input.x : 0f;
            AimAxis = horizontal ? 0f : input.y;
            FineAdjustHeld = usingFineStick || _fine.IsPressed();
        }

        private void UpdateNavigate(float deltaTime)
        {
            Vector2 raw = _navigate.ReadValue<Vector2>();
            var direction = new Vector2Int(
                raw.x > NavigateThreshold ? 1 : raw.x < -NavigateThreshold ? -1 : 0,
                raw.y > NavigateThreshold ? 1 : raw.y < -NavigateThreshold ? -1 : 0);

            // Prefer one axis so a slightly diagonal stick doesn't move two ways at once.
            if (direction.x != 0 && direction.y != 0)
            {
                if (Mathf.Abs(raw.x) > Mathf.Abs(raw.y)) direction.y = 0;
                else direction.x = 0;
            }

            NavigatePressed = Vector2Int.zero;
            if (direction != _heldDirection)
            {
                _heldDirection = direction;
                _repeatTimer = RepeatDelay;
                NavigatePressed = direction;
            }
            else if (direction != Vector2Int.zero)
            {
                _repeatTimer -= deltaTime;
                if (_repeatTimer <= 0f)
                {
                    _repeatTimer = RepeatInterval;
                    NavigatePressed = direction;
                }
            }
        }

        private void OnActionTriggered(InputAction.CallbackContext context)
        {
            if (_device != null) return; // a single-device source always has that device's family

            InputDevice device = context.control?.device;
            if (device is Keyboard) ActiveFamily = ControllerFamily.Keyboard;
            else if (device is Gamepad pad) ActiveFamily = Classify(pad);
        }

        private static ControllerFamily Classify(Gamepad pad)
        {
            if (pad is DualShockGamepad) return ControllerFamily.PlayStation; // DualSense derives from this
            string layout = pad.layout ?? "";
            if (layout.Contains("XInput") || layout.Contains("Xbox")) return ControllerFamily.Xbox;
            if (layout.Contains("Switch")) return ControllerFamily.Nintendo;
            return ControllerFamily.Generic;
        }

        private void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (device is Keyboard && (change == InputDeviceChange.Added || change == InputDeviceChange.Removed))
                HookKeyboard(Keyboard.current);

            // A controller plugged in mid-match picks up the current player's light colour.
            if (device is DualShockGamepad playStation && change == InputDeviceChange.Added)
                playStation.SetLightBarColor(_lightColor);
        }

        // Text entry uses the keyboard's text event rather than key polling, so it respects the OS
        // keyboard layout (AZERTY, etc.) and only ever feeds menus, never gameplay.
        private void HookKeyboard(Keyboard keyboard)
        {
            if (_keyboard != null) _keyboard.onTextInput -= OnTextInput;
            _keyboard = keyboard;
            if (_keyboard != null) _keyboard.onTextInput += OnTextInput;
        }

        private void OnTextInput(char character) => _typed.Append(character);
    }
}
