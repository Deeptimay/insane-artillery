using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Platform.Desktop
{
    /// <summary>
    /// Owns the motors of every controller. Several things can ask the same controller to rumble at once
    /// (an explosion for everyone, a hit for one player); the mixer runs each motor at the strongest active
    /// request and stops it only when the last request ends, so a short rumble never cuts off a longer one.
    /// </summary>
    public sealed class RumbleMixer
    {
        private struct Request
        {
            public float Low;
            public float High;
            public float EndTime;
        }

        private readonly Dictionary<Gamepad, List<Request>> _requests = new Dictionary<Gamepad, List<Request>>();
        private readonly List<Gamepad> _finished = new List<Gamepad>();
        private float _time;

        public void Add(Gamepad pad, float low, float high, float seconds)
        {
            if (!_requests.TryGetValue(pad, out List<Request> list))
            {
                list = new List<Request>();
                _requests.Add(pad, list);
            }

            list.Add(new Request { Low = Mathf.Clamp01(low), High = Mathf.Clamp01(high), EndTime = _time + seconds });
            Apply(pad, list);
        }

        public void Stop(Gamepad pad)
        {
            _requests.Remove(pad);
            if (pad.added) pad.SetMotorSpeeds(0f, 0f);
        }

        public void Tick(float deltaTime)
        {
            _time += deltaTime;
            _finished.Clear();

            foreach (KeyValuePair<Gamepad, List<Request>> entry in _requests)
            {
                int before = entry.Value.Count;
                entry.Value.RemoveAll(r => r.EndTime <= _time);
                if (entry.Value.Count == 0) _finished.Add(entry.Key);
                else if (entry.Value.Count != before) Apply(entry.Key, entry.Value);
            }

            foreach (Gamepad pad in _finished) Stop(pad);
        }

        private static void Apply(Gamepad pad, List<Request> requests)
        {
            if (!pad.added) return;
            float low = 0f, high = 0f;
            foreach (Request request in requests)
            {
                low = Mathf.Max(low, request.Low);
                high = Mathf.Max(high, request.High);
            }

            pad.SetMotorSpeeds(low, high);
        }
    }
}
