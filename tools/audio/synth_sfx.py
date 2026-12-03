"""Synthesises every sound effect of the game (no third-party recordings needed).

Crowd sounds are built from many individual synthetic "voices" (glottal pulse
trains with jitter shaped by vowel formants), mixed, placed in a stadium-sized
reverb and pushed into the distance. Kicks, bounces, the referee's pea whistle,
the net and the woodwork are physically inspired one-shots.

usage: python synth_sfx.py <out_dir>
Writes 16-bit WAV files; long loops are also encoded to Ogg Vorbis with ffmpeg.
"""
import os
import subprocess
import sys
import wave

import numpy as np
from scipy import signal

SR = 44100
rng = np.random.default_rng(20261203)

VOWELS = {
    "a": (750, 1220, 2600), "e": (480, 1900, 2550), "i": (300, 2250, 3000),
    "o": (480, 820, 2500), "u": (330, 860, 2250), "ah": (850, 1350, 2700),
    "oh": (420, 780, 2450), "oo": (310, 800, 2300),
}


def sos_band(lo, hi, order=2):
    return signal.butter(order, [lo, hi], btype="band", fs=SR, output="sos")


def lowpass(x, f, order=2):
    return signal.sosfilt(signal.butter(order, f, btype="low", fs=SR, output="sos"), x)


def highpass(x, f, order=2):
    return signal.sosfilt(signal.butter(order, f, btype="high", fs=SR, output="sos"), x)


def bandpass(x, lo, hi, order=2):
    return signal.sosfilt(sos_band(lo, hi, order), x)


def resonator(x, f, bw):
    """two-pole resonator (formant filter)"""
    r = np.exp(-np.pi * bw / SR)
    th = 2 * np.pi * f / SR
    a = [1.0, -2 * r * np.cos(th), r * r]
    b = [1.0 - r]
    return signal.lfilter(b, a, x)


def pink(n):
    white = rng.standard_normal(n)
    b = [0.049922035, -0.095993537, 0.050612699, -0.004408786]
    a = [1, -2.494956002, 2.017265875, -0.522189400]
    return signal.lfilter(b, a, white)


def norm(x, peak=0.9):
    m = np.max(np.abs(x)) + 1e-9
    return x / m * peak


def reverb(x, rt60=1.4, wet=0.35, predelay=0.02):
    n = int(rt60 * SR)
    t = np.arange(n) / SR
    ir = rng.standard_normal(n) * np.exp(-t * np.log(1000) / rt60)
    ir = lowpass(ir, 5000)
    ir[: int(predelay * SR)] = 0
    ir /= np.sqrt(np.sum(ir ** 2))
    y = signal.fftconvolve(x, ir)[: len(x)]
    return (1 - wet) * x + wet * y


def glottal(n, f0, jitter=0.02, vib_hz=5.0, vib=0.02):
    """pulse train excitation with jitter and vibrato"""
    t = np.arange(n) / SR
    f = f0 * (1 + vib * np.sin(2 * np.pi * vib_hz * t + rng.uniform(0, 6.28)))
    f *= 1 + jitter * lowpass(rng.standard_normal(n), 30) * 3
    ph = np.cumsum(f / SR)
    saw = (ph % 1.0) * 2 - 1
    pulses = np.diff(np.concatenate([[0], np.floor(ph)])) > 0
    exc = pulses.astype(float) * 1.0 + 0.15 * saw
    return exc + 0.25 * rng.standard_normal(n)  # breathiness


def voice(n, f0, vowel_seq, seg_len, shout=0.0):
    """one person talking / shouting: vowel formants changing every segment"""
    exc = glottal(n, f0, vib=0.01 + shout * 0.03)
    out = np.zeros(n)
    pos = 0
    while pos < n:
        L = int(seg_len * SR * rng.uniform(0.6, 1.5))
        seg = exc[pos: pos + L]
        if len(seg) == 0:
            break
        v = VOWELS[vowel_seq[rng.integers(len(vowel_seq))]]
        y = np.zeros(len(seg))
        for k, (fm, g) in enumerate(zip(v, (1.0, 0.6, 0.25))):
            y += g * resonator(seg, fm * rng.uniform(0.92, 1.08), 80 + 40 * k)
        env = np.ones(len(seg))
        e = min(len(seg) // 4, int(0.03 * SR))
        if e > 0:
            env[:e] = np.linspace(0, 1, e)
            env[-e:] = np.linspace(1, 0, e)
        # pauses between syllables / words
        if rng.random() < 0.3 and shout < 0.5:
            env *= 0.1
        out[pos: pos + len(seg)] = y * env
        pos += L
    return out


def crowd_babble(dur, voices=70, shout=0.0, vowels="aeiou", f0_range=(95, 260), seg=0.18):
    n = int(dur * SR)
    mix = np.zeros(n)
    for i in range(voices):
        f0 = rng.uniform(*f0_range)
        vs = list(VOWELS.keys()) if vowels is None else list(vowels)
        v = voice(n, f0, [x for x in vs if x in VOWELS] or ["a"], seg, shout)
        # slow individual loudness drift
        drift = 0.6 + 0.4 * lowpass(rng.standard_normal(n), 0.8) * 4
        mix += v * np.clip(drift, 0.1, 1.5) * rng.uniform(0.4, 1.0)
    return mix


def write_wav(path, x, stereo=None):
    x = np.clip(x, -1, 1)
    with wave.open(path, "wb") as w:
        if stereo is not None:
            s = np.clip(stereo, -1, 1)
            data = np.empty(len(x) * 2)
            data[0::2] = x
            data[1::2] = s
            w.setnchannels(2)
        else:
            data = x
            w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes((data * 32767).astype("<i2").tobytes())


def loopify(x, xfade=1.0):
    """crossfade the tail into the head so the sample loops seamlessly"""
    n = int(xfade * SR)
    head = x[:n].copy()
    tail = x[-n:].copy()
    ramp = np.linspace(0, 1, n)
    out = x[n:].copy()
    out[-n:] = tail * (1 - ramp) + head * ramp
    return out


# ----------------------------------------------------------------- crowd

def crowd_ambience(dur=16.0):
    chans = []
    for c in range(2):
        b = crowd_babble(dur + 1.0, voices=80)
        b = bandpass(b, 160, 3200)
        rumble = lowpass(pink(len(b)), 380) * 3.0
        swell = 0.75 + 0.25 * np.sin(2 * np.pi * np.arange(len(b)) / SR / 7.3 + c)
        x = norm(b) * 0.8 + norm(rumble) * 0.35
        x *= swell
        x = reverb(x, 1.6, 0.5)
        x = lowpass(x, 2800)
        chans.append(loopify(x, 1.0))
    m = max(np.max(np.abs(chans[0])), np.max(np.abs(chans[1])))
    return chans[0] / m * 0.8, chans[1] / m * 0.8


def crowd_cheer(dur=6.5):
    n = int(dur * SR)
    t = np.arange(n) / SR
    roar = crowd_babble(dur, voices=110, shout=1.0, vowels=["ah", "a", "o", "e"], f0_range=(170, 380), seg=0.6)
    roar = bandpass(roar, 180, 4200)
    noise = bandpass(pink(n), 300, 3000) * 2.0
    env = np.minimum(t / 0.35, 1.0) * np.exp(-np.maximum(t - 1.8, 0) / 3.0)
    x = (norm(roar) + norm(noise) * 0.35) * env
    # whistles from the stands
    for k in range(9):
        s = rng.uniform(0.2, dur - 1.5)
        L = rng.uniform(0.3, 0.9)
        idx = (t > s) & (t < s + L)
        f = rng.uniform(1800, 3200)
        tt = t[idx] - s
        w = np.sin(2 * np.pi * (f * tt + 60 * np.sin(2 * np.pi * 6 * tt))) * np.sin(np.pi * tt / L)
        x[idx] += w * 0.08
    # clapping texture
    claps = np.zeros(n)
    for k in range(int(dur * 60)):
        p = int(rng.uniform(0.5, dur) * SR)
        L = int(0.012 * SR)
        if p + L < n:
            claps[p: p + L] += rng.standard_normal(L) * np.exp(-np.arange(L) / (0.003 * SR))
    x += bandpass(claps, 800, 5000) * 0.12 * env
    x = reverb(x, 1.8, 0.45)
    return norm(lowpass(x, 3500), 0.95)


def crowd_ooh(dur=2.6):
    n = int(dur * SR)
    t = np.arange(n) / SR
    mix = np.zeros(n)
    for i in range(70):
        f0 = rng.uniform(140, 320)
        exc = glottal(n, f0, vib=0.015)
        # pitch-glide down feeling via formant drift
        y = resonator(exc, 330 * rng.uniform(0.9, 1.1), 90) + 0.6 * resonator(exc, 850 * rng.uniform(0.9, 1.1), 120)
        st = rng.uniform(0.0, 0.25)
        env = np.clip((t - st) / 0.25, 0, 1) * np.exp(-np.maximum(t - st - 0.5, 0) / 0.7)
        mix += y * env * rng.uniform(0.5, 1.0)
    x = reverb(bandpass(mix, 150, 3000), 1.6, 0.45)
    return norm(lowpass(x, 3000), 0.85)


# ----------------------------------------------------------------- ball

def kick(power=1.0):
    dur = 0.18
    n = int(dur * SR)
    t = np.arange(n) / SR
    f0 = 95 + 40 * power
    thump = np.sin(2 * np.pi * (f0 * t - 120 * t ** 2)) * np.exp(-t * (38 - 10 * power))
    click = highpass(rng.standard_normal(n), 2500) * np.exp(-t * 700)
    pop = bandpass(rng.standard_normal(n), 450, 1600) * np.exp(-t * (110 - 30 * power))
    leather = bandpass(rng.standard_normal(n), 1500, 4000) * np.exp(-t * 160)
    x = 1.0 * thump + (0.15 + 0.25 * power) * click + (0.45 + 0.2 * power) * pop + 0.12 * leather
    x = reverb(x, 0.5, 0.12, 0.005)
    return norm(x, 0.95)


def bounce():
    n = int(0.12 * SR)
    t = np.arange(n) / SR
    thump = np.sin(2 * np.pi * (70 * t - 60 * t ** 2)) * np.exp(-t * 45)
    pop = bandpass(rng.standard_normal(n), 250, 900) * np.exp(-t * 120)
    return norm(thump + 0.35 * pop, 0.8)


def whistle(dur=0.45, trill=27.0):
    n = int(dur * SR)
    t = np.arange(n) / SR
    f0 = 2720 + rng.uniform(-30, 30)
    fm = 55 * np.sin(2 * np.pi * trill * t)
    ph = 2 * np.pi * np.cumsum(f0 + fm) / SR
    am = 0.62 + 0.38 * np.sin(2 * np.pi * trill * t) ** 2
    tone = np.sin(ph) + 0.22 * np.sin(2 * ph) + 0.06 * np.sin(3 * ph)
    breath = bandpass(rng.standard_normal(n), 2000, 5000) * 0.18
    env = np.minimum(t / 0.015, 1) * np.minimum((dur - t) / 0.05, 1)
    x = (tone * am + breath) * np.clip(env, 0, 1)
    x = reverb(x, 1.2, 0.25)
    return norm(x, 0.8)


def whistle_seq(parts):
    """sequence of (duration, gap) whistle blasts"""
    out = []
    for d, gap in parts:
        out.append(whistle(d))
        out.append(np.zeros(int(gap * SR)))
    return norm(np.concatenate(out), 0.8)


def net():
    dur = 0.55
    n = int(dur * SR)
    t = np.arange(n) / SR
    swish = bandpass(rng.standard_normal(n), 900, 6000) * np.exp(-t * 8) * np.minimum(t / 0.01, 1)
    rattle = 0.6 + 0.4 * np.sign(np.sin(2 * np.pi * 45 * t + rng.uniform(0, 6)))
    thud = np.sin(2 * np.pi * 85 * t) * np.exp(-t * 30) * 0.5
    return norm(swish * rattle + thud, 0.8)


def post():
    dur = 1.4
    n = int(dur * SR)
    t = np.arange(n) / SR
    base = 410
    x = np.zeros(n)
    for r, dec, g in ((1.0, 5.0, 1.0), (2.76, 7.0, 0.6), (5.40, 11.0, 0.45), (8.93, 16.0, 0.3), (13.3, 22.0, 0.18)):
        x += g * np.sin(2 * np.pi * base * r * t + rng.uniform(0, 6)) * np.exp(-t * dec)
    x += highpass(rng.standard_normal(n), 3000) * np.exp(-t * 400) * 0.5
    x += np.sin(2 * np.pi * 90 * t) * np.exp(-t * 25) * 0.6
    return norm(reverb(x, 1.0, 0.2), 0.85)


def ui_click():
    n = int(0.05 * SR)
    t = np.arange(n) / SR
    x = np.sin(2 * np.pi * 1800 * t) * np.exp(-t * 120) + 0.3 * highpass(rng.standard_normal(n), 4000) * np.exp(-t * 500)
    return norm(x, 0.5)


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else "assets/audio"
    os.makedirs(out, exist_ok=True)
    files = {
        "kick_soft.wav": kick(0.2),
        "kick_mid.wav": kick(0.55),
        "kick_hard.wav": kick(1.0),
        "bounce.wav": bounce(),
        "whistle_short.wav": whistle(0.32),
        "whistle_long.wav": whistle(1.0),
        "whistle_end.wav": whistle_seq([(0.35, 0.18), (0.35, 0.18), (1.3, 0.1)]),
        "whistle_half.wav": whistle_seq([(0.4, 0.2), (1.1, 0.1)]),
        "net.wav": net(),
        "post.wav": post(),
        "ui_click.wav": ui_click(),
        "crowd_ooh.wav": crowd_ooh(),
        "crowd_cheer.wav": crowd_cheer(),
    }
    for name, x in files.items():
        write_wav(os.path.join(out, name), x)
        print("wrote", name, "%.2fs" % (len(x) / SR))
    l, r = crowd_ambience()
    amb = os.path.join(out, "crowd_ambience.wav")
    write_wav(amb, l, r)
    print("wrote crowd_ambience.wav %.2fs" % (len(l) / SR))
    # long sounds as Ogg Vorbis (much smaller)
    for name in ("crowd_ambience", "crowd_cheer", "crowd_ooh"):
        src = os.path.join(out, name + ".wav")
        dst = os.path.join(out, name + ".ogg")
        r = subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", src, "-c:a", "libvorbis", "-q:a", "5", dst])
        if r.returncode == 0:
            os.remove(src)
            print("encoded", dst)


if __name__ == "__main__":
    main()
