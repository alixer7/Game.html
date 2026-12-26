using System;
using Overcrest.Core;

namespace Overcrest.Phone
{
    /// <summary>
    /// One run of the game on a device: time, fingers and keys go in, a picture and sound come out. Everything here happens
    /// on the drawing thread; only the methods that say so may be called from elsewhere.
    /// </summary>
    public sealed class Session
    {
        private readonly App _app;
        private readonly GameView _view;
        private readonly Mixer _mixer;
        private readonly InputFrame _input = new InputFrame();
        private readonly FingerQueue _fingers = new FingerQueue();
        private double _late;

        public Session(IHost host, IFiles files, Mixer mixer)
        {
            _app = new App(host);
            _view = new GameView(_app, files);
            _mixer = mixer;
        }

        public App App { get { return _app; } }
        public GameView View { get { return _view; } }

        public bool Driving { get { return _app.Page == Page.Race && !_app.Paused && !_app.Results; } }

        /// <summary>True if the back key has nothing left to go back to.</summary>
        public bool AtHome { get { return _app.Page == Page.Home; } }

        /// <summary>Any thread: a finger has come, moved or gone. The origin is the upper left corner of the display.</summary>
        public void Touch(int id, float x, float y, TouchPhase phase)
        {
            _fingers.Add(id, x, y, phase);
        }

        /// <summary>Keys and sticks for the coming frame.</summary>
        public InputFrame Input { get { return _input; } }

        /// <summary>
        /// Moves the game on. The time between two frames is a whole number of refreshes of the display, so small errors of
        /// the clock are taken out; they would be seen as a tremble.
        /// </summary>
        public void Frame(double seconds, double refresh, int width, int height, in Box safe)
        {
            double steps = Math.Max(1, Math.Round(seconds / refresh)), even = steps * refresh;
            _late += seconds - even;
            if (Math.Abs(_late) > refresh * 0.75 || steps > 6) { even = seconds; _late = 0; }
            else { double part = _late * 0.05; even += part; _late -= part; }

            _input.PixelW = width;
            _input.PixelH = height;
            _input.Safe = safe;
            _fingers.Take(_input.Fingers, height);
            _app.Frame(even, _input);
            if (_app.SettingsChanged) _view.ApplySettings();
            _view.Watch(seconds, Driving && !_app.Loading, Math.Max(refresh, 1.0 / Math.Max(24, _app.Profile.Set.Fps)));
            _view.Update();
            if (_mixer != null) _mixer.Play(_app.Sound, seconds);
            _input.Back = _input.Enter = _input.Restart = _input.Respawn = _input.Camera = _input.Left = _input.Right = _input.Up = _input.Down = false;
        }

        /// <summary>The player has left the app, perhaps for good.</summary>
        public void Suspend()
        {
            if (Driving && _app.Race != null && _app.Race.Sim.Phase != RacePhase.Finished) _app.Paused = true;
            _app.Flush();
        }
    }
}
