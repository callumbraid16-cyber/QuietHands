# Christmas decorations and the hats sold in the shop, built one after another in the open window. Exported as Festive.fbx.
import bpy, os, time

window = bpy.context.window_manager.windows[0]
scene = bpy.data.scenes.get("Festive") or bpy.data.scenes.new("Festive")
window.scene = scene

with bpy.context.temp_override(window=window, scene=scene):
    src = open(os.path.join(PROJECT, "Tools", "models", "props.py"), encoding="utf-8").read().split("# ---- things you carry and use")[0]
    src = src.replace("for o in list(bpy.data.objects):\n    bpy.data.objects.remove(o, do_unlink=True)", "")
    exec(compile(src, "props-tools", "exec"), globals())
    COLOURS.update({"Green": (.02, .10, .04), "GlowRed": (.9, .08, .05), "GlowGreen": (.1, .8, .2)})
    for o in list(scene.collection.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    lamp = bpy.data.lights.new("FestiveSun", "SUN"); lamp.energy = 3
    sun = bpy.data.objects.new("FestiveSun", lamp); sun.rotation_euler = (.9, .25, .5)
    scene.collection.objects.link(sun)
    for area in window.screen.areas:
        if area.type == "VIEW_3D":
            v = area.spaces.active.region_3d
            v.view_location, v.view_distance = (3.2, 0, .9), 9
            v.view_rotation = (Vector((3.2, 0, .9)) - Vector((4.2, -8, 3))).to_track_quat("-Z", "Y")
            area.spaces.active.shading.type = "MATERIAL"

    made, spot = [], [0.0]

    def finish(p, wide, dent=0.0):
        """Adds the piece beside the last one and lets the window redraw, so each arrives on screen."""
        o = p.done(dent)
        spot[0] += wide / 2
        o.location = (spot[0], 0, 0)
        spot[0] += wide / 2
        made.append(o)
        bpy.context.view_layer.update()
        bpy.ops.wm.redraw_timer(type="DRAW_WIN_SWAP", iterations=1)
        time.sleep(.6)

    # ---- decorations
    p = Part("XmasTree"); p.tube((0, 0, 0), (0, 0, .35), .07, "Wood", 10).tube((0, 0, 0), (0, 0, .16), .20, "Red", 14, .24)
    tiers = ((.28, .78, .62), (.72, .64, .60), (1.12, .48, .56), (1.48, .32, .52))
    for k, (z, r, h) in enumerate(tiers):
        p.tube((0, 0, z), (0, 0, z + h), r, "Green", 13, .03)
        for i in range(13):
            a = 2 * math.pi * (i + .5 * (k % 2)) / 13
            p.tube((math.cos(a) * r * .80, math.sin(a) * r * .80, z + .07), (math.cos(a) * r * 1.10, math.sin(a) * r * 1.10, z - .07), .055, "Green", 5, .008)
        for i in range(7 - k):
            a = 2 * math.pi * i / (7 - k) + k * .7
            p.ball((math.cos(a) * r * .86, math.sin(a) * r * .86, z + .09), .048, ("Red", "Yellow", "White")[(i + k) % 3], detail=1)
            b = a + .4
            p.ball((math.cos(b) * r * .62, math.sin(b) * r * .62, z + .25), .024, ("GlowRed", "Lamp", "GlowGreen")[(i + k) % 3], detail=1)
    for i in range(5):
        a = 2 * math.pi * i / 5 + math.pi / 2
        p.tube((0, 0, 2.08), (math.cos(a) * .15, 0, 2.08 + math.sin(a) * .15), .045, "Lamp", 5, .004)
    finish(p, 1.9)

    p = Part("Wreath")
    for i in range(18):
        a = 2 * math.pi * i / 18
        for k in range(2):
            t = a + k * .17
            p.tube((math.cos(t) * .20, -.04, math.sin(t) * .20), (math.cos(t + .5) * (.31 if k else .13), -.09, math.sin(t + .5) * (.31 if k else .13)), .034, "Green", 5, .006)
    ring(p, (0, -.04, 0), .21, .040, "Green", "Y", 18, 6)
    for i in range(6):
        a = math.pi * i / 3 + .3
        p.ball((math.cos(a) * .22, -.095, math.sin(a) * .22), .024, "GlowRed" if i % 2 else "Red", detail=1)
    for s in (-1, 1):
        p.box((s * .075, -.10, -.20), (.13, .03, .08), "Red", rot=(0, s * 24, 0)).box((s * .04, -.09, -.31), (.045, .012, .18), "Red", rot=(0, s * 12, 0), bevel=0)
    p.ball((0, -.115, -.20), .032, "Red", detail=1); finish(p, .9)

    # Two metres of lights on a sagging wire, to run along a wall.
    p = Part("FairyLights")
    wire(p, [(-1, -.03, 0), (-.5, -.03, -.14), (0, -.03, 0), (.5, -.03, -.14), (1, -.03, 0)], .006, "Dark", 4, 3)
    for i in range(10):
        x = -.9 + i * .2
        z = -.14 * abs(math.sin(math.pi * x)) - .035
        p.tube((x, -.035, z + .028), (x, -.035, z + .008), .012, "Dark", 5).ball((x, -.035, z - .012), .021, ("GlowRed", "Lamp", "GlowGreen")[i % 3], (1, 1, 1.35), 1)
    finish(p, 2.2)

    p = Part("Presents")
    for at, size, m, r, turn in (((-.20, .05, .16), (.40, .36, .32), "Red", "White", 8), ((.24, -.04, .11), (.32, .30, .22), "Green", "Yellow", -14), ((-.18, .05, .40), (.24, .22, .16), "White", "Red", 25)):
        p.box(at, size, m, rot=(0, 0, turn), bevel=.006).box(at, (size[0] * 1.02, .05, size[2] * 1.03), r, rot=(0, 0, turn), bevel=0).box(at, (.05, size[1] * 1.02, size[2] * 1.03), r, rot=(0, 0, turn), bevel=0)
        for s in (-1, 1):
            p.box((at[0] + s * .045, at[1], at[2] + size[2] / 2 + .025), (.09, .04, .035), r, rot=(0, s * -25, turn), bevel=.006)
    finish(p, 1.1)

    p = Part("CandyCane")
    pts = [Vector((0, 0, z * .1)) for z in range(10)] + [Vector((.14 - math.cos(a) * .14, 0, .9 + math.sin(a) * .14)) for a in [math.pi * k / 7 for k in range(1, 8)]] + [Vector((.28, 0, .80))]
    for i, (a, b) in enumerate(zip(pts, pts[1:])):
        p.tube(a, b, .042, "Red" if i % 2 else "White", 9)
    finish(p, .7)

    p = Part("Snowman"); p.ball((0, 0, .34), .38, "White", (1, 1, .92)).ball((0, 0, .88), .28, "White").ball((0, 0, 1.28), .20, "White")
    p.tube((0, -.18, 1.27), (0, -.42, 1.24), .032, "Yellow", 8, .004)
    for s in (-1, 1):
        p.ball((s * .075, -.180, 1.34), .024, "Dark", detail=1).tube((s * .24, 0, .95), (s * .62, -.06, 1.18), .016, "Wood", 6).tube((s * .52, -.045, 1.12), (s * .60, -.02, 1.28), .010, "Wood", 5)
    for i in range(3):
        p.ball((0, -.275 + abs(i - 1) * .018, .76 + i * .11), .022, "Dark", detail=1)
    for i in range(5):
        p.ball(((i - 2) * .038, -.188 + abs(i - 2) * .008, 1.20 + abs(i - 2) * .012), .012, "Dark", detail=1)
    p.tube((0, 0, 1.08), (0, 0, 1.15), .205, "Red", 16).box((.12, -.20, .98), (.09, .03, .26), "Red", rot=(0, 8, 0)).tube((0, 0, 1.43), (0, 0, 1.45), .24, "Dark", 16).tube((0, 0, 1.45), (0, 0, 1.68), .15, "Dark", 16).tube((0, 0, 1.46), (0, 0, 1.50), .154, "Red", 16)
    finish(p, 1.5)

    p = Part("Pine"); p.tube((0, 0, 0), (0, 0, 1.0), .13, "Wood", 9, .10)
    for k, (z, r, h) in enumerate(((.7, 1.05, 1.2), (1.5, .85, 1.1), (2.3, .62, 1.0), (3.0, .38, .9))):
        p.tube((0, 0, z), (0, 0, z + h), r, "Green", 11, .03).tube((0, 0, z + h * .42), (0, 0, z + h * 1.01), r * .60, "White", 11, .02)
        for i in range(11):
            a = 2 * math.pi * (i + .5 * (k % 2)) / 11
            p.tube((math.cos(a) * r * .82, math.sin(a) * r * .82, z + .10), (math.cos(a) * r * 1.12, math.sin(a) * r * 1.12, z - .10), .09, "Green", 5, .01)
    finish(p, 2.4)

    # ---- hats. The origin is the middle of the ape's head, and the face looks along -Y.
    def brim(p, z, r, thick, m, seg=20):
        return p.tube((0, .02, z), (0, .02, z + thick), r, m, seg)

    p = Part("HatParty"); p.tube((0, .02, .115), (0, .03, .34), .092, "Red", 18, .006)
    for i in range(4):
        z = .135 + i * .045
        ring(p, (0, .021 + i * .002, z), .086 - i * .0185, .007, "Yellow" if i % 2 else "White", "Z", 16, 5)
    p.ball((0, .03, .345), .024, "Yellow", detail=1); finish(p, .5)

    p = Part("HatSanta"); brim(p, .085, .125, .045, "White")
    for i in range(14):
        a = 2 * math.pi * i / 14
        p.ball((math.cos(a) * .118, .02 + math.sin(a) * .118, .107), .031, "White", detail=1)
    last = Vector((0, .02, .12)); r = .112
    for at, r2 in (((0, .03, .20), .092), ((.02, .05, .27), .066), ((.07, .08, .31), .046), ((.13, .11, .30), .030), ((.175, .13, .25), .016)):
        p.tube(last, at, r, "Red", 16, r2); p.ball(at, r2, "Red", detail=2); last, r = Vector(at), r2
    p.ball((.185, .135, .225), .034, "White", detail=2); finish(p, .5)

    p = Part("HatHard"); p.ball((0, .02, .10), .128, "Yellow", (1, 1.08, .86), 3).box((0, -.115, .098), (.17, .09, .012), "Yellow", rot=(-10, 0, 0), bevel=.004)
    brim(p, .090, .140, .014, "Yellow", 24)
    for x in (-.035, 0, .035):
        p.box((x, .02, .205), (.012, .15, .020), "Yellow", bevel=.004)
    p.box((0, -.118, .150), (.055, .030, .045), "Dark").tube((0, -.13, .150), (0, -.142, .150), .018, "Lamp", 12); finish(p, .5)

    p = Part("HatCrown"); brim(p, .105, .108, .050, "Yellow", 20)
    for i in range(8):
        a = 2 * math.pi * i / 8
        x, y = math.cos(a) * .102, .02 + math.sin(a) * .102
        p.tube((x, y, .15), (x * 1.08, y * 1.08, .235), .034, "Yellow", 6, .004).ball((x * 1.09, y * 1.09, .238), .012, "GlowRed" if i % 2 else "White", detail=1)
        p.ball((math.cos(a + .39) * .108, .02 + math.sin(a + .39) * .108, .130), .011, "GlowGreen" if i % 2 else "Red", detail=1)
    finish(p, .5)

    p = Part("HatAntlers"); ring(p, (0, .02, .120), .104, .011, "Red", "Z", 18, 6)
    for s in (-1, 1):
        line = [(s * .055, .02, .150), (s * .095, .03, .235), (s * .165, .03, .295), (s * .180, .02, .375)]
        for (a, b), r in zip(zip(line, line[1:]), (.016, .014, .011)):
            p.tube(a, b, r, "Wood", 8, r * .85)
        p.tube((s * .095, .03, .235), (s * .060, .01, .310), .011, "Wood", 7, .005).tube((s * .165, .03, .295), (s * .235, .02, .330), .011, "Wood", 7, .005)
        p.ball((s * .090, -.055, .135), .017, "Yellow", detail=1)
    p.ball((0, -.166, .004), .021, "GlowRed", detail=2); finish(p, .6)

    p = Part("HatTop"); brim(p, .105, .165, .012, "Dark", 26); p.tube((0, .02, .115), (0, .02, .300), .100, "Dark", 24, .112).tube((0, .02, .118), (0, .02, .150), .104, "Red", 24).box((.085, -.045, .165), (.020, .010, .070), "Green", rot=(0, 15, 0), bevel=0); finish(p, .6)

    p = Part("HatBeanie"); p.ball((0, .02, .085), .130, "Red", (1, 1.06, .95), 3); ring(p, (0, .02, .095), .124, .024, "White", "Z", 22, 8)
    for i in range(12):
        a = 2 * math.pi * i / 12
        p.tube((math.cos(a) * .126, .02 + math.sin(a) * .130, .115), (math.cos(a) * .050, .02 + math.sin(a) * .052, .200), .010, "Red", 5, .006)
    p.ball((0, .02, .225), .040, "White", detail=2); finish(p, .5)

    p = Part("HatCowboy"); p.tube((0, .02, .110), (0, .02, .245), .108, "Wood", 24, .088).ball((0, .02, .240), .088, "Wood", (1, 1.1, .32), 2).tube((0, .02, .116), (0, .02, .142), .111, "Dark", 24)
    for i in range(24):
        a, b = 2 * math.pi * i / 24, 2 * math.pi * (i + 1) / 24
        lift = lambda t: .105 + .055 * abs(math.cos(t)) ** 3
        for r in (.115, .150, .185):
            p.tube((math.cos(a) * r, .02 + math.sin(a) * r * 1.12, lift(a) - (.185 - r) * .25), (math.cos(b) * r, .02 + math.sin(b) * r * 1.12, lift(b) - (.185 - r) * .25), .020 if r < .18 else .012, "Wood", 5)
    p.box((0, -.092, .130), (.034, .012, .030), "Yellow", bevel=.003); finish(p, .6)

    p = Part("HatWizard"); brim(p, .100, .190, .010, "Dark", 26); last, r = Vector((0, .02, .105)), .112
    for at, r2 in (((0, .02, .20), .086), ((.010, .035, .29), .058), ((.035, .055, .37), .034), ((.075, .085, .43), .012)):
        p.tube(last, at, r, "Dark", 18, r2).ball(at, r2, "Dark", detail=2); last, r = Vector(at), r2
    p.tube((0, .02, .110), (0, .02, .135), .114, "Yellow", 22)
    for x, z in ((-.045, .185), (.040, .215), (-.010, .265)):
        for k in range(3):
            p.box((x, -.075 + (z - .185) * .42, z), (.034, .006, .007), "Lamp", rot=(-18, k * 60, 0), bevel=0)
    p.ball((.078, .087, .436), .016, "Yellow", detail=1); finish(p, .6)

    p = Part("HatPumpkin")
    for i in range(10):
        a = 2 * math.pi * i / 10
        p.ball((math.cos(a) * .070, .02 + math.sin(a) * .070, .165), .072, "Yellow", (1, 1, 1.05), 2)
    for s in (-1, 1):
        p.box((s * .045, -.118, .185), (.034, .016, .030), "Dark", rot=(0, 45, 0), bevel=0)
    for i in range(5):
        p.box(((i - 2) * .026, -.121 + abs(i - 2) * .006, .135 + abs(i - 2) * .008), (.022, .016, .020 if i % 2 else .012), "Dark", bevel=0)
    p.tube((0, .02, .225), (.018, .03, .285), .018, "Wood", 8, .012).tube((.01, .03, .25), (.075, .02, .262), .006, "Green", 6, .003); finish(p, .5)

    p = Part("HatViking"); p.ball((0, .02, .085), .132, "Metal", (1, 1.06, 1), 3); ring(p, (0, .02, .100), .130, .014, "Yellow", "Z", 22, 6)
    p.box((0, .02, .212), (.022, .20, .014), "Yellow", bevel=.003).box((0, -.128, .060), (.020, .012, .085), "Yellow", bevel=.003)
    for s in (-1, 1):
        last, r = Vector((s * .118, .02, .145)), .034
        p.ball(last, .040, "Yellow", detail=2)
        for at, r2 in (((s * .180, .015, .165), .029), ((s * .222, .005, .215), .021), ((s * .232, -.005, .270), .012), ((s * .222, -.012, .310), .003)):
            p.tube(last, at, r, "White", 12, r2).ball(at, r2, "White", detail=1); last, r = Vector(at), r2
    for i in range(8):
        a = 2 * math.pi * (i + .5) / 8
        p.ball((math.cos(a) * .140, .02 + math.sin(a) * .143, .100), .009, "Dark", detail=1)
    finish(p, .7)

    p = Part("HatHalo"); ring(p, (0, .02, .285), .105, .014, "Lamp", "Z", 28, 8)
    p.tube((0, .125, .09), (0, .135, .20), .004, "Yellow", 6).tube((0, .135, .20), (0, .122, .285), .004, "Yellow", 6); ring(p, (0, .02, .105), .118, .006, "Yellow", "Z", 22, 5); finish(p, .5)

    # Something to stand hats on in the shop.
    p = Part("Pedestal"); p.box((0, 0, .04), (.46, .46, .08), "Dark", bevel=.008).box((0, 0, .45), (.36, .36, .78), "Wood", bevel=.010).box((0, 0, .87), (.46, .46, .06), "Red", bevel=.010)
    for s in (-1, 1):
        for f in (-1, 1):
            p.box((s * .175, f * .175, .45), (.03, .03, .78), "Yellow", bevel=.004)
    finish(p, .8)

    spots = [(o, o.location.copy()) for o in made]
    bpy.ops.object.select_all(action="DESELECT")
    for o in made:
        o.location = (0, 0, 0)
        o.select_set(True)
    bpy.context.view_layer.objects.active = made[0]
    bpy.ops.export_scene.fbx(filepath=os.path.join(PROJECT, "Tools", "staging", "Festive.fbx"), use_selection=True, object_types={"MESH"},
                             bake_space_transform=True, apply_scale_options="FBX_SCALE_UNITS", colors_type="LINEAR", bake_anim=False)
    bpy.ops.object.select_all(action="DESELECT")
    for o, l in spots:
        o.location = l
    bpy.data.libraries.write(os.path.join(PROJECT, "Tools", "blend", "festive.blend"), {scene})

RESULT = "; ".join(f"{o.name} {sum(len(f.vertices) - 2 for f in o.data.polygons)}" for o in made)
