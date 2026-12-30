# Step 1: bones, muscles, ribs, a hanging jaw and long fingers, melted into one body. The monster faces -Y.
import bpy, bmesh, math
from mathutils import Matrix, Vector

for o in list(bpy.data.objects):
    bpy.data.objects.remove(o, do_unlink=True)

# Flesh gets skin stretched across its gaps; fine parts (face, hands, feet) keep every edge.
flesh, fine = bmesh.new(), bmesh.new()
bm = flesh


def ball(at, size, rot=(0, 0, 0)):
    size = (size,) * 3 if isinstance(size, (int, float)) else size
    m = Matrix.Translation(at)
    for angle, axis in zip(rot, "XYZ"):
        m = m @ Matrix.Rotation(math.radians(angle), 4, axis)
    bmesh.ops.create_icosphere(bm, subdivisions=3, radius=1, matrix=m @ Matrix.Diagonal((*size, 1)))


def limb(points):
    """Tapered capsules through (place, radius) points."""
    for (a, ra), (b, rb) in zip(points, points[1:]):
        a, b = Vector(a), Vector(b)
        m = Matrix.Translation((a + b) / 2) @ (b - a).to_track_quat("Z", "Y").to_matrix().to_4x4()
        bmesh.ops.create_cone(bm, cap_ends=True, segments=16, radius1=ra, radius2=rb, depth=(b - a).length, matrix=m)
    for a, r in points:
        bmesh.ops.create_icosphere(bm, subdivisions=2, radius=r, matrix=Matrix.Translation(a))


# Torso: narrow starved waist under a large rib cage.
ball((0, -.03, 1.87), (.150, .108, .235))
ball((0, .00, 1.55), (.080, .060, .23))
limb([((0, .03, 1.24), .070), ((0, .025, 1.42), .056), ((0, .02, 1.60), .062)])
ball((0, .02, 1.25), (.115, .078, .085))
limb([((0, -.142, 2.05), .013), ((0, -.148, 1.80), .013)])
for i in range(8):
    z = 2.06 - i * .058
    for s in (-1, 1):
        reach = 1.0 if i < 6 else .72
        arc = []
        for k in range(9):
            a = math.pi * reach * k / 8
            h = z + .03 - .085 * math.sin(a * .55)
            slim = math.sqrt(max(.30, 1 - ((h - 1.87) / .245) ** 2))
            arc.append(((s * math.sin(a) * .153 * slim, -.03 + math.cos(a) * .111 * slim, h), .0100))
        limb(arc)
for i in range(15):
    z = 1.28 + i * .062
    back = .075 + .035 * math.sin(math.pi * min(1, max(0, (z - 1.45) / .75)))
    ball((0, back, z), (.014, .032, .017), (-25, 0, 0))

# Neck with stretched cords and a windpipe.
limb([((0, -.02, 2.10), .054), ((0, -.09, 2.24), .042), ((0, -.17, 2.40), .046)])
limb([((0, -.115, 2.12), .017), ((0, -.165, 2.24), .019), ((0, -.20, 2.33), .016)])

bm = fine
# Skull, cheekbones, and a jaw that hangs wide open.
ball((0, -.215, 2.545), (.080, .108, .098))
ball((0, -.195, 2.600), (.068, .092, .070))
ball((0, -.292, 2.475), (.046, .042, .036))
limb([((-.048, -.302, 2.555), .015), ((0, -.316, 2.546), .013), ((.048, -.302, 2.555), .015)])
limb([((0, -.318, 2.535), .010), ((0, -.332, 2.500), .012)])
limb([((-.030, -.318, 2.452), .011), ((0, -.333, 2.450), .012), ((.030, -.318, 2.452), .011)])
ball((0, -.312, 2.300), (.028, .024, .022))
for s in (-1, 1):
    limb([((s * .076, -.215, 2.500), .014), ((s * .064, -.278, 2.492), .015), ((s * .036, -.312, 2.478), .011)])
    limb([((s * .066, -.185, 2.470), .018), ((s * .060, -.225, 2.360), .015), ((s * .030, -.302, 2.302), .016)])
    # Torn skin still joining the lips.
    limb([((s * .052, -.262, 2.455), .008), ((s * .057, -.258, 2.400), .0045), ((s * .047, -.268, 2.340), .008)])
    limb([((s * .036, -.300, 2.450), .006), ((s * .043, -.292, 2.395), .0035), ((s * .034, -.298, 2.318), .006)])
    limb([((s * .030, -.085, 2.10), .013), ((s * .040, -.135, 2.24), .012), ((s * .058, -.185, 2.42), .013)])

    bm = flesh
    # Shoulders and arms.
    limb([((s * .025, -.112, 2.085), .015), ((s * .12, -.105, 2.105), .012), ((s * .205, -.035, 2.115), .017)])
    limb([((s * .03, -.02, 2.20), .034), ((s * .19, .005, 2.105), .036)])
    ball((s * .095, .068, 1.965), (.056, .022, .100), (8, 0, s * -14))
    ball((s * .220, -.005, 2.060), (.047, .052, .090), (0, s * 14, 0))
    limb([((s * .12, 0, 2.03), .050), ((s * .215, 0, 2.07), .042)])
    ball((s * .150, .030, 1.96), (.040, .050, .100), (0, s * -12, 0))
    ball((s * .085, -.112, 1.985), (.070, .024, .055))
    limb([((s * .225, 0, 2.05), .040), ((s * .270, -.012, 1.86), .039), ((s * .345, .010, 1.60), .025), ((s * .39, .03, 1.45), .027)])
    limb([((s * .255, .030, 1.98), .022), ((s * .325, .040, 1.68), .023), ((s * .385, .048, 1.47), .018)])
    ball((s * .394, .058, 1.450), (.022, .024, .032))
    limb([((s * .39, .03, 1.45), .028), ((s * .418, .012, 1.33), .037), ((s * .455, -.030, 1.08), .023), ((s * .49, -.06, .88), .018)])
    limb([((s * .405, .045, 1.40), .014), ((s * .470, .000, 1.05), .012), ((s * .505, -.045, .88), .014)])
    limb([((s * .49, -.06, .90), .019), ((s * .497, -.076, .81), .021)])
    bm = fine
    ball((s * .507, -.045, .872), .016)
    limb([((s * .49, -.06, .90), .017), ((s * .498, -.078, .80), .020)])
    ball((s * .500, -.082, .775), (.019, .049, .062))
    for spread, length in ((-.050, .27), (-.018, .355), (.014, .365), (.045, .30)):
        root = Vector((s * .507, -.080 + spread * .85, .728))
        k1 = root + Vector((s * .014, spread * .25, -length * .40))
        k2 = k1 + Vector((-s * .010, spread * .10, -length * .34))
        tip = k2 + Vector((-s * .020, spread * .05, -length * .22))
        limb([(Vector((s * .500, -.080 + spread * .45, .800)), .010), (root, .0135), (root.lerp(k1, .5), .0088), (k1, .0125), (k1.lerp(k2, .5), .0078), (k2, .0108), (tip, .0065)])
    limb([((s * .497, -.118, .800), .013), ((s * .480, -.158, .725), .0125), ((s * .470, -.170, .655), .0085), ((s * .466, -.168, .610), .006)])

    bm = flesh
    # Hips and legs.
    limb([((s * .035, .03, 1.24), .050), ((s * .098, .02, 1.20), .062)])
    limb([((s * .045, -.045, 1.255), .022), ((s * .098, -.030, 1.325), .024), ((s * .105, .040, 1.320), .026)])
    ball((s * .085, .050, 1.175), (.066, .056, .085))
    limb([((s * .11, .01, 1.17), .066), ((s * .130, -.020, .98), .056), ((s * .150, -.045, .70), .034)])
    limb([((s * .125, -.050, 1.10), .028), ((s * .152, -.072, .88), .030), ((s * .155, -.085, .71), .018)])
    ball((s * .155, -.082, .645), (.033, .030, .040))
    limb([((s * .155, -.045, .645), .035), ((s * .160, .000, .560), .033), ((s * .163, .034, .450), .041), ((s * .165, .052, .270), .023), ((s * .165, .055, .110), .021)])
    limb([((s * .150, -.062, .600), .018), ((s * .157, -.025, .400), .014), ((s * .163, .018, .130), .015)])
    bm = fine
    limb([((s * .165, .052, .200), .020), ((s * .166, .050, .080), .024)])
    ball((s * .188, .045, .100), .013)
    limb([((s * .167, .085, .040), .027), ((s * .168, .030, .075), .029), ((s * .174, -.070, .046), .024)])
    for t, (dx, long) in enumerate(((-.028, .080), (-.009, .098), (.010, .090), (.028, .072))):
        limb([((s * .172 + dx * .5, -.040, .050), .012), ((s * .174 + dx, -.075 - long * .45, .034), .0125), ((s * .175 + dx * 1.25, -.080 - long, .013), .0085)])

def shape(name, source, steps):
    me = bpy.data.meshes.new(name)
    source.to_mesh(me)
    source.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    for i, (kind, settings) in enumerate(steps):
        m = ob.modifiers.new(kind + str(i), kind)
        for k, v in settings.items():
            setattr(m, k, v)
    return ob


# Swelling the flesh until its gaps close and then shrinking it back leaves skin stretched over the bones.
GAP = .022
vox = lambda size: ("REMESH", dict(mode="VOXEL", voxel_size=size, use_smooth_shade=True))
swollen = shape("Flesh", flesh, [vox(.006), ("DISPLACE", dict(strength=GAP, mid_level=0)), vox(.006), ("SMOOTH", dict(factor=.5, iterations=3)),
                                 ("DISPLACE", dict(strength=-GAP, mid_level=0)), ("SMOOTH", dict(factor=.5, iterations=4))])
bpy.context.view_layer.update()
dg = bpy.context.evaluated_depsgraph_get()
skinned = bpy.data.meshes.new_from_object(swollen.evaluated_get(dg), depsgraph=dg)
bpy.data.objects.remove(swollen, do_unlink=True)
fine.from_mesh(skinned)
body = shape("Monster", fine, [vox(.0042), ("SMOOTH", dict(factor=.5, iterations=6))])

for window in bpy.context.window_manager.windows:
    for area in window.screen.areas:
        if area.type == "VIEW_3D":
            space = area.spaces.active
            space.shading.type = "MATERIAL"
            space.region_3d.view_perspective = "PERSP"

bpy.context.view_layer.update()
ev = body.evaluated_get(bpy.context.evaluated_depsgraph_get())
RESULT = f"faces={len(ev.data.polygons)} size={[round(d, 2) for d in ev.dimensions]}"
