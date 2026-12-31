"""Renders exported models for a visual check: blender --background --factory-startup --python preview.py -- out_dir name ..."""
import bpy, sys, os
from mathutils import Vector
out, *names = sys.argv[sys.argv.index('--') + 1:]
models = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'assets', 'models')
for name in names:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    s = bpy.context.scene
    bpy.ops.import_scene.gltf(filepath=os.path.join(models, name + '.glb'), guess_original_bind_pose=False)
    s.frame_set(1); deps = bpy.context.evaluated_depsgraph_get()
    for o in s.objects:
        if '_lod1' in o.name or '_lod2' in o.name: o.hide_render = True
    bpy.context.view_layer.update()
    # Measure the posed mesh: a rigged model's stored bounds are its unposed ones.
    pts = []
    for o in s.objects:
        if o.type != 'MESH' or o.hide_render or o.name.startswith('Icosphere'): continue
        e = o.evaluated_get(deps); m = e.to_mesh(); pts += [e.matrix_world @ v.co for v in m.vertices]
    lo, hi = [Vector([f(p[k] for p in pts) for k in range(3)]) for f in (min, max)]
    mid, size = (lo + hi) / 2, (hi - lo).length
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); s.collection.objects.link(cam); s.camera = cam
    cam.location = mid + Vector((.75, 1, .4)).normalized() * size * 1.45
    cam.rotation_euler = (mid - cam.location).to_track_quat('-Z', 'Y').to_euler(); cam.data.clip_start = .001; cam.data.clip_end = 5000; print('BOUNDS', name, [round(x, 2) for x in lo], [round(x, 2) for x in hi])
    sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sun.data.energy = 4; sun.rotation_euler = (.7, .3, 2.6); s.collection.objects.link(sun)
    s.world = bpy.data.worlds.new('w'); s.world.use_nodes = True; s.world.node_tree.nodes['Background'].inputs[0].default_value = (.5, .58, .7, 1)
    s.render.engine = 'BLENDER_EEVEE'; s.eevee.taa_render_samples = 16
    s.render.resolution_x, s.render.resolution_y = 800, 450; s.render.image_settings.file_format = 'JPEG'
    s.render.filepath = os.path.join(out, name + '.jpg'); bpy.ops.render.render(write_still=True)
