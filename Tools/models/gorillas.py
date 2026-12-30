# Three new gorillas to look at, sculpted one after another in their own Blender scene. They are not exported to the game yet.
# WHICH is set by the line that starts this script: 0 Silverback, 1 Scout, 2 Subject 9. They face -Y and stand on z = 0.
import bpy, bmesh, math, os, time
import numpy as np
from mathutils import Matrix, Vector, noise
from mathutils.bvhtree import BVHTree

WHICH = globals().get("WHICH", 0)
began = time.time()
KINDS = [
    dict(name="Silverback", at=-1.75, bulk=1.16, crest=.80, belly=1.12, fur=(.011, .010, .011), tips=(.034, .031, .032), skin=(.040, .034, .034), eye=(.30, .10, .02), length=1.0, tufts=52000),
    dict(name="Scout", at=0.0, bulk=.88, crest=.45, belly=.86, fur=(.105, .042, .016), tips=(.26, .11, .040), skin=(.105, .062, .046), eye=(.42, .20, .03), length=.85, tufts=46000),
    dict(name="Subject9", at=1.65, bulk=.84, crest=.62, belly=.66, fur=(.40, .38, .35), tips=(.66, .64, .60), skin=(.36, .235, .215), eye=(.45, .03, .02), length=1.25, tufts=30000),
]
K = KINDS[WHICH]
NAME, FAT = K["name"], K["bulk"]
rng = np.random.default_rng(40 + WHICH)
window = bpy.context.window_manager.windows[0]
scene = bpy.data.scenes.get("Gorillas") or bpy.data.scenes.new("Gorillas")
window.scene = scene
view = scene.view_layers[0]
for o in list(scene.collection.all_objects):
    if o.name.startswith(NAME) or o.name.startswith("Building"):
        bpy.data.objects.remove(o, do_unlink=True)
BASE = Vector((K["at"], 0, 0))


def material(name, colour=(.5, .5, .5), rough=.5, metal=0.0, glow=0.0, painted=False, scale=None, bump=.0):
    m = bpy.data.materials.get(name)
    if m:
        return m
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    n, l = m.node_tree.nodes, m.node_tree.links
    s = next(k for k in n if k.type == "BSDF_PRINCIPLED")
    s.inputs["Base Color"].default_value = (*colour, 1)
    s.inputs["Roughness"].default_value, s.inputs["Metallic"].default_value = rough, metal
    if glow:
        s.inputs["Emission Color"].default_value, s.inputs["Emission Strength"].default_value = (*colour, 1), glow
    if painted:
        a = n.new("ShaderNodeAttribute"); a.attribute_name = "Col"
        l.new(a.outputs["Color"], s.inputs["Base Color"])
        r = n.new("ShaderNodeMapRange")   # Alpha is 1 on bare skin, which shines more than fur.
        r.inputs["To Min"].default_value, r.inputs["To Max"].default_value = .82, .43
        l.new(a.outputs["Alpha"], r.inputs["Value"]); l.new(r.outputs["Result"], s.inputs["Roughness"])
        s.inputs["Specular IOR Level"].default_value = .35
    if bump:
        c, t, b = n.new("ShaderNodeTexCoord"), n.new("ShaderNodeTexNoise"), n.new("ShaderNodeBump")
        t.inputs["Scale"].default_value, t.inputs["Detail"].default_value = scale, 6
        b.inputs["Strength"].default_value, b.inputs["Distance"].default_value = bump, .004
        l.new(c.outputs["Object"], t.inputs["Vector"]); l.new(t.outputs["Fac"], b.inputs["Height"]); l.new(b.outputs["Normal"], s.inputs["Normal"])
    return m


HIDE = material("GorillaHide", painted=True, scale=130, bump=.55)
TUFT = material("GorillaTufts", painted=True)
CLOTH, LEATHER, STEEL, RUST = material("GorillaCloth", (.33, .28, .20), .95, scale=260, bump=.8), material("GorillaLeather", (.085, .040, .018), .55, scale=90, bump=.5), material("GorillaSteel", (.35, .35, .36), .35, 1), material("GorillaRust", (.20, .085, .035), .8, .5, scale=70, bump=.9)
LAMP, YELLOW, PAPER, NAIL = material("GorillaLamp", (1, .82, .5), .2, glow=9), material("GorillaYellow", (.55, .33, .03), .45), material("GorillaTag", (.62, .56, .40), .8), material("GorillaNail", (.030, .024, .022), .25)


def redraw(wait=0.0):
    view.update()
    bpy.ops.wm.redraw_timer(type="DRAW_WIN_SWAP", iterations=1)
    time.sleep(wait)


def link(name, me, *mats):
    o = bpy.data.objects.new(name, me)
    o.location = BASE
    scene.collection.objects.link(o)
    for m in mats:
        me.materials.append(m)
    return o


def look(target, eye):
    for area in window.screen.areas:
        if area.type == "VIEW_3D":
            space = area.spaces.active
            space.shading.type, space.overlay.show_overlays = "RENDERED", False
            r = space.region_3d
            r.view_perspective = "PERSP"
            r.view_location, r.view_distance = target, (Vector(eye) - Vector(target)).length
            r.view_rotation = (Vector(target) - Vector(eye)).to_track_quat("-Z", "Y")


class Clay:
    """Overlapping balls, melted into one skin."""
    def __init__(self):
        self.bm = bmesh.new()

    def ball(self, at, size, turn=None):
        size = (size,) * 3 if isinstance(size, (int, float)) else size
        m = Matrix.Translation(at) @ (turn.to_4x4() if turn else Matrix()) @ Matrix.Diagonal((*size, 1))
        bmesh.ops.create_icosphere(self.bm, subdivisions=3 if max(size) > .03 else 2, radius=1, matrix=m)
        return self

    def chain(self, points, steps=7):
        """A smooth line through (place, radius) pairs."""
        P = [np.array((*p, r)) for p, r in points]
        P = [2 * P[0] - P[1]] + P + [2 * P[-1] - P[-2]]
        for i in range(1, len(P) - 2):
            for s in range(steps + (i == len(P) - 3)):
                t = s / steps
                a, b, c, d = P[i - 1:i + 3]
                q = .5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3)
                self.ball(q[:3], float(max(q[3], .3 * min(b[3], c[3]))))
        return self

    def melt(self, voxel, smooth):
        me = bpy.data.meshes.new("clay")
        self.bm.to_mesh(me); self.bm.free()
        o = link("Building", me)
        r = o.modifiers.new("r", "REMESH"); r.mode, r.voxel_size = "VOXEL", voxel
        s = o.modifiers.new("s", "SMOOTH"); s.factor, s.iterations = .5, smooth
        view.update()
        dg = bpy.context.evaluated_depsgraph_get()
        out = bpy.data.meshes.new_from_object(o.evaluated_get(dg), depsgraph=dg)
        bpy.data.objects.remove(o, do_unlink=True)
        return out


def read(me):
    n = len(me.vertices)
    P, N = np.empty(n * 3), np.empty(n * 3)
    me.vertices.foreach_get("co", P)
    me.vertex_normals.foreach_get("vector", N)
    return P.reshape(-1, 3), N.reshape(-1, 3)


def write(me, P):
    me.vertices.foreach_set("co", P.ravel()); me.update()


def bumps(P, sx, sy, sz):
    return np.array([noise.noise((x * sx, y * sy, z * sz)) for x, y, z in P])


def g(d, w):
    return np.exp(-(d / w) ** 2)


def soft(a, b, v):
    t = np.clip((v - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def paint(me, colour, bare):
    a = me.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
    a.data.foreach_set("color", np.column_stack((np.clip(colour, 0, 1), bare)).astype(np.float32).ravel())


def to_line(P, a, b):
    a, b = np.array(a), np.array(b)
    t = np.clip(((P - a) @ (b - a)) / ((b - a) @ (b - a)), 0, 1)
    return np.linalg.norm(P - a - t[:, None] * (b - a), axis=1), t


with bpy.context.temp_override(window=window, scene=scene):
    if not scene.objects.get("Studio floor"):
        scene.render.engine = next(e for e in ("BLENDER_EEVEE", "BLENDER_EEVEE_NEXT") if e in {i.identifier for i in scene.render.bl_rna.properties["engine"].enum_items} or e == "BLENDER_EEVEE_NEXT")
        world = bpy.data.worlds.new("Studio"); world.use_nodes = True
        world.node_tree.nodes["Background"].inputs[0].default_value = (.045, .055, .075, 1)
        scene.world = world
        bm = bmesh.new(); bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=60)
        me = bpy.data.meshes.new("Studio floor"); bm.to_mesh(me); bm.free()
        me.materials.append(material("StudioFloor", (.10, .105, .11), .6, scale=6, bump=.3))
        scene.collection.objects.link(bpy.data.objects.new("Studio floor", me))
        for n, at, power, colour, size in (("Key", (-2.6, -4.6, 3.8), 330, (1, .90, .76), 1.8), ("Fill", (4.4, -3.6, 1.8), 120, (.62, .76, 1), 2.6), ("Rim", (1.0, 4.2, 3.6), 420, (.70, .82, 1), 2.2), ("Rim2", (-4.2, 2.6, 2.4), 220, (1, .78, .55), 1.6)):
            d = bpy.data.lights.new(n, "AREA"); d.energy, d.color, d.size = power, colour, size
            o = bpy.data.objects.new(n, d); o.location = at
            o.rotation_euler = (Vector((0, 0, .6)) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
            scene.collection.objects.link(o)
    look(BASE + Vector((0, 0, .68)), BASE + Vector((-1.5, -3.2, 1.25)))
    redraw(.1)

    # ---------------------------------------------------------------- the pose
    low = -.10 if WHICH == 2 else 0
    HEAD = Vector((0, -.50, 1.17 + low)) if WHICH != 1 else Vector((0, -.40, 1.20))
    f = FAT
    arms = {}
    for s in (-1, 1):
        shoulder, elbow, wrist = (s * .27 * f, -.17, .98 + low * .6), (s * (.44 + .03 * f), -.13, .56), (s * .40, -.33, .175)
        if WHICH == 1 and s == 1:
            elbow, wrist = (.50, -.36, .74), (.40, -.68, .90)           # The scout holds one hand up: stop.
        if WHICH == 2 and s == -1:
            elbow, wrist = (-.46, -.20, .50), (-.34, -.52, .175)
        arms[s] = (shoulder, elbow, wrist)
    hips = {s: ((s * .15 * f, .36, .56), (s * .285, .10, .40), (s * .25, .36, .105)) for s in (-1, 1)}

    # ---------------------------------------------------------------- the body
    clay, trunk = Clay(), Clay()
    b = K["belly"]
    spine = [((0, .43, .60), .17 * f), ((0, .27, .70), .225 * f * b), ((0, .06, .80 + low * .3), .235 * f * b), ((0, -.14, .92 + low * .6), .245 * f), ((0, -.29, 1.04 + low * .9), .165 * f), (tuple(HEAD + Vector((0, .08, -.02))), .115 * f)]
    clay.chain(spine, 9)
    # The body without its arms, for fitting straps that pass under them.
    trunk.chain(spine, 9)
    for s in (-1, 1):
        trunk.ball((s * .125 * f, -.285, .90 + low * .6), (.135 * f, .085 * f, .105 * f)).ball((s * .175 * f, .02, .92 + low * .5), (.12 * f, .20, .13 * f)).chain([((s * .10, -.12, 1.07 + low * .8), .105 * f), ((s * .19 * f, -.15, 1.00 + low * .7), .12 * f)], 4)
    trunk = trunk.melt(.012, 4)
    trunk_tree = BVHTree.FromPolygons([v.co for v in trunk.vertices], [q.vertices for q in trunk.polygons])
    for s in (-1, 1):
        shoulder, elbow, wrist = arms[s]
        clay.ball((s * .125 * f, -.285, .90 + low * .6), (.135 * f, .085 * f, .105 * f))            # chest
        clay.ball((s * .175 * f, .02, .92 + low * .5), (.12 * f, .20, .13 * f))                      # back muscle
        clay.ball(shoulder, (.135 * f, .14 * f, .14 * f))
        clay.chain([(tuple(Vector((s * .13, -.12, 1.07 + low * .8))), .10 * f), (shoulder, .125 * f)], 4)
        S, E, W = Vector(shoulder), Vector(elbow), Vector(wrist)
        clay.chain([(tuple(S), .115 * f), (tuple(S.lerp(E, .45) + Vector((0, -.012, 0))), .102 * f), (tuple(E), .070 * f)], 8)
        clay.chain([(tuple(E), .070 * f), (tuple(E.lerp(W, .35) + Vector((s * .012, 0, 0))), .088 * f), (tuple(E.lerp(W, .75)), .062 * f), (tuple(W), .046 * f + .006)], 7)
        H, N, A = hips[s]
        clay.chain([(H, .155 * f), (tuple(Vector(H).lerp(Vector(N), .5)), .130 * f), (N, .082 * f), (tuple(Vector(N).lerp(Vector(A), .45) + Vector((0, .02, 0))), .078 * f), (A, .048)], 7)
        # feet with a thumb-like big toe
        foot = Vector((s * .27, .20, .050))
        clay.chain([(tuple(Vector(A) + Vector((0, .055, -.055))), .046), (A, .050), (tuple(foot), .050), (tuple(foot + Vector((0, -.05, -.008))), .046)], 5)
        for i in range(4):
            x = (i - 1.2) * .030 * s
            clay.chain([(tuple(foot + Vector((x * .8, -.05, -.012))), .024), (tuple(foot + Vector((x * 1.15, -.105, -.010))), .021), (tuple(foot + Vector((x * 1.25, -.145 + abs(i - 1) * .010, -.026))), .0175)], 4)
        clay.chain([(tuple(foot + Vector((-s * .030, .02, -.012))), .028), (tuple(foot + Vector((-s * .080, -.030, -.014))), .024), (tuple(foot + Vector((-s * .098, -.075, -.026))), .019)], 4)

    # ---------------------------------------------------------------- hands
    tips, bare_lines = [], []
    for s in (-1, 1):
        W = Vector(arms[s][2])
        if WHICH == 1 and s == 1:      # open palm, facing forward
            up, side, out = Vector((-.10, -.18, .98)).normalized(), Vector((-1, 0, -.1)).normalized(), Vector((0, -1, -.18)).normalized()
            clay.chain([(tuple(W), .046), (tuple(W + up * .055), .050)], 3).ball(W + up * .085, (.062, .028, .060))
            for i, (a, reach) in enumerate(((.058, .105), (.020, .122), (-.020, .115), (-.056, .092))):
                root = W + up * .125 + side * a * .85
                way = (up + side * a * 3.0).normalized()
                pts = [(tuple(root - way * .03), .022), (tuple(root + way * reach * .45 + out * .004), .0205), (tuple(root + way * reach + out * .018), .0165)]
                clay.chain(pts, 6); tips.append((Vector(pts[2][0]), way, -out, .0150)); bare_lines.append((pts[0][0], pts[2][0], .034))
            pts = [(tuple(W + up * .045 + side * .040), .027), (tuple(W + up * .080 + side * .088 + out * .010), .023), (tuple(W + up * .120 + side * .112 + out * .018), .0175)]
            clay.chain(pts, 5); tips.append((Vector(pts[2][0]), (up + side * .5).normalized(), -out, .0155)); bare_lines.append((pts[0][0], pts[2][0], .036))
            palm = (tuple(W + up * .03), tuple(W + up * .12), .055)
        else:                          # leaning on the knuckles
            clay.chain([(tuple(W), .048), (tuple(W + Vector((0, -.045, -.045))), .052)], 3)
            for i in range(4):
                x = (i - 1.5) * .037
                k = W + Vector((x, -.082 + abs(i - 1.4) * .010, -.082))
                clay.chain([(tuple(W + Vector((x * .8, -.035, -.045))), .026), (tuple(k), .0245), (tuple(k + Vector((0, -.018, -.055))), .0225), (tuple(k + Vector((0, .045, -.072))), .0190)], 5)
            clay.chain([(tuple(W + Vector((-s * .040, -.02, -.045))), .024), (tuple(W + Vector((-s * .066, -.055, -.090))), .021), (tuple(W + Vector((-s * .060, -.085, -.125))), .017)], 4)
            palm = (tuple(W + Vector((0, -.045, -.055))), tuple(W + Vector((0, -.075, -.14))), .075)
        bare_lines.append(palm)
        F = Vector((s * .27, .20, .050))
        bare_lines.append((tuple(F + Vector((0, -.04, -.01))), tuple(F + Vector((0, -.13, -.02))), .075))

    me = clay.melt(.0078, 5)
    P, N = read(me)
    chest_bare = np.maximum(0, 1 - ((P[:, 0] / (.20 * f)) ** 2 + ((P[:, 2] - .90 - low * .6) / .125) ** 2)) * (N[:, 1] < -.25) * (P[:, 1] < -.18)
    chest_bare = soft(.02, .30, chest_bare) * (1 if WHICH != 1 else .55)
    bare = chest_bare.copy()
    for a, bb, wide in bare_lines:
        bare = np.maximum(bare, 1 - soft(wide * .9, wide * 1.35, to_line(P, a, bb)[0]))
    # Groove down the chest, belly line, spine, ribs on the thin one.
    down = np.zeros(len(P))
    down -= .016 * g(P[:, 0], .018) * (N[:, 1] < -.2) * g(P[:, 2] - .88 - low * .6, .10)
    down -= .012 * g(P[:, 0], .020) * (N[:, 2] > .2) * (P[:, 1] > -.15)
    if WHICH == 2:
        side = soft(.05, .14, np.abs(P[:, 0])) * (np.abs(P[:, 0]) < .27) * soft(-.32, -.22, P[:, 1]) * (1 - soft(.12, .24, P[:, 1]))
        down += .0085 * np.sin((P[:, 2] * .55 + P[:, 1] * .95) * 118) * side * (P[:, 2] > .60)
        down -= .030 * side * g(P[:, 2] - .66, .08)
        down += .010 * g(P[:, 0], .016) * (N[:, 2] > .3) * (.5 + .5 * np.sin(P[:, 1] * 95))
    down += (1 - bare) * .010 * bumps(P, 42, 34, 13) + bare * .0022 * bumps(P, 95, 95, 95)
    P += N * down[:, None]
    write(me, P)
    body = link(NAME, me, HIDE)
    me.shade_smooth()

    def coat(P, N, bare, head=False):
        """Colour of every point: darker underneath, lighter on top, with each gorilla's own markings."""
        fur, tip, skin = (np.array(K[k]) for k in ("fur", "tips", "skin"))
        n1, n2 = bumps(P, 9, 9, 9), bumps(P, 38, 38, 15)
        k = np.clip(.38 + .34 * N[:, 2] + .5 * n1 + .35 * n2, 0, 1)[:, None]
        c = fur * (1 - k) + tip * k
        if WHICH == 0 and not head:
            silver = soft(-.10, .10, P[:, 1] + .10 * n1) * soft(.44, .66, P[:, 2] + .08 * n2) * soft(-.35, .25, N[:, 2] + .25 * np.abs(N[:, 0])) * (np.abs(P[:, 0]) < .31)
            c = c * (1 - silver[:, None]) + np.array((.40, .40, .42)) * (.75 + .5 * k) * silver[:, None]
        if WHICH == 2:
            dirt = np.clip(1 - P[:, 2] * 2.3 + n1, 0, 1)[:, None] if not head else 0
            c = c * (1 - .55 * dirt) + np.array((.10, .07, .045)) * .55 * dirt
        s = skin * (1 + .45 * n1 + .35 * n2)[:, None]
        if WHICH == 2:
            blotch = soft(.15, .5, bumps(P + 7, 14, 14, 14))[:, None]
            s = s * (1 - .55 * blotch) + np.array((.23, .055, .055)) * .55 * blotch
        return c * (1 - bare[:, None]) + s * bare[:, None]

    colour = coat(P, N, bare)
    scars = [((-.17, -.40, .99), (.06, -.42, .82)), ((-.11, -.40, 1.01), (.10, -.42, .86))] if WHICH == 0 else [((.02, -.40, .90), (.03, -.34, .70))] if WHICH == 2 else []
    for a, bb in scars:
        a, bb = Vector(a), Vector(bb)
        d = np.abs((P[:, 0] - a.x) * (bb.z - a.z) - (P[:, 2] - a.z) * (bb.x - a.x)) / math.hypot(bb.x - a.x, bb.z - a.z)
        t = ((P[:, 0] - a.x) * (bb.x - a.x) + (P[:, 2] - a.z) * (bb.z - a.z)) / ((bb.x - a.x) ** 2 + (bb.z - a.z) ** 2)
        k = g(d, .0075) * (t > 0) * (t < 1) * (N[:, 1] < -.2) * (P[:, 1] < -.15)
        colour = colour * (1 - k[:, None]) + np.array((.13, .055, .050)) * k[:, None]
        bare = np.maximum(bare, np.minimum(1, k * 1.6))
        P -= N * (.006 * k - .004 * g(d - .013, .006) * (t > 0) * (t < 1) * (N[:, 1] < -.2) * (P[:, 1] < -.15))[:, None]
    write(me, P)
    paint(me, colour, bare)
    redraw(.3)

    # ---------------------------------------------------------------- the head
    c = K["crest"]
    clay = Clay()
    for at, size in (((0, .02, .03), (.116, .138, .108)), ((0, .055, .085 + .035 * c), (.052, .125, .062 * c)), ((0, .135, .02), (.105, .075, .12)), ((0, -.098, .058), (.088, .036, .023)),
                     ((0, -.112, -.045), (.070, .072, .055)), ((0, -.166, -.018), (.030, .020, .018)), ((0, -.105, -.103), (.060, .074, .034)), ((0, -.166, -.062), (.044, .024, .020))):
        clay.ball(at, size)
    for s in (-1, 1):
        clay.ball((s * .024, -.166, -.022), (.0215, .020, .0175)).ball((s * .066, -.088, .000), (.034, .042, .034)).ball((s * .078, -.012, -.055), (.050, .080, .078)).ball((s * .056, -.108, .060), (.040, .028, .019))
        clay.ball((s * .120, .022, .034), (.012, .025, .032)).ball((s * .128, .030, .036), (.009, .022, .030))
    hm = clay.melt(.0036, 6)
    P, N = read(hm)
    X, Y, Z = P.T
    face = 1 - soft(.86, 1.10, np.sqrt((X / .098) ** 2 + ((Z + .028) / .112) ** 2)) * 1.0
    face = face * (Y < -.045)
    ear = soft(.112, .119, np.abs(X)) * (np.abs(Y - .025) < .05)
    hb = np.maximum(face, ear)
    front = Y < -.04
    Y2 = np.zeros(len(P))
    for s in (-1, 1):
        Y2 += .024 * g(X - s * .041, .023) * g(Z - .021, .0165)                                  # eye sockets
        Y2 += .022 * g(X - s * .0195, .0085) * g(Z + .0215, .0078)                                # nostrils
        Y2 -= .0055 * g(np.hypot(X - s * .0205, Z + .0205) - .0165, .0050) * (Z > -.045)          # rims round them
        Y2 += .007 * g(X - s * (.050 + .30 * (-.02 - Z)), .0055) * g(Z + .045, .030)              # folds beside the muzzle
    lip = Z + .080 - .012 * np.cos(np.clip(X / .062, -1, 1) * math.pi / 2)
    Y2 += .016 * g(lip, .0042) * soft(.074, .056, np.abs(X))
    Y2 -= .0045 * (g(lip - .013, .008) + g(lip + .013, .008)) * soft(.066, .045, np.abs(X))
    Y2 += .0045 * g(X, .0045) * g(Z - .062, .022)                                                # frown
    wr = np.sin((Z + np.abs(X) * .30) * 560 + 2.2 * bumps(P, 30, 30, 30))
    Y2 += .0018 * wr * (g(Z - .070, .020) * g(X, .07) + g(Z + .050, .018) * g(np.abs(X) - .040, .020) + .8 * g(Z - .004, .016) * g(X, .020))
    P[:, 1] += Y2 * front
    P[:, 0] -= np.sign(P[:, 0]) * .011 * ear * g(P[:, 1] - .008, .014) * g(P[:, 2] - .036, .018)
    if WHICH == 0:      # an old bite out of one ear, and a scar through the brow
        P[:, 0] -= np.where((P[:, 0] > .10) & (np.hypot(P[:, 1] - .035, P[:, 2] - .066) < .014), .022, 0)
    P += N * ((1 - hb) * .0065 * bumps(P, 62, 40, 20) + hb * .0011 * bumps(P, 170, 170, 170))[:, None]
    write(hm, P)
    P, N = read(hm)
    colour = coat(P, N, hb, True)
    shade = np.clip(1 - 28 * np.maximum(0, Y2) * front, .35, 1)
    colour *= shade[:, None]
    if WHICH == 0:
        line = np.abs(P[:, 0] - .040 - (P[:, 2] - .04) * .35)
        k = .75 * g(line, .0030) * (P[:, 1] < -.05) * soft(-.010, .000, P[:, 2]) * (1 - soft(.085, .105, P[:, 2]))
        colour = colour * (1 - k[:, None]) + np.array((.19, .080, .070)) * k[:, None]
        P[:, 1] += .004 * k
        write(hm, P)
    lips = g(lip, .012) * soft(.07, .05, np.abs(X)) * front
    colour = colour * (1 - .35 * lips[:, None]) + np.array(K["skin"]) * 1.7 * .35 * lips[:, None]
    paint(hm, colour, hb)
    hm.shade_smooth()
    head = link(NAME + " head", hm, HIDE)
    pitch = {0: 9, 1: -3, 2: 14}[WHICH]
    size = {0: 1.16, 1: 1.00, 2: 1.02}[WHICH]
    turn = Matrix.Translation(BASE + HEAD) @ Matrix.Rotation(math.radians({0: 0, 1: -10, 2: 16}[WHICH]), 4, "Z") @ Matrix.Rotation(math.radians({0: 0, 1: 0, 2: 9}[WHICH]), 4, "Y") @ Matrix.Rotation(math.radians(pitch), 4, "X") @ Matrix.Scale(size, 4)
    head.matrix_world = turn
    skull = BVHTree.FromPolygons([v.co for v in hm.vertices], [p.vertices for p in hm.polygons])

    # Eyes with lids.
    e = bmesh.new()
    white, iris, black, wet = material("GorillaEyeWhite", (.20, .13, .09), .12), material("GorillaIris" + NAME, K["eye"], .10, glow=.35 if WHICH == 2 else 0), material("GorillaPupil", (.002, .002, .002), .05), material("GorillaBlind", (.62, .64, .62), .12)
    lid_bm = bmesh.new()
    for s in (-1, 1):
        hit = skull.ray_cast(Vector((s * .041, -1, .021)), Vector((0, 1, 0)))[0]
        at = hit + Vector((0, .0095, 0))
        blind = WHICH == 2 and s == 1
        gaze = Vector((-s * .06, -1, -.05)).normalized()
        for r, push, slot in ((.0200, 0, 3 if blind else 0), (.0122, .0122, 3 if blind else 1), (.0060, .0176, 3 if blind else 2)):
            flat = 1 if slot in (0, 3) and push == 0 else .72
            m = Matrix.Translation(at + gaze * push) @ gaze.to_track_quat("-Y", "Z").to_matrix().to_4x4() @ Matrix.Diagonal((r, r * flat, r, 1))
            for fc in {fc for v in bmesh.ops.create_uvsphere(e, u_segments=20, v_segments=12, radius=1, matrix=m)["verts"] for fc in v.link_faces}:
                fc.material_index = slot
        new = bmesh.ops.create_uvsphere(lid_bm, u_segments=32, v_segments=24, radius=.0224)["verts"]
        gone = []
        for v in new:
            d = v.co.normalized()
            z = d.z + s * d.x * .16
            if d.y < 0 and -.42 < z < (.17 if WHICH != 2 else .34) and abs(d.x) < .86:
                gone.append(v)
        keep = [v for v in new if v not in set(gone)]
        bmesh.ops.delete(lid_bm, geom=gone, context="VERTS")
        bmesh.ops.translate(lid_bm, verts=keep, vec=at)
    em = bpy.data.meshes.new(NAME + " eyes"); e.to_mesh(em); e.free(); em.shade_smooth()
    lm = bpy.data.meshes.new(NAME + " lids"); lid_bm.to_mesh(lm); lid_bm.free(); lm.shade_smooth()
    paint(lm, np.tile(np.array(K["skin"]) * .75, (len(lm.vertices), 1)), np.ones(len(lm.vertices)))
    for o in (link(NAME + " eyes", em, white, iris, black, wet), link(NAME + " lids", lm, HIDE)):
        o.matrix_world = turn
    redraw(.3)

    # ---------------------------------------------------------------- fur, as thousands of small locks
    def grow(me, count, comb, longest, name, matrix=None):
        P, N = read(me)
        tri = []
        for p in me.polygons:
            v = p.vertices
            tri += [(v[0], v[i], v[i + 1]) for i in range(1, len(v) - 1)]
        tri = np.array(tri)
        A = np.empty(len(P) * 4, np.float32); me.color_attributes["Col"].data.foreach_get("color", A); A = A.reshape(-1, 4)
        a, b2, c2 = P[tri[:, 0]], P[tri[:, 1]], P[tri[:, 2]]
        area = np.linalg.norm(np.cross(b2 - a, c2 - a), axis=1) * (1 - np.clip(A[tri].mean(1)[:, 3] * 1.7, 0, 1))
        pick = rng.choice(len(tri), count, p=area / area.sum())
        u = np.sqrt(rng.random((count, 1))); w = rng.random((count, 1))
        W3 = np.hstack((1 - u, u * (1 - w), u * w))
        at, nn, col = ((V[tri[pick]] * W3[:, :, None]).sum(1) for V in (P, N, A))
        nn /= np.linalg.norm(nn, axis=1)[:, None]
        way = comb(at, nn) + rng.normal(0, .22, (count, 3))
        way -= nn * (way * nn).sum(1)[:, None]
        way /= np.linalg.norm(way, axis=1)[:, None] + 1e-9
        side = np.cross(way, nn)
        L = (longest(at, nn) * rng.uniform(.65, 1.25, count))[:, None]
        wide = L * rng.uniform(.042, .080, count)[:, None] + .0009
        rows = [at - nn * .004 - side * wide, at - nn * .004 + side * wide,
                at + way * L * .5 + nn * L * .20 - side * wide * .8, at + way * L * .5 + nn * L * .20 + side * wide * .8, at + way * L + nn * L * .10]
        V = np.stack(rows, 1).reshape(-1, 3)
        base = np.arange(count) * 5
        T = np.concatenate([np.stack((base, base + 1, base + 3), 1), np.stack((base, base + 3, base + 2), 1), np.stack((base + 2, base + 3, base + 4), 1)])
        out = bpy.data.meshes.new(name)
        out.from_pydata(V, [], T.tolist())
        tint = col[:, :3] * rng.uniform(.70, 1.30, (count, 1))
        C = np.stack((tint * .62, tint * .62, tint * 1.05, tint * 1.05, np.minimum(1, tint * 1.45)), 1).reshape(-1, 3)
        paint(out, C, np.zeros(len(V)))
        out.shade_smooth()
        # Lit like the body underneath, so that the coat looks soft and not like paper.
        nv = np.repeat(nn, 5, 0) + np.tile(np.array([[-.25], [.25], [-.25], [.25], [0]]), (count, 1)) * np.repeat(side, 5, 0)
        nv /= np.linalg.norm(nv, axis=1)[:, None]
        out.normals_split_custom_set_from_vertices(nv.tolist())
        o = link(name, out, TUFT)
        if matrix:
            o.matrix_world = matrix
        return o

    def comb_body(p, n):
        d = np.tile(np.array((0, .30, -1.0)), (len(p), 1))
        d[:, 1] += 1.6 * soft(.3, .9, n[:, 2])
        d[:, 0] += .35 * np.sign(p[:, 0]) * soft(.2, .8, n[:, 2])
        return d

    def long_body(p, n):
        far = soft(.26, .42, np.abs(p[:, 0])) * soft(.22, .40, p[:, 2])
        return K["length"] * (.040 + .030 * far + .012 * soft(.5, 1, p[:, 2])) * (1 - .45 * soft(.30, .10, p[:, 2]))

    grow(me, K["tufts"], comb_body, long_body, NAME + " fur")
    redraw(.2)

    def comb_head(p, n):
        d = np.tile(np.array((0, 1.0, -.25)), (len(p), 1))
        d[:, 2] -= 1.1 * soft(.05, .10, np.abs(p[:, 0])) + 1.2 * soft(-.02, -.09, p[:, 2])
        return d

    grow(hm, 17000, comb_head, lambda p, n: K["length"] * (.020 + .016 * soft(-.02, .10, p[:, 1])), NAME + " head fur", turn)
    redraw(.2)

    # ---------------------------------------------------------------- nails and gear
    skin_tree = BVHTree.FromPolygons([v.co for v in me.vertices], [p.vertices for p in me.polygons])
    if tips:
        n = bmesh.new()
        for at, way, up, r in tips:
            m = Matrix((up.cross(way), way, up)).transposed().to_4x4()
            bmesh.ops.create_icosphere(n, subdivisions=3, radius=1, matrix=Matrix.Translation(at + up * r * .72 + way * r * .35) @ m @ Matrix.Diagonal((r * .72, r * .95, r * .30, 1)))
        nm = bpy.data.meshes.new(NAME + " nails"); n.to_mesh(nm); n.free(); nm.shade_smooth()
        link(NAME + " nails", nm, NAIL)

    def band(name, tree, centre, u, v, width, lift, mat, matrix=None, wave=0.0, turns=1, climb=0.0, thick=.007, reach=.75):
        """A strap pulled round whatever is inside it, found by looking in from outside."""
        u, v = Vector(u).normalized(), Vector(v).normalized()
        across = u.cross(v).normalized()
        count = 72 * turns
        rows, B2 = [], bmesh.new()
        for i in range(count + (turns > 1)):
            a = 2 * math.pi * i / 72
            d = u * math.cos(a) + v * math.sin(a)
            c0 = Vector(centre) + across * climb * i / 72
            hits = [tree.ray_cast(c0 + across * k * width * .5 + d * reach, -d, reach)[0] for k in (-1, 0, 1)]
            r = max([((h - c0).dot(d)) for h in hits if h] or [.05])
            rows.append((c0, d, r))
        R = np.array([r for _, _, r in rows])
        for _ in range(4):
            R = np.maximum(R, (np.roll(R, 1) + np.roll(R, -1)) / 2) if turns == 1 else R
        for _ in range(3):
            R = (np.roll(R, 1) + 2 * R + np.roll(R, -1)) / 4 if turns == 1 else R
        ring = []
        for i, (c0, d, _) in enumerate(rows):
            r = R[i] + lift + wave * noise.noise((i * .21, turns, 3))
            ring.append([B2.verts.new(c0 + d * (r + (thick if k in (0, 1) else 0)) + across * width * (.5 if k in (1, 2) else -.5)) for k in range(4)])
        n = len(ring)
        for i in range(n if turns == 1 else n - 1):
            p, q = ring[i], ring[(i + 1) % n]
            for k in range(4):
                B2.faces.new((p[k], p[(k + 1) % 4], q[(k + 1) % 4], q[k]))
        bmesh.ops.recalc_face_normals(B2, faces=B2.faces)
        mm = bpy.data.meshes.new(name); B2.to_mesh(mm); B2.free()
        o = link(name, mm, mat)
        if matrix:
            o.matrix_world = matrix
        w = o.modifiers.new("Soft edge", "BEVEL"); w.width, w.segments = .0022, 2
        return o, rows, R

    def solid(name, build, matrix, *mats):
        B2 = bmesh.new(); build(B2)
        mm = bpy.data.meshes.new(name); B2.to_mesh(mm); B2.free()
        o = link(name, mm, *mats); o.matrix_world = matrix
        w = o.modifiers.new("Soft edge", "BEVEL"); w.width, w.segments = .003, 2
        mm.shade_smooth(); mm.set_sharp_from_angle(angle=.6)
        return o

    def box(bmx, at, size, slot=0):
        for fc in {fc for v in bmesh.ops.create_cube(bmx, size=1, matrix=Matrix.Translation(at) @ Matrix.Diagonal((*size, 1)))["verts"] for fc in v.link_faces}:
            fc.material_index = slot

    def rod(bmx, a, b3, r, slot=0, r2=None, seg=20):
        a, b3 = Vector(a), Vector(b3)
        m = Matrix.Translation((a + b3) / 2) @ (b3 - a).to_track_quat("Z", "Y").to_matrix().to_4x4()
        for fc in {fc for v in bmesh.ops.create_cone(bmx, cap_ends=True, segments=seg, radius1=r, radius2=r if r2 is None else r2, depth=(b3 - a).length, matrix=m)["verts"] for fc in v.link_faces}:
            fc.material_index = slot

    def facing(at, out, up=(0, 0, 1)):
        """A place on the body whose -Y points out of it."""
        y = -Vector(out).normalized(); x = y.cross(Vector(up)).normalized(); z = x.cross(y)
        m = Matrix((x, y, z)).transposed().to_4x4(); m.translation = at
        return Matrix.Translation(BASE) @ m

    def on_arm(s, t, name, width, mat, lift=.012 if WHICH != 2 else .030, **more):
        S, E, W = (Vector(q) for q in arms[s])
        a, b3 = (S, E) if t < 1 else (E, W)
        k = t % 1
        axis = (b3 - a).normalized()
        u = axis.cross(Vector((0, 1, 0))).normalized()
        return band(name, skin_tree, a.lerp(b3, k), u, axis.cross(u), width, lift, mat, reach=.155 * f if t < 1 else .115 * f + .01, **more)

    if WHICH == 1:
        # Head lamp on a strap, a chest strap with a pouch, a rope belt and wrapped wrists.
        o, rows, R = band(NAME + " head strap", skull, (0, .02, .074), (0, -1, .10), (1, 0, 0), .026, .009, LEATHER, turn)
        f0 = rows[0][0] + rows[0][1] * (R[0] + .018)

        def lamp(q):
            box(q, (0, .002, 0), (.060, .014, .046), 0); rod(q, (0, -.002, 0), (0, -.034, 0), .024, 1, .027); rod(q, (0, -.030, 0), (0, -.0365, 0), .0225, 2); box(q, (.036, .004, 0), (.016, .012, .022), 1)
        solid(NAME + " head lamp", lamp, turn @ Matrix.Translation(f0) @ Matrix.Rotation(math.radians(-6), 4, "X"), LEATHER, YELLOW, LAMP)
        o, rows, R = band(NAME + " chest strap", trunk_tree, (0, -.10, .88), (0, -1, 0), (.80, 0, .62), .048, .020, LEATHER)
        i = min(range(72), key=lambda k: abs(k - 66)); c0, d, _ = rows[i]

        def pouch(q):
            box(q, (0, -.022, 0), (.100, .052, .088)); box(q, (0, -.026, .022), (.106, .060, .050)); rod(q, (0, -.050, .004), (0, -.062, .004), .008, 1)
        solid(NAME + " pouch", pouch, facing(c0 + d * (R[i] + .024), d), LEATHER, STEEL)
        i = 6; c0, d, _ = rows[i]

        def buckle(q):
            for x in (-.030, .030): box(q, (x, -.006, 0), (.008, .010, .062))
            for z in (-.028, .028): box(q, (0, -.006, z), (.064, .010, .008))
        solid(NAME + " buckle", buckle, facing(c0 + d * (R[i] + .027), d), STEEL)
        for k in range(2):
            band(NAME + " rope" + str(k), trunk_tree, (0, .20, .69 - k * .026), (0, -1, -.12), (1, 0, 0), .017, .022, CLOTH, wave=.004, thick=.015)
        for s in (-1, 1):
            on_arm(s, 1.66, NAME + " wrap" + str(s), .030, CLOTH, turns=4, climb=.021, wave=.004)
    if WHICH == 0:
        # The leader wears very little: an old cloth round one arm, and a cord with a gear on it.
        on_arm(1, .55, NAME + " arm cloth", .036, CLOTH, turns=3, climb=.022, wave=.006)
        o, rows, R = band(NAME + " cord", trunk_tree, (0, -.16, 1.00), (0, -1, -.62), (1, 0, 0), .012, .010, LEATHER)
        c0, d, _ = rows[0]

        def gear(q):
            rod(q, (0, 0, 0), (0, -.014, 0), .034, 0, seg=32); rod(q, (0, -.012, 0), (0, -.020, 0), .015, 1)
            for k in range(10):
                a = k * math.pi / 5
                m = Matrix.Translation((math.cos(a) * .037, -.007, math.sin(a) * .037)) @ Matrix.Rotation(-a, 4, "Y") @ Matrix.Diagonal((.014, .014, .011, 1))
                bmesh.ops.create_cube(q, size=1, matrix=m)
        solid(NAME + " gear", gear, facing(c0 + d * (R[0] + .018) + Vector((0, 0, -.034)), Vector((0, -1, -.15))), RUST, STEEL)
    if WHICH == 2:
        # Bandages, a metal collar with a number tag, and a broken shackle.
        o, rows, R = band(NAME + " collar", trunk_tree, (0, -.325, 1.055 + low), (0, -.72, -.70), (1, 0, 0), .040, .020, RUST, thick=.013)
        c0, d, _ = rows[0]
        solid(NAME + " tag", lambda q: (box(q, (0, 0, -.048), (.076, .006, .054)), rod(q, (0, .004, -.014), (0, -.006, -.014), .010, 1)), facing(c0 + d * (R[0] + .030), Vector((0, -1, -.1))), PAPER, STEEL)
        t = bpy.data.curves.new(NAME + " number", "FONT"); t.body, t.size, t.align_x, t.align_y, t.extrude = "09", .046, "CENTER", "CENTER", .0008
        o = bpy.data.objects.new(NAME + " number", t); scene.collection.objects.link(o); t.materials.append(NAIL)
        o.matrix_world = facing(c0 + d * (R[0] + .030), Vector((0, -1, -.1))) @ Matrix.Translation((0, -.0045, -.050)) @ Matrix.Rotation(math.pi / 2, 4, "X")
        on_arm(1, 1.12, NAME + " bandage", .040, CLOTH, turns=6, climb=.030, wave=.007)
        on_arm(-1, .42, NAME + " bandage2", .040, CLOTH, turns=4, climb=.028, wave=.007)
        on_arm(-1, 1.78, NAME + " shackle", .046, RUST, lift=.024, thick=.016)
        W, E = Vector(arms[-1][2]), Vector(arms[-1][1])
        at = E.lerp(W, .80) + Vector((-.098, -.02, -.02))

        def chain(q):
            p = Vector((0, 0, 0))
            for k in range(6):
                m = Matrix.Translation(p) @ Matrix.Rotation(math.pi / 2 * (k % 2), 4, "Z") @ Matrix.Rotation(math.radians(8 * math.sin(k * 2)), 4, "X")
                ring = [m @ Vector((math.cos(j * math.pi / 8) * .011, 0, math.sin(j * math.pi / 8) * .020)) for j in range(16)]
                for j in range(16):
                    rod(q, ring[j], ring[(j + 1) % 16], .0040, 0, seg=8)
                p = p + Vector((-.003 * k, -.002 * k, -.029))
        solid(NAME + " chain", chain, Matrix.Translation(BASE + at), RUST)
    redraw(.4)

    # ---------------------------------------------------------------- pictures
    cam = scene.objects.get("Studio camera")
    if not cam:
        cam = bpy.data.objects.new("Studio camera", bpy.data.cameras.new("Studio camera")); scene.collection.objects.link(cam)
    scene.camera = cam
    cam.data.clip_start = .02
    scene.render.image_settings.file_format = "PNG"
    spots = [(NAME, (-1.30, -2.9, 1.10), (0, -.06, .64), 62, 760, 760), (NAME + "_face", (-.34, -1.75, 1.27 + low), tuple(HEAD + Vector((0, 0, -.02))), 78, 760, 760)]
    if WHICH == 0:
        spots.append((NAME + "_back", (1.7, 2.6, 1.55), (0, -.02, .66), 58, 760, 760))
    if WHICH == 2:
        spots.append(("all", None, None, 40, 1800, 820))
    for name, eye, target, lens, wide, tall in spots:
        eye, target = (Vector((-.3, -6.4, 1.45)), Vector((-.05, 0, .62))) if eye is None else (BASE + Vector(eye), BASE + Vector(target))
        cam.location, cam.data.lens = eye, lens
        cam.rotation_euler = (target - eye).to_track_quat("-Z", "Y").to_euler()
        scene.render.resolution_x, scene.render.resolution_y = wide, tall
        scene.render.filepath = os.path.join(PROJECT, "Logs", "renders", "gorilla_" + name + ".png")
        bpy.ops.render.render(write_still=True)
    if WHICH == 2:
        look(Vector((0, 0, .66)), Vector((-.6, -5.6, 1.7)))
        redraw()
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(PROJECT, "Tools", "blend", "gorillas.blend"), copy=True)

mine = [o for o in scene.objects if o.name.startswith(NAME) and o.type == "MESH"]
RESULT = f"{NAME}: {len(mine)} pieces, {sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in mine)} triangles, {time.time() - began:.0f} s"
