# The ape's right hand with fingers that can bend, exported as Hands.fbx. The left hand is its mirror image.
# The joints below are also written to HandJoints.cs, which the game uses to bend the mesh.
import os, time
from mathutils import Quaternion
from mathutils.bvhtree import BVHTree

HERE = os.path.join(PROJECT, "Tools", "models")
source = open(os.path.join(HERE, "props.py"), encoding="utf-8").read()
# Shared helpers: materials, Part, finish_mesh and grow.
exec(source[:source.index("P = []")], globals())
exec(source[source.index("def grow("):source.index("def ape_head(")], globals())

# Name, joints from knuckle to tip, thickness at each. Fingers point to -Y, the thumb is at +X and the palm faces -Z.
FINGERS = []
for name, x, reach in (("Index", .042, .084), ("Middle", .0145, .094), ("Ring", -.0135, .088), ("Little", -.0405, .072)):
    FINGERS.append((name, [(x * (1 + .34 * t), -.046 - reach * t, z) for t, z in ((0, .002), (.42, .002), (.74, -.003), (1, -.009))], (.0128, .0120, .0110, .0096)))
FINGERS.append(("Thumb", [(.050, .016, -.006), (.074, -.010, -.012), (.089, -.034, -.016), (.097, -.054, -.018)], (.0165, .0145, .0125, .0105)))


def show(seconds=.6):
    for area in window.screen.areas:
        if area.type == "VIEW_3D":
            area.spaces.active.shading.type = "MATERIAL" if seconds < 1.2 else "SOLID"
            r = area.spaces.active.region_3d
            r.view_perspective = "PERSP"
            r.view_location, r.view_distance = (.01, -.04, 0), .42
            r.view_rotation = (Vector((.01, -.04, 0)) - Vector((.16, -.34, .32))).to_track_quat("-Z", "Y")
    bpy.ops.wm.redraw_timer(type="DRAW_WIN_SWAP", iterations=1)
    time.sleep(seconds)


# 1. The joints, as bones you can see.
rig = bpy.data.objects.new("Joints", bpy.data.armatures.new("Joints"))
bpy.context.scene.collection.objects.link(rig)
rig.show_in_front = True
with bpy.context.temp_override(window=window):
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    palm = rig.data.edit_bones.new("Palm")
    palm.head, palm.tail = (0, .07, 0), (0, -.02, 0)
    for name, joints, _ in FINGERS:
        parent = palm
        for i in range(3):
            b = rig.data.edit_bones.new(name + str(i + 1))
            b.head, b.tail, b.parent = joints[i], joints[i + 1], parent
            parent = b
    bpy.ops.object.mode_set(mode="OBJECT")
show(1.5)

# 2. Flesh: overlapping solid shapes round the bones, melted into one skin.
flesh = Part("HandShapes")
for at, size in (((0, .030, .000), (.047, .058, .023)), ((-.004, -.012, .001), (.052, .046, .021)), ((0, .072, 0), (.036, .034, .024)),
                 ((.036, .012, -.010), (.026, .036, .019)), ((-.034, .014, -.008), (.018, .040, .018))):
    flesh.ball(at, 1, "Hide", size, 3)
for name, joints, thick in FINGERS:
    root = Vector(joints[0]) + ((Vector((.020, .040, -.004)) - Vector(joints[0])) if name == "Thumb" else Vector((-joints[0][0] * .35, .040, 0)))
    flesh.tube(root, joints[0], thick[0] * .95, "Hide", 16, thick[0])
    for i in range(4):
        flesh.ball(joints[i], thick[i] * (1.07 if i in (1, 2) else 1), "Hide", detail=3)
        if i:
            flesh.tube(joints[i - 1], joints[i], thick[i - 1], "Hide", 16, thick[i])
    show(.12)

def skin(me):
    """Wrinkles over the joints and creases in the palm."""
    for v in me.vertices:
        c = v.co
        push = .0007 * noise.noise(c * 130)
        for _, joints, thick in FINGERS:
            for i in (1, 2):
                a, b = Vector(joints[i]), (Vector(joints[i + 1]) - Vector(joints[i - 1])).normalized()
                along, away = (c - a).dot(b), (c - a).length
                if away < thick[i] * 1.8:
                    push += .0005 * math.cos(along * 1500) * math.exp(-(along / .0055) ** 2) + (.0006 if c.z > a.z else -.0008) * math.exp(-(along / .006) ** 2)
        if c.z < 0 and abs(c.x) < .05:
            for y, slope in ((-.026, .25), (-.004, -.3)):
                push -= .0016 * math.exp(-((c.y - y - c.x * slope) / .0028) ** 2)
        c += v.normal * push


def melt(ob, voxel, tris):
    """One closed skin, smoothed, wrinkled, and light enough for a headset."""
    def baked(o):
        bpy.context.view_layer.update()
        dg = bpy.context.evaluated_depsgraph_get()
        return bpy.data.meshes.new_from_object(o.evaluated_get(dg), depsgraph=dg)
    r = ob.modifiers.new("r", "REMESH"); r.mode, r.voxel_size = "VOXEL", voxel
    m = ob.modifiers.new("s", "SMOOTH"); m.factor, m.iterations = .5, 5
    me = baked(ob)
    bpy.data.objects.remove(ob, do_unlink=True)
    skin(me)
    o = bpy.data.objects.new("tmp", me)
    bpy.context.scene.collection.objects.link(o)
    o.modifiers.new("d", "DECIMATE").ratio = min(1, tris / sum(len(f.vertices) - 2 for f in me.polygons))
    out = baked(o)
    bpy.data.objects.remove(o, do_unlink=True)
    return out


final = melt(flesh.done(), .0020, 3000)
final.name = "ApeFingerHand"
final.materials.clear()
for m in ("Fur", "Hide", "Dark"):
    final.materials.append(mat(m))
for f in final.polygons:
    f.material_index = 1
tree = BVHTree.FromPolygons([v.co for v in final.vertices], [f.vertices for f in final.polygons])
b = bmesh.new()
b.from_mesh(final)
for name, joints, thick in FINGERS:
    # Nails lie on the back of the fingertip, half sunk into the skin.
    d = (Vector(joints[3]) - Vector(joints[2])).normalized()
    up = Vector((0, 0, 1)) if name != "Thumb" else Vector((.5, -.1, .85))
    up = (up - d * up.dot(d)).normalized()
    at = tree.ray_cast(Vector(joints[3]) + d * .001 + up * .05, -up)[0]
    turn = Matrix((up.cross(d) * -1, d, up)).transposed().to_4x4()
    w = thick[3]
    new = bmesh.ops.create_icosphere(b, subdivisions=2, radius=1, matrix=Matrix.Translation(at - up * .0008) @ turn @ Matrix.Diagonal((w * .66, w * .86, .0026, 1)))["verts"]
    for f in {f for v in new for f in v.link_faces}:
        f.material_index = 2
bmesh.ops.recalc_face_normals(b, faces=b.faces)
b.to_mesh(final)
b.free()
hand = finish_mesh("ApeFingerHand", final, tile=3.0, smooth=180)
show(1.0)
me = hand.data
# Each finger must be its own shape, or it would tear when it bends: check there is a gap beside every one.
webbed = []
tree = BVHTree.FromPolygons([v.co for v in me.vertices], [p.vertices for p in me.polygons])
for one, two in zip(FINGERS[:3], FINGERS[1:4]):
    for i in (1, 2, 3):
        mid = (Vector(one[1][i]) + Vector(two[1][i])) / 2
        if tree.ray_cast(mid + Vector((0, 0, .1)), Vector((0, 0, -1)), .2)[0] is not None:
            webbed.append(one[0] + str(i))

# 3. Bend a copy in front of you, to see that the joints are in the right places.
test = hand.copy()
test.data = me.copy()
bpy.context.scene.collection.objects.link(test)
with bpy.context.temp_override(window=window, active_object=rig, object=rig, selected_objects=[test, rig], selected_editable_objects=[test, rig]):
    bpy.ops.object.parent_set(type="ARMATURE_AUTO")
hand.hide_set(True)
for name, joints, _ in FINGERS:
    for i in range(3):
        rig.pose.bones[name + str(i + 1)].rotation_mode = "XYZ"
joints3 = {f[0]: f[1] for f in FINGERS}
order = ["Index", "Middle", "Ring", "Little", "Thumb"]
for step in range(26):
    for k, name in enumerate(order):
        bend = max(0, min(1, step * .25 - k * .8))
        for i in range(3):
            b = rig.pose.bones[name + str(i + 1)]
            # Turn about the bone's own sideways axis, whichever way it was rolled.
            d = (Vector(joints3[name][i + 1]) - Vector(joints3[name][i])).normalized()
            axis = (b.bone.matrix_local.to_3x3().inverted() @ d.cross(Vector((0, 0, -1) if name != "Thumb" else (-.75, -.25, -.6))).normalized())
            b.rotation_mode = "QUATERNION"
            b.rotation_quaternion = Quaternion(axis, bend * math.radians((70, 85, 50)[i] if name != "Thumb" else (30, 30, 40)[i]))
    show(.04)
bpy.context.view_layer.update()
show(.8)

lamp = bpy.data.lights.new("Sun", "SUN"); lamp.energy = 3
ob = bpy.data.objects.new("Sun", lamp); ob.rotation_euler = (.7, .25, .5)
bpy.context.scene.collection.objects.link(ob)
scene = bpy.context.scene
cam = bpy.data.objects.new("CheckCam", bpy.data.cameras.new("CheckCam"))
scene.collection.objects.link(cam)
scene.camera = cam
cam.rotation_mode = "QUATERNION"
cam.data.clip_start, cam.data.lens = .01, 60
scene.render.image_settings.file_format = "PNG"
scene.render.resolution_x, scene.render.resolution_y = 700, 560
for name, eye, open_hand in (("hand_open", (.10, -.42, .38), True), ("hand_palm", (.05, -.30, -.42), True), ("hand_fist", (.30, -.36, .16), False)):
    hand.hide_set(not open_hand); hand.hide_render = not open_hand
    test.hide_set(open_hand); test.hide_render = open_hand
    cam.location = eye
    cam.rotation_quaternion = (Vector((.015, -.04, -.005)) - Vector(eye)).to_track_quat("-Z", "Y")
    scene.render.filepath = os.path.join(PROJECT, "Logs", "renders", name + ".png")
    bpy.ops.render.render(write_still=True)

bpy.data.objects.remove(test, do_unlink=True)
hand.hide_set(False); hand.hide_render = False
for b in rig.pose.bones:
    b.rotation_quaternion = (1, 0, 0, 0)
with bpy.context.temp_override(window=window, scene=scene):
    bpy.ops.object.select_all(action="DESELECT")
    hand.select_set(True)
    bpy.context.view_layer.objects.active = hand
    bpy.ops.export_scene.fbx(filepath=os.path.join(PROJECT, "Assets", "Models", "Hands.fbx"), use_selection=True, object_types={"MESH"},
                             bake_space_transform=True, apply_scale_options="FBX_SCALE_UNITS", colors_type="LINEAR", bake_anim=False)

# Unity's axes: x is -X, y is Z and z is -Y.
lines = ["using UnityEngine;", "", "namespace QuietHands", "{", "    /// <summary>Written by Tools/models/hands.py: where the right hand's fingers bend, from the knuckle to the tip.</summary>",
         "    public static class HandJoints", "    {", "        /// <summary>Index, middle, ring, little finger, thumb.</summary>", "        public static readonly Vector3[][] Fingers =", "        {"]
lines += ["            new[] { " + ", ".join(f"new Vector3({-j[0]:.4f}f, {j[2]:.4f}f, {-j[1]:.4f}f)" for j in joints) + " }," for _, joints, _ in FINGERS]
lines += ["        };", "", "        public static readonly float[] Thickness = { " + ", ".join(f"{t[0]:.4f}f" for _, _, t in FINGERS) + " };", "    }", "}", ""]
with open(os.path.join(PROJECT, "Assets", "Scripts", "Player", "HandJoints.cs"), "w", encoding="utf-8", newline="\n") as f:
    f.write("\n".join(lines))
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(PROJECT, "Tools", "blend", "hands.blend"), copy=True)
RESULT = f"{sum(len(p.vertices) - 2 for p in me.polygons)} triangles, {len(me.vertices)} points; joined fingers: {webbed or 'none'}"
