# The second monster: a low, many-eyed crawler with four long bent limbs. Built, rigged and animated in the open window.
# It faces -Y. Clips at 30 fps match the first monster: idle 1-61, walk 101-141, run 201-221, search 301-391, grab 401-431.
import bpy, bmesh, math, os, random, time
from mathutils import Matrix, Vector, noise

random.seed(12)
window = bpy.context.window_manager.windows[0]
if window.screen.is_animation_playing:
    with bpy.context.temp_override(window=window):
        bpy.ops.screen.animation_cancel(restore_frame=False)
scene = bpy.data.scenes.get("Crawler") or bpy.data.scenes.new("Crawler")
window.scene = scene
scene.render.fps = 30
for o in list(scene.collection.objects):
    bpy.data.objects.remove(o, do_unlink=True)

B = {
    "hips": ((0, .55, .80), (0, .15, .90), None),
    "chest": ((0, .15, .90), (0, -.28, .88), "hips"),
    "neck": ((0, -.28, .88), (0, -.55, .84), "chest"),
    "head": ((0, -.55, .84), (0, -.90, .80), "neck"),
    "jaw": ((0, -.67, .745), (0, -.92, .670), "head"),
}
for s, t in ((1, ".L"), (-1, ".R")):
    B["upperarm" + t] = ((s * .17, -.20, .86), (s * .58, -.36, 1.20), "chest")
    B["forearm" + t] = ((s * .58, -.36, 1.20), (s * .78, -.62, .12), "upperarm" + t)
    B["hand" + t] = ((s * .78, -.62, .12), (s * .83, -.86, .03), "forearm" + t)
    B["thigh" + t] = ((s * .14, .50, .80), (s * .55, .66, 1.16), "hips")
    B["shin" + t] = ((s * .55, .66, 1.16), (s * .74, .92, .12), "thigh" + t)
    B["foot" + t] = ((s * .74, .92, .12), (s * .80, .72, .03), "shin" + t)


def material(name, colour, rough):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    n = next(k for k in m.node_tree.nodes if k.type == "BSDF_PRINCIPLED")
    n.inputs["Base Color"].default_value = (*colour, 1)
    n.inputs["Roughness"].default_value = rough
    return m


SKIN, EYE, TOOTH = material("CrawlerSkin", (.30, .22, .19), .35), material("CrawlerEye", (.75, .72, .55), .1), material("CrawlerTooth", (.45, .38, .26), .4)

with bpy.context.temp_override(window=window, scene=scene):
    view = scene.view_layers[0]

    def redraw(wait=.0):
        view.update()
        bpy.ops.wm.redraw_timer(type="DRAW_WIN_SWAP", iterations=1)
        time.sleep(wait)

    lamp = bpy.data.lights.new("CrawlerSun", "SUN"); lamp.energy = 3
    sun = bpy.data.objects.new("CrawlerSun", lamp); sun.rotation_euler = (.8, .3, -.4); scene.collection.objects.link(sun)
    cam = bpy.data.objects.new("CrawlerCam", bpy.data.cameras.new("CrawlerCam")); scene.collection.objects.link(cam)
    cam.location = (2.1, -3.0, 1.5); cam.rotation_euler = (Vector((0, -.05, .65)) - cam.location).to_track_quat("-Z", "Y").to_euler(); cam.data.lens = 40
    scene.camera = cam
    for area in window.screen.areas:
        if area.type == "VIEW_3D":
            v = area.spaces.active.region_3d
            v.view_location, v.view_distance = (0, 0, .6), 4.2
            v.view_rotation = cam.rotation_euler.to_quaternion()
            area.spaces.active.shading.type = "MATERIAL"

    # Rough anatomy: overlapping balls, shown as they are added.
    import numpy as np
    from mathutils.bvhtree import BVHTree
    bm = bmesh.new()
    me = bpy.data.meshes.new("CrawlerMesh"); me.materials.append(SKIN)
    body = bpy.data.objects.new("Crawler", me); scene.collection.objects.link(body)

    def ball(at, r, scale=(1, 1, 1)):
        bmesh.ops.create_icosphere(bm, subdivisions=2, radius=r, matrix=Matrix.Translation(at) @ Matrix.Diagonal((*scale, 1)))

    def limb(a, b, r1, r2, bulge=0.0, side=(0, 0, 0)):
        a, b, side = Vector(a), Vector(b), Vector(side)
        n = max(3, int((b - a).length / (min(r1, r2) * .5)))
        for i in range(n + 1):
            k = i / n
            belly = math.sin(math.pi * min(1, k * 1.5)) if k < .667 else 0
            ball(a.lerp(b, k) + side * belly, r1 + (r2 - r1) * k + bulge * belly)

    def show(wait=.18):
        bm.to_mesh(me); me.update(); redraw(wait)

    # Pelvis, starved waist, deep ribcage, shoulder blades.
    limb((0, .60, .80), (0, .40, .85), .085, .080); limb((0, .40, .85), (0, .14, .90), .070, .085); show()
    limb((0, .14, .87), (0, -.06, .83), .110, .165); limb((0, -.06, .83), (0, -.28, .84), .165, .135); show()
    for s in (1, -1):
        limb((s * .05, .60, .84), (s * .125, .46, .87), .045, .055); limb((s * .06, .02, .985), (s * .15, -.18, .95), .032, .055); limb((s * .03, -.33, .80), (s * .17, -.22, .87), .030, .045)
    show()
    # Neck with cords, long skull, brow, cheekbones, and two jaws held apart.
    limb((0, -.26, .88), (0, -.58, .85), .078, .062)
    for s in (1, -1): limb((s * .055, -.28, .82), (s * .060, -.60, .80), .026, .020)
    limb((0, -.27, .79), (0, -.62, .755), .032, .028); show()
    ball((0, -.67, .855), .125, (.90, 1.20, .90)); ball((0, -.60, .87), .100, (.95, 1.1, .9)); show()
    for s in (1, -1):
        limb((s * .030, -.835, .868), (s * .095, -.775, .872), .022, .026); limb((s * .105, -.66, .790), (s * .060, -.850, .785), .028, .024); limb((s * .092, -.655, .765), (s * .045, -.905, .672), .025, .020)
    limb((0, -.76, .815), (0, -.915, .785), .062, .040); ball((0, -.895, .775), .050, (1.05, .9, .55)); ball((0, -.915, .672), .040, (1.1, .9, .7)); show()
    limb((0, -.70, .735), (0, -.86, .690), .026, .018); show()
    claws = []
    for s in (1, -1):
        t = ".L" if s > 0 else ".R"
        for (up, lowr, end), (r1, r2, r3, r4) in ((("upperarm", "forearm", "hand"), (.062, .034, .030, .024)), (("thigh", "shin", "foot"), (.068, .036, .031, .024))):
            a, b, _ = B[up + t]; limb(a, b, r1, r2, .016, (0, .014, .016)); limb(a, b, .030, .024, .018, (0, -.030, -.024))
            a, b, _ = B[lowr + t]; limb(a, b, r2, r3, .013, (s * .012, 0, 0)); limb(a, b, .020, .013, .012, (-s * .014, .022, 0)); limb(a, b, .012, .011, .006, (0, -.030, 0))
            ball(a, .047); ball(Vector(a) + Vector((s * .012, 0, .022)), .030); ball(b, .037); show()
            a, b, _ = B[end + t]; limb(a, b, r3, r4 + .004)
            way = (Vector(b) - Vector(a)); way = Vector((way.x, way.y, 0)).normalized()
            for f in range(5):
                out = Matrix.Rotation(math.radians(-52 + 25 * f), 3, "Z") @ way
                long = (.72, .95, 1.08, 1.0, .80)[f]
                j0 = Vector(b) + out * .02; j1 = Vector(b) + out * .095 * long + Vector((0, 0, .042)); j2 = Vector(b) + out * .19 * long + Vector((0, 0, .026)); j3 = Vector(b) + out * .262 * long + Vector((0, 0, -.012))
                limb(j0, j1, .016, .0125); limb(j1, j2, .012, .010); limb(j2, j3, .010, .0075); ball(j1, .0165); ball(j2, .0135)
                claws.append((j3, (j3 - j2).normalized(), end + t))
            show()

    # One dense skin.
    m = body.modifiers.new("Melt", "REMESH"); m.mode = "VOXEL"; m.voxel_size = .0050
    m = body.modifiers.new("Soft", "SMOOTH"); m.factor, m.iterations = .5, 9
    dg = bpy.context.evaluated_depsgraph_get()
    dense = bpy.data.meshes.new_from_object(body.evaluated_get(dg), depsgraph=dg)
    body.modifiers.clear(); body.data = dense; dense.shade_smooth(); redraw(.6)

    n = len(dense.vertices)
    P = np.empty(n * 3); dense.vertices.foreach_get("co", P); P = P.reshape(-1, 3)
    N = np.empty(n * 3); dense.vertices.foreach_get("normal", N); N = N.reshape(-1, 3)
    grid = np.random.default_rng(8).uniform(-1, 1, (64, 64, 64))

    def fuzz(p, f):
        q = p * f + 31.7; i = np.floor(q).astype(int); t = q - i; t = t * t * (3 - 2 * t); out = 0
        for dx in (0, 1):
            for dy in (0, 1):
                for dz in (0, 1):
                    w = (t[:, 0] if dx else 1 - t[:, 0]) * (t[:, 1] if dy else 1 - t[:, 1]) * (t[:, 2] if dz else 1 - t[:, 2])
                    out = out + w * grid[(i[:, 0] + dx) % 64, (i[:, 1] + dy) % 64, (i[:, 2] + dz) % 64]
        return out

    def bell(d, w): return np.exp(-(d / w) ** 2)
    def blend(c, colour, amount): return c + (np.array(colour) - c) * np.clip(amount, 0, 1)[:, None]

    # Fourteen eyes of different sizes, each sunk into the surface.
    tree = BVHTree.FromPolygons([v.co.copy() for v in dense.vertices], [tuple(p.vertices) for p in dense.polygons])
    middle, eyes = Vector((0, -.69, .84)), []
    for way, r in (((.42, -1, .16), .027), ((.80, -.62, .28), .022), ((.36, -.80, .62), .017), ((.95, -.25, .02), .016), ((.74, -.45, .72), .015), ((.20, -1, .42), .011), ((.62, -.95, .42), .010)):
        for s in (1, -1):
            d = Vector((s * way[0], way[1], way[2])).normalized()
            hit, normal = tree.ray_cast(middle + d * .5, -d)[:2]
            if hit: eyes.append((hit - normal * r * .42, r, normal.copy()))

    x, y, z = P.T; ax = np.abs(x)
    head = (y < -.56) & (ax < .2) & (z > .55)
    socket, lid = np.zeros(n), np.zeros(n)
    for e, r, _ in eyes:
        d = np.linalg.norm(P - np.array(e), axis=1)
        socket = np.maximum(socket, bell(d, r * 1.05)); lid = np.maximum(lid, bell(d - r * 1.32, r * .22))
    scar = np.zeros(n)
    for k in range(60):
        c = P[random.randrange(n)]; d = np.array([random.uniform(-1, 1) for _ in range(3)]); d /= np.linalg.norm(d); half = random.uniform(.02, .10)
        t = np.clip((P - c) @ d, -half, half)
        away = np.linalg.norm(P - (c + d * t[:, None]) + .006 * fuzz(P, 55)[:, None], axis=1)
        scar = np.maximum(scar, bell(away, .0055) * random.uniform(.4, 1))
        if k % 4 == 0: scar = np.maximum(scar, bell(away, .014) * bell((t % .015) - .0075, .002) * .8)
    chest = (ax < .24) & (y > -.30) & (y < .16) & (z < .985)
    rib = np.sin((y + z * .32 + .006 * fuzz(P, 12)) * 2 * math.pi / .047) * chest * np.clip((ax - .025) / .05, 0, 1) * np.clip((.985 - z) / .05, 0, 1)
    ridge = (ax < .05) * (N[:, 2] > .15) * (y > -.55) * (y < .62)
    knob = np.clip(np.cos(y * 2 * math.pi / .058), -.2, 1) * bell(ax, .022) * ridge
    vein = np.clip(1 - np.abs(fuzz(P, 12) + .35 * fuzz(P, 29)) * 10, 0, 1) * np.clip(fuzz(P, 4) * 2 + .55, 0, 1)
    legs = ax > .22
    cords = np.sin((np.arctan2(y - .1, ax - .6) * 9 + 3 * fuzz(P, 6)) * 2) * legs
    folds = np.sin((y + .02 * fuzz(P, 15)) * 2 * math.pi / .0165) * bell(y + .47, .11) * (ax < .12) + np.sin((ax * 1.1 + z + .012 * fuzz(P, 25)) * 2 * math.pi / .0135) * head * (1 - socket) * .7
    folds += np.sin((z + .01 * fuzz(P, 20)) * 2 * math.pi / .014) * legs * (bell(z - 1.13, .06) + bell(z - .13, .05))
    gum = head * bell((z - (.752 + (y + .80) * .10)) / 1.0, .022) * (y < -.70) + head * bell(z - (.700 + (y + .80) * .20), .020) * (y < -.70)
    nose = head * bell(ax - .013, .0065) * bell(z - .815, .012) * (y < -.90)
    sores = np.clip(fuzz(P, 21) - .52, 0, 1) * np.clip(fuzz(P, 5) + .2, 0, 1)
    push = fuzz(P, 10) * .0042 + fuzz(P, 34) * .0017 + cords * .0013 + rib * .0085 + knob * .016 + vein * .0028 - scar * .0050 + folds * .0015 - socket * .010 + lid * .0055 - nose * .014 + sores * .012 + gum * np.sin(x * 2 * math.pi / .012) * .0022
    P2 = P + N * push[:, None]
    dense.vertices.foreach_set("co", P2.ravel()); dense.update(); redraw(.5)

    c = np.array([.245, .195, .165]) + (np.array([.085, .065, .095]) - np.array([.245, .195, .165])) * np.clip(fuzz(P, 5) * .9 + .30, 0, 1)[:, None]
    c = blend(c, (.30, .27, .20), np.clip(fuzz(P, 16) - .3, 0, 1) * .8)
    c = blend(c, (.050, .022, .060), vein * .7); c = blend(c, (.21, .030, .022), scar * .9); c = blend(c, (.26, .060, .030), sores * 3)
    c = blend(c, (.12, .020, .022), lid * .9 + socket * .5); c = blend(c, (.22, .028, .030), gum * .95); c = blend(c, (.010, .004, .004), nose * 1.4)
    inside = head & (y < -.68) & (ax < .062) & (z > .690 + (y + .80) * .15) & (z < .752 + (y + .80) * .08)
    c = blend(c, (.040, .004, .006), inside * .95); c = blend(c, (.060, .045, .045), -rib * .5 * (rib < 0)); c = blend(c, (.035, .026, .026), np.clip((.16 - z) / .16, 0, 1) * .85)
    layer = dense.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
    layer.data.foreach_set("color", np.column_stack([np.clip(c, 0, 1), np.ones(n)]).astype(np.float32).ravel())

    # Pores and cracked skin live in the dense version's material and end up in the baked texture.
    sculpt = material("CrawlerSculpt", (.2, .2, .2), .3)
    for mt in (sculpt, SKIN):
        for k in [k for k in mt.node_tree.nodes if k.type not in ("BSDF_PRINCIPLED", "OUTPUT_MATERIAL")]: mt.node_tree.nodes.remove(k)
    nodes, links = sculpt.node_tree.nodes, sculpt.node_tree.links
    shader = next(k for k in nodes if k.type == "BSDF_PRINCIPLED")
    tint = nodes.new("ShaderNodeVertexColor"); tint.layer_name = "Col"; links.new(tint.outputs["Color"], shader.inputs["Base Color"])
    where = nodes.new("ShaderNodeTexCoord"); last = None
    for kind, scale, strength, deep in (("ShaderNodeTexNoise", 360, .45, .0012), ("ShaderNodeTexVoronoi", 170, .6, .0020)):
        t = nodes.new(kind); t.inputs["Scale"].default_value = scale; links.new(where.outputs["Object"], t.inputs["Vector"])
        if kind.endswith("Voronoi"): t.feature = "DISTANCE_TO_EDGE"
        b = nodes.new("ShaderNodeBump"); b.inputs["Strength"].default_value, b.inputs["Distance"].default_value = strength, deep
        links.new(t.outputs["Distance"] if kind.endswith("Voronoi") else t.outputs[0], b.inputs["Height"])
        if last: links.new(last.outputs["Normal"], b.inputs["Normal"])
        last = b
    links.new(last.outputs["Normal"], shader.inputs["Normal"])
    dense.materials.clear(); dense.materials.append(sculpt); redraw(1.2)
    sculpted = len(dense.polygons)

    # The light copy for the game. The head keeps far more of its shape than the legs.
    high = body; high.name = "CrawlerHigh"
    body = bpy.data.objects.new("Crawler", dense.copy()); scene.collection.objects.link(body)
    group = body.vertex_groups.new(name="Reduce")
    for w, which in ((.10, head), (.55, ~head & ~legs), (1.0, ~head & legs)): group.add([int(i) for i in np.nonzero(which)[0]], w, "REPLACE")
    m = body.modifiers.new("Reduce", "DECIMATE"); m.ratio = 13500 / sum(len(p.vertices) - 2 for p in dense.polygons); m.vertex_group = "Reduce"
    dg = bpy.context.evaluated_depsgraph_get()
    light = bpy.data.meshes.new_from_object(body.evaluated_get(dg), depsgraph=dg)
    body.modifiers.clear(); body.vertex_groups.clear(); body.data = light
    for a in list(light.color_attributes): light.color_attributes.remove(a)
    light.materials.clear(); light.materials.append(SKIN); light.shade_smooth()

    def pick(*obs):
        bpy.ops.object.select_all(action="DESELECT")
        for o in obs: o.select_set(True)
        view.objects.active = obs[-1]

    pick(body)
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT"); bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=.002); bpy.ops.object.mode_set(mode="OBJECT")
    uv = light.uv_layers.active; uv.name = "UVMap"
    for p in light.polygons:
        if p.center.y < -.56 and abs(p.center.x) < .2 and p.center.z > .55:
            for li in p.loop_indices: uv.data[li].uv = uv.data[li].uv * 2.2
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT"); bpy.ops.uv.select_all(action="SELECT"); bpy.ops.uv.pack_islands(margin=.002); bpy.ops.object.mode_set(mode="OBJECT")

    SIZE = 2048
    nodes, links = SKIN.node_tree.nodes, SKIN.node_tree.links
    shader = next(k for k in nodes if k.type == "BSDF_PRINCIPLED")
    target = nodes.new("ShaderNodeTexImage"); nodes.active = target
    engine, scene.render.engine = scene.render.engine, "CYCLES"
    bake = scene.render.bake; bake.use_selected_to_active, bake.cage_extrusion, bake.max_ray_distance, bake.margin = True, .008, .024, 8
    pick(high, body); baked = {}
    for kind, samples, extra in (("NORMAL", 1, {}), ("DIFFUSE", 1, {"pass_filter": {"COLOR"}}), ("AO", 14, {})):
        im = bpy.data.images.new("Crawl" + kind, SIZE, SIZE, alpha=False, float_buffer=kind != "NORMAL"); im.colorspace_settings.name = "Non-Color"
        target.image = im; scene.cycles.samples = samples
        bpy.ops.object.bake(type=kind, **extra)
        a = np.empty(SIZE * SIZE * 4, np.float32); im.pixels.foreach_get(a); baked[kind] = a.reshape(SIZE, SIZE, 4)
        target.image = None; bpy.data.images.remove(im)
    scene.render.engine = engine
    textures = os.path.join(PROJECT, "Tools", "staging", "Textures"); os.makedirs(textures, exist_ok=True)

    def picture(name, rgb, space):
        old = bpy.data.images.get(name)
        if old: bpy.data.images.remove(old)
        im = bpy.data.images.new(name, SIZE, SIZE, alpha=True); im.alpha_mode = "CHANNEL_PACKED"; im.colorspace_settings.name = space
        im.pixels.foreach_set(np.dstack([rgb, np.ones((SIZE, SIZE))]).astype(np.float32).ravel())
        im.filepath_raw = os.path.join(textures, name + ".png"); im.file_format = "PNG"; im.save()
        return im

    shade = np.clip(baked["AO"][..., :1], 0, 1)
    flat = np.clip(baked["DIFFUSE"][..., :3], 0, 1) * (.25 + .75 * shade) * 1.35
    target.image = picture("CrawlerSkin", np.where(flat <= .0031308, flat * 12.92, 1.055 * np.maximum(flat, 1e-6) ** (1 / 2.4) - .055), "sRGB")
    links.new(target.outputs["Color"], shader.inputs["Base Color"])
    second = nodes.new("ShaderNodeTexImage"); second.image = picture("CrawlerSkin_n", baked["NORMAL"][..., :3], "Non-Color")
    bend = nodes.new("ShaderNodeNormalMap"); links.new(second.outputs["Color"], bend.inputs["Color"]); links.new(bend.outputs["Normal"], shader.inputs["Normal"])
    high.hide_set(True); high.hide_render = True; redraw(.6)

    # Eyes, teeth, claws and bristles join the game mesh. Each new point remembers which bone it belongs to.
    bm = bmesh.new(); bm.from_mesh(light)
    layer = bm.verts.layers.float_color.new("Col"); uvs = bm.loops.layers.uv["UVMap"]
    for v in bm.verts: v[layer] = (1, 1, 1, 1)
    for k in (EYE, TOOTH): light.materials.append(k)
    fixed_from, owner = len(bm.verts), []

    def tag(new, slot, tone, bone):
        for v in new: v[layer] = (*tone(v.co), 1); owner.append(bone)
        for f in {f for v in new for f in v.link_faces}:
            f.material_index, f.smooth = slot, True
            for lp in f.loops: lp[uvs].uv = (lp.vert.co.x * 8, lp.vert.co.z * 8)

    def spike(root, way, long, r, tone, bone, seg=6, curl=(0, 0, 0)):
        way = Vector(way).normalized()
        new = bmesh.ops.create_cone(bm, segments=seg, radius1=r, radius2=r * .55, depth=long * .5, matrix=Matrix.Translation(Vector(root) + way * long * .25) @ way.to_track_quat("Z", "Y").to_matrix().to_4x4())["verts"]
        way2 = (way + Vector(curl)).normalized()
        new += bmesh.ops.create_cone(bm, segments=seg, radius1=r * .58, radius2=r * .05, depth=long * .55, matrix=Matrix.Translation(Vector(root) + way * long * .47 + way2 * long * .275) @ way2.to_track_quat("Z", "Y").to_matrix().to_4x4())["verts"]
        a = Vector(root)
        tag(new, 2, lambda co: tuple(q * (.35 + .65 * min(1, (co - a).length / long)) for q in tone), bone)

    for e, r, look in eyes:
        look = (look + Vector((0, -.6, 0))).normalized()

        def iris(co, e=e, look=look):
            k = (co - e).normalized().dot(look)
            return (.02, .015, .015) if k > .93 else (.75, .42, .10) if k > .80 else (.36, .16, .06) if k > .72 else (.95, .86, .70) if k > .1 else (.6, .22, .18)
        tag(bmesh.ops.create_icosphere(bm, subdivisions=3 if r > .02 else 2, radius=r, matrix=Matrix.Translation(e))["verts"], 1, iris, "head")
    for row in (0, 1):
        for i in range(19):
            a = math.radians(-82 + 164 * i / 18 + random.uniform(-3, 3)); inset = row * .013
            tone = (1, .92, .72) if random.random() > .3 else (.55, .40, .26)
            wide = Vector((math.sin(a) * (.050 - inset), -.868 - math.cos(a) * (.052 - inset) + abs(math.sin(a)) ** 3 * .07, 0))
            spike(wide + Vector((0, 0, .762)), (math.sin(a) * .15, .05, -1), random.uniform(.026, .058) * (1 - .3 * row), .0052, tone, "head", 6, (0, .35, 0))
            spike(wide * .95 + Vector((0, -.040, .684)), (math.sin(a) * .15, .05, 1), random.uniform(.022, .048) * (1 - .3 * row), .0048, tone, "jaw", 6, (0, .35, 0))
    for at, way, bone in claws: spike(at - way * .010, way, .062, .0080, (.16, .12, .10), bone, 7, (0, 0, -.55))
    tree = BVHTree.FromPolygons([v.co.copy() for v in light.vertices], [tuple(p.vertices) for p in light.polygons])
    for i in range(70):
        at_y = random.uniform(-.50, .55); hit, normal = tree.ray_cast(Vector((random.gauss(0, .035), at_y, 1.6)), Vector((0, 0, -1)))[:2]
        if hit: spike(hit - normal * .004, normal + Vector((random.uniform(-.3, .3), .8, 0)), random.uniform(.03, .085), .0026, (.10, .08, .08), "chest" if at_y < .15 and at_y > -.28 else "neck" if at_y <= -.28 else "hips", 4, (0, .4, -.2))
    bm.verts.index_update(); bm.to_mesh(light); bm.free(); redraw(.6)

    # Skeleton and weights.
    arm = bpy.data.armatures.new("CrawlerRig"); rig = bpy.data.objects.new("CrawlerRig", arm); scene.collection.objects.link(rig)
    view.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    for name, (a, b, parent) in B.items():
        bone = arm.edit_bones.new(name); bone.head, bone.tail = a, b
        if parent: bone.parent = arm.edit_bones[parent]
    bpy.ops.object.mode_set(mode="OBJECT")
    groups = {n: body.vertex_groups.new(name=n) for n in B}
    lines = {n: (Vector(a), Vector(b)) for n, (a, b, _) in B.items()}
    for v in light.vertices:
        p = v.co
        if v.index >= fixed_from:
            groups[owner[v.index - fixed_from]].add([v.index], 1, "REPLACE"); continue
        if p.y < -.62 and abs(p.x) < .2 and p.z > .5:
            # Below the line between the lips the skin follows the jaw, blending in at the hinge.
            k = max(0, min(1, (-.655 - p.y) / .06)) * max(0, min(1, (.728 + (p.y + .80) * .12 - p.z) / .012 + .5))
            groups["head"].add([v.index], 1 - k, "REPLACE"); groups["jaw"].add([v.index], k, "REPLACE"); continue
        near = []
        for n, (a, b) in lines.items():
            if n == "jaw": continue
            if n.endswith(".L") and p.x < -.01 or n.endswith(".R") and p.x > .01: continue
            ab = b - a; k = max(0, min(1, (p - a).dot(ab) / ab.length_squared))
            near.append((1 / ((p - (a + ab * k)).length + .012) ** 5, n))
        near = sorted(near, reverse=True)[:3]; total = sum(k for k, _ in near)
        for k, n in near: groups[n].add([v.index], k / total, "REPLACE")
    body.parent = rig
    body.modifiers.new("Rig", "ARMATURE").object = rig
    for pb in rig.pose.bones: pb.rotation_mode = "QUATERNION"

    def pose(frame, angles, lift=0.0, along=0.0):
        for pb in rig.pose.bones:
            x, y, z = angles.get(pb.name, (0, 0, 0))
            turn = Matrix.Rotation(math.radians(z), 3, "Z") @ Matrix.Rotation(math.radians(y), 3, "Y") @ Matrix.Rotation(math.radians(x), 3, "X")
            rest = pb.bone.matrix_local.to_3x3()
            pb.rotation_quaternion = (rest.inverted() @ turn @ rest).to_quaternion()
            pb.keyframe_insert("rotation_quaternion", frame=frame)
        h = rig.pose.bones["hips"]
        h.location = h.bone.matrix_local.to_3x3().inverted() @ Vector((0, along, lift)); h.keyframe_insert("location", frame=frame)

    TAU = 2 * math.pi
    for f in range(0, 61, 6):
        a = TAU * f / 60
        pose(1 + f, {"chest": (2 * math.sin(a), 0, 0), "neck": (0, 0, 9 * math.sin(a)), "head": (4 * math.sin(2 * a), 14 * math.sin(a), 6 * math.sin(a)), "jaw": (-5 + 5 * math.sin(2 * a), 0, 0)}, .012 * math.sin(a))

    def gait(start, length, stride, high, bob, low):
        for k in range(9):
            a = TAU * k / 8
            d = {"hips": (0, 3 * math.sin(a), 5 * math.sin(a)), "chest": (0, 0, -9 * math.sin(a)), "neck": (-4, 0, 4 * math.sin(a)), "head": (-3, 7 * math.sin(a + .7), 0), "jaw": (high * .3 * (1 + math.sin(2 * a)), 0, 0)}
            for name, lower, phase in (("upperarm.L", "forearm.L", 0), ("upperarm.R", "forearm.R", math.pi), ("thigh.L", "shin.L", math.pi), ("thigh.R", "shin.R", 0)):
                s = 1 if name.endswith("L") else -1
                swing, up = math.sin(a + phase), max(0, math.cos(a + phase))
                d[name] = (0, -s * high * up, -s * stride * swing)
                d[lower] = (0, s * high * .5 * up, -s * stride * .25 * swing)
            pose(start + length * k / 8, d, low + bob * math.cos(2 * a))

    gait(101, 40, 20, 16, .012, 0)
    gait(201, 20, 38, 27, .040, -.06)
    for f, turn, tilt, k in ((301, 0, 0, 0), (316, 46, 30, 1), (331, 52, -34, 1), (346, 0, 12, .5), (361, -48, -30, 1), (376, -44, 34, 1), (391, 0, 0, 0)):
        pose(f, {"chest": (-13 * k, 0, turn * .25), "neck": (-9 * k, 0, turn * .35), "head": (8 * k, tilt, turn * .4), "jaw": (12 * k, 0, 0)})
    for f, k, shake in ((401, 0, 0), (406, -.25, 0), (411, 1, 0), (415, 1.05, 10), (419, 1, -10), (423, 1.05, 9), (427, 1, -7), (431, 1, 0)):
        d = {"hips": (-30 * k, 0, 0), "chest": (-26 * k, 0, 0), "neck": (22 * k, 0, 0), "head": (30 * k, shake, shake * .5), "jaw": (34 * max(0, k), 0, 0)}
        for t, s in ((".L", 1), (".R", -1)):
            d["upperarm" + t] = (0, 0, -s * 42 * k); d["forearm" + t] = (-62 * k, 0, 0); d["hand" + t] = (-24 * k, 0, 0); d["thigh" + t] = (30 * k, 0, 0)
        pose(f, d, .10 * k, -.10 * k)

    staging = os.path.join(PROJECT, "Tools", "staging", "Models"); os.makedirs(staging, exist_ok=True)
    scene.frame_start, scene.frame_end = 1, 431
    bpy.ops.object.select_all(action="DESELECT")
    rig.select_set(True); body.select_set(True); view.objects.active = rig
    out = os.path.join(staging, "Crawler.fbx")
    bpy.ops.export_scene.fbx(filepath=out, use_selection=True, object_types={"ARMATURE", "MESH"}, add_leaf_bones=False, colors_type="LINEAR",
                             apply_scale_options="FBX_SCALE_UNITS", bake_anim=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False, bake_anim_simplify_factor=0.2)
    bpy.data.libraries.write(os.path.join(PROJECT, "Tools", "blend", "crawler.blend"), {scene})

    lamp.energy = .5
    for spot, power, size in (((1.6, -2.4, 2.4), 90, .8), ((-2.2, 1.4, 2.2), 110, .6), ((-1.2, -2.2, .3), 14, .5)):
        l = bpy.data.lights.new("CrawlerArea", "AREA"); l.energy, l.size = power, size
        o = bpy.data.objects.new("CrawlerArea", l); o.location = spot; o.rotation_euler = (Vector((0, -.2, .7)) - o.location).to_track_quat("-Z", "Y").to_euler(); scene.collection.objects.link(o)
    scene.render.resolution_x, scene.render.resolution_y = 900, 750
    world = bpy.data.worlds.get("CrawlerWorld") or bpy.data.worlds.new("CrawlerWorld"); scene.world = world
    for label, frame in (("idle", 1), ("walk", 111), ("run", 206), ("search", 316), ("grab", 411), ("face", 416), ("side", 1)):
        scene.frame_set(frame)
        if label in ("face", "side"):
            jaw = rig.matrix_world @ rig.pose.bones["head"].center
            cam.location = jaw + (Vector((.30, -.75, .02)) if label == "face" else Vector((.62, -.50, .28))); cam.rotation_euler = (jaw - cam.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(PROJECT, "Logs", "renders", "crawler_" + label + ".png")
        bpy.ops.render.render(write_still=True, scene=scene.name)

    # Leave it running on the spot for whoever is watching.
    arm.display_type = "STICK"
    scene.frame_start, scene.frame_end = 101, 140
    scene.frame_set(101)
    if not window.screen.is_animation_playing: bpy.ops.screen.animation_play()

RESULT = f"sculpt {sculpted} faces; crawler {sum(len(p.vertices) - 2 for p in light.polygons)} triangles, {len(B)} bones, fbx {os.path.getsize(out) // 1024} KB"
