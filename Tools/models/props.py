# Facility parts and the player ape, laid out in rows, then exported as Props.fbx and Ape.fbx.
import bpy, bmesh, math, os, random
from mathutils import Matrix, Vector, noise

random.seed(4)
window = bpy.context.window_manager.windows[0]
if window.screen.is_animation_playing:
    with bpy.context.temp_override(window=window):
        bpy.ops.screen.animation_cancel(restore_frame=False)
for o in list(bpy.data.objects):
    bpy.data.objects.remove(o, do_unlink=True)

COLOURS = {"Metal": (.10, .12, .12), "Rust": (.16, .07, .03), "Dark": (.02, .02, .022), "Glass": (.10, .16, .14),
           "Yellow": (.35, .22, .03), "Red": (.28, .02, .015), "White": (.42, .43, .40), "Copper": (.35, .15, .06),
           "Lamp": (.9, .8, .6), "Wood": (.13, .075, .035), "Paper": (.45, .42, .33), "Fur": (.10, .085, .075), "Hide": (.17, .13, .11)}


def mat(name):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    s = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    s.inputs["Base Color"].default_value = (*COLOURS[name], 1)
    s.inputs["Roughness"].default_value = .45
    return m


class Part:
    def __init__(self, name):
        self.name, self.bm, self.slots = name, bmesh.new(), []

    def _finish(self, new, material, matrix, bevel):
        if material not in self.slots:
            self.slots.append(material)
        slot = self.slots.index(material)
        if bevel:
            edges = {e for v in new for e in v.link_edges}
            sharp = [e for e in edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > .9]
            r = bmesh.ops.bevel(self.bm, geom=sharp, offset=bevel, segments=1, affect="EDGES", clamp_overlap=True)
            new = list({v for f in r["faces"] for v in f.verts} | {v for v in new if v.is_valid})
            stack, seen = list(new), set(new)
            while stack:
                for e in stack.pop().link_edges:
                    for v in e.verts:
                        if v not in seen:
                            seen.add(v)
                            stack.append(v)
            new = list(seen)
        for f in {f for v in new for f in v.link_faces}:
            f.material_index = slot
        bmesh.ops.transform(self.bm, matrix=matrix, verts=new)
        return self

    def box(self, at, size, material, rot=(0, 0, 0), bevel=.006):
        new = bmesh.ops.create_cube(self.bm, size=1, matrix=Matrix.Diagonal((*size, 1)))["verts"]
        m = Matrix.Translation(at) @ (Matrix.Rotation(math.radians(rot[2]), 4, "Z") @ Matrix.Rotation(math.radians(rot[1]), 4, "Y") @ Matrix.Rotation(math.radians(rot[0]), 4, "X"))
        return self._finish(new, material, m, min(bevel, min(size) * .3))

    def tube(self, a, b, r, material, segments=12, r2=None):
        a, b = Vector(a), Vector(b)
        new = bmesh.ops.create_cone(self.bm, cap_ends=True, segments=segments, radius1=r, radius2=r if r2 is None else r2, depth=(b - a).length)["verts"]
        m = Matrix.Translation((a + b) / 2) @ (b - a).to_track_quat("Z", "Y").to_matrix().to_4x4()
        return self._finish(new, material, m, 0)

    def ball(self, at, r, material, scale=(1, 1, 1), detail=2):
        new = bmesh.ops.create_icosphere(self.bm, subdivisions=detail, radius=r)["verts"]
        return self._finish(new, material, Matrix.Translation(at) @ Matrix.Diagonal((*scale, 1)), 0)

    def done(self, dent=0.0):
        me = bpy.data.meshes.new(self.name)
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        self.bm.to_mesh(me)
        self.bm.free()
        for s in self.slots:
            me.materials.append(mat(s))
        return finish_mesh(self.name, me, dent)


def finish_mesh(name, me, dent=0.0, tile=1.0, smooth=38):
    if dent:
        for v in me.vertices:
            v.co += v.normal * noise.noise(v.co * 4) * dent
    low = min(v.co.z for v in me.vertices)
    tall = max(.2, max(v.co.z for v in me.vertices) - low)
    col = me.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
    for i, v in enumerate(me.vertices):
        g = .55 + .45 * min(1, (v.co.z - low) / tall * 2.2) + noise.noise(v.co * 5) * .16
        g = max(.3, min(1, g))
        col.data[i].color = (g, g * .985, g * .96, 1)
    uv = me.uv_layers.new(name="UVMap")
    for p in me.polygons:
        axis = max(range(3), key=lambda k: abs(p.normal[k]))
        a, b = ((1, 2), (0, 2), (0, 1))[axis]
        for li in p.loop_indices:
            c = me.vertices[me.loops[li].vertex_index].co
            uv.data[li].uv = (c[a] * tile, c[b] * tile)
    me.shade_smooth()
    me.set_sharp_from_angle(angle=math.radians(smooth))
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


P = []


def add(p, dent=0.0):
    P.append(p.done(dent))


def ring(p, centre, r, thick, material, axis="Z", n=16, seg=6):
    """A hoop made of short tubes."""
    c = Vector(centre)
    for i in range(n):
        q = []
        for a in (2 * math.pi * i / n, 2 * math.pi * (i + 1) / n):
            u, w = math.cos(a) * r, math.sin(a) * r
            q.append(c + Vector({"Z": (u, w, 0), "Y": (u, 0, w), "X": (0, u, w)}[axis]))
        p.tube(q[0], q[1], thick, material, seg)
    return p


def bolts(p, spots, out=(0, -1, 0), r=.011, material="Dark"):
    for s in spots:
        p.tube(s, Vector(s) + Vector(out) * r * .9, r, material, 6)
    return p


def wire(p, points, r, material="Dark", seg=6, steps=5):
    """A cable through points, sagging smoothly."""
    pts = [Vector(q) for q in points]
    line = []
    for i in range(len(pts) - 1):
        a, b, c, d = pts[max(0, i - 1)], pts[i], pts[i + 1], pts[min(len(pts) - 1, i + 2)]
        for k in range(steps):
            t = k / steps
            line.append(.5 * ((2 * b) + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    line.append(pts[-1])
    for a, b in zip(line, line[1:]):
        if (b - a).length > 1e-4:
            p.tube(a, b, r, material, seg)
    return p


# ---- things you carry and use
p = Part("Fuse"); p.tube((0, 0, -.11), (0, 0, .11), .038, "Glass", 18)
for s in (-1, 1):
    p.tube((0, 0, s * .095), (0, 0, s * .15), .046, "Copper", 18).tube((0, 0, s * .15), (0, 0, s * .185), .015, "Copper", 10)
    for k in range(3):
        p.tube((0, 0, s * (.103 + k * .016)), (0, 0, s * (.109 + k * .016)), .0485, "Metal", 18)
    bolts(p, [(math.cos(a) * .046, math.sin(a) * .046, s * .118) for a in (0, 2.1, 4.2)], (0, 0, s), .005)
for i in range(9):
    z = -.085 + i * .0212
    p.tube((.010 * math.cos(i * 2.2), .010 * math.sin(i * 2.2), z), (.010 * math.cos((i + 1) * 2.2), .010 * math.sin((i + 1) * 2.2), z + .0212), .0045, "Lamp", 6)
p.box((0, -.0385, 0), (.034, .003, .07), "Paper", bevel=0); add(p)

p = Part("Keycard"); p.box((0, 0, 0), (.13, .006, .085), "White", bevel=.002).box((0, -.0036, .026), (.13, .002, .020), "Red", bevel=0).box((-.038, -.0036, -.012), (.032, .002, .040), "Dark", bevel=0)
p.box((.022, -.0036, .002), (.060, .002, .005), "Dark", bevel=0).box((.014, -.0036, -.010), (.044, .002, .004), "Dark", bevel=0).box((.018, -.0036, -.026), (.018, .002, .014), "Copper", bevel=0).box((0, .0036, .022), (.13, .002, .014), "Dark", bevel=0)
p.box((0, 0, .050), (.030, .004, .020), "Metal", bevel=.001); add(p)

p = Part("KeyReader"); p.box((0, 0, 0), (.16, .07, .26), "Metal", bevel=.010).box((0, -.038, .06), (.11, .01, .06), "Dark").box((0, -.042, -.055), (.12, .012, .012), "Dark").ball((.05, -.038, .108), .010, "Lamp", detail=1).ball((.022, -.038, .108), .010, "Red", detail=1)
for i in range(6):
    p.box((-.034 + (i % 3) * .034, -.040, .006 - (i // 3) * .026), (.024, .010, .018), "White", bevel=.003)
bolts(p, [(a * .068, -.035, b * .118) for a in (-1, 1) for b in (-1, 1)], r=.006)
p.box((0, -.045, -.085), (.13, .018, .010), "Yellow").tube((0, 0, .13), (0, .01, .9), .012, "Metal", 8); add(p)

p = Part("FuseBox"); p.box((0, 0, 0), (.95, .16, .75), "Rust", bevel=.012).box((0, -.07, 0), (.86, .06, .66), "Dark")
for i in (-1, 0, 1):
    for z in (-.20, .20):
        p.box((i * .28, -.11, z), (.13, .05, .05), "Copper").box((i * .28 - .045, -.130, z), (.018, .035, .075), "Copper").box((i * .28 + .045, -.130, z), (.018, .035, .075), "Copper")
        bolts(p, [(i * .28, -.135, z)], r=.012, material="Metal")
    p.box((i * .28, -.103, 0), (.10, .006, .24), "Metal", bevel=0)
    wire(p, [(i * .28, -.11, .23), (i * .28 + .03, -.13, .28), (i * .22, -.09, .33)], .008, "Red" if i else "Yellow")
p.box((-.66, -.18, 0), (.42, .02, .74), "Rust", rot=(0, 0, 38)).box((-.66, -.196, .15), (.17, .006, .14), "Yellow", rot=(0, 0, 38), bevel=0).box((-.53, -.10, 0), (.02, .05, .10), "Dark", rot=(0, 0, 38))
for z in (-.28, .28):
    p.tube((-.485, -.085, z - .04), (-.485, -.085, z + .04), .014, "Metal", 8)
for x in (-.2, .05, .2):
    p.tube((x, 0, .37), (x, 0, 1.4), .025 if x != .05 else .014, "Metal", 10).tube((x, 0, .37), (x, 0, .42), .036, "Dark", 10)
bolts(p, [(a * .44, -.08, b * .34) for a in (-1, 1) for b in (-1, 0, 1)]); add(p, .003)

p = Part("Generator"); p.box((0, 0, .12), (3.0, 1.35, .24), "Rust", bevel=.02).box((-.55, 0, .85), (1.5, 1.0, 1.2), "Metal", bevel=.03)
p.tube((.25, 0, .88), (1.35, 0, .88), .46, "Metal", 28).tube((1.30, 0, .88), (1.42, 0, .88), .50, "Rust", 28)
for i in range(9):
    p.tube((.36 + i * .10, 0, .88), (.385 + i * .10, 0, .88), .485, "Metal", 28)
for i in range(7):
    p.box((-1.05 + i * .17, 0, 1.50), (.05, .86, .16), "Dark")
for r in (.12, .22, .32, .42):
    ring(p, (1.43, 0, .88), r, .010, "Dark", "X", 18)
for i in range(6):
    a = math.pi * i / 3
    p.tube((1.43, 0, .88), (1.43, math.cos(a) * .46, .88 + math.sin(a) * .46), .010, "Dark", 6)
for i in range(4):
    x = -1.1 + i * .36
    p.tube((x, -.50, .8), (x, -.62, .8), .09, "Rust", 14).tube((x, -.60, .8), (x, -.63, .8), .105, "Metal", 14)
    wire(p, [(x, -.62, .8), (x + .02, -.67, .92), (x + .05, -.60, 1.15), (x + .05, -.50, 1.25)], .013)
    bolts(p, [(x + math.cos(a) * .085, -.63, .8 + math.sin(a) * .085) for a in (.8, 2.4, 3.9, 5.5)], r=.010)
p.tube((-.9, .25, 1.4), (-.9, .25, 2.9), .10, "Rust", 16)
for z in (1.5, 2.2, 2.75):
    p.tube((-.9, .25, z), (-.9, .25, z + .08), .135, "Metal", 16)
    bolts(p, [(-.9 + math.cos(a) * .118, .25 + math.sin(a) * .118, z + .08) for a in (0, 1.05, 2.1, 3.15, 4.2, 5.25)], (0, 0, 1), .011)
wire(p, [(-.3, .3, 1.42), (-.3, .3, 1.75), (.1, .3, 1.75), (.4, .3, 1.36)], .045, "Copper", 10)
p.box((.55, -.62, .95), (.55, .12, .50), "Dark", bevel=.012).box((.55, -.685, 1.10), (.42, .02, .09), "Lamp")
for i in range(3):
    p.tube((.39 + i * .16, -.68, .95), (.39 + i * .16, -.70, .95), .050, "White", 16).box((.39 + i * .16, -.703, .965), (.006, .004, .040), "Red", rot=(0, 25 - i * 30, 0), bevel=0)
    ring(p, (.39 + i * .16, -.70, .95), .052, .006, "Metal", "Y", 14, 5)
for i in range(5):
    p.tube((.37 + i * .09, -.68, .80), (.37 + i * .09, -.705, .80), .016, ("Red", "Yellow", "White", "White", "Red")[i], 10)
for s in (-1, 1):
    p.tube((-1.35, s * .60, .24), (-1.35, s * .60, .72), .020, "Yellow", 8).tube((-.02, s * .60, .24), (-.02, s * .60, .55), .020, "Yellow", 8)
p.tube((-1.35, -.60, .72), (-1.35, .60, .72), .020, "Yellow", 8)
for i in range(12):
    p.box((-1.38 + i * .25, -.68, .12), (.12, .012, .20), "Yellow" if i % 2 else "Dark", rot=(0, 28, 0), bevel=0)
bolts(p, [(-1.25 + i * .235, -.50, z) for i in range(7) for z in (.30, 1.40)], r=.014)
p.box((-.55, -.505, 1.18), (.52, .012, .15), "White", bevel=0).box((-.55, -.513, 1.20), (.44, .006, .05), "Red", bevel=0); add(p, .004)

p = Part("Lever"); p.tube((0, 0, 0), (0, 0, .42), .020, "Metal", 12).tube((0, 0, .36), (0, 0, .52), .032, "Red", 16).tube((-.06, 0, 0), (.06, 0, 0), .040, "Dark", 16)
for i in range(5):
    p.tube((0, 0, .375 + i * .028), (0, 0, .383 + i * .028), .035, "Dark", 16)
p.ball((0, 0, .525), .034, "Red").box((-.055, 0, 0), (.012, .11, .13), "Rust").box((.055, 0, 0), (.012, .11, .13), "Rust").tube((.022, 0, .08), (.022, 0, .33), .007, "Metal", 6); add(p)

p = Part("Bottle"); p.tube((0, 0, -.12), (0, 0, .04), .038, "Glass", 16).tube((0, 0, .04), (0, 0, .085), .038, "Glass", 16, .014).tube((0, 0, .085), (0, 0, .135), .014, "Glass", 12).tube((0, 0, .125), (0, 0, .140), .017, "Glass", 12).tube((0, 0, -.075), (0, 0, .015), .0388, "Paper", 16)
p.tube((0, 0, -.045), (0, 0, -.020), .0392, "Red", 16).tube((0, 0, -.122), (0, 0, -.112), .034, "Glass", 16); add(p)

# ---- furniture
p = Part("Locker"); p.box((0, .23, .98), (.62, .02, 1.92), "Rust")
for s in (-1, 1):
    p.box((s * .30, 0, .98), (.02, .46, 1.92), "Metal")
p.box((0, 0, 1.94), (.62, .48, .02), "Metal").box((0, 0, .03), (.62, .48, .05), "Metal").box((0, 0, 1.6), (.58, .44, .015), "Metal").box((-.42, -.38, .98), (.03, .56, 1.86), "Metal", rot=(0, 0, 24))
for z0 in (1.52, .32):
    for i in range(5):
        p.box((-.40, -.38, z0 + i * .045), (.05, .26, .012), "Dark", rot=(0, 0, 24))
p.box((-.345, -.535, 1.02), (.035, .035, .17), "Dark", rot=(0, 0, 24)).box((-.372, -.42, 1.40), (.012, .13, .06), "White", rot=(0, 0, 24))
for z in (.25, 1.0, 1.72):
    p.tube((-.305, -.225, z - .05), (-.305, -.225, z + .05), .013, "Metal", 8)
p.tube((-.28, 0, 1.52), (.28, 0, 1.52), .012, "Metal", 8)
wire(p, [(.08, 0, 1.52), (.08, 0, 1.46), (.10, 0, 1.43)], .004, "Metal")
wire(p, [(-.08, 0, 1.35), (.10, 0, 1.43), (.26, 0, 1.35)], .006, "Dark")
p.box((.10, .02, 1.12), (.30, .10, .55), "Wood", bevel=.03).box((-.12, .03, .12), (.11, .27, .11), "Dark", bevel=.02).box((.03, .03, .12), (.11, .27, .11), "Dark", bevel=.02).box((.12, .05, 1.70), (.24, .20, .15), "Paper", rot=(0, 0, 11)); add(p, .003)

p = Part("Desk"); p.box((0, 0, .75), (1.6, .75, .05), "Wood", bevel=.008).box((-.55, 0, .37), (.42, .68, .70), "Metal").box((.75, 0, .37), (.05, .68, .70), "Metal").box((.1, .32, .50), (1.25, .02, .42), "Metal")
for i in range(3):
    p.box((-.55, -.35, .15 + i * .22), (.38, .02, .19), "Rust").box((-.55, -.375, .17 + i * .22), (.14, .012, .016), "Dark").box((-.62, -.365, .17 + i * .22), (.012, .03, .016), "Dark").box((-.48, -.365, .17 + i * .22), (.012, .03, .016), "Dark").box((-.55, -.363, .215 + i * .22), (.09, .004, .03), "Paper", bevel=0)
for i in range(6):
    p.box((.30 + .012 * (i % 3), -.10, .778 + i * .003), (.30, .21, .002), "Paper", rot=(0, 0, 17 + i * 5), bevel=0)
p.box((.1, .1, .782), (.21, .30, .004), "Paper", rot=(0, 0, -9), bevel=0).box((.62, .18, .81), (.20, .26, .07), "Red", rot=(0, 0, 6)).box((.62, .18, .86), (.19, .25, .035), "Dark", rot=(0, 0, -4))
p.tube((-.02, -.20, .775), (-.02, -.20, .865), .038, "White", 14).tube((.42, -.24, .782), (.54, -.20, .782), .004, "Red", 6)
p.tube((-.62, .22, .775), (-.62, .22, .80), .075, "Dark", 16).tube((-.62, .22, .80), (-.66, .20, 1.03), .010, "Metal", 8).tube((-.66, .20, 1.03), (-.52, .06, 1.18), .010, "Metal", 8).tube((-.52, .06, 1.18), (-.46, .00, 1.10), .035, "Rust", 14, .075); add(p, .003)

p = Part("Monitor"); p.box((0, .05, .21), (.46, .36, .38), "White", bevel=.025).box((0, -.130, .22), (.41, .02, .32), "White", bevel=.008).box((0, -.137, .235), (.34, .014, .25), "Dark", bevel=.006).box((0, .05, .01), (.30, .28, .03), "White")
for i in range(6):
    p.box((0, .06 + i * .024, .402), (.30, .010, .006), "Dark", bevel=0)
for i in range(4):
    p.tube((.07 + i * .032, -.138, .078), (.07 + i * .032, -.150, .078), .009, "Dark", 10)
p.ball((-.17, -.140, .078), .006, "Red", detail=1)
wire(p, [(.05, .22, .12), (.07, .235, .05), (.12, .22, .01)], .008); add(p)

p = Part("Chair"); p.box((0, 0, .46), (.44, .44, .05), "Dark", bevel=.015).box((0, .22, .78), (.42, .04, .36), "Dark", rot=(-8, 0, 0), bevel=.012).box((.05, -.05, .487), (.16, .12, .004), "Paper", rot=(0, 0, 24), bevel=0)
for a in (-1, 1):
    for b in (-1, 1):
        p.tube((a * .20, b * .20, 0), (a * .18, b * .18, .45), .013, "Metal", 8).tube((a * .20, b * .20, 0), (a * .20, b * .20, .025), .018, "Dark", 8)
    p.tube((a * .18, .20, .45), (a * .18, .24, .95), .013, "Metal", 8).tube((a * .19, -.19, .20), (a * .19, .19, .20), .009, "Metal", 6)
    bolts(p, [(a * .18, .205, .70), (a * .18, .200, .86)], r=.009, material="Metal")
p.tube((-.19, .19, .20), (.19, .19, .20), .009, "Metal", 6); add(p)

p = Part("LabBench"); p.box((0, 0, .90), (2.4, .85, .06), "White", bevel=.010).box((0, .05, .45), (2.3, .70, .84), "Metal").box((0, .40, .99), (2.4, .03, .12), "White").box((0, .03, .04), (2.24, .62, .08), "Dark")
for i in range(4):
    x = -.86 + i * .57
    p.box((x, -.31, .38), (.53, .03, .56), "White", bevel=.008).box((x, -.31, .76), (.53, .03, .16), "White", bevel=.008).box((x, -.345, .76), (.16, .014, .014), "Dark").box((x - .07, -.335, .76), (.012, .03, .014), "Dark").box((x + .07, -.335, .76), (.012, .03, .014), "Dark").box((x + .20, -.34, .52), (.016, .025, .13), "Dark")
p.box((.6, 0, .925), (.52, .42, .02), "Dark").box((.6, 0, .934), (.56, .46, .008), "Metal").box((.6, 0, .942), (.46, .36, .006), "Dark", bevel=0)
wire(p, [(.6, .28, .93), (.6, .28, 1.24), (.6, .16, 1.32), (.6, .06, 1.20)], .015, "Metal", 10)
for s in (-1, 1):
    p.tube((.6 + s * .09, .28, .93), (.6 + s * .09, .28, .99), .014, "Metal", 10).box((.6 + s * .09, .28, .995), (.07, .016, .012), "Red" if s > 0 else "Glass")
for i, (r, h) in enumerate(((.045, .16), (.032, .20), (.055, .11), (.028, .13))):
    x = -.95 + i * .15
    p.tube((x, .20, .93), (x, .20, .93 + h * .7), r, "Glass", 14).tube((x, .20, .93 + h * .7), (x, .20, .93 + h), r, "Glass", 14, r * .4)
p.box((-.25, .12, .955), (.22, .16, .05), "Dark", bevel=.01).tube((-.25, .17, .97), (-.25, .17, 1.18), .022, "White", 10).tube((-.25, .16, 1.15), (-.25, .06, 1.24), .024, "Dark", 12).tube((-.25, .10, 1.10), (-.25, .10, 1.02), .018, "Metal", 10).box((-.25, .09, 1.0), (.10, .10, .010), "Metal")
p.box((.08, -.14, .933), (.30, .21, .004), "Paper", rot=(0, 0, 12), bevel=0).box((1.0, .1, .965), (.22, .26, .06), "Yellow", rot=(0, 0, -8)); add(p, .002)

p = Part("Tank"); p.tube((0, 0, 0), (0, 0, .30), .58, "Metal", 28).tube((0, 0, .30), (0, 0, 2.15), .47, "Glass", 28).tube((0, 0, 2.15), (0, 0, 2.45), .58, "Rust", 28)
for z, r, m in ((.05, .60, "Rust"), (.27, .60, "Rust"), (.33, .505, "Dark"), (1.2, .490, "Metal"), (2.12, .505, "Dark"), (2.18, .60, "Metal"), (2.42, .60, "Metal")):
    p.tube((0, 0, z - .02), (0, 0, z + .02), r, m, 28)
for i in range(4):
    a = math.pi / 2 * i + .4
    p.tube((math.cos(a) * .52, math.sin(a) * .52, .25), (math.cos(a) * .52, math.sin(a) * .52, 2.2), .025, "Metal", 8)
for i in range(12):
    a = math.pi / 6 * i
    for z in (.30, 2.45):
        p.tube((math.cos(a) * .54, math.sin(a) * .54, z), (math.cos(a) * .54, math.sin(a) * .54, z + .018), .018, "Dark", 6)
p.tube((.2, 0, 2.4), (.2, 0, 3.1), .07, "Rust", 14).tube((.2, 0, 2.60), (.2, 0, 2.66), .10, "Metal", 14).tube((-.24, .1, 2.4), (-.24, .1, 3.1), .035, "Copper", 10)
p.box((0, -.585, .16), (.30, .04, .16), "Dark").box((-.05, -.608, .18), (.12, .006, .06), "Lamp", bevel=0).tube((.09, -.60, .17), (.09, -.615, .17), .022, "Red", 12)
wire(p, [(.05, .02, 2.15), (.10, -.05, 1.75), (-.06, .06, 1.40), (.02, 0, 1.05)], .016); add(p, .002)

p = Part("Barrel"); p.tube((0, 0, 0), (0, 0, .88), .29, "Rust", 24)
for z in (.02, .30, .58, .86):
    p.tube((0, 0, z - .015), (0, 0, z + .015), .305, "Rust", 24)
for i in range(6):
    p.tube((0, 0, .09 + i * .033), (0, 0, .097 + i * .033), .294, "Metal", 24).tube((0, 0, .65 + i * .030), (0, 0, .657 + i * .030), .294, "Metal", 24)
p.tube((.14, 0, .87), (.14, 0, .905), .035, "Dark", 12).tube((-.16, .05, .87), (-.16, .05, .895), .020, "Metal", 10)
p.box((0, -.296, .44), (.20, .010, .20), "Yellow", rot=(0, 45, 0), bevel=0).box((0, -.303, .44), (.035, .006, .12), "Dark", bevel=0); add(p, .010)

p = Part("Crate"); p.box((0, 0, .40), (.72, .72, .72), "Wood")
for s in (-1, 1):
    for i in range(5):
        z = .11 + i * .145
        p.box((0, s * .368, z), (.74, .022, .132), "Wood", bevel=.005).box((s * .368, 0, z), (.022, .74, .132), "Wood", bevel=.005)
    for z in (.07, .73):
        p.box((0, s * .39, z), (.80, .03, .10), "Wood").box((s * .39, 0, z), (.03, .80, .10), "Wood")
        bolts(p, [(k * .35, s * .405, z) for k in (-1, 1)], (0, s, 0), .010, "Metal")
        bolts(p, [(s * .405, k * .35, z) for k in (-1, 1)], (s, 0, 0), .010, "Metal")
    for k in (-1, 1):
        p.box((k * .355, s * .39, .40), (.09, .028, .60), "Wood").box((s * .39, k * .355, .40), (.028, .09, .60), "Wood")
    p.box((0, s * .388, .40), (.88, .02, .085), "Wood", rot=(0, 40, 0))
for i in range(5):
    p.box((-.31 + i * .155, 0, .785), (.145, .79, .022), "Wood", bevel=.005)
for k in (-1, 1):
    for s in (-1, 1):
        p.box((k * .385, s * .385, .775), (.07, .07, .05), "Metal", bevel=.008)
add(p, .003)

p = Part("Shelf")
for a in (-1, 1):
    for b in (-1, 1):
        p.box((a * .85, b * .24, 1.05), (.04, .04, 2.1), "Rust")
        bolts(p, [(a * .85, b * .24 - .020, .18 + i * .60) for i in range(4)], r=.010, material="Metal")
    p.tube((a * .85, -.24, .25), (a * .85, .24, .95), .008, "Metal", 6).tube((a * .85, .24, 1.0), (a * .85, -.24, 1.75), .008, "Metal", 6)
for i in range(4):
    p.box((0, 0, .18 + i * .60), (1.74, .52, .022), "Metal").box((0, -.255, .165 + i * .60), (1.70, .014, .05), "Rust").box((0, .255, .165 + i * .60), (1.70, .014, .05), "Rust")
for at, size, turn in (((-.5, 0, .92), (.36, .32, .26), 8), ((.3, .02, 1.53), (.42, .30, .28), -12), ((-.42, .03, 1.50), (.30, .28, .22), 5), ((-.40, .02, 1.70), (.26, .24, .16), -14)):
    p.box(at, size, "Paper", rot=(0, 0, turn)).box((at[0], at[1], at[2] + size[2] / 2), (size[0] * 1.01, .05, .006), "Wood", rot=(0, 0, turn), bevel=0)
p.tube((.6, 0, .79), (.6, 0, 1.04), .09, "Red", 16).tube((.6, 0, 1.04), (.6, 0, 1.055), .094, "Metal", 16).tube((.36, .06, .79), (.36, .06, .97), .065, "White", 14).tube((.36, .06, .97), (.36, .06, .985), .068, "Metal", 14)
for i in range(7):
    p.box((-.60 + i * .055, .04, .32), (.040, .24, .26 + .02 * (i % 3)), ("Red", "Paper", "Dark", "Yellow", "Paper", "Dark", "Red")[i], rot=(0, 5 if i == 6 else 0, 0), bevel=.003)
p.box((.35, 0, .27), (.46, .26, .17), "Metal", bevel=.012).box((.35, 0, .37), (.20, .02, .03), "Dark").box((.62, 0, 2.05), (.30, .26, .10), "Dark", rot=(0, 0, 14))
ring(p, (-.35, 0, 2.03), .15, .020, "Dark", "Z", 16).tube((.05, .05, 2.0), (.05, .05, 2.10), .055, "Copper", 14); add(p, .002)

p = Part("Pipe"); p.tube((0, 0, 0), (0, 0, 2), .10, "Rust", 16)
for z in (.05, 1.95):
    p.tube((0, 0, z - .03), (0, 0, z + .03), .145, "Metal", 16)
    bolts(p, [(math.cos(a) * .122, math.sin(a) * .122, z + (.03 if z < 1 else -.03)) for a in (.4, 1.45, 2.5, 3.55, 4.6, 5.65)], (0, 0, 1 if z < 1 else -1), .013)
p.tube((0, 0, .98), (0, 0, 1.02), .112, "Dark", 16); add(p, .004)

p = Part("Valve"); p.tube((0, 0, 0), (0, -.20, 0), .022, "Metal", 10).tube((0, .02, 0), (0, -.05, 0), .060, "Rust", 14).tube((0, -.19, 0), (0, -.225, 0), .034, "Metal", 12)
ring(p, (0, -.2, 0), .17, .017, "Red", "Y", 20, 8)
for i in range(5):
    a = 2 * math.pi * i / 5
    p.tube((0, -.2, 0), (math.cos(a) * .17, -.2, math.sin(a) * .17), .010, "Red", 8)
bolts(p, [(math.cos(a) * .045, -.05, math.sin(a) * .045) for a in (.8, 2.4, 3.9, 5.5)], r=.009); add(p)

p = Part("LampCage"); p.box((0, 0, -.02), (.62, .20, .04), "Metal", bevel=.010).tube((-.24, 0, -.085), (.24, 0, -.085), .035, "Lamp", 14)
for s in (-1, 1):
    p.tube((s * .235, 0, -.085), (s * .275, 0, -.085), .040, "White", 12).box((s * .268, 0, -.055), (.03, .05, .06), "Metal")
    p.tube((-.28, s * .055, -.14), (.28, s * .055, -.14), .005, "Dark", 5)
for i in range(6):
    x = -.27 + i * .108
    p.tube((x, -.08, -.03), (x, -.055, -.14), .005, "Dark", 5).tube((x, .08, -.03), (x, .055, -.14), .005, "Dark", 5).tube((x, -.055, -.14), (x, .055, -.14), .005, "Dark", 5)
add(p)

p = Part("VentGrate")
for s in (-1, 1):
    p.box((0, 0, s * .47), (1.0, .05, .06), "Metal").box((s * .47, 0, 0), (.06, .05, 1.0), "Metal")
for i in range(9):
    p.box((0, 0, -.38 + i * .095), (.90, .04, .02), "Rust", rot=(35, 0, 0), bevel=0)
p.box((0, .015, 0), (.03, .02, .92), "Metal")
bolts(p, [(a * .47, -.025, b * .47) for a in (-1, 0, 1) for b in (-1, 1)], r=.013); add(p, .002)

p = Part("DoorFrame")
for s in (-1, 1):
    p.box((s * 1.08, 0, 1.25), (.16, .44, 2.5), "Rust", bevel=.012).box((s * 1.005, 0, 1.25), (.02, .12, 2.46), "Dark")
    for f in (-1, 1):
        bolts(p, [(s * 1.10, f * .22, z) for z in (.15, .75, 1.35, 1.95, 2.4)], (0, f, 0), .018)
        for i in range(3):
            p.box((s * 1.08, f * .223, .55 + i * .22), (.15, .008, .075), "Yellow" if i % 2 == 0 else "Dark", rot=(0, s * 30, 0), bevel=0)
p.box((0, 0, 2.58), (2.32, .44, .16), "Rust", bevel=.012)
for f in (-1, 1):
    p.box((0, f * .23, 2.58), (.62, .03, .11), "Dark").box((0, f * .247, 2.58), (.56, .006, .07), "White", bevel=0)
    p.box((.72, f * .235, 2.58), (.14, .05, .07), "Metal").ball((.72, f * .265, 2.58), .024, "Red", detail=1)
add(p, .003)

p = Part("BlastDoor"); p.box((0, 0, 1.24), (2.0, .26, 2.46), "Metal", bevel=.03)
for f in (-1, 1):
    for x in (-.78, 0, .78):
        p.box((x, f * .15, 1.24), (.12, .05, 2.3), "Rust", bevel=.012)
        bolts(p, [(x, f * .175, .25 + k * .33) for k in range(7)], (0, f, 0), .020)
    for z in (.42, 2.06):
        p.box((0, f * .148, z), (1.9, .045, .12), "Rust", bevel=.012)
    for i in range(10):
        p.box((-.9 + i * .2, f * .135, .16), (.10, .02, .22), "Yellow" if i % 2 else "Dark", rot=(0, 24, 0), bevel=0)
    p.tube((0, f * .17, 1.3), (0, f * .23, 1.3), .27, "Rust", 24)
    ring(p, (0, f * .25, 1.3), .21, .020, "Metal", "Y", 24, 8)
    for i in range(6):
        a = math.pi * i / 3
        p.tube((0, f * .24, 1.3), (math.cos(a) * .21, f * .25, 1.3 + math.sin(a) * .21), .014, "Metal", 8)
        p.tube((math.cos(a) * .27, f * .165, 1.3 + math.sin(a) * .27), (math.cos(a) * .52, f * .165, 1.3 + math.sin(a) * .52), .026, "Metal", 10)
    p.box((.42, f * .14, 1.80), (.40, .012, .20), "White", bevel=0).box((.42, f * .147, 1.83), (.34, .006, .06), "Red", bevel=0)
add(p, .002)

p = Part("Rubble")
for i in range(34):
    a, r, s = random.uniform(0, 6.28), random.uniform(0, .75), random.choice((.05, .07, .10, .16, .24))
    p.box((math.cos(a) * r, math.sin(a) * r, s * .3), (s, s * random.uniform(.6, 1.3), s * random.uniform(.4, .8)), "White", rot=[random.uniform(0, 180) for _ in range(3)], bevel=.02)
for i in range(4):
    a = random.uniform(0, 6.28)
    wire(p, [(math.cos(a) * .2, math.sin(a) * .2, .05), (math.cos(a) * .35, math.sin(a) * .35, .24), (math.cos(a + .4) * .52, math.sin(a + .4) * .52, .33)], .009, "Rust")
add(p, .02)

# ---- the building itself
p = Part("Beam"); p.box((0, 0, -.02), (2.0, .20, .025), "Rust", bevel=.004).box((0, 0, -.24), (2.0, .20, .025), "Rust", bevel=.004).box((0, 0, -.13), (2.0, .022, .22), "Rust", bevel=0)
for x in (-.9, -.3, .3, .9):
    for s in (-1, 1):
        bolts(p, [(x, s * .06, -.253)], (0, 0, -1), .014)
    p.box((x, 0, -.13), (.016, .16, .20), "Rust", bevel=0)
add(p, .002)

p = Part("Column"); p.box((0, 0, 1.6), (.34, .20, 3.2), "White", bevel=.025).box((0, 0, .10), (.42, .26, .20), "Metal", bevel=.012)
for i in range(4):
    p.box((0, -.102, .32 + i * .16), (.33, .006, .08), "Yellow" if i % 2 == 0 else "Dark", bevel=0)
bolts(p, [(a * .17, -.13, z) for a in (-1, 1) for z in (.05, .15)], r=.016); add(p, .010)

p = Part("WallBox"); p.box((0, .06, 0), (.42, .16, .56), "Metal", bevel=.012).box((0, -.028, 0), (.38, .02, .52), "Metal", bevel=.008).box((.14, -.045, 0), (.03, .02, .09), "Dark").box((-.03, -.040, .14), (.15, .004, .13), "Yellow", bevel=0).box((-.03, -.043, .14), (.03, .004, .08), "Dark", rot=(0, 20, 0), bevel=0)
for x in (-.12, 0, .12):
    p.tube((x, .07, .27), (x, .07, 1.35), .016, "Metal", 8).tube((x, .07, .27), (x, .07, .30), .024, "Dark", 8)
wire(p, [(-.08, .05, -.28), (-.10, .02, -.50), (.04, .03, -.62), (.10, .05, -.95)], .012)
bolts(p, [(a * .17, -.038, b * .235) for a in (-1, 1) for b in (-1, 1)], r=.008); add(p, .002)

p = Part("CableTray")
for s in (-1, 1):
    p.box((0, s * .14, 0), (2.0, .012, .06), "Metal", bevel=0)
for i in range(7):
    p.box((-.90 + i * .30, 0, -.022), (.03, .28, .010), "Metal", bevel=0)
for i, (y, r, m) in enumerate(((-.09, .020, "Dark"), (-.045, .015, "Red"), (0, .022, "Dark"), (.045, .014, "Yellow"), (.09, .019, "Dark"))):
    wire(p, [(-1, y, .004), (-.5, y + .014 * (-1) ** i, .012), (0, y - .010, .002), (.5, y + .012, .014), (1, y, .004)], r, m, 6, 3)
wire(p, [(.30, .10, 0), (.36, .13, -.20), (.42, .10, -.34), (.50, .09, -.22), (.56, .06, 0)], .013)
for x in (-.7, .7):
    p.tube((x, 0, -.02), (x, 0, .30), .007, "Metal", 6)
add(p)

p = Part("Papers")
for i in range(15):
    p.box((random.uniform(-.65, .65), random.uniform(-.5, .5), .004 + i * .0009), (.21, .297, .0012), "Paper", rot=(random.uniform(-2, 2), random.uniform(-2, 2), random.uniform(0, 180)), bevel=0)
p.box((.2, .1, .022), (.23, .31, .025), "Red", rot=(0, 0, 30), bevel=.003); add(p)

p = Part("Shards")
for i in range(26):
    a, r, s = random.uniform(0, 6.28), random.uniform(0, .6), random.uniform(.03, .11)
    p.box((math.cos(a) * r, math.sin(a) * r, .008), (s, s * random.uniform(.4, 1), .008), "Glass" if i % 3 else "White", rot=(random.uniform(-14, 14), random.uniform(-14, 14), random.uniform(0, 180)), bevel=0)
add(p)

p = Part("SignPlate"); p.box((0, 0, 0), (1.0, .025, .30), "Dark", bevel=.006).box((0, -.012, .128), (.98, .006, .02), "Yellow", bevel=0).box((0, -.012, -.128), (.98, .006, .02), "Yellow", bevel=0)
bolts(p, [(a * .46, -.012, b * .10) for a in (-1, 1) for b in (-1, 1)], r=.010, material="Metal"); add(p)

p = Part("Drain"); p.box((0, 0, .004), (.62, .62, .012), "Metal", bevel=.003).box((0, 0, .008), (.52, .52, .008), "Dark", bevel=0)
for i in range(9):
    p.box((-.22 + i * .055, 0, .013), (.020, .52, .008), "Rust", bevel=0)
add(p)

p = Part("Cot"); p.box((0, 0, .42), (.78, 1.90, .13), "White", bevel=.035).box((0, .72, .53), (.52, .34, .11), "Paper", bevel=.04).box((.02, -.42, .495), (.82, 1.02, .05), "Wood", rot=(0, 2, 2), bevel=.02)
for a in (-1, 1):
    p.tube((a * .39, -.96, .33), (a * .39, .96, .33), .018, "Metal", 8)
    for b in (-1, 1):
        p.tube((a * .39, b * .96, 0), (a * .39, b * .96, .72), .018, "Metal", 8).ball((a * .39, b * .96, .73), .024, "Metal", detail=1)
for b in (-1, 1):
    p.tube((-.39, b * .96, .70), (.39, b * .96, .70), .014, "Metal", 8).tube((-.39, b * .96, .55), (.39, b * .96, .55), .010, "Metal", 8)
add(p, .004)

p = Part("Whiteboard"); p.box((0, 0, 0), (1.6, .03, 1.0), "White", bevel=.004)
for s in (-1, 1):
    p.box((0, -.008, s * .50), (1.66, .05, .04), "Metal").box((s * .81, -.008, 0), (.04, .05, 1.04), "Metal")
p.box((0, -.06, -.52), (1.0, .10, .015), "Metal")
for i, m in enumerate(("Red", "Dark", "Red")):
    p.tube((-.3 + i * .16, -.07, -.505), (-.18 + i * .16, -.06, -.505), .009, m, 8)
wire(p, [(-.65, -.018, .30), (-.40, -.018, .34), (-.30, -.018, .15), (-.55, -.018, .08), (-.62, -.018, .22)], .004, "Dark", 4)
wire(p, [(-.28, -.018, .20), (0, -.018, .24), (.20, -.018, .05)], .004, "Red", 4)
for i in range(6):
    p.box((.42, -.017, .36 - i * .09), (.52 - .10 * (i % 3), .003, .012), "Dark", bevel=0)
p.box((.1, -.020, -.24), (.21, .004, .29), "Paper", rot=(0, 6, 0), bevel=0).box((-.42, -.020, -.22), (.29, .004, .21), "Paper", rot=(0, -5, 0), bevel=0); add(p)

p = Part("AirUnit"); p.box((0, 0, 0), (1.5, .62, .46), "Metal", bevel=.015)
for i in range(8):
    p.box((-.2, -.315, -.17 + i * .048), (.92, .02, .012), "Dark", rot=(28, 0, 0), bevel=0)
for r in (.06, .11, .16):
    ring(p, (.52, -.315, 0), r, .007, "Dark", "Y", 16, 5)
p.box((.52, -.312, 0), (.34, .008, .34), "Rust", bevel=0)
for x in (-.65, .65):
    for y in (-.24, .24):
        p.tube((x, y, .2), (x, y, .62), .010, "Metal", 6)
p.tube((-.75, 0, .02), (-1.05, 0, .02), .15, "Metal", 16).tube((-.98, 0, .02), (-1.02, 0, .02), .165, "Dark", 16)
bolts(p, [(-.70 + i * .28, -.31, z) for i in range(6) for z in (-.20, .205)], r=.010); add(p, .003)

p = Part("Extinguisher"); p.tube((0, 0, .06), (0, 0, .48), .078, "Red", 18).ball((0, 0, .48), .078, "Red", (1, 1, .7)).tube((0, 0, .52), (0, 0, .58), .024, "Dark", 10).box((0, -.03, .60), (.03, .14, .018), "Dark").box((0, -.03, .575), (.026, .12, .012), "Metal", rot=(10, 0, 0)).box((0, -.079, .32), (.09, .006, .14), "White", bevel=0)
wire(p, [(0, .03, .57), (.10, .02, .50), (.11, 0, .25), (.085, -.02, .14)], .012)
p.box((0, .085, .34), (.16, .02, .40), "Metal").tube((0, 0, .32), (0, 0, .335), .082, "Dark", 18); add(p)

# ---- the lobby computer. The game adds its keys and screen text, so these sizes match RoomComputer.cs.
p = Part("Terminal"); p.box((0, .10, .33), (1.16, .52, .66), "Metal", bevel=.016).box((0, .06, .04), (1.10, .50, .08), "Dark")
p.box((0, -.12, .76), (1.12, .52, .050), "Dark", rot=(25, 0, 0), bevel=.010)
for s in (-1, 1):
    p.box((s * .575, -.06, .755), (.030, .60, .22), "White", rot=(25, 0, 0), bevel=.012)
    for i in range(7):
        p.box((s * .583, .02 + i * .035, .36), (.006, .014, .34), "Dark", bevel=0)
p.box((0, .20, .74), (1.14, .34, .20), "Metal", bevel=.012).tube((0, .28, .82), (0, .28, .98), .12, "Dark", 18)
p.box((0, .28, 1.22), (.80, .42, .60), "White", bevel=.040).box((0, .33, 1.22), (.62, .50, .44), "White", bevel=.05)
for s in (-1, 1):
    p.box((0, .035, 1.22 + s * .245), (.78, .05, .07), "White", bevel=.012).box((s * .345, .035, 1.22), (.09, .05, .44), "White", bevel=.012)
p.box((0, .040, 1.22), (.62, .024, .44), "Dark", bevel=.006)
for i in range(9):
    p.box((0, .16 + i * .036, 1.522), (.52, .014, .006), "Dark", bevel=0)
p.box((.30, .012, .965), (.13, .012, .020), "Dark").ball((-.33, .012, .975), .009, "Red", detail=1).ball((-.30, .012, .975), .009, "Lamp", detail=1)
for i in range(3):
    p.tube((.05 + i * .055, .015, .975), (.05 + i * .055, -.006, .975), .014, "Dark", 12)
p.box((-.28, -.165, .42), (.42, .014, .30), "Metal", bevel=.006).box((-.12, -.180, .42), (.02, .02, .10), "Dark").box((.28, -.165, .50), (.42, .014, .13), "Dark", bevel=.004).box((.28, -.175, .50), (.30, .006, .014), "White", bevel=0).box((.43, -.178, .465), (.04, .012, .016), "Lamp")
for i in range(6):
    p.box((.28, -.162, .20 + i * .032), (.40, .008, .012), "Dark", bevel=0)
bolts(p, [(a * .54, -.160, z) for a in (-1, 1) for z in (.12, .36, .60)], r=.012, material="Metal")
wire(p, [(.30, .48, 1.15), (.42, .54, .90), (.36, .50, .45), (.44, .44, .10), (.62, .38, .02)], .018)
wire(p, [(-.24, .50, 1.10), (-.34, .55, .80), (-.30, .48, .40), (-.50, .42, .03)], .013, "Red")
p.box((-.42, -.012, 1.42), (.09, .004, .09), "Yellow", rot=(0, 7, 0), bevel=0); add(p, .0015)

# ---- layout
x = 0
for i, ob in enumerate(P):
    ob["spot"] = (i % 8) * 3.2 - 11
    ob.location = (ob["spot"], (i // 8) * 3.4, 0)


# The ape: round, heavy shapes grown from sticks, split so Unity can place head, chest, arms and hands.
def grow(name, points, links, material, voxel, tris, sculpt=None, nails=()):
    me = bpy.data.meshes.new(name + "Sticks")
    me.from_pydata([q[0] for q in points], links, [])
    ob = bpy.data.objects.new(name + "Sticks", me)
    bpy.context.scene.collection.objects.link(ob)
    ob.modifiers.new("s", "SKIN")
    for i, q in enumerate(points):
        me.skin_vertices[0].data[i].radius = q[1]
    me.skin_vertices[0].data[0].use_root = True
    ob.modifiers.new("d", "SUBSURF").levels = 2
    m = ob.modifiers.new("r", "REMESH")
    m.mode, m.voxel_size = "VOXEL", voxel
    d = ob.modifiers.new("t", "DECIMATE")
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    count = sum(len(f.vertices) - 2 for f in ob.evaluated_get(dg).data.polygons)
    d.ratio = min(1, tris / count)
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    final = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), depsgraph=dg)
    final.name = name
    bpy.data.objects.remove(ob, do_unlink=True)
    final.materials.clear()
    for s in ("Fur", "Hide"):
        final.materials.append(mat(s))
    for f in final.polygons:
        f.material_index = 1 if material == "Hide" else 0
    if sculpt:
        sculpt(final)
    if nails:
        final.materials.append(mat("Dark"))
        b = bmesh.new()
        b.from_mesh(final)
        for at, size in nails:
            new = bmesh.ops.create_icosphere(b, subdivisions=2, radius=1, matrix=Matrix.Translation(at) @ Matrix.Diagonal((*size, 1)))["verts"]
            for f in {f for v in new for f in v.link_faces}:
                f.material_index = 2
        b.to_mesh(final)
        b.free()
    return finish_mesh(name, final, tile=3.0, smooth=180)


def ape_head():
    """Skull, crest, brow, muzzle and jaw as overlapping shapes, melted together and then detailed."""
    p = Part("ApeHeadShapes")
    for at, size in (((0, .025, .055), (.098, .122, .098)), ((0, .045, .135), (.036, .088, .044)), ((0, -.078, .064), (.084, .034, .019)),
                     ((0, -.098, -.040), (.060, .064, .047)), ((0, -.070, -.086), (.056, .064, .030)), ((0, -.052, .012), (.074, .050, .055)),
                     ((0, -.128, .002), (.031, .024, .015)), ((0, .045, -.060), (.082, .080, .070)),
                     ((-.106, .020, .030), (.016, .026, .034)), ((.106, .020, .030), (.016, .026, .034))):
        p.ball(at, 1, "Fur", size, 3)
    ob = p.done()
    for kind, settings in (("REMESH", dict(mode="VOXEL", voxel_size=.0048)), ("SMOOTH", dict(factor=.5, iterations=7))):
        m = ob.modifiers.new(kind, kind)
        for k, v in settings.items():
            setattr(m, k, v)
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), depsgraph=dg)
    bpy.data.objects.remove(ob, do_unlink=True)

    def g(d, w):
        return math.exp(-(d / w) ** 2)

    for v in me.vertices:
        c = v.co
        bare = (c.x / .070) ** 2 + ((c.z + .022) / .084) ** 2 < 1 and c.y < -.055
        if not bare and abs(c.x) < .100:
            # Clumps of coarse hair, longer over the crest and cheeks.
            c += v.normal * (.0030 + .0030 * max(0, c.z * 8)) * noise.noise(Vector((c.x * 75, c.y * 45, c.z * 24)))
        elif bare:
            c += v.normal * .0011 * noise.noise(c * 170)
        if abs(c.x) > .100:
            c.x -= math.copysign(.010, c.x) * g(c.y - .012, .012) * g(c.z - .032, .017)
        if c.y > -.02:
            continue
        for s in (-1, 1):
            c.y += .021 * g(c.x - s * .036, .019) * g(c.z - .034, .014)
            c.y += .012 * g(c.x - s * .013, .0065) * g(c.z + .004, .0060)
            c.y += .007 * g(c.x - s * .058, .012) * g(c.z + .010, .030)
        c.y += .014 * g(c.z + .064, .0050) * g(c.x, .052)
        c.y -= .004 * g(c.z + .054, .0060) * g(c.x, .045)
        c.y += .003 * math.sin(c.z * 520) * g(c.z - .012, .014) * g(c.x, .035)
        c.y += .0024 * math.sin((c.z + abs(c.x) * .35) * 620) * g(c.z + .030, .022) * g(abs(c.x) - .038, .018)
        c.y += .0022 * math.sin(c.z * 700) * g(c.z - .070, .012) * g(c.x, .06)
        c.y += .0016 * math.sin(c.x * 900) * g(c.z + .064, .012) * g(c.x, .045)
    ob = bpy.data.objects.new("tmp", me)
    bpy.context.scene.collection.objects.link(ob)
    m = ob.modifiers.new("t", "DECIMATE")
    m.ratio = min(1, 4800 / sum(len(f.vertices) - 2 for f in me.polygons))
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    final = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), depsgraph=dg)
    final.name = "ApeHead"
    bpy.data.objects.remove(ob, do_unlink=True)
    final.materials.clear()
    for s in ("Fur", "Hide"):
        final.materials.append(mat(s))
    for f in final.polygons:
        c = f.center
        mask = (c.x / .070) ** 2 + ((c.z + .022) / .084) ** 2 < 1 and c.y < -.055
        f.material_index = 1 if mask or abs(c.x) > .101 else 0
    return finish_mesh("ApeHead", final, tile=3.0, smooth=180)


def chest(me):
    for v in me.vertices:
        c = v.co
        n1 = noise.noise(Vector((c.x * 40, c.y * 40, c.z * 14)))
        for s in (-1, 1):
            c.y -= .024 * math.exp(-((c.x - s * .075) / .055) ** 2 - ((c.z + .17) / .070) ** 2) * (c.y < 0)
        c.y += .012 * math.exp(-(c.x / .016) ** 2 - ((c.z + .22) / .16) ** 2) * (c.y < 0)
        c += v.normal * .010 * n1
        # Round the shoulders into a neck that narrows until it is hidden under the jaw.
        if c.z > -.06:
            c.z = min(c.z, .115)
            k = min(1, (c.z + .06) / .175)
            most = .185 * (1 - k) ** .7 + .058
            wide = math.hypot(c.x, c.y)
            if wide > most:
                c.x *= most / wide
                c.y *= most / wide
        # Pull nearby points onto the outline, so the bare skin has a clean edge.
        e = math.sqrt((c.x / .125) ** 2 + ((c.z + .20) / .115) ** 2)
        if c.y < -.05 and .85 < e < 1.15:
            c.x /= e
            c.z = -.20 + (c.z + .20) / e
    for f in me.polygons:
        c = f.center
        f.material_index = 1 if c.y < -.05 and (c.x / .125) ** 2 + ((c.z + .20) / .115) ** 2 < .985 else 0


def shaggy(me):
    for v in me.vertices:
        v.co += v.normal * .009 * noise.noise(Vector((v.co.x * 60, v.co.y * 60, v.co.z * 11)))


def knuckles(me):
    for v in me.vertices:
        c = v.co
        if c.z > 0:
            c.z += .0022 * math.sin(c.y * 420) * math.exp(-((c.y + .085) / .040) ** 2) + .0014 * noise.noise(c * 120)
        else:
            c.z += .0016 * math.sin((c.x + c.y * .6) * 300) * math.exp(-(c.y / .035) ** 2)


head = ape_head()
A = [head,
     grow("ApeTorso", [((0, 0, 0), (.13, .115)), ((0, .01, -.18), (.185, .150)), ((0, 0, -.40), (.165, .145)), ((0, .01, -.56), (.120, .110)),
                       ((-.20, 0, -.10), (.085, .085)), ((.20, 0, -.10), (.085, .085)), ((0, -.005, .065), (.088, .084)), ((0, -.030, .125), (.056, .056))], [(0, 1), (1, 2), (2, 3), (1, 4), (1, 5), (0, 6), (6, 7)], "Fur", .013, 3300, chest),
     # Limb pieces are 1 m long down +Z so Unity can stretch them between joints.
     grow("ApeUpperArm", [((0, 0, 0), (.072, .072)), ((0, 0, .22), (.080, .076)), ((0, 0, .50), (.070, .074)), ((0, 0, 1), (.050, .050))], [(0, 1), (1, 2), (2, 3)], "Fur", .014, 900, shaggy),
     grow("ApeForearm", [((0, 0, 0), (.052, .052)), ((0, 0, .28), (.070, .066)), ((0, 0, .60), (.056, .052)), ((0, 0, 1), (.036, .036))], [(0, 1), (1, 2), (2, 3)], "Fur", .012, 900, shaggy)]
palm = [((0, .07, 0), (.034, .024)), ((0, 0, 0), (.046, .024))]
links = [(0, 1)]
nails = [((.0815, -.0335, -.0095), (.0080, .0095, .0035))]
for fx, reach in ((-.036, .078), (-.012, .092), (.013, .088), (.036, .070)):
    palm += [((fx, -.045, .002), (.0150, .0150)), ((fx * 1.12, -.045 - reach * .5, -.004), (.0135, .0135)), ((fx * 1.15, -.045 - reach, -.020), (.0115, .0115))]
    nails.append(((fx * 1.15, -.049 - reach, -.0105), (.0075, .0095, .0035)))
    k = len(palm)
    links += [(1, k - 3), (k - 3, k - 2), (k - 2, k - 1)]
palm += [((.056, .010, -.006), (.0165, .0165)), ((.080, -.030, -.018), (.0130, .0130))]
links += [(1, len(palm) - 2), (len(palm) - 2, len(palm) - 1)]
A.append(grow("ApeHand", palm, links, "Hide", .0038, 2600, knuckles, nails))

eyes = Part("ApeEyes")
for s in (-1, 1):
    hit = head.ray_cast(Vector((s * .036, -1, .033)), Vector((0, 1, 0)))
    at = hit[1] + Vector((0, .0045, 0))
    eyes.ball(at, .0118, "White", detail=2)
    eyes.ball(at + Vector((0, -.0068, 0)), .0076, "Copper", (1, .75, 1), 2)
    eyes.ball(at + Vector((0, -.0108, 0)), .0040, "Dark", (1, .6, 1), 1)
A.append(eyes.done())
for i, ob in enumerate(A):
    ob.location = (i * 1.2 - 3, -3.5, 1.0)
A[-1].location = A[0].location

lamp = bpy.data.lights.new("Sun", "SUN"); lamp.energy = 3
ob = bpy.data.objects.new("Sun", lamp); ob.rotation_euler = (.7, .25, .5)
bpy.context.scene.collection.objects.link(ob)

for area in window.screen.areas:
    if area.type == "VIEW_3D":
        v = area.spaces.active.region_3d
        v.view_location, v.view_distance = (0, 2, .8), 21
        v.view_rotation = (Vector((0, 2, .8)) - Vector((2, -14, 9))).to_track_quat("-Z", "Y")


def export(objects, file):
    spots = [(o, o.location.copy()) for o in objects]
    with bpy.context.temp_override(window=window, scene=bpy.context.scene):
        bpy.ops.object.select_all(action="DESELECT")
        for o, _ in spots:
            o.location = (0, 0, 0)
            o.select_set(True)
        bpy.context.view_layer.objects.active = objects[0]
        bpy.ops.export_scene.fbx(filepath=os.path.join(PROJECT, "Assets", "Models", file), use_selection=True, object_types={"MESH"},
                                 bake_space_transform=True, apply_scale_options="FBX_SCALE_UNITS", colors_type="LINEAR", bake_anim=False)
        bpy.ops.object.select_all(action="DESELECT")
    for o, l in spots:
        o.location = l


export(P, "Props.fbx")
export(A, "Ape.fbx")
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(PROJECT, "Tools", "blend", "props.blend"), copy=True)

# Check renders: everything in rows, and a close-up of the ape's head and hand.
scene = bpy.context.scene
cam = bpy.data.objects.new("CheckCam", bpy.data.cameras.new("CheckCam"))
scene.collection.objects.link(cam)
scene.camera = cam
cam.rotation_mode = "QUATERNION"
scene.render.image_settings.file_format = "PNG"
for name, eye, target, lens, w, h in (("props", (2, -13, 10), (0, 3.6, .6), 38, 1500, 800), ("ape", (-1.6, -6.6, 1.5), (-.4, -3.5, .95), 34, 1300, 600), ("ape_face", (-2.72, -4.45, 1.10), (-3, -3.5, 1.02), 80, 700, 600)):
    cam.location = eye
    cam.rotation_quaternion = (Vector(target) - Vector(eye)).to_track_quat("-Z", "Y")
    cam.data.lens = lens
    scene.render.resolution_x, scene.render.resolution_y = w, h
    scene.render.filepath = os.path.join(PROJECT, "Logs", "renders", name + ".png")
    bpy.ops.render.render(write_still=True)
RESULT = "; ".join(f"{o.name} {sum(len(f.vertices) - 2 for f in o.data.polygons)}" for o in P + A)
