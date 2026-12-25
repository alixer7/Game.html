using System;
using Overcrest.Core;
using UnityEngine;

namespace Overcrest
{
    /// <summary>
    /// Shows a track in the editor while the game is not running. It uses the real game, frozen on the start line, so what
    /// can be seen is exactly what a race looks like. Nothing it creates is saved with the scene.
    /// </summary>
    internal sealed class Preview : IDisposable
    {
        private const double Budget = 25;

        /// <summary>Reads what ships with the game but keeps away from the player's records and settings.</summary>
        private sealed class ReadOnlyHost : IHost
        {
            public long Today
            {
                get { return 0; }
            }

            public byte[] Asset(string path)
            {
                var file = Resources.Load<TextAsset>(path);
                return file != null ? file.bytes : null;
            }

            public string AssetText(string path)
            {
                var file = Resources.Load<TextAsset>(path);
                return file != null ? file.text : "";
            }

            public byte[] ReadFile(string name)
            {
                return null;
            }

            public void WriteFile(string name, byte[] data)
            {
            }

            public void Haptic(double strength, int milliseconds)
            {
            }
        }

        private readonly Camera _camera;
        private readonly Light _sun;
        private readonly InputFrame _input = new InputFrame();

        private App _app;
        private World _world;

        public Preview(Camera camera, Light sun)
        {
            _camera = camera;
            _sun = sun;
        }

        /// <summary>The track on display, null until the first one is ready.</summary>
        public LoadedTrack Track
        {
            get { return _app != null ? _app.Track : null; }
        }

        public bool Busy { get; private set; } = true;

        /// <summary>Call regularly. Returns true when there is something new to see.</summary>
        public bool Step(string track)
        {
            if (_app == null)
            {
                var host = new ReadOnlyHost();
                _app = new App(host);
                _world = new World(_camera, _sun, host.Asset("Models/Car")) { DetailRange = 400 };
            }

            track = App.FindTrack(track).Id;
            if (_app.Wanted != track)
            {
                _app.Select(track);
                Busy = true;
            }
            if (!Busy) return false;

            LoadedTrack before = _app.Track;
            _app.Frame(0, _input);
            _world.Show(_app, Budget);
            if (_app.Track == before || _app.Loading) return false;

            _app.Go(Page.Race);
            _app.Frame(0, _input);
            _world.Show(_app, Budget);
            Busy = false;
            return true;
        }

        public void Dispose()
        {
            if (_world != null) _world.Dispose();
            _world = null;
            _app = null;
        }
    }
}
