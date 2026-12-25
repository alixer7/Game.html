using System;
using System.Collections.Generic;
using System.IO;
using Overcrest.Core;

namespace Overcrest.Phone
{
    /// <summary>
    /// A sound in memory: 16 bit samples, or a stream of IMA ADPCM blocks that is unpacked while it plays.
    /// File: mark, rate, channels, frames, frames per block (0 = plain samples), then the data.
    /// </summary>
    public sealed class Clip
    {
        public const int Mark = 0x444E534F;

        public int Rate, Channels, Frames, BlockFrames;
        public short[] Samples;
        public byte[] Packed;

        private static readonly int[] IndexSteps = { -1, -1, -1, -1, 2, 4, 6, 8 };
        private static readonly int[] Steps = CreateSteps();

        private static int[] CreateSteps()
        {
            return new[]
            {
                7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449, 494,
                544, 598, 658, 724, 796, 876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487,
                12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767
            };
        }

        public static Clip Read(byte[] file)
        {
            if (file == null) return null;
            using (var r = new BinaryReader(new MemoryStream(file)))
            {
                if (r.ReadInt32() != Mark) throw new InvalidDataException("not a sound file");
                var c = new Clip { Rate = r.ReadInt32(), Channels = r.ReadInt32(), Frames = r.ReadInt32(), BlockFrames = r.ReadInt32() };
                if (c.BlockFrames > 0) { c.Packed = r.ReadBytes(file.Length); return c; }
                c.Samples = new short[c.Frames * c.Channels];
                Buffer.BlockCopy(file, 20, c.Samples, 0, c.Samples.Length * 2);
                return c;
            }
        }

        public byte[] Write()
        {
            using (var m = new MemoryStream())
            using (var w = new BinaryWriter(m))
            {
                w.Write(Mark); w.Write(Rate); w.Write(Channels); w.Write(Frames); w.Write(BlockFrames);
                if (BlockFrames > 0) w.Write(Packed);
                else foreach (short s in Samples) w.Write(s);
                w.Flush();
                return m.ToArray();
            }
        }

        private int BlockBytes { get { return Channels * (4 + BlockFrames / 2); } }

        /// <summary>Packs to four bits per sample. The number of frames must be a multiple of the block.</summary>
        public Clip Pack(int blockFrames)
        {
            int blocks = Frames / blockFrames;
            var c = new Clip { Rate = Rate, Channels = Channels, Frames = blocks * blockFrames, BlockFrames = blockFrames };
            c.Packed = new byte[blocks * c.BlockBytes];
            var index = new int[Channels];
            for (int b = 0, at = 0; b < blocks; b++)
            {
                for (int ch = 0; ch < Channels; ch++)
                {
                    int value = Samples[b * blockFrames * Channels + ch];
                    c.Packed[at++] = (byte)value; c.Packed[at++] = (byte)(value >> 8); c.Packed[at++] = (byte)index[ch]; c.Packed[at++] = 0;
                    for (int i = 0; i < blockFrames; i++)
                    {
                        int step = Steps[index[ch]], diff = Samples[(b * blockFrames + i) * Channels + ch] - value, code = 0;
                        if (diff < 0) { code = 8; diff = -diff; }
                        if (diff >= step) { code |= 4; diff -= step; }
                        if (diff >= step >> 1) { code |= 2; diff -= step >> 1; }
                        if (diff >= step >> 2) code |= 1;
                        Advance(code, ref value, ref index[ch]);
                        if ((i & 1) == 0) c.Packed[at] = (byte)code; else c.Packed[at++] |= (byte)(code << 4);
                    }
                }
            }
            return c;
        }

        private static void Advance(int code, ref int value, ref int index)
        {
            int step = Steps[index], d = step >> 3;
            if ((code & 4) != 0) d += step;
            if ((code & 2) != 0) d += step >> 1;
            if ((code & 1) != 0) d += step >> 2;
            value += (code & 8) != 0 ? -d : d;
            if (value > 32767) value = 32767; else if (value < -32768) value = -32768;
            index += IndexSteps[code & 7];
            if (index < 0) index = 0; else if (index > 88) index = 88;
        }

        /// <summary>Unpacks one block to interleaved samples.</summary>
        public void Unpack(int block, short[] to)
        {
            int at = block * BlockBytes;
            for (int ch = 0; ch < Channels; ch++)
            {
                int value = (short)(Packed[at] | Packed[at + 1] << 8), index = Packed[at + 2];
                at += 4;
                for (int i = 0; i < BlockFrames; i += 2)
                {
                    int two = Packed[at++];
                    Advance(two & 15, ref value, ref index);
                    to[i * Channels + ch] = (short)value;
                    Advance(two >> 4, ref value, ref index);
                    to[(i + 1) * Channels + ch] = (short)value;
                }
            }
        }
    }

    /// <summary>
    /// Mixes loops, single sounds and music in software. The game thread hands over what it wants to hear once per frame, the
    /// sound thread glides there, so nothing clicks however uneven the frames are.
    /// </summary>
    public sealed class Mixer
    {
        private const int Voices = 14, Loops = (int)Loop.Count;
        private const float Silence = 0.0005f, FadeSeconds = 1.5f;

        /// <summary>Something that plays: a position in a clip with volume and pitch on their way to a target.</summary>
        private sealed class Player
        {
            public Clip Clip;
            public bool Loop, Active;
            public double At;
            public float Volume, Pitch = 1, Goal, PitchGoal = 1;
            public short[] Block;
            public int Loaded = -1;
        }

        private readonly IFiles _files;
        private readonly int _rate;
        private readonly object _gate = new object();
        private readonly Player[] _loops = new Player[Loops], _voices = new Player[Voices];
        private readonly Player _menu = new Player { Loop = true }, _race = new Player { Loop = true };
        private readonly Clip[] _hits = new Clip[(int)Hit.Count];
        private readonly Queue<Shot> _shots = new Queue<Shot>();
        private readonly float[] _wanted = new float[Loops], _pitches = new float[Loops];
        private float _menuGoal, _raceGoal, _blend, _master, _limit = 1;
        private Clip _ambience;
        private int _ambienceId = -1, _next;
        private bool _swap;
        private float[] _left = new float[0], _right = new float[0];

        public Mixer(IFiles files, int rate)
        {
            _files = files;
            _rate = rate;
            for (int i = 0; i < Loops; i++) _loops[i] = new Player { Loop = true, Clip = (Loop)i == Loop.Ambient ? null : Load("Loop" + (Loop)i) };
            for (int i = 0; i < Voices; i++) _voices[i] = new Player();
            for (int i = 0; i < _hits.Length; i++) _hits[i] = Load(((Hit)i).ToString());
            _menu.Clip = Load("MusicMenu");
            _race.Clip = Load("MusicRace");
        }

        private Clip Load(string name) { return Clip.Read(_files.Read("Audio/" + name + ".snd")); }

        /// <summary>Game thread: what should be heard from now on.</summary>
        public void Play(Sound sound, double seconds)
        {
            Clip ambience = null;
            bool swap = sound.Ambience != _ambienceId;
            if (swap)
            {
                _ambienceId = sound.Ambience;
                ambience = _ambienceId >= 0 ? Load("Ambience" + _ambienceId) : null;
            }
            float step = (float)seconds / FadeSeconds;
            _blend = sound.RaceMusic ? Math.Min(1, _blend + step) : Math.Max(0, _blend - step);
            lock (_gate)
            {
                System.Array.Copy(sound.Volume, _wanted, Loops);
                System.Array.Copy(sound.Pitch, _pitches, Loops);
                foreach (Shot s in sound.Shots) if (_shots.Count < 24) _shots.Enqueue(s);
                _menuGoal = sound.Music * (float)Math.Sqrt(1 - _blend);
                _raceGoal = sound.Music * (float)Math.Sqrt(_blend);
                if (swap) { _ambience = ambience; _swap = true; }
            }
        }

        /// <summary>Sound thread: the next frames, left and right in turn.</summary>
        public void Fill(short[] to, int frames)
        {
            if (_left.Length < frames) { _left = new float[frames]; _right = new float[frames]; }
            System.Array.Clear(_left, 0, frames);
            System.Array.Clear(_right, 0, frames);
            lock (_gate)
            {
                for (int i = 0; i < Loops; i++) { _loops[i].Goal = Math.Min(1, _wanted[i]); _loops[i].PitchGoal = _pitches[i]; }
                _menu.Goal = _menuGoal;
                _race.Goal = _raceGoal;
                if (_swap)
                {
                    // the old sound of the place goes on for as long as it needs to fade out
                    Player old = _loops[(int)Loop.Ambient];
                    if (old.Clip == null || old.Volume < Silence) { old.Clip = _ambience; old.At = 0; old.Loaded = -1; _swap = false; }
                    else old.Goal = 0;
                }
                while (_shots.Count > 0) Start(_shots.Dequeue());
            }

            foreach (Player p in _loops) Add(p, frames);
            foreach (Player p in _voices) if (p.Active) Add(p, frames);
            Add(_menu, frames);
            Add(_race, frames);

            // Peaks turn the whole mix down for a moment and what is left is rounded off, so it never clips.
            float peak = 0;
            for (int i = 0; i < frames; i++) peak = Math.Max(peak, Math.Max(Math.Abs(_left[i]), Math.Abs(_right[i])));
            float goal = peak > 0.85f ? 0.85f / peak : 1, from = _limit * _master;
            _limit = goal < _limit ? goal : _limit + (goal - _limit) * Math.Min(1, frames / (0.35f * _rate));
            _master = Math.Min(1, _master + frames / (0.12f * _rate));
            float step = (_limit * _master - from) / frames;
            for (int i = 0; i < frames; i++, from += step)
            {
                to[i * 2] = Round(_left[i] * from);
                to[i * 2 + 1] = Round(_right[i] * from);
            }
        }

        private static short Round(float x)
        {
            float a = Math.Abs(x);
            if (a > 0.8f) { a = 0.8f + 0.2f * (1 - 1 / (1 + (a - 0.8f) * 5)); x = x < 0 ? -a : a; }
            return (short)(x * 32000);
        }

        private void Start(Shot s)
        {
            Clip clip = _hits[(int)s.Sound];
            if (clip == null) return;
            Player p = _voices[_next];
            _next = (_next + 1) % Voices;
            p.Clip = clip;
            p.At = 0;
            p.Loaded = -1;
            p.Active = true;
            p.Volume = p.Goal = Math.Min(1, s.Volume);
            p.Pitch = p.PitchGoal = s.Pitch;
        }

        private void Add(Player p, int frames)
        {
            Clip c = p.Clip;
            if (c == null) return;
            if (p.Goal < Silence && p.Volume < Silence) { p.Volume = 0; p.Pitch = p.PitchGoal; if (!p.Loop) p.Active = false; return; }
            float volume = p.Volume, volumeStep = (p.Goal - volume) / frames;
            double step = p.Pitch * c.Rate / (double)_rate, stepStep = (p.PitchGoal - p.Pitch) * c.Rate / _rate / frames, at = p.At;
            int end = c.Frames, ch = c.Channels;
            const float Scale = 1 / 32768f;
            for (int i = 0; i < frames; i++)
            {
                int n = (int)at;
                float f = (float)(at - n), l, r;
                if (c.Packed != null)
                {
                    l = Smooth(p, n, 0, f);
                    r = ch > 1 ? Smooth(p, n, 1, f) : l;
                }
                else
                {
                    short[] s = c.Samples;
                    int a = n > 0 ? n - 1 : p.Loop ? end - 1 : 0, b = n + 1 < end ? n + 1 : p.Loop ? 0 : n, d = b + 1 < end ? b + 1 : p.Loop ? b + 1 - end : b;
                    l = Curve(s[a * ch], s[n * ch], s[b * ch], s[d * ch], f);
                    r = ch > 1 ? Curve(s[a * ch + 1], s[n * ch + 1], s[b * ch + 1], s[d * ch + 1], f) : l;
                }
                _left[i] += l * volume * Scale;
                _right[i] += r * volume * Scale;
                volume += volumeStep;
                step += stepStep;
                at += step;
                if (at < end) continue;
                if (!p.Loop) { p.Active = false; break; }
                at -= end;
            }
            p.At = at;
            p.Volume = p.Goal;
            p.Pitch = p.PitchGoal;
        }

        private static float Curve(float a, float b, float c, float d, float t)
        {
            float m = (c - a) * 0.5f, k = (d - b) * 0.5f;
            return b + t * (m + t * (3 * (c - b) - 2 * m - k + t * (2 * (b - c) + m + k)));
        }

        /// <summary>Packed sounds are long and play at their own pitch, so straight lines between the samples are enough.</summary>
        private static float Smooth(Player p, int n, int channel, float f)
        {
            float a = Sample(p, n, channel), b = n + 1 < p.Clip.Frames ? (n + 1) / p.Clip.BlockFrames == p.Loaded ? Sample(p, n + 1, channel) : a : a;
            return a + (b - a) * f;
        }

        private static float Sample(Player p, int n, int channel)
        {
            Clip c = p.Clip;
            int block = n / c.BlockFrames;
            if (block != p.Loaded)
            {
                if (p.Block == null || p.Block.Length != c.BlockFrames * c.Channels) p.Block = new short[c.BlockFrames * c.Channels];
                c.Unpack(block, p.Block);
                p.Loaded = block;
            }
            return p.Block[(n - block * c.BlockFrames) * c.Channels + channel];
        }
    }
}
