# Original seamless textures with normal maps. Alpha holds wetness (1 = wet and shiny).
import bpy, os
import numpy as np

N = 1024
out = os.path.join(PROJECT, "Assets", "Textures")
os.makedirs(out, exist_ok=True)
fx = np.fft.fftfreq(N)[:, None] * N
fy = np.fft.fftfreq(N)[None, :] * N
FREQ = np.sqrt(fx * fx + fy * fy)


def norm(a):
    return (a - a.min()) / (a.max() - a.min() + 1e-9)


def cloud(seed, power=1.6, low=1, high=N):
    """Noise built from frequencies, so its edges always meet."""
    rng = np.random.default_rng(seed)
    f = np.maximum(FREQ, 1)
    spectrum = np.fft.fft2(rng.standard_normal((N, N))) * f ** -power * ((FREQ >= low) & (FREQ <= high))
    return norm(np.real(np.fft.ifft2(spectrum)))


def smooth(a, lo, hi):
    t = np.clip((a - lo) / (hi - lo), 0, 1)
    return t * t * (3 - 2 * t)


def cracks(seed, width):
    """Thin lines where a noise field crosses its middle value."""
    f = cloud(seed, 1.9, 2, 26) + .05 * cloud(seed + 7, 1.2, 20, 120)
    gx = np.roll(f, -1, 1) - np.roll(f, 1, 1)
    gy = np.roll(f, -1, 0) - np.roll(f, 1, 0)
    d = np.abs(f - np.median(f)) / (np.sqrt(gx * gx + gy * gy) + 1e-4)
    return (1 - smooth(d, width * .4, width)) * smooth(cloud(seed + 1, 1.8), .52, .70) * (.45 + .55 * cloud(seed + 3, 1.2, 4, 80))


def mix(a, b, t):
    return a * (1 - t[..., None]) + np.array(b)[None, None, :] * t[..., None]


def flat(c):
    return np.ones((N, N, 3)) * np.array(c)[None, None, :]


def save(name, rgb, wet, height, strength):
    def write(path, rgba, colour):
        im = bpy.data.images.new(name, N, N, alpha=True)
        im.alpha_mode = "CHANNEL_PACKED"
        im.colorspace_settings.name = colour
        im.pixels.foreach_set(rgba.astype(np.float32).ravel())
        im.filepath_raw = path
        im.file_format = "PNG"
        im.save()
        bpy.data.images.remove(im)

    write(os.path.join(out, name + ".png"), np.dstack([np.clip(rgb, 0, 1), np.clip(wet, .02, 1)]), "sRGB")
    dx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * strength
    dy = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) * strength
    n = np.dstack([-dx, -dy, np.ones_like(dx)])
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    write(os.path.join(out, name + "_n.png"), np.dstack([n * .5 + .5, np.ones((N, N))]), "Non-Color")


grain = cloud(1, .55, 40)
y = np.linspace(0, 1, N, endpoint=False)[:, None] * np.ones((1, N))
x = np.linspace(0, 1, N, endpoint=False)[None, :] * np.ones((N, 1))

# Wet, stained concrete.
base, stain, damp, crack = cloud(10, 1.5), cloud(12, 1.9), smooth(cloud(13, 1.45), .42, .78), cracks(14, 1.5)
pits = smooth(cloud(16, .7, 30, 160), .72, .82)
rgb = flat((.40, .40, .38)) * (.72 + .4 * base + .22 * (grain - .5))[..., None]
rgb = mix(rgb, (.24, .20, .14), smooth(stain, .50, .95) * .40)
rgb = mix(rgb, (.13, .17, .10), smooth(cloud(17, 1.5), .60, .95) * .35)
rgb = rgb * (1 - .28 * damp)[..., None]
rgb = mix(rgb, (.05, .05, .045), np.clip(crack + pits * .5, 0, 1) * .75)
save("Concrete", rgb, .12 + .85 * damp, base * .5 + grain * .10 - crack * .20 - pits * .10, 7)

# Cracked ceramic tiles, 4 x 4.
tx, ty = (x * 4) % 1, (y * 4) % 1
edge = np.minimum(np.minimum(tx, 1 - tx), np.minimum(ty, 1 - ty))
tile = smooth(edge, .018, .035)
ids = (np.floor(x * 4) + 4 * np.floor(y * 4)).astype(int)
rng = np.random.default_rng(5)
tone = rng.uniform(.80, 1.02, 16)[ids]
broken = np.isin(ids, rng.choice(16, 3, replace=False)) & (cloud(22, 1.6) > .50)
crack = np.maximum(cracks(23, 1.3), cracks(27, 1.0)) * tile
dirt = smooth(cloud(25, 1.8), .42, .75)
rgb = flat((.55, .59, .55)) * (tone * (.94 + .1 * grain))[..., None]
rgb = mix(rgb, (.25, .20, .12), dirt * .75)
rgb = mix(rgb, (.10, .09, .07), 1 - tile)
rgb = mix(rgb, (.04, .035, .03), crack)
rgb = np.where(broken[..., None], flat((.24, .23, .21)) * (.7 + .5 * grain)[..., None], rgb)
height = tile * .30 - crack * .16 - broken * .22 + grain * .02
save("Tile", rgb, np.where(broken, .1, .85 - .55 * dirt) * (.3 + .7 * tile), height, 8)

# Painted metal, rusting through.
rust, scratch = smooth(cloud(30, 1.6), .50, .60), cloud(31, .6, 60)
rgb = flat((.22, .27, .26)) * (.85 + .25 * cloud(33, 1.4))[..., None]
flakes = flat((.30, .13, .05)) * (.45 + 1.0 * cloud(34, 1.0, 6))[..., None]
rgb = rgb * (1 - rust[..., None]) + flakes * rust[..., None]
edge = smooth(cloud(30, 1.6), .47, .50) * (1 - rust)
rgb = mix(rgb, (.42, .38, .30), edge * .5)
save("RustMetal", rgb * (.9 + .2 * scratch)[..., None], .75 - .6 * rust, -rust * .10 + rust * cloud(35, .8, 20) * .22, 7)

# Short ape fur and rough hide, both kept light so each player's colour can tint them.
strands = cloud(40, .35, 90)
for k in range(1, 14):
    strands = strands + np.roll(cloud(40, .35, 90), k, 0)
strands = norm(strands)
save("Fur", flat((.62, .60, .58)) * (.35 + .9 * strands)[..., None], np.full((N, N), .10), strands * .5, 6)
hide, wrinkle = cloud(45, 1.2), cracks(46, 3.5)
save("Hide", mix(flat((.60, .55, .52)) * (.7 + .5 * hide)[..., None], (.22, .19, .18), wrinkle * .7), np.full((N, N), .35), hide * .3 - wrinkle * .15 + grain * .05, 6)
# Poured concrete walls: 2 m of formwork with seams each metre, tie holes, and water running down.
def streaks(seed, across, along):
    rng = np.random.default_rng(seed)
    f = np.maximum(np.sqrt((fy / across) ** 2 + (fx / along) ** 2), .05)
    return norm(np.real(np.fft.ifft2(np.fft.fft2(rng.standard_normal((N, N))) * f ** -1.5 * (f > .06))))


base, damp, crack = cloud(60, 1.5), smooth(cloud(61, 1.5), .45, .80), cracks(62, 1.4)
u1, v2 = np.minimum(x, 1 - x), np.abs(((y * 2 + .5) % 1) - .5) / 2
seam = np.maximum(1 - smooth(u1, .0012, .0045), 1 - smooth(v2, .0012, .0045))
lip = np.maximum(1 - smooth(u1, .005, .016), 1 - smooth(v2, .005, .016))
holes = np.zeros((N, N)); rims = np.zeros((N, N))
for hx in (.25, .75):
    for hy in (.25, .75):
        d = np.sqrt((x - hx) ** 2 + (y - hy) ** 2)
        holes = np.maximum(holes, 1 - smooth(d, .0085, .0115)); rims = np.maximum(rims, 1 - smooth(d, .012, .026))
runs = smooth(streaks(64, 26, 1.4), .50, .82) * (.35 + .65 * cloud(65, 1.6))
rusty = smooth(streaks(66, 34, 1.6), .60, .88)
chips = smooth(cloud(67, 1.1, 6, 90), .70, .76) * np.maximum(lip, .15)
bubbles = smooth(cloud(68, .6, 40, 200), .76, .84)
planks = np.sin(y * 2 * np.pi * 16) * .5 + .5
rgb = flat((.42, .42, .40)) * (.74 + .34 * base + .20 * (grain - .5) + .03 * planks)[..., None]
rgb = mix(rgb, (.20, .18, .14), runs * .62)
rgb = mix(rgb, (.27, .13, .055), rusty * .42)
rgb = mix(rgb, (.11, .15, .09), smooth(cloud(69, 1.6), .62, .95) * .45)
rgb = mix(rgb, (.52, .50, .46), chips * .6)
rgb = mix(rgb, (.055, .052, .046), np.clip(seam * .8 + holes + crack * .75 + bubbles * .4 + rims * .22, 0, 1))
save("ConcreteWall", rgb, .10 + .55 * damp + .45 * runs, base * .35 + grain * .09 - seam * .24 - holes * .5 - crack * .2 - chips * .14 - bubbles * .09 + planks * .025, 7)

# Weathered wood grain along the first texture axis.
g1 = norm(np.sin((y * 9 + 1.6 * streaks(70, 1.2, 9).T + .5 * cloud(71, 1.8)) * 2 * np.pi * 3) + 1.4 * streaks(72, 60, 1.5).T)
split = smooth(streaks(73, 60, 1.2).T, .70, .86)
rgb = flat((.50, .36, .22)) * (.50 + .75 * g1)[..., None] * (.85 + .3 * cloud(74, 1.5))[..., None]
rgb = mix(rgb, (.30, .29, .27), smooth(cloud(75, 1.7), .5, .9) * .5)
rgb = mix(rgb, (.05, .035, .022), split * .85)
save("Wood", rgb, .12 + .3 * smooth(cloud(76, 1.6), .5, .9), g1 * .16 - split * .28 + grain * .05, 6)
RESULT = str(sorted(os.listdir(out)))
