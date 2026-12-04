using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;

namespace Game.Platform.Desktop
{
    /// <summary>
    /// Keeps one InputSystemInputSource per connected gamepad (and the keyboard), plus a shared source
    /// that reads all of them. Sources are created and disposed as devices come and go.
    /// </summary>
    public sealed class InputSystemPlayerInputs : IPlayerInputs, IDisposable
    {
        private readonly FeedbackSettings _settings = new FeedbackSettings();
        private readonly InputSystemInputSource _shared;
        private readonly List<InputSystemInputSource> _devices = new List<InputSystemInputSource>();
        private bool _dirty = true;

        public InputSystemPlayerInputs()
        {
            _shared = new InputSystemInputSource(null, _settings);
            InputSystem.onDeviceChange += OnDeviceChange;
            Refresh();
        }

        public IInputSource Shared => _shared;
        public IControllerFeedback SharedFeedback => _shared;
        public int DeviceCount => _devices.Count;

        public int GamepadCount
        {
            get
            {
                int count = 0;
                foreach (InputSystemInputSource source in _devices)
                    if (source.Device is Gamepad) count++;
                return count;
            }
        }

        public IInputSource GetSource(int deviceIndex) => _devices[deviceIndex];
        public IControllerFeedback GetFeedback(int deviceIndex) => _devices[deviceIndex];

        public string GetName(int deviceIndex)
        {
            InputDevice device = _devices[deviceIndex].Device;
            if (!(device is Gamepad)) return "Keyboard";

            int number = 1;
            for (int i = 0; i < deviceIndex; i++)
                if (_devices[i].Device is Gamepad) number++;
            return "Controller " + number;
        }

        public bool IsConnected(IInputSource source)
        {
            if (source == _shared) return true;
            foreach (InputSystemInputSource device in _devices)
                if (device == source) return true;
            return false;
        }

        public void Tick(float deltaTime)
        {
            // Rebuild here rather than inside the device-change callback, so sources never change while
            // a screen is in the middle of reading them.
            if (_dirty) Refresh();

            _settings.Mixer.Tick(deltaTime);
            _shared.Tick(deltaTime);
            foreach (InputSystemInputSource source in _devices) source.Tick(deltaTime);
        }

        public void Dispose()
        {
            InputSystem.onDeviceChange -= OnDeviceChange;
            foreach (InputSystemInputSource source in _devices) source.Dispose();
            _devices.Clear();
            _shared.Dispose();
        }

        private void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (device is Gamepad || device is Keyboard) _dirty = true;
        }

        private void Refresh()
        {
            _dirty = false;

            // Gamepads in connection order (deviceId grows as devices are added), then the keyboard.
            var wanted = new List<InputDevice>();
            var pads = new List<Gamepad>(Gamepad.all);
            pads.Sort((a, b) => a.deviceId.CompareTo(b.deviceId));
            wanted.AddRange(pads);
            if (Keyboard.current != null) wanted.Add(Keyboard.current);

            // Keep existing sources for devices still present (so a player's controller keeps working),
            // drop the rest, and add sources for new devices.
            var kept = new List<InputSystemInputSource>();
            foreach (InputDevice device in wanted)
            {
                InputSystemInputSource existing = _devices.Find(s => s.Device == device);
                kept.Add(existing ?? new InputSystemInputSource(device, _settings));
            }

            foreach (InputSystemInputSource old in _devices)
                if (!kept.Contains(old)) old.Dispose();

            _devices.Clear();
            _devices.AddRange(kept);
        }
    }
}
