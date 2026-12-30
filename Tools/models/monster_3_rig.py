# Step 3: skeleton, skin weights, animations on one timeline, then save and export for Unity.
# Clips (frames at 30 fps): idle 1-61, walk 101-141, run 201-221, search 301-391, grab 401-431.
import bpy, math, os
from mathutils import Matrix, Vector

scene = bpy.context.scene
scene.render.fps = 30
old = bpy.data.objects.get("MonsterRig")
if old:
    raise RuntimeError("Already rigged: run steps 1 and 2 again first")

# One mesh: reduced body + eyes + teeth.
body = bpy.data.objects["Monster"]
dg = bpy.context.evaluated_depsgraph_get()
reduced = bpy.data.meshes.new_from_object(body.evaluated_get(dg), depsgraph=dg)
verts, faces, mats, cols, coords = [], [], [], [], []
materials = []
head_only = set()
for ob, me in ((body, reduced), (bpy.data.objects["MonsterEyes"], bpy.data.objects["MonsterEyes"].data),
               (bpy.data.objects["MonsterTeeth"], bpy.data.objects["MonsterTeeth"].data),
               (bpy.data.objects["MonsterClaws"], bpy.data.objects["MonsterClaws"].data)):
    base = len(verts)
    if me.materials[0] not in materials:
        materials.append(me.materials[0])
    slot = materials.index(me.materials[0])
    baked = me.uv_layers.active
    coords += [[tuple(baked.data[li].uv) if baked else None for li in p.loop_indices] for p in me.polygons]
    verts += [v.co.copy() for v in me.vertices]
    faces += [tuple(base + i for i in p.vertices) for p in me.polygons]
    mats += [slot] * len(me.polygons)
    layer = me.color_attributes.get("Col")
    cols += [tuple(layer.data[i].color) for i in range(len(me.vertices))] if layer else [(1, 1, 1, 1)] * len(me.vertices)
    if ob.name in ("MonsterEyes", "MonsterTeeth"):
        head_only.update(range(base, len(verts)))

mesh = bpy.data.meshes.new("MonsterMeshFinal")
mesh.from_pydata(verts, [], faces)
for m in materials:
    mesh.materials.append(m)
for p, m in zip(mesh.polygons, mats):
    p.material_index = m
    p.use_smooth = True
attr = mesh.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
for i, c in enumerate(cols):
    attr.data[i].color = c
uv = mesh.uv_layers.new(name="UVMap")
for p in mesh.polygons:
    n = p.normal
    axis = max(range(3), key=lambda k: abs(n[k]))
    a, b = ((1, 2), (0, 2), (0, 1))[axis]
    for k, li in enumerate(p.loop_indices):
        co = verts[mesh.loops[li].vertex_index]
        uv.data[li].uv = coords[p.index][k] or (co[a] * 2, co[b] * 2)

for name in ("Monster", "MonsterHigh", "MonsterEyes", "MonsterTeeth", "MonsterClaws"):
    bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)
skin = bpy.data.objects.new("Monster", mesh)
scene.collection.objects.link(skin)

# Skeleton. name: (start, end, parent)
B = {
    "hips": ((0, .02, 1.20), (0, .01, 1.38), None),
    "spine": ((0, .01, 1.38), (0, -.03, 1.68), "hips"),
    "chest": ((0, -.03, 1.68), (0, -.04, 2.10), "spine"),
    "neck": ((0, -.04, 2.10), (0, -.17, 2.34), "chest"),
    "head": ((0, -.17, 2.34), (0, -.23, 2.64), "neck"),
}
for s, t in ((1, ".L"), (-1, ".R")):
    B["upperarm" + t] = ((s * .20, -.01, 2.09), (s * .39, .03, 1.45), "chest")
    B["forearm" + t] = ((s * .39, .03, 1.45), (s * .49, -.06, .86), "upperarm" + t)
    B["hand" + t] = ((s * .49, -.06, .86), (s * .505, -.08, .70), "forearm" + t)
    B["fingers" + t] = ((s * .505, -.08, .70), (s * .50, -.09, .42), "hand" + t)
    B["thigh" + t] = ((s * .11, .02, 1.16), (s * .155, -.05, .64), "hips")
    B["shin" + t] = ((s * .155, -.05, .64), (s * .165, .05, .10), "thigh" + t)
    B["foot" + t] = ((s * .165, .05, .10), (s * .18, -.17, .035), "shin" + t)

arm = bpy.data.armatures.new("MonsterRig")
rig = bpy.data.objects.new("MonsterRig", arm)
scene.collection.objects.link(rig)
window = bpy.context.window_manager.windows[0]
with bpy.context.temp_override(window=window, scene=scene):
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    for name, (a, b, parent) in B.items():
        bone = arm.edit_bones.new(name)
        bone.head, bone.tail = a, b
        if parent:
            bone.parent = arm.edit_bones[parent]
    bpy.ops.object.mode_set(mode="OBJECT")

# Smooth weights from distance to each bone; left and right limbs never share.
segments = {n: (Vector(a), Vector(b)) for n, (a, b, _) in B.items()}
groups = {n: skin.vertex_groups.new(name=n) for n in B}


def distance(p, a, b):
    ab = b - a
    t = max(0, min(1, (p - a).dot(ab) / ab.length_squared))
    return (p - (a + ab * t)).length


for i, p in enumerate(verts):
    if i in head_only or (p.y < -.205 and p.z > 2.27) or p.z > 2.50:
        groups["head"].add([i], 1, "REPLACE")
        continue
    w = []
    for n, (a, b) in segments.items():
        if (n.endswith(".L") and p.x < -.01) or (n.endswith(".R") and p.x > .01):
            continue
        w.append((1 / (distance(p, a, b) + .012) ** 5, n))
    w = sorted(w, reverse=True)[:3]
    total = sum(k for k, _ in w)
    for k, n in w:
        groups[n].add([i], k / total, "REPLACE")
skin.parent = rig
skin.modifiers.new("Rig", "ARMATURE").object = rig

# Animation. Angles in degrees: x + leans forward/bends back, y tilts sideways, z twists.
for pb in rig.pose.bones:
    pb.rotation_mode = "QUATERNION"


def pose(frame, angles, lift=0.0, drop_y=0.0):
    for pb in rig.pose.bones:
        x, y, z = angles.get(pb.name, (0, 0, 0))
        world = Matrix.Rotation(math.radians(z), 3, "Z") @ Matrix.Rotation(math.radians(y), 3, "Y") @ Matrix.Rotation(math.radians(x), 3, "X")
        rest = pb.bone.matrix_local.to_3x3()
        pb.rotation_quaternion = (rest.inverted() @ world @ rest).to_quaternion()
        pb.keyframe_insert("rotation_quaternion", frame=frame)
    hips = rig.pose.bones["hips"]
    hips.location = hips.bone.matrix_local.to_3x3().inverted() @ Vector((0, drop_y, lift))
    hips.keyframe_insert("location", frame=frame)


def sided(d, name, x, y=0, z=0):
    d[name + ".L"] = (x, y, z)
    d[name + ".R"] = (x, -y, -z)


TAU = 2 * math.pi
for f in range(0, 61, 6):
    a = TAU * f / 60
    d = {"spine": (7 + 2 * math.sin(a), 0, 0), "chest": (9 + 2.5 * math.sin(a), 0, 0),
         "neck": (8, 0, 0), "head": (-14 + 3 * math.sin(a + 1), 7 * math.sin(a), 0)}
    sided(d, "upperarm", -4 - 3 * math.sin(a))
    sided(d, "forearm", -12)
    sided(d, "fingers", -14 - 8 * math.sin(2 * a))
    pose(1 + f, d, -.004 + .004 * math.sin(a))


def gait(start, length, stride, knee, lean, reach, bob):
    for k in range(9):
        a = TAU * k / 8
        d = {"hips": (lean * .35, 0, 6 * math.sin(a)), "spine": (lean * .5, 0, -5 * math.sin(a)),
             "chest": (lean * .5, 3 * math.sin(a), -5 * math.sin(a)), "neck": (4, 0, 0),
             "head": (-lean * .9, 6 * math.sin(a + .6), 3 * math.sin(2 * a))}
        for t, ph in ((".L", 0), (".R", math.pi)):
            swing = math.sin(a + ph)
            lift = max(0, math.cos(a + ph))
            d["thigh" + t] = (-stride * swing - lean * .35 - 6, 0, 0)
            d["shin" + t] = (8 + knee * lift, 0, 0)
            d["foot" + t] = (stride * .4 * swing - 4, 0, 0)
            d["upperarm" + t] = (-reach + stride * .8 * swing, 0, 0)
            d["forearm" + t] = (-16 - reach * .35 - 8 * swing, 0, 0)
            d["fingers" + t] = (-22, 0, 0)
        pose(start + length * k / 8, d, -.035 + bob * math.cos(2 * a))


gait(101, 40, 24, 38, 16, 8, .018)
gait(201, 20, 42, 72, 38, 58, .045)

for f, turn, tilt, crouch in ((301, 0, 0, 0), (316, 38, 14, 1), (331, 42, -16, 1), (346, 0, 8, .6), (361, -40, 16, 1), (376, -36, -12, 1), (391, 0, 0, 0)):
    d = {"spine": (10 + 14 * crouch, 0, turn * .25), "chest": (10 + 12 * crouch, 0, turn * .35),
         "neck": (6, 0, turn * .3), "head": (-16 - 10 * crouch, tilt, turn * .5)}
    sided(d, "upperarm", -6 - 22 * crouch)
    sided(d, "forearm", -14 - 26 * crouch)
    sided(d, "fingers", -16)
    sided(d, "thigh", -20 * crouch)
    sided(d, "shin", 38 * crouch)
    sided(d, "foot", -18 * crouch)
    pose(f, d, -.075 * crouch)

for f, k, shake in ((401, 0, 0), (406, -.35, 0), (411, 1, 0), (415, 1.05, 9), (419, 1, -9), (423, 1.05, 8), (427, 1, -6), (431, 1, 0)):
    d = {"spine": (8 + 20 * k, 0, 0), "chest": (8 + 18 * k, 0, 0), "neck": (4 + 8 * k, 0, 0),
         "head": (-14 - 26 * k, shake, shake * .6)}
    sided(d, "upperarm", -8 - 84 * k)
    sided(d, "forearm", -14 - 14 * k)
    sided(d, "hand", -18 * max(0, k))
    sided(d, "fingers", 18 * k)
    pose(f, d)

out = os.path.join(PROJECT, "Assets", "Models")
source = os.path.join(PROJECT, "Tools", "blend")
os.makedirs(out, exist_ok=True)
os.makedirs(source, exist_ok=True)
scene.frame_start, scene.frame_end = 1, 431
with bpy.context.temp_override(window=window, scene=scene):
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(source, "monster.blend"), copy=True)
    bpy.ops.object.select_all(action="DESELECT")
    rig.select_set(True)
    skin.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.export_scene.fbx(filepath=os.path.join(out, "Monster.fbx"), use_selection=True,
                             object_types={"ARMATURE", "MESH"}, add_leaf_bones=False, colors_type="LINEAR",
                             apply_scale_options="FBX_SCALE_UNITS", bake_anim=True, bake_anim_use_nla_strips=False,
                             bake_anim_use_all_actions=False, bake_anim_simplify_factor=0.2)

# Check renders of the main poses.
cam = bpy.data.objects["CheckCam"]
cam.location = (3.4, -3.6, 1.7)
cam.rotation_quaternion = (Vector((0, -.2, 1.2)) - cam.location).to_track_quat("-Z", "Y")
cam.data.lens = 38
scene.render.resolution_x, scene.render.resolution_y = 420, 520
for label, frame in (("idle", 1), ("walk", 111), ("run", 206), ("search", 316), ("grab", 411)):
    scene.frame_set(frame)
    scene.render.filepath = os.path.join(PROJECT, "Logs", "renders", "pose_" + label + ".png")
    bpy.ops.render.render(write_still=True)

# Leave the walk playing in the window.
arm.display_type = "STICK"
scene.frame_start, scene.frame_end = 101, 140
scene.frame_set(101)
for area in window.screen.areas:
    if area.type == "VIEW_3D":
        with bpy.context.temp_override(window=window, area=area, region=area.regions[-1]):
            if not window.screen.is_animation_playing:
                bpy.ops.screen.animation_play()
        break
RESULT = f"verts={len(verts)} bones={len(B)} fbx={os.path.getsize(os.path.join(out, 'Monster.fbx')) // 1024} KB"
