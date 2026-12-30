# The second monster's clicks, shriek and pattering nails, made with the same tools as all the other sounds.
import os
src = open(os.path.join(PROJECT, "Tools", "models", "sounds.py"), encoding="utf-8").read().split("# Hands on each kind of surface.")[0]
scope = {"PROJECT": PROJECT}
exec(compile(src, "sound-tools", "exec"), scope)
exec('''
OUT = os.path.join(PROJECT, "Tools", "staging", "Audio")
rng = np.random.default_rng(1414)
for i in range(3):
    s = 1.0
    t = T(s); x = np.zeros(len(t)); at = .02; gap = .115 - .02 * i
    while at < .8:
        k = np.maximum(0, t - at)
        x += (t > at) * (np.sin(2 * np.pi * (1250 + 260 * i) * k) * np.exp(-k / .005) + .7 * np.sin(2 * np.pi * 410 * k) * np.exp(-k / .012))
        at += gap; gap *= .86 if gap > .028 else 1.0
    save(f"crawler_click_{i+1}", tail(x + .12 * band(noise(s), 900, 5000) * np.abs(x), 1.2, .45, 3200), .85)
for i in range(4):
    t = T(.22)
    taps = sum((t > o) * band(noise(.22), 1400, 7500) * np.exp(-np.maximum(0, t - o) / .007) * a for o, a in zip(np.sort(rng.uniform(0, .10, 4)), rng.uniform(.5, 1, 4)))
    save(f"crawler_step_{i+1}", taps + .5 * np.sin(2 * np.pi * (88 + 9 * i) * t) * decay(t, .025), .75)
t = T(1.5)
f = 1150 + 900 * np.exp(-((t - .22) / .16) ** 2) - 420 * t + 160 * np.sin(2 * np.pi * 43 * t)
voice = sum(a * np.sign(sweep(f * k)) * np.abs(sweep(f * k)) ** .5 for k, a in ((1, 1), (1.34, .7), (.51, .8)))
save("crawler_shriek", tail(np.tanh((band(voice, 420, 6800) + band(noise(1.5), 1500, 7000) * (.3 + slow(1.5, 42))) * 1.4) * np.minimum(1, t / .025) * np.exp(-np.maximum(0, t - .8) / .22), 1.6, .4), .95)
''', scope)
RESULT = f"{len(scope['made'])} sounds: " + ", ".join(m[0] for m in scope["made"])
