using System;
using Game.Core.Rules;
using Game.Online;
using Game.Platform;
using Game.Platform.Desktop;
using Game.Presentation.Audio;
using Game.Presentation.CameraControl;
using Game.Presentation.Common;
using Game.Presentation.UI;
using UnityEngine;

namespace Game.Presentation.App
{
    /// <summary>
    /// The game's entry point and composition root: the only component placed in a scene. It creates the
    /// platform services, camera, audio and UI, then switches between screens.
    /// </summary>
    /// <remarks>
    /// This is the one place that names concrete platform classes. A console build would swap
    /// FileSaveService etc. for its own implementations here, and nothing else would change.
    /// </remarks>
    public sealed class GameBootstrap : MonoBehaviour
    {
        /// <summary>Player-facing name. Placeholder until the real title is chosen.</summary>
        public const string DisplayName = "Artillery";

        private InputSystemPlayerInputs _inputs;
        private NetcodeOnlineService _online;
        private IScreen _screen;
        private IScreen _nextScreen;

        /// <summary>Reads every device; for menus and anything any player may press.</summary>
        public IInputSource Controls => _inputs.Shared;

        /// <summary>Rumble and light on every controller.</summary>
        public IControllerFeedback Feedback => _inputs.SharedFeedback;

        /// <summary>Individual devices, for giving each couch player their own controller.</summary>
        public IPlayerInputs Inputs => _inputs;
        public ISaveService Save { get; private set; }
        public IAchievementService Achievements { get; private set; }
        public IStoreService Store { get; private set; }
        public IOnlineService Online => _online;
        public RectTransform UiRoot { get; private set; }
        public CameraRig CameraRig { get; private set; }
        public SfxPlayer Sfx { get; private set; }

        public static ulong NewSeed() => (ulong)DateTime.UtcNow.Ticks ^ (ulong)Environment.TickCount;

        public void ShowMenu() => Show(new MenuScreen(this));

        /// <summary>Shorthand for the button name of an action on the device the player is holding.</summary>
        public string Prompt(PromptAction action) => ButtonPrompts.For(_inputs.Shared.ActiveFamily, action);
        public void ShowJoinCode() => Show(new JoinCodeScreen(this));
        public void ShowLobby(bool host, string joinCode) => Show(new LobbyScreen(this, host, joinCode));

        public void StartLocalMatch(MatchSettings settings, SeatKind[] seats, CpuDifficulty difficulty, bool shareControllers) =>
            Show(new MatchController(this, settings, seats, ControllerAssignment.Assign(seats, _inputs, shareControllers),
                difficulty, shareControllers: shareControllers));

        public void StartOnlineMatch(OnlineMatchStart start)
        {
            var seats = new SeatKind[start.PlayerCount];
            for (int i = 0; i < seats.Length; i++)
                seats[i] = i == start.LocalSeat ? SeatKind.LocalHuman : start.IsCpuSeat(i) ? SeatKind.Cpu : SeatKind.Remote;

            // Online there is one person per machine, so whatever they hold plays their seat.
            Show(new MatchController(this, start.ToMatchSettings(), seats, ControllerAssignment.Assign(seats, _inputs),
                start.CpuDifficulty, _online, start.LocalSeat));
        }

        public void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>
        /// Builds start in borderless full screen at the display's native resolution (sharp on Retina and 4K,
        /// any aspect ratio), synced to the display's refresh rate. The Editor's Game view is left alone.
        /// Alt+Enter / the green macOS button still switch to a window.
        /// </summary>
        private static void ConfigureDisplay()
        {
            QualitySettings.vSyncCount = 1;
            Application.targetFrameRate = -1;
            if (Application.isEditor) return;

            // currentResolution is the desktop's resolution in real pixels (Retina included).
            Resolution desktop = Screen.currentResolution;
            Screen.SetResolution(desktop.width, desktop.height, FullScreenMode.FullScreenWindow);
        }

        private void Awake()
        {
            // Desktop builds normally freeze when unfocused, which would time out online peers (and makes
            // testing two windows side by side impossible).
            Application.runInBackground = true;
            ConfigureDisplay();

            _inputs = new InputSystemPlayerInputs();
            Save = new FileSaveService();
            Achievements = new LocalAchievementService(Save);
            Store = new DesktopStoreService();
            _inputs.SharedFeedback.RumbleEnabled = MenuPreferences.Load(Save).vibration;
            _online = new NetcodeOnlineService();

            CameraRig = CameraRig.Create();
            PostEffects.Apply(CameraRig.Camera, transform);
            Sfx = new SfxPlayer(CameraRig.Camera.gameObject);
            UiRoot = (RectTransform)UiFactory.CreateCanvas(transform).transform;
            // Darker corners on every screen draw the eye to the middle and add a sense of depth.
            UiFactory.CreateVignette(UiRoot);

            ShowMenu();
        }

        private void Update()
        {
            float deltaTime = Time.unscaledDeltaTime;
            _inputs.Tick(deltaTime);

            // Screen changes requested during an update take effect between frames, so a screen is never
            // disposed while its own Update is still running.
            if (_nextScreen != null)
            {
                _screen?.Dispose();
                _screen = _nextScreen;
                _nextScreen = null;
            }

            _screen?.Update(deltaTime);
            CameraRig.Update(deltaTime);
        }

        private void OnDestroy()
        {
            _screen?.Dispose();
            _nextScreen?.Dispose();
            _online?.Dispose();
            _inputs?.Dispose();
        }

        private void Show(IScreen screen)
        {
            _nextScreen?.Dispose();
            _nextScreen = screen;
        }
    }
}
