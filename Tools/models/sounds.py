# Every sound in the game, synthesised from noise and sine waves. No recordings.
# Names ending in _loop repeat seamlessly.
import os, wave
import numpy as np

R = 44100
OUT = os.path.join(PROJECT, "Tools", "staging", "Audio")
os.makedirs(OUT, exist_ok=True)
rng = np.random.default_rng(77)
made = []


def T(s): return np.arange(int(s * R)) / R
def noise(s): return rng.standard_normal(int(s * R))


def band(x, lo, hi, soft=.35):
    """Band-pass in the frequency domain, which also keeps loops seamless."""
    f = np.fft.rfftfreq(len(x), 1 / R)
    lf = np.log2(np.maximum(f, 1))
    g = 1 / (1 + np.exp(-(lf - np.log2(lo)) / (soft / 4))) / (1 + np.exp((lf - np.log2(hi)) / (soft / 4)))
    return np.fft.irfft(np.fft.rfft(x) * g, len(x))


def unit(x): return x / (np.abs(x).max() + 1e-9)
def decay(t, tau, attack=.001): return np.minimum(1, t / attack) * np.exp(-t / tau)


def sweep(f):
    """Sine with a changing frequency."""
    return np.sin(2 * np.pi * np.cumsum(f) / R)


def modes(t, pairs):
    return sum(a * np.sin(2 * np.pi * f * t + rng.uniform(0, 6)) * np.exp(-t / d) for f, a, d in pairs)


def slow(s, rate, lo=0., hi=1.):
    """Smooth random curve that repeats after s seconds."""
    n = max(3, int(s * rate))
    p = rng.uniform(lo, hi, n)
    x = np.arange(int(s * R)) / (s * R) * n
    i = x.astype(int)
    k = x - i
    k = k * k * (3 - 2 * k)
    return p[i % n] * (1 - k) + p[(i + 1) % n] * k


def tail(x, s=1.6, wet=.35, dark=2600):
    """Echo of a large concrete space."""
    ir = band(noise(s), 90, dark) * np.exp(-T(s) / (s * .22))
    n = len(x) + len(ir)
    y = np.fft.irfft(np.fft.rfft(x, n) * np.fft.rfft(ir, n), n)
    return np.concatenate([x, np.zeros(len(ir))]) + unit(y) * np.abs(x).max() * wet


def save(name, x, peak=.9):
    loop = name.endswith("_loop")
    x = np.nan_to_num(np.asarray(x, float))
    x = x - x.mean()
    if not loop:
        n = min(len(x) // 4, int(.02 * R))
        x[-n:] *= np.linspace(1, 0, n)
        x[:40] *= np.linspace(0, 1, 40)
    x = unit(np.tanh(unit(x) * 1.3)) * peak
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(R)
        w.writeframes((x * 32767).astype("<i2").tobytes())
    seam = abs(x[0] - x[-1]) / (np.abs(np.diff(x)).max() + 1e-9) if loop else 0
    made.append((name, len(x) / R, float(np.sqrt((x ** 2).mean())), seam))


# Hands on each kind of surface.
for i in range(3):
    t = T(.28)
    save(f"slap_concrete_{i+1}", band(noise(.28), 500, 5200) * decay(t, .016) + .9 * np.sin(2 * np.pi * (115 + 14 * i) * t) * decay(t, .035) + .3 * band(noise(.28), 150, 900) * decay(t, .05))
    t = T(.9)
    save(f"slap_metal_{i+1}", band(noise(.9), 700, 6000) * decay(t, .012) + modes(t, [(f * (1 + .05 * i), a, d) for f, a, d in ((212, .5, .20), (487, .35, .26), (911, .25, .18), (1530, .16, .12), (2380, .08, .08))]))
    t = T(.7)
    bubbles = sum(np.roll(np.pad(sweep(np.linspace(f, f * 1.7, int(.05 * R))) * decay(T(.05), .014), (0, len(t) - int(.05 * R))), int(o * R)) for f, o in zip(rng.uniform(380, 1300, 9), rng.uniform(.03, .45, 9)))
    save(f"slap_water_{i+1}", band(noise(.7), 350, 7000) * decay(t, .09, .006) + .35 * bubbles)

# The monster's bare, wet feet and dragging nails.
for i in range(4):
    t = T(.42)
    save(f"monster_step_{i+1}", 1.2 * np.sin(2 * np.pi * (52 + 5 * i) * t) * decay(t, .07, .004) + .5 * band(noise(.42), 200, 1500) * decay(t, .045, .006) + .22 * band(noise(.42), 1800, 5200) * np.exp(-((t - .15) / .05) ** 2))


def breath(s, rough, pitch, cycles):
    t = T(s)
    phase = (t / s * cycles) % 1
    into = np.where(phase < .42, np.sin(np.pi * np.clip(phase / .42, 0, 1)) ** 1.5, 0)
    away = np.where(phase > .48, np.sin(np.pi * np.clip((phase - .48) / .50, 0, 1)) ** 1.2, 0)
    air = band(noise(s), 500, 2600) * into * .6 + band(noise(s), 220, 1300) * away
    rattle = np.clip(np.sin(2 * np.pi * pitch * t + 5 * slow(s, 3)), 0, 1) ** 6
    return air + rough * band(rattle * (.4 + slow(s, 24)), 70, 1500) * away * 2.2


save("monster_breath_loop", breath(7.2, .55, 27, 2), .7)
save("monster_chase_loop", breath(2.4, 1.6, 41, 3) + .5 * band(sweep(62 + 14 * slow(2.4, 8)) * slow(2.4, 20), 50, 700), .9)
save("warning_breath", tail(breath(2.0, .9, 23, 1), 2.4, .8, 1500), .85)

# The scream: several strained voices sliding against each other.
t = T(1.9)
rise = np.minimum(1, t / .03) * np.exp(-np.maximum(0, t - 1.1) / .25)
voices = 0
for f0, a in ((410, 1), (433, .9), (618, .7), (905, .55), (1290, .4)):
    f = f0 * (1 + .55 * np.exp(-((t - .28) / .22) ** 2) - .22 * t / 1.9) * (1 + .035 * np.sin(2 * np.pi * 31 * t) + .05 * (slow(1.9, 45) - .5))
    s = sweep(f)
    voices = voices + a * np.sign(s) * np.abs(s) ** .4
save("scream", tail(np.tanh((band(voices, 320, 5200) + 1.1 * band(noise(1.9), 900, 6500) * (.5 + slow(1.9, 38)) + .9 * sweep(75 - 20 * t)) * 1.3) * rise, 1.2, .3), .97)

for i in range(3):
    t = T(.62)
    save(f"growl_{i+1}", tail(band(np.clip(np.sin(2 * np.pi * np.cumsum(34 + 16 * slow(.62, 9)) / R), 0, 1) ** 4 * (.4 + slow(.62, 30)), 60, 1100) * np.sin(np.pi * t / .62) ** .7, 1.2, .5, 1200), .8)

t = T(.95)
save("heartbeat", np.sin(2 * np.pi * 47 * t) * decay(t, .06, .008) + .7 * np.where(t > .27, np.sin(2 * np.pi * 41 * (t - .27)) * decay(np.maximum(0, t - .27), .07, .008), 0), .9)

# The building itself.
s = 24
t = T(s)
drone = sum(a * np.sin(2 * np.pi * round(f * s) / s * t) * (.5 + .5 * slow(s, .4)) for f, a in ((36.7, 1), (49.1, .7), (55.4, .5), (73.9, .3), (110.6, .12)))
save("ambience_loop", drone + .5 * unit(band(noise(s), 60, 420)) * (.3 + .7 * slow(s, .5)) + .12 * unit(band(noise(s), 700, 1900)) * slow(s, .8) ** 3, .55)
for i in range(4):
    t = T(1.6)
    base = (96, 131, 74, 163)[i]
    hit = modes(t, [(base * k * rng.uniform(.98, 1.02), a, d) for k, a, d in ((1, 1, .7), (2.76, .6, .5), (5.4, .35, .3), (8.9, .18, .16))]) + band(noise(1.6), 300, 2500) * decay(t, .02)
    if i == 2:
        hit = band(np.sign(sweep(88 + 60 * slow(1.6, 5))) * slow(1.6, 26), 150, 1500) * np.sin(np.pi * t / 1.6)
    save(f"distant_metal_{i+1}", tail(band(hit, 50, 1300), 3.2, 1.3, 900), .7)
for i in range(3):
    t = T(.14)
    f = 900 + 330 * i
    save(f"drip_{i+1}", tail(sweep(f + f * .9 * (t / .14) ** 2) * decay(t, .022), 1.1, .5, 4000), .5)

# Machines, items and lights.
s = 2
t = T(s)
save("generator_loop", sum(a * np.sin(2 * np.pi * f * t + p) for f, a, p in ((25, 1, 0), (50, .9, 1), (75, .5, 2), (100, .5, .4), (150, .25, 3), (200, .12, 1))) * (1 + .3 * np.sin(2 * np.pi * 12.5 * t)) + .35 * unit(band(noise(s), 180, 1700)) * (.6 + .4 * np.sin(2 * np.pi * 25 * t)), .75)
s = 4.2
t = T(s)
spin = 6 + 19 * np.clip((t - .8) / 2.6, 0, 1) ** 1.5
beat = np.maximum(0, np.sin(2 * np.pi * np.cumsum(spin) / R)) ** 3
save("generator_start", band(noise(s), 300, 4000) * decay(t, .05) * 2 + beat * (np.sin(2 * np.pi * 48 * t) + unit(band(noise(s), 120, 1500)) * .8) * np.clip(t / 2, .15, 1), .9)
t = T(1)
save("lamp_hum_loop", sum(a * np.sin(2 * np.pi * f * t) for f, a in ((100, 1), (200, .55), (300, .4), (500, .2), (700, .12))) + .15 * unit(band(noise(1), 2500, 6000)), .35)
t = T(1.2)
save("lamp_flicker", band(noise(1.2), 1200, 8000) * (rng.random(60).repeat(int(1.2 * R / 60) + 1)[:len(t)] > .72) * (.5 + .5 * np.sign(np.sin(2 * np.pi * 100 * t))), .6)
t = T(.7)
save("fuse_in", band(noise(.7), 500, 5000) * decay(t, .02) + modes(t, [(620, .5, .08), (1450, .3, .06)]) + np.where(t > .16, band(noise(.7), 1500, 9000) * decay(np.maximum(0, t - .16), .12), 0) * .8)
t = T(.5)
save("lever", band(noise(.5), 200, 2600) * decay(t, .05) + modes(t, [(150, .9, .1), (340, .5, .09), (870, .3, .06)]))
t = T(.5)
save("card_ok", np.where(t < .13, np.sin(2 * np.pi * 880 * t), np.where((t > .18) & (t < .42), np.sin(2 * np.pi * 1320 * t), 0)) + .02 * noise(.5), .5)
t = T(.3)
save("button", band(noise(.3), 400, 3500) * decay(t, .02) + modes(t, [(210, .8, .07)]))
s = 3.4
t = T(s)
save("blast_door", tail((unit(band(noise(s), 60, 700)) + .7 * unit(band(np.sign(sweep(46 + 22 * slow(s, 7))) * slow(s, 30), 90, 1700))) * np.minimum(1, t / .2) * np.minimum(1, (s - t) / .25), 1.8, .5, 1500), .9)
save("lift", tail((np.sin(2 * np.pi * 55 * t) + .6 * np.sin(2 * np.pi * 110.7 * t) + .5 * unit(band(noise(s), 100, 1300))) * np.sin(np.pi * t / s) ** .5, 1.2, .3), .8)
for i in range(2):
    t = T(.5)
    save(f"item_drop_{i+1}", band(noise(.5), 600, 6500) * decay(t, .014) + modes(t, [((720 + 210 * i), .5, .07), (1810, .3, .05)]) + np.where(t > .13, band(noise(.5), 800, 6000) * decay(np.maximum(0, t - .13), .012), 0) * .5)
t = T(.16)
save("grab", band(noise(.16), 250, 2400) * decay(t, .03, .008), .4)
s = 4
t = T(s)
save("won", tail(sum(np.sin(2 * np.pi * f * t) * decay(np.maximum(0, t - o), 1.3, .2) * (t > o) for f, o in ((110, 0), (164.8, .5), (220, 1.0), (277.2, 1.5))), 2, .5), .6)
save("lost", tail(sum(np.sin(2 * np.pi * f * (1 - .02 * t) * t) for f in (55, 58.3, 82, 87)) * decay(t, 1.4, .05), 2, .5, 900), .7)

for i in range(2):
    t = T(1.1)
    shards = sum(np.where(t > o, np.sin(2 * np.pi * f * (t - o)) * decay(np.maximum(0, t - o), d), 0) * a for f, o, d, a in zip(rng.uniform(2100, 7600, 26), rng.exponential(.11, 26), rng.uniform(.015, .09, 26), rng.uniform(.15, .6, 26)))
    save(f"glass_break_{i+1}", tail(band(noise(1.1), 1500, 10000) * decay(t, .035) * 1.4 + shards, 1.2, .25), .95)

bad = [m[0] for m in made if m[3] > 1.5 or m[2] < .01]
RESULT = f"{len(made)} sounds, {sum(m[1] for m in made):.0f} s in total; problems: {bad or 'none'}"
