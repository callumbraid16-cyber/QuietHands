# Keeps a visible Blender window linked to this project.
# Scripts dropped into Tools/live/blender are run in order, in the open window.
import bpy, os, traceback

HERE = os.path.dirname(os.path.abspath(__file__))
QUEUE = os.path.join(HERE, "live", "blender")
os.makedirs(QUEUE, exist_ok=True)


def tick():
    for name in sorted(n for n in os.listdir(QUEUE) if n.endswith(".py")):
        path = os.path.join(QUEUE, name)
        result = path[:-3] + ".result.txt"
        try:
            with open(path, encoding="utf-8") as f:
                code = f.read()
            os.replace(path, path + ".done")
            scope = {"__name__": "__main__", "__file__": path, "PROJECT": os.path.dirname(HERE)}
            exec(compile(code, path, "exec"), scope)
            text = "OK " + str(scope.get("RESULT", ""))
        except Exception:
            text = "FAILED\n" + traceback.format_exc()
        with open(result, "w", encoding="utf-8") as f:
            f.write(text)
    return 0.5


bpy.app.timers.register(tick, first_interval=1.0, persistent=True)
with open(os.path.join(QUEUE, "ready.txt"), "w") as f:
    f.write("ready " + bpy.app.version_string)
