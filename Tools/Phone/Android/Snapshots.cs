using System;
using System.IO;
using Android.Graphics;
using Android.Opengl;
using Java.Nio;

namespace Overcrest.Phone
{
    /// <summary>
    /// For test phones that cannot take screenshots: saves what the game has drawn every few seconds, where a computer can
    /// fetch it. Only part of builds made with -p:Snapshots=true.
    /// </summary>
    internal sealed partial class GameSurface
    {
        private const double Every = 6;
        private const int Keep = 40;
        private double _nextSnapshot;
        private int _snapshots;

        partial void Snapshot(double now)
        {
            if (now < _nextSnapshot) return;
            _nextSnapshot = now + Every;
            ByteBuffer pixels = ByteBuffer.AllocateDirect(_w * _h * 4);
            GLES30.GlBindFramebuffer(GLES30.GlFramebuffer, 0);
            GLES30.GlPixelStorei(0xD05, 1);
            GLES30.GlReadPixels(0, 0, _w, _h, GLES30.GlRgba, GLES30.GlUnsignedByte, pixels);
            int error = GLES30.GlGetError();
            using (Bitmap upside = Bitmap.CreateBitmap(_w, _h, Bitmap.Config.Argb8888))
            {
                upside.CopyPixelsFromBuffer(pixels);
                var flip = new Android.Graphics.Matrix();
                flip.PreScale(1, -1);
                using (Bitmap picture = Bitmap.CreateBitmap(upside, 0, 0, _w, _h, flip, false))
                using (FileStream file = File.Create(System.IO.Path.Combine(_activity.GetExternalFilesDir(null).AbsolutePath, "shot" + _snapshots % Keep + ".jpg")))
                    picture.Compress(Bitmap.CompressFormat.Jpeg, 90, file);
            }
            Android.Util.Log.Info("Overcrest", "snapshot " + _snapshots++ + " after " + now.ToString("0.0") + " s, frame " + _frames + ", page " + _session.App.Page + ", speed " + (_session.App.Race != null ? (_session.App.Race.Car.Speed * 3.6).ToString("0") : "-") + ", GL error " + error);
        }
    }
}
