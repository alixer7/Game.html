#!/usr/bin/env python3
"""
Builds the game's audio set from the downloaded CC0 / CC-BY recordings (see ASSET_LICENSES.md) plus a few
synthesised layers. Output: OGG Vorbis under Assets/_Project/Art/Audio (mono for 3D effects, stereo ambience).

  python3 audio_build.py <downloads_dir> <out_dir>

* single shots are sliced from multi-shot recordings by onset detection, normalised, faded
* per weapon: near shots (variants), a DISTANT version (air absorption low-pass + ground / terrain echoes),
  an outdoor tail (slap-back echoes) and an indoor tail (dense short reflections)
* bullet crack / whiz for near misses is synthesised (N-wave + high-passed noise): physically it is the
  supersonic shock wave, not a recording of a gun
* the distant battle bed is mixed from the processed distant shots (so it sounds like the same weapons)
"""
import os, sys, glob, subprocess, random
import numpy as np

SRC, OUT = sys.argv[1], sys.argv[2]
SR = 48000
rng = np.random.default_rng(11); random.seed(11)

def load(path, sr=SR, ch=1):
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", path, "-ac", str(ch), "-ar", str(sr), "-f", "f32le", "-"], capture_output=True).stdout
    a = np.frombuffer(raw, np.float32).copy()
    return a.reshape(-1, ch) if ch > 1 else a

def save(path, x, sr=SR, q=5):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    x = np.asarray(x, np.float32)
    ch = 1 if x.ndim == 1 else x.shape[1]
    p = subprocess.run(["ffmpeg", "-v", "error", "-y", "-f", "f32le", "-ar", str(sr), "-ac", str(ch), "-i", "-", "-c:a", "libvorbis", "-q:a", str(q), path],
                       input=x.astype(np.float32).tobytes())
    return path

def ff(x, filt, ch=1):
    """run an ffmpeg audio filter chain on a numpy signal"""
    p = subprocess.run(["ffmpeg", "-v", "error", "-f", "f32le", "-ar", str(SR), "-ac", str(ch), "-i", "-", "-af", filt, "-f", "f32le", "-ar", str(SR), "-ac", str(ch), "-"],
                       input=np.asarray(x, np.float32).tobytes(), capture_output=True).stdout
    y = np.frombuffer(p, np.float32).copy()
    return y.reshape(-1, ch) if ch > 1 else y

def norm(x, peak=0.89):
    m = np.max(np.abs(x)) + 1e-9
    return x * (peak / m)

def fade(x, fin=0.002, fout=0.25):
    x = x.copy(); n = len(x)
    a = int(fin * SR); b = min(n, int(fout * SR))
    if a > 0: x[:a] *= np.linspace(0, 1, a)
    if b > 0: x[-b:] *= np.linspace(1, 0, b) ** 2
    return x

def onsets(x, rel=0.45, min_gap=0.25):
    env = np.abs(x); win = 240
    e = np.array([env[i:i + win].max() for i in range(0, len(env) - win, win)])
    out, last = [], -1e9
    for i in range(1, len(e)):
        t = i * win / SR
        if e[i] > rel * e.max() and e[i - 1] < 0.5 * e[i] and t - last > min_gap:
            out.append(i * win); last = t
    return out

def slice_shots(path, length=1.1, rel=0.5, max_n=6):
    x = load(path)
    on = onsets(x, rel)
    shots = []
    for k, s in enumerate(on):
        e = on[k + 1] - int(0.01 * SR) if k + 1 < len(on) else len(x)
        seg = x[max(0, s - int(0.004 * SR)): min(e, s + int(length * SR))]
        if len(seg) < int(0.15 * SR): continue
        shots.append(fade(norm(seg), 0.001, min(0.35, len(seg) / SR * 0.5)))
    shots.sort(key=lambda s: -np.max(np.abs(s[:int(0.02 * SR)])))
    return shots[:max_n]

def pitch(x, factor):
    return ff(x, f"asetrate={int(SR * factor)},aresample={SR}")

def distant(x):
    # air absorption (high frequencies die first), lower level, terrain / tree line reflections
    y = ff(x, "highpass=f=70,lowpass=f=1100,lowpass=f=1600,aecho=0.8:0.6:180|420|900:0.45|0.3|0.2,volume=0.9")
    return fade(norm(np.concatenate([y, np.zeros(int(0.8 * SR), np.float32)])), 0.004, 0.9)

def tail(x, indoor):
    if indoor:
        y = ff(x, "aecho=0.9:0.85:23|37|53|71|97:0.6|0.5|0.4|0.3|0.25,lowpass=f=5000")
    else:
        y = ff(x, "aecho=0.8:0.7:140|330|610|1100:0.35|0.28|0.2|0.12,lowpass=f=2500")
    y = y[int(0.06 * SR):]  # the direct sound is the near shot itself
    return fade(norm(np.concatenate([y, np.zeros(int(0.6 * SR), np.float32)]), 0.6), 0.02, 1.0)

# ------------------------------------------------------------------ weapons
src = lambda *p: os.path.join(SRC, *p)
sks = slice_shots(src("gunshot-sounds/sounds/sks.wav"), 1.0, 0.5, 6)
mosin = slice_shots(src("gunshot-sounds/sounds/mosin.wav"), 1.3, 0.55, 6)
cz = slice_shots(src("gunshot-sounds/sounds/cz.wav"), 0.8, 0.5, 5)
shotgun = [fade(norm(load(src("gunshot-sounds/sounds/shotty.wav"))), 0.001, 0.3)]
shotgun += [fade(norm(load(src("chaingun/shots/shotgun.wav"))), 0.001, 0.4)]
rifle_by = [fade(norm(load(src("chaingun/shots/rifle.wav"))), 0.001, 0.5)]
gs0 = sorted(glob.glob(src("gunshots-0/*.wav")))
heavy = [fade(norm(load(p)), 0.001, 0.4) for p in gs0[:6]]
print("sliced", len(sks), len(mosin), len(cz), len(shotgun), len(heavy))
weapons = {
    "AR5": [s for s in sks[:4]],
    "BR7": [pitch(s, 0.94) for s in mosin[:3]] + [pitch(rifle_by[0], 0.95)],
    "SMG9": [pitch(s, 1.06) for s in cz[:4]],
    "CB4": [pitch(s, 1.07) for s in sks[2:6]],
    "DMR8": [pitch(s, 1.02) for s in mosin[2:5]],
    "SR3": [s for s in mosin[:4]],
    "LMG6": [pitch(s, 0.9) for s in (heavy[:3] or sks[:3])] + [pitch(sks[0], 0.92)],
    "SG12": shotgun,
}
for wid, shots in weapons.items():
    d = os.path.join(OUT, "Weapons", wid)
    for i, s in enumerate(shots): save(os.path.join(d, f"{wid}_shot_near_{i}.ogg"), s)
    for i, s in enumerate(shots[:2]): save(os.path.join(d, f"{wid}_shot_far_{i}.ogg"), distant(s))
    save(os.path.join(d, f"{wid}_tail_out.ogg"), tail(shots[0], False))
    save(os.path.join(d, f"{wid}_tail_in.ogg"), tail(shots[0], True))

# ------------------------------------------------------------------ handling
def part(path, t0, t1):
    x = load(path); return fade(norm(x[int(t0 * SR):int(t1 * SR)], 0.8), 0.003, 0.05)
H = os.path.join(OUT, "Handling")
ar = load(src("gun-reload-sounds/arreload.wav")); on = onsets(ar, 0.3, 0.15)
print("ar reload onsets", [round(o / SR, 2) for o in on])
save(os.path.join(H, "mag_out.ogg"), fade(norm(ar[: int(0.55 * SR)], 0.8), 0.002, 0.1))
save(os.path.join(H, "mag_in.ogg"), fade(norm(load(src("gun-reload-sound-effects/clipload1.wav")), 0.85), 0.002, 0.05))
save(os.path.join(H, "mag_in_2.ogg"), fade(norm(load(src("gun-reload-sound-effects/clipload2.wav")), 0.85), 0.002, 0.05))
save(os.path.join(H, "round_in.ogg"), fade(norm(load(src("gun-reload-sound-effects/singlebullet1.wav")), 0.8), 0.002, 0.05))
save(os.path.join(H, "charge.ogg"), fade(norm(ar[int(0.9 * SR):], 0.85), 0.003, 0.1))
save(os.path.join(H, "reload_full.ogg"), fade(norm(load(src("gun-reload-sounds/gunreload1.wav")), 0.85), 0.003, 0.1))
save(os.path.join(H, "pump.ogg"), fade(norm(load(src("gun-reload-sounds/shotguncock.wav")), 0.9), 0.002, 0.05))
for i, p in enumerate(sorted(glob.glob(src("shotgun-reload-sound-effects/**/*.wav"), recursive=True))[:4]):
    save(os.path.join(H, f"shell_in_{i}.ogg"), fade(norm(load(p), 0.8), 0.002, 0.05))
clicks = load(src("equipment-clicks-ii/equipmentclicks.wav")); con = onsets(clicks, 0.3, 0.12)
for i, s in enumerate(con[:6]):
    save(os.path.join(H, f"click_{i}.ogg"), fade(norm(clicks[s: s + int(0.25 * SR)], 0.7), 0.001, 0.08))
for i, p in enumerate(sorted(glob.glob(src("2-gun-reloads/*.ogg")))):
    save(os.path.join(H, f"reload_alt_{i}.ogg"), fade(norm(load(p), 0.85), 0.003, 0.1))

# ------------------------------------------------------------------ footsteps per surface + gear
F = os.path.join(OUT, "Footsteps")
groups = {
    "Earth": glob.glob(src("footsteps-surfaces/footsteps/grass/*.ogg")) + glob.glob(src("fantozzi/**/ogg/*rass*.ogg"), recursive=True),
    "Gravel": glob.glob(src("footsteps-surfaces/footsteps/gravel/*.ogg")) + sorted(glob.glob(src("gravel/**/*.flac"), recursive=True))[:6],
    "Concrete": glob.glob(src("footsteps-surfaces/footsteps/tile/*.ogg")) + glob.glob(src("footsteps-surfaces/footsteps/boots/*.ogg")),
    "Wood": glob.glob(src("footsteps-surfaces/footsteps/wood/*.ogg")),
    "Metal": glob.glob(src("footsteps-surfaces/footsteps/metal/*.ogg")) + glob.glob(src("gear/**/step_metal*.ogg"), recursive=True),
    "Water": glob.glob(src("footsteps-surfaces/footsteps/water/*.ogg")),
    "Sand": glob.glob(src("fantozzi/**/ogg/*and*.ogg"), recursive=True),
    "Stone": glob.glob(src("fantozzi/**/ogg/*tone*.ogg"), recursive=True),
}
for g, files in groups.items():
    for i, p in enumerate(sorted(set(files))[:8]):
        x = load(p)
        if len(x) > int(0.9 * SR):          # long takes: take the loudest step
            o = onsets(x, 0.5, 0.25); s = o[0] if o else 0
            x = x[max(0, s - int(0.01 * SR)): s + int(0.6 * SR)]
        save(os.path.join(F, g, f"step_{g.lower()}_{i}.ogg"), fade(norm(x, 0.8), 0.002, 0.1))
for i, p in enumerate(sorted(glob.glob(src("gear/**/step_cloth*.ogg"), recursive=True) + glob.glob(src("gear/**/step_lth*.ogg"), recursive=True))):
    save(os.path.join(OUT, "Foley", f"gear_{i}.ogg"), fade(norm(load(p), 0.6), 0.002, 0.1))
save(os.path.join(OUT, "Foley", "breathing_tired.ogg"), fade(norm(load(src("breathing/breathing.wav")), 0.7), 0.05, 0.2))

# ------------------------------------------------------------------ impacts (CC0 100-sfx) + synthesised cracks
I = os.path.join(OUT, "Impacts")
for name, pat in (("body", "hit_0*"), ("wood", "wooden_0*"), ("metal", "metal_0[2-6]*"), ("water", "splash_0*"), ("glass", "glass_0[1-3]*")):
    for i, p in enumerate(sorted(glob.glob(src("cc0sfx", pat + ".ogg")))[:4]):
        x = load(p)
        if name == "body": x = ff(x, "lowpass=f=2200,volume=1.2")
        save(os.path.join(I, f"impact_{name}_{i}.ogg"), fade(norm(x[: int(0.8 * SR)], 0.8), 0.001, 0.2))
for i in range(4):   # dirt / concrete: short filtered noise bursts with a click
    n = int(0.25 * SR); t = np.arange(n) / SR
    x = rng.normal(0, 1, n).astype(np.float32) * np.exp(-t * (28 + 6 * i))
    x[:60] += np.linspace(1, 0, 60) * 3
    save(os.path.join(I, f"impact_dirt_{i}.ogg"), fade(norm(ff(x, f"lowpass=f={1800 + 400 * i},highpass=f=150"), 0.7), 0.0005, 0.1))
    save(os.path.join(I, f"impact_concrete_{i}.ogg"), fade(norm(ff(x, f"highpass=f={600 + 200 * i},lowpass=f=7000"), 0.75), 0.0005, 0.1))
for i in range(5):   # supersonic crack: N-wave (~0.3 ms) + whistle of the passing round
    n = int(0.35 * SR); t = np.arange(n) / SR
    nw = int(0.0004 * SR * (1 + 0.3 * i))
    x = np.zeros(n, np.float32); x[:nw] = np.linspace(1, -1, nw)
    whiz = rng.normal(0, 1, n).astype(np.float32) * np.exp(-t * 18) * 0.25
    x += ff(whiz, f"highpass=f={2500 + 300 * i},lowpass=f=9000")
    x = ff(x, "aecho=0.6:0.4:35|90:0.3|0.15")
    save(os.path.join(I, f"crack_{i}.ogg"), fade(norm(x, 0.9), 0.0002, 0.15))

# ------------------------------------------------------------------ ambience (stereo) + distant battle bed
A = os.path.join(OUT, "Ambience")
for name, p in (("wind", "ambient-mountain/**/amb_wind_1.flac"), ("forest", "ambient-mountain/**/amb_forest.flac")):
    m = glob.glob(src(p), recursive=True)
    if not m: continue
    x = load(m[0], ch=2)[: 60 * SR]
    xf = x.copy(); L = int(2 * SR)
    xf[:L] *= np.linspace(0, 1, L)[:, None]; xf[-L:] *= np.linspace(1, 0, L)[:, None]
    save(os.path.join(A, f"amb_{name}.ogg"), norm(xf, 0.5), q=3)
bed = np.zeros((60 * SR, 2), np.float32)
far = [distant(s) for s in sks[:3] + mosin[:2] + cz[:2] + shotgun[:1]]
t = 0.0
while t < 58:
    t += rng.exponential(0.35)
    burst = rng.integers(1, 6)
    s = far[rng.integers(0, len(far))]
    for b in range(burst):
        st = int((t + b * rng.uniform(0.08, 0.12)) * SR)
        if st + len(s) >= len(bed): break
        g = rng.uniform(0.05, 0.35); pan = rng.uniform(0, 1)
        bed[st:st + len(s), 0] += s * g * (1 - pan); bed[st:st + len(s), 1] += s * g * pan
L = int(3 * SR); bed[:L] *= np.linspace(0, 1, L)[:, None]; bed[-L:] *= np.linspace(1, 0, L)[:, None]
save(os.path.join(A, "distant_battle.ogg"), norm(ff(bed, "lowpass=f=2500", ch=2), 0.6), q=3)
exp = glob.glob(src("explosions/**/explodemini.wav"), recursive=True)
if exp: save(os.path.join(A, "distant_explosion.ogg"), distant(load(exp[0])))
print("audio ->", OUT)
