# The Scout gorilla made light enough for the headset: same head and fur, with the fine detail baked into one texture.
# Writes Scout.fbx, Scout.png and Scout_n.png to Tools/staging/Scout. Reuses the sculpting tools in gorillas.py.
import re, textwrap
WHICH = 1
src = open(PROJECT + "/Tools/models/gorillas.py", encoding="utf-8").read().replace("\r\n", "\n").replace('"Gorillas"', '"ScoutGame"')
exec(compile(src[:src.index("with bpy.context.temp_override(window=window, scene=scene):")], "tools", "exec"), globals())


def lift(start, end, *swaps):
    a = re.search(start, src).start()
    t = src[a:a + re.search(end, src[a:]).start()]
    for o, n in swaps:
        assert o in t, o
        t = t.replace(o, n)
    exec(compile(textwrap.dedent(t), start, "exec"), globals())


NAME = "GameScout"   # Not the name of the sculpture, which stays open in the other scene.
for o in list(scene.collection.all_objects):
    bpy.data.objects.remove(o, do_unlink=True)
low, f = 0, 1.0
HEAD = Vector((0, 0, 0))
K["crest"] = .80
OUT = os.path.join(PROJECT, "Tools", "staging", "Scout"); os.makedirs(OUT, exist_ok=True)
SIZE = 2048
FULL = .148 / .62          # Brightness stored as 1. The orange itself is in the game's material, so each player can have their own colour.
RECTS = dict(headskin=(0, .4, .6), headfur=(.6, .6, .4), torsofur=(0, 0, .4), upperfur=(.4, 0, .3), forefur=(.7, 0, .3), torsoskin=(.6, .4, .2))
PATCH = (.90, .50)

with bpy.context.temp_override(window=window, scene=scene):
    world = bpy.data.worlds.get("Studio")
    if world: scene.world = world
    for n, at, power in (("KeyG", (-2.2, -3.6, 2.6), 160), ("FillG", (3, -2.5, 1), 60), ("RimG", (.5, 3, 2.5), 160)):
        d = bpy.data.lights.new(n, "AREA"); d.energy, d.size = power, 1.6
        o = bpy.data.objects.new(n, d); o.location = at; o.rotation_euler = (-Vector(at)).to_track_quat("-Z", "Y").to_euler(); scene.collection.objects.link(o)
    look(Vector((0, 0, -.2)), Vector((-.8, -2.0, .2)))
    lift(r"    def coat\(", r"    colour = coat\(P, N, bare\)\n    scars")
    lift(r"    # -+ the head\n", r"    # -+ fur, as", ("u_segments=20, v_segments=12", "u_segments=12, v_segments=8"), ("u_segments=32, v_segments=24", "u_segments=20, v_segments=14"))
    for o in scene.objects:
        if o.name.startswith(NAME): o.matrix_world = Matrix()
    lift(r"    def grow\(", r"    def comb_body")
    dense_fur = grow
    lift(r"    def grow\(", r"    def comb_body", ("rng.uniform(.042, .080, count)", "rng.uniform(.105, .165, count)"))
    lift(r"    def comb_head\(", r"    grow\(hm")
    lift(r"    def band\(", r"    def on_arm\(", ("72", "SEG"))
    SEG = 28
    redraw(.3)

    def limb(points):
        c = Clay(); c.chain(points, 8); return c.melt(.0075, 5)

    t = Clay()
    t.chain([((0, .01, -.55), .112), ((0, .01, -.40), .150), ((0, .005, -.20), .162), ((0, 0, -.04), .128), ((0, -.015, .06), .088), ((0, -.028, .120), .060)], 9)
    for s in (-1, 1):
        t.ball((s * .080, -.090, -.17), (.098, .070, .085)).ball((s * .205, 0, -.085), (.088, .088, .092)).ball((s * .110, .055, -.16), (.090, .085, .130)).chain([((s * .06, 0, .02), .075), ((s * .19, 0, -.07), .085)], 5)
    parts_high = {"torso": t.melt(.0075, 5),
                  "upper": limb([((0, 0, 0), .088), ((0, -.004, .20), .084), ((0, 0, .40), .066), ((0, 0, .52), .060)]),
                  "fore": limb([((0, 0, 0), .060), ((0, -.003, .17), .073), ((0, 0, .40), .054), ((0, 0, .49), .040), ((0, 0, .54), .022)])}
    LONG = {"torso": 1, "upper": .52, "fore": .55}
    obs = {"head": head}
    hair, cards = {}, {}
    for k, me in parts_high.items():
        P, N = read(me)
        bare = np.zeros(len(P))
        if k == "torso":
            e = ((P[:, 0] / .120) ** 2 + ((P[:, 2] + .175) / .100) ** 2)
            bare = soft(.02, .30, np.maximum(0, 1 - e) * (N[:, 1] < -.2)) * .75
            P += N * (-.013 * g(P[:, 0], .018) * (N[:, 1] < -.2) * g(P[:, 2] + .18, .10))[:, None]
        P += N * ((1 - bare) * .008 * bumps(P, 42, 34, 13) + bare * .002 * bumps(P, 95, 95, 95))[:, None]
        write(me, P); paint(me, coat(P, N, bare), bare); me.shade_smooth()
        obs[k] = link(NAME + " " + k, me, HIDE)
    obs["torso"].location.x, obs["upper"].location.x, obs["fore"].location.x = 0, 0, 0

    def comb_torso(p, n):
        d = np.tile(np.array((0, .15, -1.0)), (len(p), 1)); d[:, 0] += .8 * np.sign(p[:, 0]) * soft(.3, .9, n[:, 2]); return d

    def comb_arm(p, n):
        return np.tile(np.array((0, .15, 1.0)), (len(p), 1))
    meshes = {"head": hm, **parts_high}
    combs = dict(head=comb_head, torso=comb_torso, upper=comb_arm, fore=comb_arm)
    longs = dict(head=lambda p, n: .85 * (.020 + .016 * soft(-.02, .10, p[:, 1])), torso=lambda p, n: np.full(len(p), .038), upper=lambda p, n: np.full(len(p), .036), fore=lambda p, n: .036 * (1 - .85 * soft(.40, .49, p[:, 2])))
    for k, many, few in (("head", 17000, 640), ("torso", 21000, 860), ("upper", 9000, 340), ("fore", 9000, 330)):
        hair[k] = dense_fur(meshes[k], many, combs[k], longs[k], NAME + " hair " + k)
        cards[k] = grow(meshes[k], few, combs[k], lambda p, n, k=k: longs[k](p, n) * 1.55, NAME + " cards " + k)
        cards[k].hide_render = True; cards[k].hide_set(True)
    redraw(.3)

    # ---------------------------------------------------------------- light copies, each with its own part of the texture
    def pick(*o2):
        bpy.ops.object.select_all(action="DESELECT")
        for o in o2: o.hide_set(False); o.select_set(True)
        view.objects.active = o2[-1]

    from mathutils.kdtree import KDTree
    target_mat = bpy.data.materials.new("ScoutBake"); target_mat.use_nodes = True
    node = target_mat.node_tree.nodes.new("ShaderNodeTexImage"); target_mat.node_tree.nodes.active = node
    light = {}
    for k, tris in (("head", 3900), ("torso", 1700), ("upper", 480), ("fore", 480)):
        o = bpy.data.objects.new("Low " + k, meshes[k].copy()); scene.collection.objects.link(o)
        m = o.modifiers.new("d", "DECIMATE"); m.ratio = tris / sum(len(p.vertices) - 2 for p in o.data.polygons)
        view.update(); dg = bpy.context.evaluated_depsgraph_get()
        me = bpy.data.meshes.new_from_object(o.evaluated_get(dg), depsgraph=dg); o.modifiers.clear(); o.data = me
        me.materials.clear(); me.materials.append(target_mat); me.materials.append(target_mat)
        A = np.empty(len(meshes[k].vertices) * 4, np.float32); meshes[k].color_attributes["Col"].data.foreach_get("color", A); A = A.reshape(-1, 4)[:, 3]
        kd = KDTree(len(A))
        for i, v in enumerate(meshes[k].vertices): kd.insert(v.co, i)
        kd.balance()
        for p in me.polygons: p.material_index = 1 if k in ("head", "torso") and A[kd.find(p.center)[1]] > .45 else 0
        for a in list(me.color_attributes): me.color_attributes.remove(a)
        for a in list(me.uv_layers): me.uv_layers.remove(a)
        me.uv_layers.new(name="UVMap"); me.shade_smooth()
        pick(o)
        for slot, name in ((0, "fur"), (1, "skin")):
            if k + name not in RECTS: continue
            pick(o)
            for p in me.polygons: p.select = p.material_index == slot
            bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_mode(type="FACE"); bpy.ops.object.mode_set(mode="OBJECT")
            for p in me.polygons: p.select = p.material_index == slot
            bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=.006); bpy.ops.object.mode_set(mode="OBJECT")
            x, y, w = RECTS[k + name]
            uv = me.uv_layers.active.data
            for p in me.polygons:
                if p.material_index == slot:
                    for li in p.loop_indices: uv[li].uv = Vector((x, y)) + Vector((w, w)) * .008 + uv[li].uv * w * .984
        light[k] = o
    redraw(.3)

    # ---------------------------------------------------------------- bake
    engine, scene.render.engine = scene.render.engine, "CYCLES"
    bake = scene.render.bake
    bake.use_selected_to_active, bake.cage_extrusion, bake.max_ray_distance, bake.margin, bake.use_clear = True, .013, .045, 8, False
    baked = {}
    for kind, samples, extra in (("NORMAL", 1, {}), ("DIFFUSE", 1, {"pass_filter": {"COLOR"}}), ("AO", 10, {})):
        im = bpy.data.images.new("Scout" + kind, SIZE, SIZE, alpha=False, float_buffer=kind != "NORMAL"); im.colorspace_settings.name = "Non-Color"
        im.generated_color = (.5, .5, 1, 1) if kind == "NORMAL" else (1, 1, 1, 1) if kind == "AO" else (.09, .055, .042, 1)   # Shows wherever the bake misses a spot.
        node.image = im; scene.cycles.samples = samples
        for k in light:
            for j in obs:
                for o in (obs[j], hair[j], light[j]): o.hide_set(j != k); o.hide_render = j != k
            pick(obs[k], hair[k], light[k])
            bpy.ops.object.bake(type=kind, **extra)
        a = np.empty(SIZE * SIZE * 4, np.float32); im.pixels.foreach_get(a); baked[kind] = a.reshape(SIZE, SIZE, 4)[..., :3]
        node.image = None; bpy.data.images.remove(im)
    scene.render.engine = engine
    shade = .35 + .65 * np.clip(baked["AO"][..., :1], 0, 1)
    flat = np.clip(baked["DIFFUSE"], 0, 1)
    grey = np.repeat((flat @ np.array((.3, .6, .1)))[..., None] / FULL, 3, 2) * 1.25
    # Fur that hangs over bare skin takes the skin colour, because only the fur changes colour with the player.
    furry = soft(2.9, 4.2, flat[..., 0] / np.maximum(flat[..., 2], .004))[..., None]
    tone = np.array(K["skin"]); flat = flat * (1 - furry) + tone * np.clip((flat @ np.array((.3, .6, .1)))[..., None] / (tone @ np.array((.3, .6, .1))), .4, 1.3) * furry
    out = np.ones_like(flat)
    for name, (x, y, w) in RECTS.items():
        a, b2, c2, d2 = (int(q * SIZE) for q in (y, y + w, x, x + w))
        out[a:b2, c2:d2] = (grey if name.endswith("fur") else flat * np.array((1.55, 1.25, 1.05)))[a:b2, c2:d2] * shade[a:b2, c2:d2]
    out = np.clip(out, 0, 1)

    def picture(name, rgb, space):
        im = bpy.data.images.get(name)
        if im: bpy.data.images.remove(im)
        im = bpy.data.images.new(name, SIZE, SIZE, alpha=False); im.colorspace_settings.name = space
        im.pixels.foreach_set(np.dstack([rgb, np.ones((SIZE, SIZE))]).astype(np.float32).ravel())
        im.filepath_raw = os.path.join(OUT, name + ".png"); im.file_format = "PNG"; im.save()
        return im
    colour_im = picture("Scout", np.where(out <= .0031308, out * 12.92, 1.055 * np.maximum(out, 1e-6) ** (1 / 2.4) - .055), "sRGB")
    normal_im = picture("Scout_n", baked["NORMAL"], "Non-Color")

    def final_mat(name, base):
        m = bpy.data.materials.get(name)
        if m: bpy.data.materials.remove(m)
        m = bpy.data.materials.new(name); m.use_nodes = True
        n, l = m.node_tree.nodes, m.node_tree.links
        s = next(q for q in n if q.type == "BSDF_PRINCIPLED"); s.inputs["Roughness"].default_value = .65
        t1, t2, a, nm = n.new("ShaderNodeTexImage"), n.new("ShaderNodeTexImage"), n.new("ShaderNodeAttribute"), n.new("ShaderNodeNormalMap")
        t1.image, t2.image, a.attribute_name = colour_im, normal_im, "Col"
        m1, m2 = n.new("ShaderNodeVectorMath"), n.new("ShaderNodeVectorMath"); m1.operation = m2.operation = "MULTIPLY"
        m2.inputs[1].default_value = base
        l.new(t1.outputs[0], m1.inputs[0]); l.new(a.outputs["Color"], m1.inputs[1]); l.new(m1.outputs[0], m2.inputs[0]); l.new(m2.outputs[0], s.inputs["Base Color"])
        l.new(t2.outputs[0], nm.inputs["Color"]); l.new(nm.outputs[0], s.inputs["Normal"])
        return m
    FUR, SKIN2, GLOW = final_mat("ScoutFur", tuple(q / .62 for q in K["tips"])), final_mat("ScoutSkin", (1, 1, 1)), material("Lamp", (1, .82, .5), .2, glow=9)

    # ---------------------------------------------------------------- everything on one body part becomes one mesh
    class Join:
        def __init__(self): self.V, self.F, self.N, self.C, self.U, self.M = [], [], [], [], [], []

        def add(self, me, slot=None, colour=None, uv=False, hard=False, at=Matrix()):
            """colour: one for all, a list for each material slot, or None for the mesh's own."""
            A = None
            if colour is None and "Col" in me.color_attributes:
                A = np.empty(len(me.vertices) * 4, np.float32); me.color_attributes["Col"].data.foreach_get("color", A); A = A.reshape(-1, 4)[:, :3]
            turn3 = at.to_3x3().inverted().transposed()
            corner = me.corner_normals
            seen = {}
            layer = me.uv_layers.active.data if uv else None
            for p in me.polygons:
                face = []
                for li, vi in zip(p.loop_indices, p.vertices):
                    co = me.vertices[vi].co
                    u = tuple(layer[li].uv) if uv else (PATCH[0] + max(-.05, min(.05, co.x * .1 + co.y * .03)), PATCH[1] + max(-.05, min(.05, co.z * .1 - co.y * .03)))
                    n = p.normal if hard else corner[li].vector
                    c = (1, 1, 1) if uv else tuple(A[vi]) if A is not None else colour[p.material_index] if isinstance(colour, list) else colour
                    m = p.material_index if slot is None else slot
                    key = (vi, round(u[0], 5), round(u[1], 5), tuple(round(q, 2) for q in n), c, m)
                    if key not in seen:
                        seen[key] = len(self.V)
                        self.V.append(at @ co); self.N.append((turn3 @ Vector(n)).normalized()); self.C.append(c); self.U.append(u)
                    face.append(seen[key])
                self.F.append(face); self.M.append(p.material_index if slot is None else slot)
            return self

        def done(self, name, matrix, *mats):
            me = bpy.data.meshes.new(name)
            me.from_pydata([matrix @ v for v in self.V], [], self.F)
            for m in mats: me.materials.append(m)
            layer = me.uv_layers.new(name="UVMap").data
            for p, s in zip(me.polygons, self.M):
                p.material_index, p.use_smooth = s, True
                for li, vi in zip(p.loop_indices, p.vertices): layer[li].uv = self.U[vi]
            paint(me, np.array(self.C), np.ones(len(self.V)))
            t3 = matrix.to_3x3().inverted().transposed()
            me.normals_split_custom_set_from_vertices([(t3 @ n).normalized() for n in self.N])
            o = bpy.data.objects.new(name, me); scene.collection.objects.link(o)
            return o

    def greyed(o):
        """Fur locks keep only their brightness: the colour comes from the material."""
        a = o.data.color_attributes["Col"]; C = np.empty(len(a.data) * 4, np.float32); a.data.foreach_get("color", C); C = C.reshape(-1, 4)
        C[:, :3] = np.clip((C[:, :3] @ np.array((.3, .6, .1)))[:, None] / FULL * 1.15, 0, 1)
        a.data.foreach_set("color", C.ravel()); return o.data

    HIDE_C, STEEL_C, CLOTH_C, YELLOW_C = (.11, .052, .024), (.30, .30, .31), (.36, .30, .21), (.55, .33, .03)
    fit = Matrix.Translation((0, 0, .016)) @ Matrix.Scale(.85, 4)
    eyes, lids = scene.objects[NAME + " eyes"], scene.objects[NAME + " lids"]
    done = []
    j = Join().add(light["head"].data, uv=True).add(greyed(cards["head"]), 0)
    j.add(eyes.data, 1, [(.42, .33, .24), K["eye"], (.004, .004, .004), (.6, .6, .6)]).add(lids.data, 1)
    done.append(j.done("ScoutHead", fit, FUR, SKIN2))

    o, rows, R = band(NAME + " head strap", skull, (0, .02, .074), (0, -1, .10), (1, 0, 0), .026, .010, HIDE)
    f0 = rows[0][0] + rows[0][1] * (R[0] + .018)

    def lampshape(q):
        box(q, (0, .002, 0), (.060, .014, .046), 0); rod(q, (0, -.002, 0), (0, -.034, 0), .024, 1, .027, 16); rod(q, (0, -.030, 0), (0, -.0365, 0), .0225, 2, None, 16)
    lampo = solid(NAME + " lamp", lampshape, Matrix.Translation(f0) @ Matrix.Rotation(math.radians(-6), 4, "X"), HIDE, HIDE, GLOW)
    j = Join().add(o.data, 0, HIDE_C, hard=True)
    view.update()
    j2 = Join().add(lampo.data, None, [HIDE_C, YELLOW_C, (1, 1, 1)], hard=True, at=lampo.matrix_world)
    base = len(j.V)
    j.V += j2.V; j.N += j2.N; j.C += j2.C; j.U += j2.U; j.F += [[i + base for i in q] for q in j2.F]; j.M += [1 if m == 2 else 0 for m in j2.M]
    done.append(j.done("ScoutLamp", fit, SKIN2, GLOW))

    tme = parts_high["torso"]
    tt = BVHTree.FromPolygons([v.co for v in tme.vertices], [p.vertices for p in tme.polygons])
    j = Join().add(light["torso"].data, uv=True).add(greyed(cards["torso"]), 0)
    o, rows, R = band(NAME + " strap", tt, (0, 0, -.215), (0, -1, 0), (.80, 0, .75), .044, .016, HIDE)
    j.add(o.data, 1, HIDE_C, hard=True)
    i = 26; c0, d, _ = rows[i]
    a = solid(NAME + " pouch", lambda q: (box(q, (0, -.022, 0), (.092, .050, .080)), box(q, (0, -.026, .020), (.098, .058, .046)), rod(q, (0, -.050, .004), (0, -.060, .004), .008, 1, None, 10)), facing(c0 + d * (R[i] + .020), d), HIDE, HIDE)
    view.update(); j.add(a.data, 1, [HIDE_C, STEEL_C], hard=True, at=a.matrix_world)
    i = 2; c0, d, _ = rows[i]
    a = solid(NAME + " buckle", lambda q: [box(q, (x, -.006, 0), (.008, .010, .058)) for x in (-.028, .028)] + [box(q, (0, -.006, z), (.060, .010, .008)) for z in (-.026, .026)], facing(c0 + d * (R[i] + .022), d), HIDE)
    view.update(); j.add(a.data, 1, STEEL_C, hard=True, at=a.matrix_world)
    for n in range(2):
        o, _, _ = band(NAME + " rope" + str(n), tt, (0, .005, -.445 - n * .024), (0, -1, -.05), (1, 0, 0), .016, .014, HIDE, wave=.004, thick=.014)
        j.add(o.data, 1, CLOTH_C)
    done.append(j.done("ScoutTorso", Matrix(), FUR, SKIN2))

    done.append(Join().add(light["upper"].data, uv=True).add(greyed(cards["upper"]), 0).done("ScoutUpperArm", Matrix.Diagonal((1, 1, 1 / .52, 1)), FUR))
    fme = parts_high["fore"]
    ft = BVHTree.FromPolygons([v.co for v in fme.vertices], [p.vertices for p in fme.polygons])
    o, _, _ = band(NAME + " wrap", ft, (0, 0, .415), (1, 0, 0), (0, 1, 0), .028, .012, HIDE, turns=3, climb=.021, wave=.004)
    done.append(Join().add(light["fore"].data, uv=True).add(greyed(cards["fore"]), 0).add(o.data, 1, CLOTH_C, hard=True).done("ScoutForearm", Matrix.Diagonal((1, 1, 1 / .55, 1)), FUR, SKIN2))

    # Only the finished pieces stay; they are exported together, then put together for a picture.
    for o in list(scene.objects):
        if o not in done and o.type == "MESH": bpy.data.objects.remove(o, do_unlink=True)
    bpy.ops.object.select_all(action="DESELECT")
    for o in done: o.hide_set(False); o.select_set(True)
    view.objects.active = done[0]
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "Scout.fbx"), use_selection=True, object_types={"MESH"}, bake_space_transform=True, apply_scale_options="FBX_SCALE_UNITS", colors_type="LINEAR", bake_anim=False)

    def show(o, m): c = o.copy(); scene.collection.objects.link(c); c.matrix_world = m; return c
    done[2].location = (0, .05, -.165)
    for s in (-1, 1):
        S, E, W = Vector((s * .20, .05, -.245)), Vector((s * .46, .10, -.62)), Vector((s * .34, -.22, -.98))
        for o, a, b2, ln in ((done[3], S, E, 1), (done[4], E, W, 1)):
            show(o, Matrix.Translation(a) @ (b2 - a).to_track_quat("Z", "Y").to_matrix().to_4x4() @ Matrix.Diagonal((1, 1, (b2 - a).length, 1)))
    done[3].hide_render = done[4].hide_render = True; done[3].hide_set(True); done[4].hide_set(True)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scene.collection.objects.link(cam); scene.camera = cam; cam.data.clip_start = .02
    scene.render.image_settings.file_format = "PNG"; scene.render.resolution_x = scene.render.resolution_y = 700
    for name, eye, at, lens in (("body", (-.9, -2.5, .1), (0, 0, -.40), 62), ("face", (-.25, -.95, .05), (0, 0, .02), 70), ("back", (1.3, 2.1, .2), (0, 0, -.35), 62)):
        cam.location, cam.data.lens = eye, lens; cam.rotation_euler = (Vector(at) - Vector(eye)).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(PROJECT, "Logs", "renders", "scout_" + name + ".png"); bpy.ops.render.render(write_still=True)
    redraw()
    bpy.data.libraries.write(os.path.join(PROJECT, "Tools", "blend", "scout_game.blend"), {scene})

RESULT = ", ".join(f"{o.name} {sum(len(p.vertices) - 2 for p in o.data.polygons)}" for o in done) + f" triangles, {time.time() - began:.0f} s"
