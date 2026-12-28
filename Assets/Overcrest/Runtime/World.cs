using System;
using Overcrest.Core;
using UnityEngine;

namespace Overcrest
{
    /// <summary>
    /// The three-dimensional picture: it always shows what the public state of the <see cref="App"/> describes. The running
    /// game and the editor preview share it.
    /// </summary>
    internal sealed class World : IDisposable
    {
        private readonly Bag _bag = new Bag();
        private readonly Transform _root;
        private readonly MaterialFactory _materials = new MaterialFactory();
        private readonly Rig _rig;
        private readonly Atmosphere _atmosphere;
        private readonly CarModel _player, _rival;
        private readonly EffectsView _effects;

        private TrackView _track, _next;
        private readonly CarView _warmUp = new CarView { Visible = true, IsGhost = true, Fade = 0 };
        private bool _warm;

        public World(Camera camera, Light sun, byte[] carModel)
        {
            GameObject root = _bag.Keep(_bag.Child("Overcrest (generated)", null));
            root.AddComponent<GeneratedRoot>();
            _root = root.transform;

            _rig = new Rig(camera, sun, _root, _bag);
            _atmosphere = new Atmosphere(_root, _rig.Sun, _bag, _materials);
            _effects = new EffectsView(_root, _bag, _materials);

            CarMesh[] car = CarMesh.Load(carModel);
            _player = new CarModel("Car", car[0], false, _root, _bag, _materials);
            _rival = new CarModel("Ghost", car[1], true, _root, _bag, _materials);
        }

        public Transform Root
        {
            get { return _root; }
        }

        public MaterialFactory Materials
        {
            get { return _materials; }
        }

        public float DetailRange
        {
            set { _rig.DetailRange = value; }
        }

        /// <summary>Brings the picture in line with the game. Spends about the given time on a track that is being loaded.</summary>
        public void Show(App app, double milliseconds)
        {
            if (app.Pending != null) Prepare(app, milliseconds);
            if (app.Track == null || _track == null) return;

            Theme theme = app.Track.Theme;
            _rig.Aim(app.Camera, app.Fov);
            _atmosphere.Animate(app.Time);
            _atmosphere.Light(app.Lamps);
            _track.Animate(app.SceneTime);
            _player.Show(app.Player, theme);
            _rival.Show(_warm ? app.Rival : WarmUp(app.Player), theme);
            _effects.Show(app.Fx, app.Marks);
            _warm = true;
        }

        public void Dispose()
        {
            if (_next != null) _next.Dispose();
            if (_track != null) _track.Dispose();
            _next = _track = null;
            _bag.Dispose();
        }

        private void Prepare(App app, double milliseconds)
        {
            if (_next != null && _next.Track != app.Pending)
            {
                _next.Dispose();
                _next = null;
            }
            if (_next == null) _next = new TrackView(app.Pending, _root, _materials, _atmosphere);
            if (!_next.Build(milliseconds)) return;

            if (_track != null) _track.Dispose();
            _track = _next;
            _next = null;
            _track.Show();
            _atmosphere.Apply(_track.Track.Theme, _track.Track.Data.Glow, false);
            _warm = false;
            app.Adopt();

            // Building leaves a lot of garbage behind, and right now the screen is dark.
            GC.Collect();
        }

        /// <summary>
        /// An invisible ghost, drawn in the first frame of a track. The graphics driver prepares its shader then and not in
        /// the middle of a race.
        /// </summary>
        private CarView WarmUp(CarView like)
        {
            _warmUp.Body = like.Body;
            for (int i = 0; i < like.Wheels.Length; i++) _warmUp.Wheels[i] = like.Wheels[i];
            return _warmUp;
        }
    }
}
