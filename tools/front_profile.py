"""The SMT's head-on line drawing for the stores panel of the tactical display, in place of the KR-67's (multirole1_frontProfile:
1024 x 256, light grey outlines on black, drawn additively so the black disappears). Freestyle lines of the SMT's own airframe:
silhouette, creases and part borders, faces black.

blender -b --factory-startup -P tools/front_profile.py -- <mig29_mesh.json> <out.png>
"""
import bpy, bmesh, json, math, sys
from mathutils import Matrix, Vector

argv = sys.argv[sys.argv.index("--") + 1:]
MESH, OUT = argv[0], argv[1]
SKIP = {"cockpit"}

for o in list(bpy.data.objects): bpy.data.objects.remove(o)
sc = bpy.context.scene

# game frame x right, y up, z forward -> Blender x, z, y; each part its own object, so their borders draw as lines
d = json.load(open(MESH))
objs = []
for p in d["parts"]:
    if p["name"] in SKIP: continue
    v = p["vertices"]; t = p["triangles"]
    off = Vector(p.get("pivot", [0, 0, 0]))
    bm = bmesh.new()
    vs = [bm.verts.new((v[i] + off.x, v[i + 2] + off.z, v[i + 1] + off.y)) for i in range(0, len(v), 3)]
    for i in range(0, len(t), 3):
        try: bm.faces.new((vs[t[i]], vs[t[i + 1]], vs[t[i + 2]]))
        except ValueError: pass
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.004)
    me = bpy.data.meshes.new(p["name"]); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(p["name"], me); sc.collection.objects.link(o); objs.append(o)

black = bpy.data.materials.new("black"); black.use_nodes = True
nt = black.node_tree; nt.nodes.clear()
e = nt.nodes.new("ShaderNodeEmission"); e.inputs[0].default_value = (0, 0, 0, 1)
out = nt.nodes.new("ShaderNodeOutputMaterial"); nt.links.new(e.outputs[0], out.inputs[0])
for o in objs: o.data.materials.append(black)

# bounds, for the framing: wingspan across, fin tops to gear doors up and down
pts = [o.matrix_world @ v.co for o in objs for v in o.data.vertices]
xmin = min(p.x for p in pts); xmax = max(p.x for p in pts); zmin = min(p.z for p in pts); zmax = max(p.z for p in pts)
cx, cz = (xmin + xmax) / 2, (zmin + zmax) / 2
W, H = 1024, 256
span = xmax - xmin; height = zmax - zmin
scale = max(span / 0.92, height / 0.95 * W / H)   # metres across the image: the stock drawing spans ~92% of the width
print(f"[front] span {span:.2f} m, height {height:.2f} m, image {scale:.2f} m across")

cam_d = bpy.data.cameras.new("cam"); cam_d.type = "ORTHO"; cam_d.ortho_scale = scale
cam = bpy.data.objects.new("cam", cam_d); sc.collection.objects.link(cam)
cam.location = (cx, 60, cz); cam.rotation_euler = (math.radians(90), 0, math.radians(180))   # in front of the nose, looking aft
sc.camera = cam

sc.render.engine = "CYCLES"; sc.cycles.device = "CPU"; sc.cycles.samples = 4; sc.cycles.max_bounces = 0
sc.render.resolution_x, sc.render.resolution_y, sc.render.resolution_percentage = W, H, 100
sc.view_settings.view_transform = "Standard"
w = bpy.data.worlds.new("w"); w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0, 0, 0, 1); sc.world = w

sc.render.use_freestyle = True
sc.render.line_thickness_mode = "ABSOLUTE"; sc.render.line_thickness = 1.0
vl = sc.view_layers[0]; vl.use_freestyle = True
fs = vl.freestyle_settings; fs.crease_angle = math.radians(140)
ls = fs.linesets[0] if fs.linesets else fs.linesets.new("lines")
ls.select_by_visibility = True; ls.visibility = "VISIBLE"
ls.select_silhouette = True; ls.select_border = True; ls.select_crease = True; ls.select_contour = True; ls.select_external_contour = True
ls.select_material_boundary = False; ls.select_edge_mark = False
style = ls.linestyle
style.color = (0.62, 0.62, 0.62)   # ~214 of 255 on screen, as the stock drawing
style.thickness = 2.0
style.chaining = "PLAIN"

sc.render.image_settings.file_format = "PNG"; sc.render.image_settings.color_mode = "RGBA"
sc.render.film_transparent = False
sc.render.filepath = OUT
bpy.ops.render.render(write_still=True)
print("[front] wrote", OUT)
