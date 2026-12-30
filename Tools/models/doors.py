# The swinging hallway door, built piece by piece in the open window so it can be watched. Exported as Doors.fbx.
# Works in its own Blender scene, so whatever else is open stays as it is.
import bpy, os, time

window = bpy.context.window_manager.windows[0]
scene = bpy.data.scenes.get("Doors") or bpy.data.scenes.new("Doors")
window.scene = scene

with bpy.context.temp_override(window=window, scene=scene):
    # The tools (Part, bolts, ring...) come from props.py. Its own scene clearing is left out.
    src = open(os.path.join(PROJECT, "Tools", "models", "props.py"), encoding="utf-8").read().split("# ---- things you carry and use")[0]
    src = src.replace("for o in list(bpy.data.objects):\n    bpy.data.objects.remove(o, do_unlink=True)", "")
    exec(compile(src, "props-tools", "exec"), globals())
    for o in list(scene.collection.objects):
        bpy.data.objects.remove(o, do_unlink=True)

    lamp = bpy.data.lights.new("DoorSun", "SUN"); lamp.energy = 3
    sun = bpy.data.objects.new("DoorSun", lamp); sun.rotation_euler = (.9, .25, .5)
    scene.collection.objects.link(sun)
    for area in window.screen.areas:
        if area.type == "VIEW_3D":
            v = area.spaces.active.region_3d
            v.view_location, v.view_distance = (.5, 0, 1.2), 4.6
            v.view_rotation = (Vector((.5, 0, 1.2)) - Vector((1.9, -4, 2.1))).to_track_quat("-Z", "Y")
            area.spaces.active.shading.type = "MATERIAL"

    preview = bpy.data.objects.new("Building", bpy.data.meshes.new("Building"))
    scene.collection.objects.link(preview)

    def show(p, wait=.45):
        me = bpy.data.meshes.new("Building")
        p.bm.to_mesh(me)
        for s in p.slots:
            me.materials.append(mat(s))
        old, preview.data = preview.data, me
        bpy.data.meshes.remove(old)
        bpy.context.view_layer.update()
        bpy.ops.wm.redraw_timer(type="DRAW_WIN_SWAP", iterations=1)
        time.sleep(wait)

    # The hinge is at x = 0 and the door reaches to x = .97. Both faces are the same, so one model serves both sides.
    p = Part("HallDoor")
    p.box((.485, 0, .55), (.97, .055, 1.06), "Metal", bevel=.008); show(p)
    p.box((.485, 0, 2.17), (.97, .055, .58), "Metal", bevel=.008); show(p)
    for x, w in ((.15, .30), (.82, .30)):
        p.box((x, 0, 1.48), (w, .055, .80), "Metal", bevel=.006); show(p)
    p.box((.485, 0, 1.48), (.40, .022, .82), "Dark", bevel=0); show(p)
    for f in (-1, 1):
        for x in (.30, .67):
            p.box((x, f * .032, 1.48), (.035, .018, .86), "Dark", bevel=.004)
        for z in (1.07, 1.89):
            p.box((.485, f * .032, z), (.40, .018, .035), "Dark", bevel=.004)
        show(p)
        for i in range(3):
            p.tube((.39 + i * .095, f * .020, 1.08), (.39 + i * .095, f * .020, 1.88), .007, "Metal", 6)
        show(p)
        p.box((.485, f * .031, .20), (.90, .010, .30), "Dark", bevel=.003); show(p)
        for i in range(6):
            p.box((.11 + i * .15, f * .038, .43), (.075, .004, .085), "Yellow", rot=(0, 28, 0), bevel=0)
        show(p)
        p.box((.86, f * .034, 1.22), (.11, .010, .40), "Metal", bevel=.003)
        p.tube((.86, f * .075, 1.08), (.86, f * .075, 1.36), .014, "Dark", 10)
        for z in (1.10, 1.34):
            p.tube((.86, f * .030, z), (.86, f * .075, z), .010, "Dark", 8)
        show(p)
        bolts(p, [(x, f * .029, z) for x in (.05, .92) for z in (.70, .95, 2.0, 2.38)], (0, f, 0), .013)
        show(p)
        for z in (.86,):
            p.box((.42, f * .030, z), (.52, .006, .10), "Yellow", bevel=0)
        show(p)
    for z in (.30, 1.25, 2.20):
        p.tube((0, 0, z - .07), (0, 0, z + .07), .024, "Dark", 10)
    show(p)
    p.box((.955, 0, 1.23), (.022, .066, 2.40), "Dark", bevel=0); show(p, .8)

    door = p.done(.002)
    bpy.data.objects.remove(preview, do_unlink=True)

    # A second one shows how the pair swings.
    pair = bpy.data.objects.new("OtherHalf", door.data)
    pair.location, pair.rotation_euler = (1.96, 0, 0), (0, 0, math.pi)
    scene.collection.objects.link(pair)
    for i in range(48):
        a = math.radians(85) * math.sin(math.pi * i / 47) ** 2
        door.rotation_euler, pair.rotation_euler = (0, 0, a), (0, 0, math.pi - a)
        bpy.context.view_layer.update()
        bpy.ops.wm.redraw_timer(type="DRAW_WIN_SWAP", iterations=1)
        time.sleep(.03)
    door.rotation_euler = (0, 0, 0)

    bpy.ops.object.select_all(action="DESELECT")
    door.select_set(True)
    bpy.context.view_layer.objects.active = door
    bpy.ops.export_scene.fbx(filepath=os.path.join(PROJECT, "Assets", "Models", "Doors.fbx"), use_selection=True, object_types={"MESH"},
                             bake_space_transform=True, apply_scale_options="FBX_SCALE_UNITS", colors_type="LINEAR", bake_anim=False)
    door.select_set(False)

    # Its sounds, made with the same tools as all the others.
    snd = open(os.path.join(PROJECT, "Tools", "models", "sounds.py"), encoding="utf-8").read().split("# Hands on each kind of surface.")[0]
    s_scope = {"PROJECT": PROJECT}
    exec(compile(snd, "sound-tools", "exec"), s_scope)
    exec('''
OUT = os.path.join(PROJECT, "Assets", "Audio")
rng = np.random.default_rng(311)
for i in range(3):
    s = 1.1 + .15 * i
    t = T(s)
    stick = np.clip(np.sin(2 * np.pi * np.cumsum(26 + 40 * slow(s, 5)) / R), 0, 1) ** 9
    save(f"door_creak_{i+1}", tail(band(stick * sweep(330 + 90 * i + 240 * slow(s, 4)) + .25 * stick * noise(s), 220, 3200) * np.sin(np.pi * t / s) ** .8, 1.1, .35, 2200), .6)
for i in range(2):
    t = T(1.2)
    hit = band(noise(1.2), 150, 3800) * decay(t, .028) * 1.3 + modes(t, [(f * (1 + .07 * i), a, d) for f, a, d in ((63, 1.2, .16), (141, .9, .30), (318, .55, .26), (742, .3, .16), (1490, .15, .10))])
    again = np.roll(hit, int(.16 * R)); again[:int(.16 * R)] = 0
    save(f"door_slam_{i+1}", tail(hit + .35 * again, 1.8, .5, 1800), .95)
''', s_scope)

os.makedirs(os.path.join(PROJECT, "Tools", "blend"), exist_ok=True)
bpy.data.libraries.write(os.path.join(PROJECT, "Tools", "blend", "doors.blend"), {scene})
low, high = [min(v.co[k] for v in door.data.vertices) for k in range(3)], [max(v.co[k] for v in door.data.vertices) for k in range(3)]
RESULT = f"HallDoor {sum(len(f.vertices) - 2 for f in door.data.polygons)} triangles, {len(door.data.materials)} materials, from {[round(a, 2) for a in low]} to {[round(a, 2) for a in high]}; sounds {[(m[0], round(m[1], 1), round(m[2], 2)) for m in s_scope['made']]}"
