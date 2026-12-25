using System;
using Overcrest.Core;
using UnityEngine;

namespace Overcrest
{
    /// <summary>The running game: feeds the core with time and input, then shows and plays what it answers.</summary>
    internal sealed class Game : IDisposable
    {
        /// <summary>Milliseconds per frame for uploading a track: during the opening picture, and while something moves.</summary>
        private const double OpeningBudget = 14, RunningBudget = 3.5;

        private readonly Bag _bag = new Bag();
        private readonly DeviceHost _host = new DeviceHost();
        private readonly InputReader _input = new InputReader();
        private readonly Picture _picture = new Picture();
        private readonly EdgeGestures _edges = new EdgeGestures();
        private readonly App _app;
        private readonly World _world;
        private readonly InterfaceView _interface;
        private readonly Speakers _speakers;

        private bool _awake;

        public Game(Camera camera, Light sun)
        {
            _app = new App(_host);
            _world = new World(camera, sun, _host.Asset("Models/Car"));
            _interface = new InterfaceView(_world.Root, _bag, _world.Materials);
            _speakers = new Speakers(_world.Root, _bag);
            ApplyPicture();
        }

        private bool Driving
        {
            get { return _app.Page == Page.Race && !_app.Paused && !_app.Results; }
        }

        public void Frame()
        {
            InputFrame input = _input.Read();
            if (input.Back && _app.Page == Page.Home) Leave();

            _app.Frame(Time.deltaTime, input);
            if (_app.SettingsChanged) ApplyPicture();
            else if (_picture.Watch(Time.unscaledDeltaTime, Driving && !_app.Loading)) _world.DetailRange = _picture.DetailRange;

            _world.Show(_app, _app.Track == null ? OpeningBudget : RunningBudget);
            _interface.Show(_app.Ui.Mesh, _app.Ui.H);
            _speakers.Play(_app.Sound, Time.unscaledDeltaTime);
            KeepAwake(Driving);
            _edges.Hold(Driving);
        }

        /// <summary>The player has left the app, perhaps for good.</summary>
        public void Suspend()
        {
            if (Driving && _app.Race != null && _app.Race.Sim.Phase != RacePhase.Finished) _app.Paused = true;
            _app.Flush();
            _host.Finish();
        }

        public void Dispose()
        {
            _app.Flush();
            _host.Finish();
            _picture.Dispose();
            _bag.Dispose();
            _world.Dispose();
        }

        private void ApplyPicture()
        {
            _picture.Apply(_app.Profile.Set);
            _world.DetailRange = _picture.DetailRange;
        }

        private void KeepAwake(bool awake)
        {
            if (awake == _awake) return;
            _awake = awake;
            Screen.sleepTimeout = awake ? SleepTimeout.NeverSleep : SleepTimeout.SystemSetting;
        }

        private static void Leave()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            {
                activity.Call<bool>("moveTaskToBack", true);
            }
#endif
        }
    }
}
