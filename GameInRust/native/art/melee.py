"""The knife: "Tactical Knife" by re1monsen (art/source/guns/knife, CC BY 4.0; the credit in the settings and CREDITS.txt must stay), turned for the hand.
In the game's space the handle runs along Z with the blade towards +Z, the edge looks to -Y, and the origin is the middle of the handle; one unit is 48 cm. It is 22 cm long.
Run: blender --background --factory-startup --python native/art/melee.py, then textures.py"""
import os, sys; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from arsenal import *
LONG, THICK = .22 / .48, 2.2  # the artist's handle is as thin as a ruler: a fist needs eleven millimetres of it
fresh(); bpy.ops.import_scene.gltf(filepath=os.path.join(GUNS, 'knife', 'tactical_knife.glb')); bpy.context.view_layer.update()
parts = [o for o in bpy.data.objects if o.type == 'MESH']; ends = []
for o in parts:
    o.data.transform(o.matrix_world); o.parent = None; o.matrix_world = Matrix(); ends.append((min(v.co.x for v in o.data.vertices), max(v.co.x for v in o.data.vertices)))
    for c in list(o.data.color_attributes): o.data.color_attributes.remove(c)
blade = min(parts, key=lambda o: ends[parts.index(o)][0]); cord = max(parts, key=lambda o: ends[parts.index(o)][0]); grip = next(o for o in parts if o not in (blade, cord))
k = LONG / (max(e[1] for e in ends) - min(e[0] for e in ends)); middle = sum(ends[parts.index(grip)]) / 2
for o in parts:
    # The artist's blade looks to -X with the edge to -Y.
    o.data.transform(UP @ Matrix(((0, 0, k if o == cord else k * THICK, 0), (0, k, 0, 0), (-k, 0, 0, k * middle), (0, 0, 0, 1))))
nodes = blade.data.materials[0].node_tree.nodes; colour = next(n.image for n in nodes if n.type == 'TEX_IMAGE' and n.image.colorspace_settings.name == 'sRGB')
for i in {n.image for n in nodes if n.type == 'TEX_IMAGE'}:
    w, h = i.size; a = np.empty(w * h * 4, np.float32); i.pixels.foreach_get(a); a = a.reshape(h, w, 4)
    for x0, y0, x1, y1 in ((1392, 924, 1802, 996), (1804, 930, 1932, 1064)):  # the maker's lettering and emblem on the blade
        t = np.linspace(0, 1, x1 - x0)[None, :, None]; rows = slice(h - y1, h - y0); a[rows, x0:x1] = a[rows, x0 - 6:x0].mean((0, 1)) * (1 - t) + a[rows, x1:x1 + 6].mean((0, 1)) * t
    i.pixels.foreach_set(a.ravel()); size = 2048 if i == colour else 1024; i.scale(size, size); i.pack()
o = join(parts, 'knife_gun'); tidy([o]); export('knife'); save('knife')
