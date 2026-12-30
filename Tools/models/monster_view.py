# Aims the visible window at the monster and saves check renders.
import bpy, os
from mathutils import Vector

out = os.path.join(PROJECT, "Logs", "renders")
os.makedirs(out, exist_ok=True)
scene = bpy.context.scene


def aim(eye, target):
    return (Vector(target) - Vector(eye)).to_track_quat("-Z", "Y")


for window in bpy.context.window_manager.windows:
    for area in window.screen.areas:
        if area.type == "VIEW_3D":
            view = area.spaces.active.region_3d
            view.view_perspective = "PERSP"
            view.view_location = (0, 0, 1.35)
            view.view_distance = 4.6
            view.view_rotation = aim((1.6, -4.2, 1.7), (0, 0, 1.35))

cam = bpy.data.objects.get("CheckCam")
if not cam:
    cam = bpy.data.objects.new("CheckCam", bpy.data.cameras.new("CheckCam"))
    scene.collection.objects.link(cam)
scene.camera = cam
cam.rotation_mode = "QUATERNION"
engines = [e.identifier for e in scene.render.bl_rna.properties["engine"].enum_items]
scene.render.engine = next((e for e in engines if "EEVEE" in e), scene.render.engine)
scene.render.resolution_x, scene.render.resolution_y = 600, 900
scene.render.image_settings.file_format = "PNG"
for name, eye, target, lens in (("monster_full", (1.6, -4.4, 1.6), (0, 0, 1.3), 45),
                                ("monster_face", (0.35, -1.5, 2.5), (0, -0.2, 2.35), 75)):
    cam.location = eye
    cam.rotation_quaternion = aim(eye, target)
    cam.data.lens = lens
    scene.render.filepath = os.path.join(out, name + ".png")
    bpy.ops.render.render(write_still=True)
RESULT = scene.render.engine
