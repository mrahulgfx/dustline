"""Takes the rifle out of the first-person model for the soldiers to carry, and paints the effect sprites. Run: blender --background --factory-startup --python native/art/rifle.py"""
import bpy, os
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, '..', 'assets', 'models')
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, 'source', 'fp_m4a1.glb'), guess_original_bind_pose=False)
gun = bpy.data.objects['Gun_m4a1']; bpy.context.view_layer.update(); home = gun.matrix_world.inverted()
parts = [o for o in gun.children_recursive if o.type == 'MESH']; groups = {'rifle_body': [], 'rifle_magazine': []}
for o in parts:
    world = home @ o.matrix_world; o.data = o.data.copy(); o.data.transform(world); groups['rifle_magazine' if 'Magazine' in o.name else 'rifle_body'].append(o)
for o in parts: o.parent = None; o.matrix_world = Matrix()
for o in [o for o in bpy.data.objects if o not in parts]: bpy.data.objects.remove(o)
for name, group in groups.items():
    bpy.ops.object.select_all(action='DESELECT')
    for o in group: o.select_set(True)
    bpy.context.view_layer.objects.active = group[0]
    if len(group) > 1: bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active; o.name = o.data.name = name
    d = o.modifiers.new('fewer', 'DECIMATE'); d.ratio = .22; bpy.ops.object.modifier_apply(modifier='fewer'); o.data.calc_loop_triangles()
    lo, hi = [Vector([f(v.co[k] for v in o.data.vertices) for k in range(3)]) for f in (min, max)]
    game = lambda v: tuple(round(x, 3) for x in (v.x, v.z, -v.y))
    print('RIFLE', name, len(o.data.loop_triangles), 'centre', game((lo + hi) / 2), 'corners', game(lo), game(hi))
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, 'blend', 'rifle.blend'), compress=True)
bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, 'rifle.glb'), export_format='GLB', export_tangents=True)
