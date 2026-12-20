"""The SMT's start-up video for the tactical display: its own airframe as a low-poly wireframe, in the style of the game's boot videos
(grey faces, light edges, black background; the game tints it with the HUD colour). Rendered with Blender, encoded to VP8 WebM (as the
game's own) by encode_boot_video.sh.

blender -b --factory-startup -P tools/boot_video.py -- <mig29_mesh.json> <out_dir> [--frames 240] [--preview]

4 s at 60 fps, 1024 x 512: the wireframe builds up seen from above, nose left, then turns to a three-quarter view, the front and the side.
"""
import bpy, bmesh, json, math, sys
from mathutils import Matrix, Vector, Quaternion

argv = sys.argv[sys.argv.index("--") + 1:]
MESH, OUT = argv[0], argv[1]
FRAMES = int(argv[argv.index("--frames") + 1]) if "--frames" in argv else 240
PREVIEW = "--preview" in argv
VOXEL = float(argv[argv.index("--remesh") + 1]) if "--remesh" in argv else 0.03
SMOOTH = int(argv[argv.index("--smooth") + 1]) if "--smooth" in argv else 0
SHARP = int(argv[argv.index("--sharp") + 1]) if "--sharp" in argv else 0
ONLY = [int(x) for x in argv[argv.index("--only") + 1].split(",")] if "--only" in argv else None
SKIP = {"cockpit"}   # the cockpit interior: hidden under the canopy, only clutter as wire

for o in list(bpy.data.objects): bpy.data.objects.remove(o)
sc = bpy.context.scene

# ---- the airframe (game frame x right, y up, z forward -> Blender x, z, y): the hull, and apart from it the thin moving surfaces,
# which a voxel grid only half catches (their edges came out as a sawtooth on the fins)
SURFACES = ("aileron", "flap", "rudder", "stab")
d = json.load(open(MESH))
def build(name, keep):
    bm = bmesh.new()
    for p in d["parts"]:
        if p["name"] in SKIP or not keep(p["name"]): continue
        v = p["vertices"]; t = p["triangles"]
        off = Vector(p.get("pivot", [0, 0, 0]))
        vs = [bm.verts.new((v[i] + off.x, v[i + 2] + off.z, v[i + 1] + off.y)) for i in range(0, len(v), 3)]
        for i in range(0, len(t), 3):
            try: bm.faces.new((vs[t[i]], vs[t[i + 1]], vs[t[i + 2]]))
            except ValueError: pass
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.01)
    m = bpy.data.meshes.new(name); bm.to_mesh(m); bm.free()
    o = bpy.data.objects.new(name, m); sc.collection.objects.link(o)
    return o
jet = build("smt", lambda n: not n.startswith(SURFACES))
surf = build("surf", lambda n: n.startswith(SURFACES))
me = jet.data
bb = [Vector(c) for c in jet.bound_box]
ctr = sum(bb, Vector()) / 8
me.transform(Matrix.Translation(-ctr)); surf.data.transform(Matrix.Translation(-ctr))

def apply(o, mod):
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.modifier_apply(modifier=mod.name)

# ---- low-poly like the stock videos. The hull: a watertight shell first (the source has open seams and panel slivers that collapse
# into long spikes), then collapse
bpy.ops.object.select_all(action="DESELECT")
bpy.context.view_layer.objects.active = jet; jet.select_set(True)
if VOXEL > 0:
    rm = jet.modifiers.new("rm", "REMESH"); rm.mode = "VOXEL"; rm.voxel_size = VOXEL; rm.adaptivity = 0
    bpy.ops.object.modifier_apply(modifier="rm")
elif SHARP > 0:
    rm = jet.modifiers.new("rm", "REMESH"); rm.mode = "SHARP"; rm.octree_depth = SHARP; rm.sharpness = 1.0; rm.use_remove_disconnected = False
    bpy.ops.object.modifier_apply(modifier="rm")
if SMOOTH > 0:
    sm = jet.modifiers.new("sm", "SMOOTH"); sm.factor = 0.5; sm.iterations = SMOOTH
    bpy.ops.object.modifier_apply(modifier="sm")
dec = jet.modifiers.new("dec", "DECIMATE"); dec.ratio = 700 / max(1, len(me.polygons))
bpy.ops.object.modifier_apply(modifier="dec")
# the moving surfaces: already simple; a light collapse, then joined to the hull
sd = surf.modifiers.new("sd", "DECIMATE"); sd.ratio = 0.5; apply(surf, sd)
bpy.ops.object.select_all(action="DESELECT")
surf.select_set(True); jet.select_set(True); bpy.context.view_layer.objects.active = jet
bpy.ops.object.join()
me = jet.data
# then merge only nearly flat neighbours into quads (big concave panels make the wire modifier spike at their sharp corners)
bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.mesh.tris_convert_to_quads(face_threshold=math.radians(12), shape_threshold=math.radians(40))
bpy.ops.object.mode_set(mode="OBJECT")
print("[boot] faces", len(me.polygons), "edges", len(me.edges))

def emit(name, val):
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; nt.nodes.clear()
    e = nt.nodes.new("ShaderNodeEmission"); e.inputs[0].default_value = (val, val, val, 1); e.inputs[1].default_value = 1
    o = nt.nodes.new("ShaderNodeOutputMaterial"); nt.links.new(e.outputs[0], o.inputs[0])
    return m

me.materials.append(emit("face", 0.11))   # ~95 of 255 on screen, as the stock faces
wire = jet.copy(); wire.data = me.copy(); wire.name = "wire"; sc.collection.objects.link(wire)
wire.data.materials.clear(); wire.data.materials.append(emit("edge", 0.55))   # ~195, as the stock edges
wm = wire.modifiers.new("wf", "WIREFRAME"); wm.thickness = 0.075; wm.use_replace = True; wm.use_even_offset = False
wire.location.z = 0  # same place
# build up over the first 1.5 s: faces appear in random order, the same order for faces and edges
for o in (jet, wire):
    b = o.modifiers.new("build", "BUILD"); b.frame_start = 1; b.frame_duration = int(FRAMES * 0.375); b.use_random_order = True; b.seed = 7
    if o is wire: o.modifiers.move(o.modifiers.find("build"), 0)

rig = bpy.data.objects.new("rig", None); sc.collection.objects.link(rig)
jet.parent = rig; wire.parent = rig
rig.rotation_mode = "QUATERNION"

# ---- camera: orthographic, looking straight down (screen up = +Y)
cam_d = bpy.data.cameras.new("cam"); cam_d.type = "ORTHO"; cam_d.ortho_scale = 50.0
# 50 m across. The SMT's boot box spans the tactical display at about 3.45:1 and shows only the middle band of this 2:1 frame
# (BootPages.cs), 50 / 3.45 = 14.5 m high: room round the 11.4 m wingspan and the fins. The jet sits right of centre; the left 40% is for the text.
cam = bpy.data.objects.new("cam", cam_d); sc.collection.objects.link(cam)
cam.location = (-0.12 * 50.0, 0, 40); sc.camera = cam   # the jet a little right of centre, clear of the text

def orient(nose, up):
    """rig rotation that puts the jet's nose (Blender +Y) along `nose` and its top (+Z) along `up`, in camera space"""
    n = Vector(nose).normalized(); u = Vector(up); u = (u - n * u.dot(n)).normalized(); r = n.cross(u)
    return Matrix((r, n, u)).transposed().to_quaternion()

top = orient((-1, 0, 0), (0, 0, 1))                 # from above, nose left
iso = orient((-0.62, -0.45, 0.64), (0.25, 0.78, 0.57))   # three-quarter, from in front and above
front = orient((0, 0, 1), (0, 1, 0))                # nose at the viewer
side = orient((-1, 0, 0), (0, 1, 0))                # left side, nose left
keys = [(0.00, top), (0.46, top), (0.62, iso), (0.70, iso), (0.80, front), (0.86, front), (0.95, side), (1.00, side)]

def smooth(t): return t * t * (3 - 2 * t)
def at(f):
    x = (f - 1) / max(1, FRAMES - 1)
    for (a, qa), (b, qb) in zip(keys, keys[1:]):
        if x <= b: return qa.slerp(qb, smooth((x - a) / (b - a)) if b > a else 1)
    return keys[-1][1]

# ---- render: black, emission only, a few samples for clean edges
sc.render.engine = "CYCLES"; sc.cycles.device = "CPU"; sc.cycles.samples = 6; sc.cycles.use_denoising = False
sc.cycles.max_bounces = 0
sc.render.resolution_x, sc.render.resolution_y = 1024, 512
sc.render.resolution_percentage = 50 if PREVIEW else 100
sc.view_settings.view_transform = "Standard"
w = bpy.data.worlds.new("w"); w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0, 0, 0, 1); sc.world = w
sc.render.image_settings.file_format = "PNG"; sc.render.image_settings.color_mode = "RGB"
frames = ONLY if ONLY else [1, int(FRAMES * .2), int(FRAMES * .4), int(FRAMES * .55), int(FRAMES * .66), int(FRAMES * .83), FRAMES] if PREVIEW else range(1, FRAMES + 1)
for f in frames:
    sc.frame_set(f)
    rig.rotation_quaternion = at(f)
    sc.render.filepath = f"{OUT}/f{f:04d}.png"
    bpy.ops.render.render(write_still=True)
print("[boot] done", len(list(frames)), "frames")
