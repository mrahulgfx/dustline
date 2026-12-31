"""What the hands take out of the pouches: the three grenades with their levers, the pull ring by itself, the injector of the medkit and a pack of magazines.
In metres, each upright about its middle; the lever and the ring's lug look to +Z. Run: blender --background --factory-startup --python native/art/gear.py [-- preview folder], then textures.py"""
import os
HERE = os.path.dirname(os.path.abspath(__file__))
exec(open(os.path.join(HERE, 'machines.py'), encoding='utf8').read().split('todo = {')[0])
for k in SCALE: SCALE[k] = .09
STEELY, OLIVE, YELLOW = 0x8d9296, 0x434a2c, 0xb9952c
def turned(steps, kind, c, sides=28, x=0, z=0):
    """A round part from (height, radius) steps, lowest first."""
    b = bmesh.new(); rows = [[b.verts.new((x + r * math.cos(k * math.tau / sides), y, z + r * math.sin(k * math.tau / sides))) for k in range(sides)] for y, r in steps]
    for p, q in zip(rows, rows[1:]):
        for k in range(sides): b.faces.new((p[k], q[k], q[(k + 1) % sides], p[(k + 1) % sides]))
    b.faces.new(rows[0]); b.faces.new(rows[-1]); own(b, kind, c)
def own(b, kind, c):
    bmesh.ops.recalc_face_normals(b, faces=b.faces); b.transform(UP); uv, tint = b.loops.layers.uv.new('UVMap'), b.loops.layers.float_color.new('Color'); rgb = linear(c)
    for f in b.faces:
        n = f.normal; f.smooth = True
        for l in f.loops: q = l.vert.co; l[uv].uv = ((q.y if abs(n.x) > .6 else q.x) / .09, (q.z if abs(n.z) < .6 else q.y) / .09); l[tint] = rgb + [1]
    t = bpy.data.meshes.new('t'); b.to_mesh(t); b.free(); mine.setdefault(kind, bmesh.new()).from_mesh(t); bpy.data.meshes.remove(t)
mine = {}
def fuse(y, r):
    """The fuse on top with its safety lever down the side."""
    turned([(y - .004, .0135), (y + .004, .0135), (y + .006, .011), (y + .016, .011), (y + .02, .008)], 'metal', STEELY, 20)
    box(0, y + .017, .006, .014, .007, .03, 'metal', STEELY, bevel=.0015)
    path = [(y + .019, .018), (y + .008, r + .008), (y - .02, r + .009), (y - .05, r + .006)]
    for (y0, z0), (y1, z1) in zip(path, path[1:]):
        a = math.atan2(z1 - z0, y0 - y1); m = place(0, (y0 + y1) / 2, (z0 + z1) / 2, 0, -a); box(0, 0, 0, .013, math.hypot(y1 - y0, z1 - z0) + .002, .0022, 'paint', c_lever, at=m, bevel=.0006)
# The pieces are too small for the helper's own limit on bevels.
def box(x, y, z, w, h, d, kind='metal', c=IRON, at=None, bevel=.002):
    b = bmesh.new(); bmesh.ops.create_cube(b, size=1); b.transform(Matrix.Translation((x, y, z)) @ Matrix.Diagonal((w, h, d, 1)))
    bmesh.ops.bevel(b, geom=b.edges[:], offset=min(bevel, min(w, h, d) * .3), segments=2, profile=.6, affect='EDGES'); b.transform(at or place(0, 0, 0)); put(b, kind, c)
def finish(name, eye=(.13, .09, .2)):
    parent = node(name); gather(parent)
    for kind, b in list(mine.items()): make(f'{name}_{kind}_round', b, NAMES[kind], parent)
    mine.clear()
    # So small in the picture that small pictures do.
    for i in bpy.data.images:
        if i.size[0] > 128: i.scale(128, 128); i.pack()
    shoot(name, eye, (0, 0, 0), 36); done(name)
c_lever = OLIVE
fresh(); s = .032; turned([(-s * math.cos(a), max(s * math.sin(a), .004)) for a in [math.pi * k / 18 for k in range(1, 17)]] + [(.034, .013)], 'paint', OLIVE); turned([(-.003, .0326), (-.0015, .0332), (.0015, .0332), (.003, .0326)], 'paint', 0x3a4126)
turned([(.0165, .0283), (.0215, .0252)], 'paint', YELLOW); fuse(.036, .0265); finish('nade_frag')
c_lever = STEELY
fresh(); turned([(-.058, .026), (-.056, .0285), (-.052, .029), (.043, .029), (.047, .0285), (.049, .025), (.05, .013)], 'paint', 0x4d5650); turned([(.02, .0293), (.03, .0293)], 'paint', 0xc9ccc6); turned([(-.053, .0302), (-.05, .0302)], 'metal', STEELY)
turned([(.044, .0302), (.047, .0302)], 'metal', STEELY); fuse(.053, .024); finish('nade_smoke', (.17, .1, .26))
fresh(); turned([(-.048, .019), (.036, .019)], 'paint', 0xa9aca8); turned([(-.056, .024), (-.054, .0265), (-.043, .0265), (-.041, .024)], 'metal', 0x2b2e30, 8); turned([(.03, .024), (.032, .0265), (.041, .0265), (.043, .024)], 'metal', 0x2b2e30, 8)
for k in range(8):
    a = (k + .5) * math.tau / 8; rod((.0225 * math.cos(a), -.045, .0225 * math.sin(a)), (.0225 * math.cos(a), .034, .0225 * math.sin(a)), .0036, 'metal', 0x2b2e30, 8)
fuse(.046, .0215); finish('nade_flash', (.17, .1, .26))
# The ring, with the split pin that comes out with it.
fresh(); n = 22; p = [(.0125 * math.cos(k * math.tau / n), .0125 * math.sin(k * math.tau / n), 0) for k in range(n + 1)]
for a, b in zip(p, p[1:]): rod(a, b, .0011, 'metal', STEELY, 8)
rod((-.0125, 0, 0), (-.036, .001, 0), .0011, 'metal', STEELY, 6); rod((-.0125, 0, .0016), (-.034, -.002, .0016), .001, 'metal', STEELY, 6); finish('ring', (.02, .03, .12))
# The injector: a grey barrel with a window, an orange tip below and a blue cap on top.
fresh(); turned([(-.05, .0098), (-.048, .0112), (.046, .0112), (.048, .0098)], 'paint', 0xb9bdb8); turned([(-.072, .0045), (-.068, .0068), (-.052, .0085), (-.05, .0085)], 'paint', 0xc8481c); turned([(.048, .0092), (.05, .0104), (.062, .0104), (.064, .0092)], 'paint', 0x2a4a6a)
turned([(-.012, .01135), (.022, .01135)], 'paint', 0x2f5d3a); box(0, .03, .0112, .006, .02, .0015, 'glass', 0x10202a, bevel=.0005); finish('stim', (.15, .06, .24))
# Two magazines strapped together, as they come out of a case.
fresh()
for x in (-.0145, .0145): box(x, 0, 0, .025, .17, .062, 'paint', 0x2a2c2d, bevel=.004); box(x, .087, .002, .015, .008, .05, 'metal', 0xb08a42, bevel=.002); box(x, -.088, 0, .028, .01, .068, 'paint', 0x1b1d1f, bevel=.003)
for y in (-.035, .035): box(0, y, 0, .059, .02, .067, 'canvas', 0x4a5436, bevel=.003)
finish('mags', (.25, .15, .4))
