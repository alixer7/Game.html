using System;
using System.Threading;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Hardware;
using Android.Opengl;
using Android.OS;
using Android.Runtime;
using Android.Views;
using Javax.Microedition.Khronos.Egl;
using Javax.Microedition.Khronos.Opengles;
using Overcrest.Core;
using Axis = Android.Views.Axis;
using EGLConfig = Javax.Microedition.Khronos.Egl.EGLConfig;
using EGLDisplay = Javax.Microedition.Khronos.Egl.EGLDisplay;
using EGLSurface = Javax.Microedition.Khronos.Egl.EGLSurface;

namespace Overcrest.Phone
{
    /// <summary>The app: a full screen surface, the sensors and the life cycle around one game session.</summary>
    [Activity(Label = "Overcrest Preview", MainLauncher = true, Exported = true, Theme = "@style/Game", LaunchMode = LaunchMode.SingleTask, ScreenOrientation = ScreenOrientation.SensorLandscape, ResizeableActivity = false,
        ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation | ConfigChanges.UiMode | ConfigChanges.Density)]
    public sealed class GameActivity : Activity, ISensorEventListener
    {
        private GameSurface _surface;
        private Device _device;
        private SoundThread _sound;
        private SensorManager _sensors;
        private Sensor _gravity;
        private bool _awake, _tilting, _failed;

        internal Device Device { get { return _device; } }
        internal SoundThread Sound { get { return _sound; } }

        protected override void OnCreate(Bundle state)
        {
            base.OnCreate(state);
            VolumeControlStream = Android.Media.Stream.Music;
            _device = new Device(this);
            _sound = new SoundThread(this);
            _sensors = GetSystemService(SensorService) as SensorManager;
            _gravity = _sensors == null ? null : _sensors.GetDefaultSensor(SensorType.Gravity) ?? _sensors.GetDefaultSensor(SensorType.Accelerometer);
            _surface = new GameSurface(this);
            SetContentView(_surface);
            HideBars();
        }

        protected override void OnResume()
        {
            base.OnResume();
            _surface.OnResume();
            _surface.Beat(true);
            HideBars();
        }

        protected override void OnPause()
        {
            // The drawing thread finishes the frame it is in, then saves; after that nothing runs until the player returns.
            _surface.Beat(false);
            _surface.Suspend();
            _surface.OnPause();
            _device.Finish();
            Tilt(false);
            base.OnPause();
        }

        protected override void OnDestroy()
        {
            _sound.Stop();
            base.OnDestroy();
        }

        public override void OnWindowFocusChanged(bool focus)
        {
            base.OnWindowFocusChanged(focus);
            if (focus) HideBars();
        }

        private void HideBars()
        {
            Window.DecorView.SystemUiFlags = SystemUiFlags.LayoutStable | SystemUiFlags.LayoutFullscreen | SystemUiFlags.LayoutHideNavigation | SystemUiFlags.Fullscreen | SystemUiFlags.HideNavigation | SystemUiFlags.ImmersiveSticky;
        }

        // ---------------------------------------------------------------- what the session asks for

        /// <summary>Drawing thread: keeps the display on and the sensors running only while they are needed.</summary>
        internal void Driving(bool driving, bool tilt)
        {
            if (driving != _awake)
            {
                _awake = driving;
                RunOnUiThread(() =>
                {
                    if (driving) Window.AddFlags(WindowManagerFlags.KeepScreenOn); else Window.ClearFlags(WindowManagerFlags.KeepScreenOn);
                    _surface.HoldEdges(driving);
                });
            }
            if (tilt != _tilting) RunOnUiThread(() => Tilt(tilt));
        }

        private void Tilt(bool on)
        {
            if (on == _tilting || _gravity == null) return;
            _tilting = on;
            if (on) _sensors.RegisterListener(this, _gravity, SensorDelay.Game);
            else _sensors.UnregisterListener(this);

            // Turning the phone like a wheel must not turn the picture over.
            RequestedOrientation = on ? ScreenOrientation.Locked : ScreenOrientation.SensorLandscape;
        }

        public void OnAccuracyChanged(Sensor sensor, SensorStatus accuracy) { }

        public void OnSensorChanged(SensorEvent e)
        {
            float x = e.Values[0], y = e.Values[1], z = e.Values[2];
            double g = Math.Sqrt(x * x + y * y + z * z);
            if (g < 2) return;
            bool left = WindowManager.DefaultDisplay.Rotation == SurfaceOrientation.Rotation90;
            _surface.Tilt = (left ? y : -y) / g;
        }

        internal void Leave() { RunOnUiThread(() => MoveTaskToBack(true)); }

        /// <summary>Shows what went wrong instead of closing without a word.</summary>
        internal void Fail(Exception problem)
        {
            Android.Util.Log.Error("Overcrest", problem.ToString());
            if (_failed) return;
            _failed = true;
            string text = problem.Message + "\n\n" + problem.StackTrace;
            RunOnUiThread(() =>
            {
                _sound.Stop();
                new AlertDialog.Builder(this).SetTitle("Overcrest ran into a problem").SetMessage(text).SetCancelable(false)
                    .SetPositiveButton("Close", (s, e) => FinishAndRemoveTask())
                    .SetNeutralButton("Copy text", (s, e) =>
                    {
                        ((ClipboardManager)GetSystemService(ClipboardService)).PrimaryClip = ClipData.NewPlainText("Overcrest", text + "\n" + Build.Manufacturer + " " + Build.Model + ", Android " + Build.VERSION.Release + "\n" + _surface.Description);
                        FinishAndRemoveTask();
                    }).Show();
            });
        }

        // ---------------------------------------------------------------- keys and gamepads

        public override bool OnKeyDown(Keycode code, KeyEvent e) { return _surface.Key(code, true, e.RepeatCount > 0) || base.OnKeyDown(code, e); }
        public override bool OnKeyUp(Keycode code, KeyEvent e) { return _surface.Key(code, false, false) || base.OnKeyUp(code, e); }

        public override bool OnGenericMotionEvent(MotionEvent e)
        {
            if ((e.Source & InputSourceType.Joystick) == InputSourceType.Joystick && e.Action == MotionEventActions.Move) { _surface.Stick(e); return true; }
            return base.OnGenericMotionEvent(e);
        }
    }

    /// <summary>The surface the game is drawn on, with its own drawing thread.</summary>
    internal sealed partial class GameSurface : GLSurfaceView, GLSurfaceView.IRenderer
    {
        private readonly GameActivity _activity;
        private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
        private readonly object _keys = new object();
        private Session _session;
        private Mixer _mixer;
        private int _w, _h, _fps, _frames, _nextReport;
        private long _last, _gap, _beat;
        private double _nextLook, _refresh = 1 / 60.0;
        private bool _srgb, _broken, _new, _silent = true;

        /// <summary>What a camera hole takes away: left, top, right, bottom. Replaced as a whole by the main thread.</summary>
        private volatile int[] _cutout = new int[4];

        // written by the main thread, read by the drawing thread
        private bool _left, _right, _gas, _brake, _padGas, _padBrake, _back, _enter, _restart, _respawn, _camera, _pressLeft, _pressRight, _pressUp, _pressDown, _crossLeft, _crossRight;
        private double _stick;
        public volatile string Description = "";
        public double Tilt;

        public GameSurface(GameActivity activity) : base(activity)
        {
            _activity = activity;
            PreserveEGLContextOnPause = true;
            SetEGLContextClientVersion(3);
            SetEGLConfigChooser(8, 8, 8, 0, 0, 0);
            SetEGLWindowSurfaceFactory(new SrgbSurface(on => _srgb = on));
            SetRenderer(this);
            RenderMode = Rendermode.WhenDirty;
            Focusable = true;
            _metronome = new Metronome(this);
        }

        // ---------------------------------------------------------------- the beat of the display

        private readonly Metronome _metronome;

        /// <summary>
        /// Starts every picture together with a refresh of the display. Drawing as soon as there is room would keep finished
        /// pictures waiting in a queue, and the car would answer the thumb one or two pictures later. If the display is faster
        /// than the player wants, refreshes are left out evenly; Android itself cannot do that.
        /// </summary>
        private sealed class Metronome : Java.Lang.Object, Choreographer.IFrameCallback
        {
            private readonly GameSurface _surface;
            private long _shown;

            public Metronome(GameSurface surface) { _surface = surface; }

            public void DoFrame(long nanoseconds)
            {
                Choreographer.Instance.PostFrameCallback(this);
                if (nanoseconds - _shown < Volatile.Read(ref _surface._gap)) return;
                _shown = nanoseconds;
                Volatile.Write(ref _surface._beat, nanoseconds);
                _surface.RequestRender();
            }
        }

        /// <summary>Main thread.</summary>
        public void Beat(bool on)
        {
            Choreographer.Instance.RemoveFrameCallback(_metronome);
            Volatile.Write(ref _beat, 0);
            if (on) Choreographer.Instance.PostFrameCallback(_metronome);
        }

        public void Suspend()
        {
            QueueEvent(() =>
            {
                _activity.Sound.Stop();
                if (_session != null) _session.Suspend();
                _activity.Driving(false, false);
                _silent = true;
                _last = 0;
            });
        }

        // ---------------------------------------------------------------- drawing thread

        public void OnSurfaceCreated(IGL10 gl, EGLConfig config)
        {
            // Called again only if the system has thrown everything away; the game then starts from its saved state.
            _session = null;
            _new = true;
            Process.SetThreadPriority(Android.OS.ThreadPriority.Display);
        }

        public void OnSurfaceChanged(IGL10 gl, int width, int height)
        {
            _w = width;
            _h = height;
            _nextLook = 0;
        }

        /// <summary>The part of the display without camera holes, with the origin at the bottom.</summary>
        private Box SafeArea()
        {
            int[] c = _cutout;
            return new Box(c[0], c[3], _w - c[0] - c[2], _h - c[1] - c[3]);
        }

        /// <summary>Main thread. Comes again whenever the phone is turned over.</summary>
        public override WindowInsets OnApplyWindowInsets(WindowInsets insets)
        {
            var sides = new int[4];
            if (OperatingSystem.IsAndroidVersionAtLeast(28) && insets.DisplayCutout is DisplayCutout cutout) sides = new[] { cutout.SafeInsetLeft, cutout.SafeInsetTop, cutout.SafeInsetRight, cutout.SafeInsetBottom };
            _cutout = sides;
            return base.OnApplyWindowInsets(insets);
        }

        public void OnDrawFrame(IGL10 gl)
        {
            if (_broken) return;
            try
            {
                if (_new)
                {
                    _new = false;
                    if (_mixer == null) _mixer = new Mixer(_activity.Device, _activity.Sound.Rate);
                    _session = new Session(_activity.Device, _activity.Device, _mixer);
                    Description = _session.View.Description;
                    Android.Util.Log.Info("Overcrest", Description + ", " + _w + "x" + _h + (_srgb ? " sRGB" : " plain") + ", " + Math.Round(1 / _refresh) + " Hz");
                }
                double now = _clock.Elapsed.TotalSeconds;
                long beat = Volatile.Read(ref _beat);
                if (_silent) { _silent = false; _activity.Sound.Start(_mixer); }
                double seconds = _last == 0 || beat <= _last ? _refresh : (beat - _last) * 1e-9;
                _last = beat;
                if (now >= _nextLook)
                {
                    // The system changes the rate of the display on its own, and also because Pace asks for it.
                    _nextLook = now + 0.5;
                    _refresh = 1 / Math.Max(30, Math.Min(240, _activity.WindowManager.DefaultDisplay.RefreshRate));
                }
                Pace(_session.App.Profile.Set.Fps);
                Keys(_session.Input);
                if (_session.Input.Back && _session.AtHome) { _activity.Leave(); _session.Input.Back = false; }
                _session.Frame(seconds, _refresh, _w, _h, SafeArea());
                _session.View.Draw(0, _w, _h, _srgb);
                _activity.Driving(_session.Driving, _session.Driving && _session.App.Profile.Set.Steer == SteerMode.Tilt);
                if (++_frames >= _nextReport) Report(now); if (_told != _session.App.Track) { _told = _session.App.Track; Android.Util.Log.Info("Overcrest", "track " + _told.Info.Id + " loaded in " + _session.App.LoadTime.ToString("0.0") + " s, on screen after " + now.ToString("0.0") + " s, managed memory " + GC.GetTotalMemory(false) / 1048576 + " MB"); }
                Snapshot(now);
            }
            catch (Exception problem)
            {
                _broken = true;
                _activity.Fail(problem);
            }
        }

        private LoadedTrack _told;
        partial void Snapshot(double now);

        /// <summary>A line in the system log after the 1st, 10th, 100th... frame, for finding out why a device stays dark or is slow.</summary>
        private void Report(double now)
        {
            _nextReport = Math.Max(10, _frames * 10);
            Android.Util.Log.Info("Overcrest", "frame " + _frames + " after " + now.ToString("0.0") + " s, page " + _session.App.Page + (_session.App.Loading ? ", loading" : "") + ", GL error " + GLES30.GlGetError());
        }

        /// <summary>
        /// Asks the system for a display rate that suits the player's choice, and works out how much time belongs between two
        /// pictures in case the system says no.
        /// </summary>
        private void Pace(int fps)
        {
            double every = Math.Max(1, Math.Round(1 / _refresh / Math.Max(24, fps)));
            Volatile.Write(ref _gap, (long)((every - 0.5) * _refresh * 1e9));
            if (fps == _fps) return;
            _fps = fps;
            _activity.RunOnUiThread(() =>
            {
                WindowManagerLayoutParams p = _activity.Window.Attributes;
                p.PreferredRefreshRate = fps;
                _activity.Window.Attributes = p;
            });
        }

        // ---------------------------------------------------------------- main thread: fingers, keys, sticks

        /// <summary>While driving, a swipe from the edge steers. Everywhere else it means "back", as in other apps.</summary>
        public void HoldEdges(bool hold)
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(29)) return;
            var areas = new System.Collections.Generic.List<Android.Graphics.Rect>();
            if (hold) areas.Add(new Android.Graphics.Rect(0, 0, Width, Height));
            SystemGestureExclusionRects = areas;
        }

        public override bool OnTouchEvent(MotionEvent e)
        {
            Session session = _session;
            if (session == null) return true;
            int i = e.ActionIndex;
            switch (e.ActionMasked)
            {
                case MotionEventActions.Down:
                case MotionEventActions.PointerDown:
                    RequestUnbufferedDispatch(e);
                    session.Touch(e.GetPointerId(i), e.GetX(i), e.GetY(i), Core.TouchPhase.Began);
                    break;
                case MotionEventActions.Move:
                    for (i = 0; i < e.PointerCount; i++) session.Touch(e.GetPointerId(i), e.GetX(i), e.GetY(i), Core.TouchPhase.Held);
                    break;
                case MotionEventActions.Up:
                case MotionEventActions.PointerUp:
                    session.Touch(e.GetPointerId(i), e.GetX(i), e.GetY(i), Core.TouchPhase.Ended);
                    break;
                case MotionEventActions.Cancel:
                    for (i = 0; i < e.PointerCount; i++) session.Touch(e.GetPointerId(i), e.GetX(i), e.GetY(i), Core.TouchPhase.Ended);
                    break;
            }
            return true;
        }

        public bool Key(Keycode code, bool down, bool repeat)
        {
            bool press = down && !repeat;
            lock (_keys)
            {
                switch (code)
                {
                    case Keycode.Back: case Keycode.Escape: case Keycode.ButtonStart: _back |= press; return true;
                    case Keycode.DpadLeft: case Keycode.A: _left = down; _pressLeft |= press; return true;
                    case Keycode.DpadRight: case Keycode.D: _right = down; _pressRight |= press; return true;
                    case Keycode.DpadUp: case Keycode.W: _gas = down; _pressUp |= press; return true;
                    case Keycode.DpadDown: case Keycode.S: case Keycode.Space: _brake = down; _pressDown |= press; return true;
                    case Keycode.ButtonA: _gas = down; _enter |= press; return true;
                    case Keycode.ButtonX: _brake = down; return true;
                    case Keycode.ButtonR2: _padGas = down; return true;
                    case Keycode.ButtonL2: _padBrake = down; return true;
                    case Keycode.ButtonB: _respawn |= press; return true;
                    case Keycode.ButtonY: case Keycode.R: case Keycode.Del: _restart |= press; return true;
                    case Keycode.Enter: case Keycode.DpadCenter: _enter |= press; _respawn |= press; return true;
                    case Keycode.C: case Keycode.ButtonSelect: _camera |= press; return true;
                    default: return false;
                }
            }
        }

        public void Stick(MotionEvent e)
        {
            float x = e.GetAxisValue(Axis.X), cross = e.GetAxisValue(Axis.HatX);
            float gas = Math.Max(e.GetAxisValue(Axis.Rtrigger), e.GetAxisValue(Axis.Gas)), brake = Math.Max(e.GetAxisValue(Axis.Ltrigger), e.GetAxisValue(Axis.Brake));
            lock (_keys)
            {
                double a = Math.Abs(x);
                _stick = Math.Abs(cross) > 0.5f ? cross : a > 0.12 ? Math.Sign(x) * Math.Min(1, (a - 0.12) / 0.83) : 0;
                _padGas = gas > 0.35f;
                _padBrake = brake > 0.35f;
                bool left = cross < -0.5f, right = cross > 0.5f;
                _pressLeft |= left && !_crossLeft;
                _pressRight |= right && !_crossRight;
                _crossLeft = left;
                _crossRight = right;
            }
        }

        private void Keys(InputFrame f)
        {
            lock (_keys)
            {
                f.Axis = _stick != 0 ? _stick : (_right ? 1 : 0) - (_left ? 1 : 0);
                f.Gas = _gas || _padGas;
                f.Brake = _brake || _padBrake;
                f.Back = _back; f.Enter = _enter; f.Restart = _restart; f.Respawn = _respawn; f.Camera = _camera;
                f.Left = _pressLeft; f.Right = _pressRight; f.Up = _pressUp; f.Down = _pressDown;
                _back = _enter = _restart = _respawn = _camera = _pressLeft = _pressRight = _pressUp = _pressDown = false;
            }
            f.Tilt = Tilt;
        }
    }

    /// <summary>Asks for a surface that stores sRGB, so that blending happens in linear light as it should.</summary>
    internal sealed class SrgbSurface : Java.Lang.Object, GLSurfaceView.IEGLWindowSurfaceFactory
    {
        private readonly Action<bool> _result;

        public SrgbSurface(Action<bool> result) { _result = result; }

        public EGLSurface CreateWindowSurface(IEGL10 egl, EGLDisplay display, EGLConfig config, Java.Lang.Object window)
        {
            const int ColourSpace = 0x309D, Srgb = 0x3089, None = 0x3038;
            EGLSurface surface = null;
            string extensions = egl.EglQueryString(display, 0x3055) ?? "";
            if (extensions.Contains("EGL_KHR_gl_colorspace"))
            {
                surface = egl.EglCreateWindowSurface(display, config, window, new[] { ColourSpace, Srgb, None });
                if (surface != null && surface.Handle != IntPtr.Zero && !surface.Equals(IEGL10.EglNoSurface)) { _result(true); return surface; }
                egl.EglGetError();
            }
            _result(false);
            return egl.EglCreateWindowSurface(display, config, window, null);
        }

        public void DestroySurface(IEGL10 egl, EGLDisplay display, EGLSurface surface) { egl.EglDestroySurface(display, surface); }
    }
}
