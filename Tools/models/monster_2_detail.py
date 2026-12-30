# Step 2: sculpt veins, scars, wrinkles and sockets on a dense body, make a light copy, and bake the detail into textures.
import bpy, math, os, random
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

random.seed(9)
SIZE, TRIS = 2048, 15000
TEX = os.path.join(PROJECT, "Assets", "Textures")
scene = bpy.context.scene
window = bpy.context.window_manager.windows[0]
high = bpy.data.objects["Monster"]
dg = bpy.context.evaluated_depsgraph_get()
mesh = bpy.data.meshes.new_from_object(high.evaluated_get(dg), depsgraph=dg)
mesh.name = "MonsterHigh"
for m in list(high.modifiers):
    high.modifiers.remove(m)
high.data = mesh
high.name = "MonsterHigh"

n = len(mesh.vertices)
P = np.empty(n * 3); mesh.vertices.foreach_get("co", P); P = P.reshape(-1, 3)
N = np.empty(n * 3); mesh.vertices.foreach_get("normal", N); N = N.reshape(-1, 3)
grid = np.random.default_rng(3).uniform(-1, 1, (64, 64, 64))


def noise(p, f):
    """Smooth 3D noise in -1..1."""
    q = p * f + 31.7
    i = np.floor(q).astype(int)
    t = q - i
    t = t * t * (3 - 2 * t)
    out = 0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (t[:, 0] if dx else 1 - t[:, 0]) * (t[:, 1] if dy else 1 - t[:, 1]) * (t[:, 2] if dz else 1 - t[:, 2])
                out = out + w * grid[(i[:, 0] + dx) % 64, (i[:, 1] + dy) % 64, (i[:, 2] + dz) % 64]
    return out


def g(d, w): return np.exp(-(d / w) ** 2)
def near(c, w): return g(np.linalg.norm(P - np.array(c), axis=1), w)


tree = BVHTree.FromPolygons([v.co.copy() for v in mesh.vertices], [tuple(p.vertices) for p in mesh.polygons])


def front(x, z):
    hit = tree.ray_cast(Vector((x, -2, z)), Vector((0, 1, 0)))[0]
    return hit if hit else Vector((x, -.3, z))


EYES = [front(s * .034, 2.522) for s in (-1, 1)]
x, y, z = P.T
ax = np.abs(x)
head = (z > 2.28) & (y < -.10)

# Long scars, some of them deep.
scar = np.zeros(n)
for k in range(38):
    c = P[random.randrange(n)]
    d = np.array([random.uniform(-1, 1) for _ in range(3)]); d /= np.linalg.norm(d)
    a, b = c - d * random.uniform(.03, .12), c + d * random.uniform(.03, .12)
    t = np.clip((P - a) @ (b - a) / ((b - a) @ (b - a)), 0, 1)[:, None]
    away = np.linalg.norm(P - (a + (b - a) * t) + .006 * noise(P, 60)[:, None], axis=1)
    scar = np.maximum(scar, g(away, .0075) * random.uniform(.5, 1))
    stitched = np.abs(((t[:, 0] * np.linalg.norm(b - a)) % .017) - .0085)
    if k % 3 == 0:
        scar = np.maximum(scar, g(away, .017) * g(stitched, .0022) * .8)

vein = np.clip(1 - np.abs(noise(P, 11) + .35 * noise(P, 27)) * 11, 0, 1) * np.clip(noise(P, 4) * 2 + .5, 0, 1)
limbs = (ax > .24) | (z < 1.15)
fold = np.sin((z + .02 * noise(P, 14)) * 2 * math.pi / .021) * (g(z - 1.50, .07) * (ax < .12) + g(z - 1.45, .035) * (ax > .33) * .8 + g(z - .645, .04) * (y > -.05) * .6 + g(z - 2.22, .05) * (y > -.12) * .7)
cords = np.sin((np.arctan2(y + .02, ax) * 5 + 3 * noise(P, 5)) * 2) * limbs * .5
eye = np.maximum(*[near(e, .023) for e in EYES])
nose = head * (g(ax - .0085, .0042) * g(z - 2.503, .0095) * (y < -.315))
crease = head * np.sin((ax * 1.2 - (z - 2.54) * .8 + .008 * noise(P, 30)) * 2 * math.pi / .0125) * (g(z - 2.575, .025) + .7 * g(ax - .055, .020) * g(z - 2.505, .035))
inside = (z > 2.312) & (z < 2.452) & (ax < .046) & (y > -.296) & (y < -.10)
push = noise(P, 9) * .0045 + noise(P, 33) * .0018 + cords * .0016
push += vein * .0026 - scar * .0052 + fold * .0017 + crease * .0013 - eye * .024 - nose * .012
P2 = P + N * push[:, None]
mesh.vertices.foreach_set("co", P2.ravel())
mesh.update()

base = np.array([.200, .172, .148]); bruise = np.array([.078, .066, .085])
c = base + (bruise - base) * np.clip(noise(P, 5.5) * .9 + .45, 0, 1)[:, None]


def blend(c, colour, amount): return c + (np.array(colour) - c) * np.clip(amount, 0, 1)[:, None]


c = blend(c, (.060, .026, .055), vein * .65)
c = blend(c, (.235, .205, .150), np.clip(noise(P, 17) - .35, 0, 1) * .7)
c = blend(c, (.190, .030, .022), scar * .85)
c = blend(c, (.012, .004, .005), eye * 1.3)
c = blend(c, (.010, .004, .004), nose * 1.5)
c = blend(c, (.105, .012, .012), head * g(np.linalg.norm((P - np.array([0, -.29, 2.385])) / np.array([.055, .05, .085]), axis=1), .85) * .95)
c = blend(c, (.022, .003, .003), inside * 1.0)
c = blend(c, (.045, .032, .030), np.clip((.66 - z) / .16, 0, 1) * (ax > .42) + np.clip((.10 - z) / .10, 0, 1) * .8)
col = mesh.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
col.data.foreach_set("color", np.column_stack([np.clip(c, 0, 1), np.ones(n)]).astype(np.float32).ravel())


def material(name, rough, colour=None):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    nodes, links = m.node_tree.nodes, m.node_tree.links
    shader = next(k for k in nodes if k.type == "BSDF_PRINCIPLED")
    shader.inputs["Roughness"].default_value = rough
    if colour:
        shader.inputs["Base Color"].default_value = (*colour, 1)
    return m, nodes, links, shader


# Pores and fine cracked skin exist only in the dense version's material, and end up in the baked texture.
skin, nodes, links, shader = material("MonsterSculpt", .3)
for k in [k for k in nodes if k.type not in ("BSDF_PRINCIPLED", "OUTPUT_MATERIAL")]:
    nodes.remove(k)
attr = nodes.new("ShaderNodeVertexColor"); attr.layer_name = "Col"
where = nodes.new("ShaderNodeTexCoord")
pores = nodes.new("ShaderNodeTexNoise"); pores.inputs["Scale"].default_value = 330
cells = nodes.new("ShaderNodeTexVoronoi"); cells.feature = "DISTANCE_TO_EDGE"; cells.inputs["Scale"].default_value = 150
for t in (pores, cells):
    links.new(where.outputs["Object"], t.inputs["Vector"])
b1 = nodes.new("ShaderNodeBump"); b1.inputs["Strength"].default_value = .45; b1.inputs["Distance"].default_value = .0014
b2 = nodes.new("ShaderNodeBump"); b2.inputs["Strength"].default_value = .55; b2.inputs["Distance"].default_value = .0022
links.new(pores.outputs[0], b1.inputs["Height"])
links.new(cells.outputs["Distance"], b2.inputs["Height"])
links.new(b1.outputs["Normal"], b2.inputs["Normal"])
links.new(b2.outputs["Normal"], shader.inputs["Normal"])
links.new(attr.outputs["Color"], shader.inputs["Base Color"])
mesh.materials.clear()
mesh.materials.append(skin)

# The light copy that the game uses.
low = bpy.data.objects.new("MonsterLow", mesh.copy())
scene.collection.objects.link(low)
fine = low.vertex_groups.new(name="Reduce")
careful = np.where(head | ((ax > .42) & (z < .84)), .10, np.where(z > 1.6, .7, 1.0))
for w in np.unique(careful):
    fine.add([int(i) for i in np.nonzero(careful == w)[0]], float(w), "REPLACE")
dec = low.modifiers.new("Reduce", "DECIMATE")
dec.ratio = TRIS / sum(len(p.vertices) - 2 for p in mesh.polygons)
dec.vertex_group = "Reduce"
dg = bpy.context.evaluated_depsgraph_get()
light = bpy.data.meshes.new_from_object(low.evaluated_get(dg), depsgraph=dg)
bpy.data.objects.remove(low, do_unlink=True)
light.name = "MonsterLight"
for a in list(light.color_attributes):
    light.color_attributes.remove(a)
low = bpy.data.objects.new("Monster", light)
scene.collection.objects.link(low)
final, nodes, links, shader = material("MonsterSkin", .28)
for k in [k for k in nodes if k.type not in ("BSDF_PRINCIPLED", "OUTPUT_MATERIAL")]:
    nodes.remove(k)
light.materials.clear()
light.materials.append(final)
light.shade_smooth()


def select(active, *others):
    bpy.ops.object.select_all(action="DESELECT")
    for o in (*others, active):
        o.select_set(True)
    bpy.context.view_layer.objects.active = active


with bpy.context.temp_override(window=window, scene=scene):
    select(low)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=.002)
    bpy.ops.object.mode_set(mode="OBJECT")
    # The face fills the view in a jumpscare, so it gets twice the texture detail.
    uv = light.uv_layers.active.data
    for p in light.polygons:
        if p.center.z > 2.27 and p.center.y < -.12:
            for li in p.loop_indices:
                uv[li].uv = uv[li].uv * 2.0
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.pack_islands(margin=.002)
    bpy.ops.object.mode_set(mode="OBJECT")

images = {}
target = nodes.new("ShaderNodeTexImage")
nodes.active = target
engine, scene.render.engine = scene.render.engine, "CYCLES"
scene.render.bake.use_selected_to_active = True
scene.render.bake.cage_extrusion = .010
scene.render.bake.max_ray_distance = .030
scene.render.bake.margin = 8
with bpy.context.temp_override(window=window, scene=scene):
    select(low, high)
    for kind, samples, extra in (("NORMAL", 1, {}), ("DIFFUSE", 1, {"pass_filter": {"COLOR"}}), ("AO", 14, {})):
        old = bpy.data.images.get("Bake" + kind)
        if old:
            bpy.data.images.remove(old)
        im = bpy.data.images.new("Bake" + kind, SIZE, SIZE, alpha=False, float_buffer=kind != "NORMAL")
        im.colorspace_settings.name = "Non-Color"
        target.image = im
        scene.cycles.samples = samples
        bpy.ops.object.bake(type=kind, **extra)
        a = np.empty(SIZE * SIZE * 4, np.float32); im.pixels.foreach_get(a)
        images[kind] = a.reshape(SIZE, SIZE, 4)
scene.render.engine = engine


def save(name, rgb, alpha, space):
    old = bpy.data.images.get(name)
    if old:
        bpy.data.images.remove(old)
    im = bpy.data.images.new(name, SIZE, SIZE, alpha=True)
    im.alpha_mode = "CHANNEL_PACKED"
    im.colorspace_settings.name = space
    im.pixels.foreach_set(np.dstack([rgb, np.full((SIZE, SIZE), alpha)]).astype(np.float32).ravel())
    im.filepath_raw = os.path.join(TEX, name + ".png")
    im.file_format = "PNG"
    im.save()
    return im


ao = np.clip(images["AO"][..., :1], 0, 1)
linear = np.clip(images["DIFFUSE"][..., :3], 0, 1) * (.28 + .72 * ao) * 1.35
encoded = np.where(linear <= .0031308, linear * 12.92, 1.055 * np.maximum(linear, 1e-6) ** (1 / 2.4) - .055)
colour = save("MonsterSkin", encoded, 1, "sRGB")
normal = save("MonsterSkin_n", images["NORMAL"][..., :3], 1, "Non-Color")
target.image = colour
links.new(target.outputs["Color"], shader.inputs["Base Color"])
second = nodes.new("ShaderNodeTexImage"); second.image = normal
bend = nodes.new("ShaderNodeNormalMap")
links.new(second.outputs["Color"], bend.inputs["Color"])
links.new(bend.outputs["Normal"], shader.inputs["Normal"])


def part(name, verts, faces, mat, colours=None):
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    me.materials.append(mat)
    me.shade_smooth()
    if colours:
        layer = me.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
        for i, k in enumerate(colours):
            layer.data[i].color = (*k, 1)
    scene.collection.objects.link(bpy.data.objects.new(name, me))


# Clouded eyes with a faint dead pupil.
v, f, k = [], [], []
for e in EYES:
    start, rings, segs = len(v), 10, 16
    centre = e + Vector((0, .024, 0))
    for r in range(rings + 1):
        a = math.pi * r / rings
        for s in range(segs):
            b = 2 * math.pi * s / segs
            v.append(centre + Vector((math.sin(a) * math.cos(b), -math.cos(a), math.sin(a) * math.sin(b))) * .0145)
            k.append((.42, .46, .46) if r <= 1 else (.62, .66, .62) if r == 2 else (1.0, .95, .84) if r < 5 else (.8, .42, .36))
    for r in range(rings):
        for s in range(segs):
            t = (s + 1) % segs
            f.append((start + r * segs + s, start + r * segs + t, start + (r + 1) * segs + t, start + (r + 1) * segs + s))
part("MonsterEyes", v, f, material("MonsterEye", .08, (.30, .31, .27))[0], k)


def cone(v, f, k, root, tip, width, bend, tone):
    """A curved, six-sided spike."""
    start, way = len(v), (tip - root)
    a = way.orthogonal().normalized(); b = way.normalized().cross(a)
    for r in range(3):
        t = r / 3
        for s in range(6):
            q = 2 * math.pi * s / 6
            v.append(root + way * t + bend * math.sin(math.pi * t) + (a * math.cos(q) + b * math.sin(q)) * width * (1 - t * .75))
            k.append(tuple(c * (.35 + .65 * t) for c in tone))
    v.append(tip); k.append(tone)
    for r in range(2):
        for s in range(6):
            t = (s + 1) % 6
            f.append((start + r * 6 + s, start + r * 6 + t, start + (r + 1) * 6 + t, start + (r + 1) * 6 + s))
    for s in range(6):
        f.append((start + 12 + s, start + 12 + (s + 1) % 6, start + 18))


# Two uneven rows of needle teeth in each jaw.
v, f, k = [], [], []
for row, inset in ((0, 0), (1, .012)):
    for i in range(17):
        a = (i / 16 - .5) * 2.7 + random.uniform(-.05, .05)
        long = random.uniform(.014, .036) * (1.0 if row == 0 else .7)
        up = Vector((math.sin(a) * (.040 - inset), -.284 - math.cos(a) * (.040 - inset) + .004, 2.446))
        down = Vector((math.sin(a) * (.036 - inset), -.268 - math.cos(a) * (.040 - inset) + .002, 2.318 + abs(math.sin(a)) * .018))
        tone = (1, .92, .74) if random.random() > .25 else (.55, .42, .28)
        cone(v, f, k, up, up + Vector((random.uniform(-.004, .004), random.uniform(-.002, .008), -long)), .0036, Vector((0, .003, 0)), tone)
        cone(v, f, k, down, down + Vector((random.uniform(-.004, .004), random.uniform(-.002, .008), long * .9)), .0034, Vector((0, .003, 0)), tone)
part("MonsterTeeth", v, f, material("MonsterTooth", .35, (.19, .145, .075))[0], k)

# Broken black claws on fingers and toes.
v, f, k = [], [], []
for s in (-1, 1):
    for spread, long in ((-.050, .27), (-.018, .355), (.014, .365), (.045, .30)):
        tip = Vector((s * (.507 + .014 - .010 - .020), -.080 + spread * 1.25, .728 - long * .96))
        cone(v, f, k, tip + Vector((0, 0, .012)), tip + Vector((-s * .016, 0, -.050)), .0072, Vector((s * .006, 0, 0)), (.30, .24, .2))
    cone(v, f, k, Vector((s * .466, -.168, .618)), Vector((s * .454, -.160, .568)), .0068, Vector((s * .004, 0, 0)), (.30, .24, .2))
    for dx, long in ((-.028, .080), (-.009, .098), (.010, .090), (.028, .072)):
        root = Vector((s * .175 + dx * 1.25, -.076 - long, .015))
        cone(v, f, k, root, root + Vector((0, -.026, -.010)), .0070, Vector((0, 0, .004)), (.30, .24, .2))
part("MonsterClaws", v, f, material("MonsterTooth", .35)[0], k)

high.hide_set(True)
high.hide_render = True
for spot, energy, name, turn in (((1.8, -2.6, 3.2), 120, "Key", (50, 0, 35)), ((-2.4, 1.5, 2.6), 70, "Rim", (65, 0, -122))):
    if name not in bpy.data.objects:
        lamp = bpy.data.lights.new(name, "AREA")
        lamp.energy, lamp.size = energy, 1.0
        ob = bpy.data.objects.new(name, lamp)
        ob.location = spot
        ob.rotation_euler = [math.radians(t) for t in turn]
        scene.collection.objects.link(ob)
RESULT = f"sculpt {len(mesh.polygons)} faces, game body {sum(len(p.vertices) - 2 for p in light.polygons)} tris, normal spread {images['NORMAL'][..., 0].std():.3f}, ao mean {ao.mean():.2f}"
