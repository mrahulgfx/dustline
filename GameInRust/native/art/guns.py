"""Models the guns that did not come with the first game: an AK, a suppressed MP5, a scoped M110, a big pistol, a shotgun, a machine gun, a suppressor and a holographic sight.
Each is built from side profiles, turned parts and bevelled blocks, then fitted into the hands of the M4 model.
The P226 comes from convert.py and only gets the body of its magazine here: run `guns.py -- <folder> p226` after converting it again.
Run: blender --background --factory-startup --python native/art/guns.py [-- preview folder], then textures.py"""
import bpy, bmesh, math, os, sys
import numpy as np
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, '..', 'assets', 'models')
preview = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else None
UP = Matrix(((1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))  # game space (Y up, muzzle to -Z) to Blender; one unit is half a metre
STEEL, BLUED, WORN, POLY, WOOD, TAN, BRASS, GLASS = 0x34373b, 0x24272b, 0x5b5f63, 0x1d1f20, 0x5e3216, 0x8a7656, 0xb08a42, 0x10202a
parts, part = {}, 'body'

def linear(c): return [((v / 255 + .055) / 1.055) ** 2.4 if v > 10 else v / 255 / 12.92 for v in (c >> 16, c >> 8 & 255, c & 255)]
def put(b, kind, c, edges=()):
    """Adds a finished piece (game space). Bevelled edges are rubbed brighter, the way a carried gun wears."""
    bmesh.ops.recalc_face_normals(b, faces=b.faces); b.transform(UP)
    uv, tint = b.loops.layers.uv.new('UVMap'), b.loops.layers.float_color.new('Color'); rgb = linear(c); worn = set(edges); s = .32
    for f in b.faces:
        n = f.normal; f.smooth = True; k = 1.9 if f in worn and kind == 'gun_steel' else 1.35 if f in worn else 1
        for l in f.loops:
            q = l.vert.co; l[uv].uv = ((q.y if abs(n.x) > .6 or abs(n.z) > .6 else q.x) / s, (q.z if abs(n.z) < .6 else q.x) / s); l[tint] = [min(1, v * k) for v in rgb] + [1]
    t = bpy.data.meshes.new('t'); b.to_mesh(t); b.free(); parts.setdefault((part, kind), bmesh.new()).from_mesh(t); bpy.data.meshes.remove(t)
def finish_edges(b, r, segments=2):
    if not r: return ()
    sharp = [e for e in b.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > .5]
    return bmesh.ops.bevel(b, geom=sharp, offset=r, segments=segments, profile=.6, affect='EDGES', clamp_overlap=True)['faces']
def plate(points, w, kind='gun_steel', c=STEEL, x=0, r=.004, taper=1):
    """A side profile of (z, y) corners, made w thick; `taper` narrows its lower edge."""
    b = bmesh.new(); lo, hi = min(p[1] for p in points), max(p[1] for p in points)
    k = lambda y: taper + (1 - taper) * (y - lo) / (hi - lo)
    sides = [[b.verts.new((x + s * w / 2 * k(y), y, z)) for z, y in points] for s in (-1, 1)]; n = len(points)
    b.faces.new(sides[0]); b.faces.new(sides[1])
    for i in range(n): b.faces.new((sides[0][i], sides[0][(i + 1) % n], sides[1][(i + 1) % n], sides[1][i]))
    bmesh.ops.recalc_face_normals(b, faces=b.faces); worn = finish_edges(b, r); put(b, kind, c, worn)
def block(x, y, z, w, h, d, kind='gun_steel', c=STEEL, r=.003, tilt=0, roll=0):
    b = bmesh.new(); bmesh.ops.create_cube(b, size=1); b.transform(Matrix.Diagonal((w, h, d, 1))); worn = finish_edges(b, min(r, min(w, h, d) * .3))
    b.transform(Matrix.Translation((x, y, z)) @ Matrix.Rotation(tilt, 4, 'X') @ Matrix.Rotation(roll, 4, 'Z')); put(b, kind, c, worn)
def turn(profile, x=0, y=0, kind='gun_steel', c=STEEL, sides=32):
    """A turned part along the barrel from (z, radius) steps, front first."""
    b = bmesh.new(); rows = [[b.verts.new((x + r * math.cos(k * math.tau / sides), y + r * math.sin(k * math.tau / sides), z)) for k in range(sides)] for z, r in profile]
    for p, q in zip(rows, rows[1:]):
        for k in range(sides): b.faces.new((p[k], p[(k + 1) % sides], q[(k + 1) % sides], q[k]))
    b.faces.new(rows[0]); b.faces.new(rows[-1]); worn = finish_edges(b, .0018, 1); put(b, kind, c, worn)
def pin(x0, x1, y, z, r, kind='gun_steel', c=WORN, sides=14):
    b = bmesh.new(); bmesh.ops.create_cone(b, cap_ends=True, segments=sides, radius1=r, radius2=r, depth=abs(x1 - x0)); worn = finish_edges(b, r * .18, 1)
    b.transform(Matrix.Translation(((x0 + x1) / 2, y, z)) @ Matrix.Rotation(math.pi / 2, 4, 'Y')); put(b, kind, c, worn)
def rail(z0, z1, y, x=0, w=.042, flip=0, c=BLUED, kind='gun_steel'):
    """A toothed accessory rail. `flip` turns it about the barrel axis in quarter turns, `y` being its distance from there."""
    n = round((z1 - z0) / .02); turned = Matrix.Rotation(flip * math.pi / 2, 4, 'Z')
    for i in range(n):
        for h, d, wide in ((.006, .02, .8), (.009, .0105, 1)):
            b = bmesh.new(); bmesh.ops.create_cube(b, size=1); b.transform(Matrix.Diagonal((w * wide, h, d, 1))); worn = finish_edges(b, .0014, 1) if wide == 1 else ()
            b.transform(Matrix.Translation((x, AXIS, 0)) @ turned @ Matrix.Translation((0, y + (.003 if wide < 1 else .009), z0 + (i + .5) * .02))); put(b, kind, c, worn)
def tube(points, r, kind='gun_steel', c=BLUED, sides=10):
    for a, b2 in zip(points, points[1:]):
        a, b2 = Vector(a), Vector(b2); d = b2 - a; b = bmesh.new(); bmesh.ops.create_cone(b, cap_ends=True, segments=sides, radius1=r, radius2=r, depth=d.length + r * .6)
        b.transform(Matrix.Translation((a + b2) / 2) @ d.to_track_quat('Z', 'Y').to_matrix().to_4x4()); put(b, kind, c)
def curved(z0, y0, length, depth, width, bend, kind, c, ribs=0, steps=12, lean=0.):
    """A curved box magazine hanging from (z0, y0): it leans forward and bends further forward on the way down."""
    centre = []; z, y, a = z0, y0, lean
    for i in range(steps + 1): centre.append((z, y, a)); a += bend / steps; z -= math.sin(a) * length / steps; y -= math.cos(a) * length / steps
    side = lambda s: [(z + s * math.cos(a) * depth / 2, y - s * math.sin(a) * depth / 2) for z, y, a in centre]
    plate(side(-1) + side(1)[::-1], width, kind, c, r=.005)
    for k in range(ribs):
        t = .22 + .62 * k / max(1, ribs - 1); z, y, a = centre[round(t * steps)]; block(0, y, z, width * 1.07, .008, depth * .84, kind, c, .002, tilt=a)
    z, y, a = centre[-1]; block(0, y, z, width * 1.16, .014, depth * 1.08, kind, c, .003, tilt=a)
def screw(x, y, z, r=.009):
    s = 1 if x > 0 else -1; pin(x - s * .004, x + s * .003, y, z, r); block(x + s * .0032, y, z, .0012, .0022, r * 1.4, 'gun_steel', 0x0c0d0e, 0, tilt=.7)
def grip(points, w, c=POLY, lines=6):
    plate(points, w, 'gun_poly', c, r=.013)
    (z0, y0), (z1, y1) = points[-1], points[-2]
    for i in range(lines):
        t = .25 + .6 * i / lines; block(0, y0 + (y1 - y0) * t, z0 + (z1 - z0) * t + .002, w * .86, .005, .01, 'gun_poly', c, .001)
def trigger(z, y, w=.018):
    tube([(0, y, z - .055), (0, y - .062, z - .05), (0, y - .072, z - .03), (0, y - .072, z + .03), (0, y - .05, z + .062), (0, y, z + .066)], .0045, c=BLUED)
    plate([(z - .006, y), (z + .012, y), (z + .008, y - .03), (z - .006, y - .055), (z - .012, y - .055), (z - .002, y - .028)], w * .7, c=WORN, r=.002)

AXIS = .11
def suppressor(z, y=None, length=.3, r=.034, c=0x1b1d1f):
    """Runs forward from z."""
    e = z - length; y = AXIS if y is None else y
    turn([(e, .012), (e, r * .9), (e + .006, r), (e + .05, r), (e + .053, r * .95), (e + .058, r * .95), (e + .061, r), (z - .06, r), (z - .057, r * .93), (z - .05, r * .93), (z - .047, r), (z - .008, r), (z, r * .8), (z + .012, r * .6)], 0, y, 'gun_steel', c, 40)
    for k in range(18): a = k * math.tau / 18; block(r * .985 * math.cos(a), y + r * .985 * math.sin(a), z - .028, .004, .004, .03, 'gun_steel', c, .001, roll=a)
    turn([(e - .0008, .0115), (e + .002, .0115)], 0, y, 'gun_steel', 0x030303, 20)

def ak():
    global part, AXIS
    AXIS = .118; part = 'body'
    # Stamped receiver with its ribbed dust cover, trunnion rivets and selector lever
    plate([(-.13, .06), (-.13, .142), (.36, .142), (.4, .128), (.4, .046), (.36, .035), (.13, .035), (.1, .045), (-.02, .045), (-.05, .055)], .07, r=.005)
    b = bmesh.new(); arc = [(.035 * math.cos(a), .028 + .036 * math.sin(a)) for a in [math.pi * k / 12 for k in range(13)]]; rows = [[b.verts.new((x, .114 + y, z)) for x, y in arc] for z in (-.02, .1, .37, .385)]
    for v in rows[-1]: v.co.y = .114 + (v.co.y - .114) * .72
    for p, q in zip(rows, rows[1:]):
        for k in range(12): b.faces.new((p[k], p[k + 1], q[k + 1], q[k]))
    b.faces.new(rows[0]); b.faces.new(rows[-1]); put(b, 'gun_steel', BLUED)
    for i in range(7):
        z = .1 + i * .037; ring = [(.0362 * math.cos(a), .142 + .0372 * math.sin(a), z) for a in [math.pi * (.12 + .76 * k / 8) for k in range(9)]]; tube(ring, .0042, c=BLUED, sides=8)
    for z, y in ((-.115, .08), (-.115, .118), (-.085, .075), (.34, .07), (.365, .11), (.375, .06), (.21, .05), (.13, .06)):
        for s in (-1, 1): pin(s * .034, s * .0385, y, z, .0062)
    for s in (-1, 1): plate([(.0, .062), (.0, .09), (.075, .09), (.075, .062)], .003, c=BLUED, x=s * .0355, r=.0015)
    plate([(.045, .13), (.06, .14), (.24, .097), (.262, .09), (.262, .076), (.235, .078), (.05, .112)], .005, c=WORN, x=.039, r=.002); pin(.035, .046, .085, .25, .012); block(.043, .125, .05, .012, .012, .02, c=WORN)
    block(.0355, .127, .09, .003, .022, .16, c=0x0c0d0e, r=.001)
    # Barrel, gas tube, sights and slant brake
    turn([(-.92, .0165), (-.13, .0165)], 0, AXIS, c=BLUED); turn([(-.655, .012), (-.62, .019), (-.13, .019)], 0, .182, c=BLUED); turn([(-.52, .0225), (-.5, .0225)], 0, .182)
    plate([(-.67, .1), (-.67, .15), (-.655, .195), (-.61, .2), (-.6, .165), (-.59, .1)], .042, r=.004); block(0, .083, -.63, .02, .02, .06)
    plate([(-.86, .1), (-.86, .14), (-.835, .205), (-.8, .205), (-.79, .14), (-.785, .1)], .036, r=.004)
    for s in (-1, 1): plate([(-.835, .2), (-.84, .258), (-.825, .266), (-.812, .258), (-.805, .2)], .0045, x=s * .0145, r=.0015)
    pin(-.0035, .0035, .228, -.822, .001); turn([(-.8245, .003), (-.8195, .003)], 0, .243, c=WORN, sides=8); tube([(0, .2, -.822), (0, .247, -.822)], .0032, c=WORN)
    turn([(-.965, .0125), (-.962, .0215), (-.925, .022), (-.9, .022), (-.895, .018)], 0, AXIS, c=STEEL); block(0, AXIS + .016, -.952, .026, .022, .03, c=STEEL, tilt=.6)
    tube([(0, .078, -.86), (0, .078, -.55)], .0045, c=WORN, sides=8)
    part = 'sight'
    plate([(-.16, .15), (-.16, .215), (-.13, .225), (-.06, .222), (-.02, .2), (-.02, .15)], .05, r=.004); plate([(-.12, .224), (-.13, .234), (-.02, .24), (.0, .25), (.008, .25), (.008, .234), (-.02, .222)], .026, c=BLUED, r=.002)
    block(-.0095, .2525, .004, .007, .012, .008, c=BLUED, r=.001); block(.0095, .2525, .004, .007, .012, .008, c=BLUED, r=.001); block(0, .231, -.055, .036, .014, .016, c=WORN); part = 'body'
    # Laminated wood
    plate([(-.5, .078), (-.505, .1), (-.505, .142), (-.17, .142), (-.17, .07), (-.2, .058), (-.3, .052), (-.42, .058)], .074, 'gun_wood', WOOD, r=.014)
    plate([(-.5, .158), (-.49, .2), (-.47, .208), (-.2, .21), (-.17, .204), (-.17, .158)], .054, 'gun_wood', WOOD, r=.016); block(0, .11, -.512, .078, .075, .016, c=BLUED, r=.004); block(0, .11, -.168, .07, .08, .014, c=BLUED)
    for i in range(2): block(.03, .182, -.4 + i * .13, .012, .012, .07, 'gun_steel', 0x0c0d0e, .003); block(-.03, .182, -.4 + i * .13, .012, .012, .07, 'gun_steel', 0x0c0d0e, .003)
    plate([(.4, .046), (.4, .126), (.46, .122), (.84, .098), (.846, .09), (.83, -.09), (.82, -.1), (.8, -.098), (.5, .028)], .058, 'gun_wood', WOOD, r=.013)
    plate([(.836, .096), (.85, .09), (.834, -.096), (.822, -.1)], .05, r=.003); tube([(-.022, .02, .7), (-.034, .0, .705), (-.034, -.02, .72), (-.022, -.035, .725)], .004, c=WORN)
    grip([(.275, .045), (.355, .045), (.375, .02), (.41, -.12), (.4, -.135), (.35, -.14), (.335, -.125), (.305, -.02)], .05, 0x4a2412); trigger(.225, .037); block(0, .02, .145, .022, .035, .008, c=WORN, tilt=.4)
    part = 'magazine'; curved(.045, .05, .36, .108, .05, .62, 'gun_steel', 0x3b3a37, ribs=5, lean=.08)
    part = 'slide'; block(.004, .148, .085, .046, .02, .15, c=WORN, r=.004); tube([(.034, .146, .05), (.068, .146, .047), (.082, .15, .045)], .0085, c=WORN, sides=12); pin(.078, .09, .151, .045, .011)
    return -.965

def mp5():
    global part, AXIS
    AXIS = .128; part = 'body'
    # Pressed receiver tube with its lower housing
    plate([(-.13, .085), (-.13, .15), (-.115, .172), (.4, .172), (.42, .16), (.42, .09), (.4, .078)], .062, r=.012); block(0, .176, .13, .022, .012, .5, c=STEEL, r=.004)
    for s in (-1, 1): block(s * .0315, .12, .17, .004, .012, .42, c=BLUED, r=.002)
    block(.0325, .145, .06, .004, .034, .11, c=0x0b0c0d, r=.001)
    plate([(.14, .08), (.41, .08), (.41, .03), (.36, .02), (.17, .026), (.14, .05)], .066, 'gun_poly', POLY, r=.008); plate([(-.05, .1), (.085, .1), (.09, .02), (.078, -.0), (-.036, .0), (-.045, .03)], .06, r=.006)
    for z in (.17, .39): pin(-.035, .035, .066, z, .009)
    pin(-.041, .041, .062, .27, .014, c=POLY); block(-.042, .058, .28, .006, .009, .045, c=WORN, tilt=.5); block(.042, .058, .28, .006, .009, .045, c=WORN, tilt=.5)
    # The long ribbed handguard over the suppressor, which carries the barrel's gas ports
    turn([(-.5, .043), (-.495, .05), (-.15, .05), (-.13, .046)], 0, AXIS - .006, 'gun_poly', POLY, 40)
    for i in range(9):
        a = math.pi * (1.12 + .76 * i / 8); b = bmesh.new(); bmesh.ops.create_cube(b, size=1); b.transform(Matrix.Diagonal((.006, .006, .27, 1))); worn = finish_edges(b, .0018, 1); b.transform(Matrix.Translation((.05 * math.cos(a), AXIS - .006 + .05 * math.sin(a), -.32))); put(b, 'gun_poly', POLY, worn)
    suppressor(-.5, AXIS, .27, .041, BLUED); tube([(0, .172, -.12), (0, .172, -.33)], .015, c=STEEL, sides=20); turn([(-.36, .016), (-.33, .018)], 0, .172)
    block(-.026, .182, -.3, .03, .012, .02, c=WORN, r=.004)
    # Hooded front post and drum rear sight
    block(0, .19, -.34, .034, .04, .035, r=.004); b = bmesh.new(); hoop = [[(r * math.cos(k * math.tau / 28), .238 + r * math.sin(k * math.tau / 28), z) for k in range(28)] for r, z in ((.029, -.352), (.029, -.328), (.0235, -.328), (.0235, -.352))]; hoop = [[b.verts.new(v) for v in row] for row in hoop]
    for j in range(4):
        for k in range(28): b.faces.new((hoop[j][k], hoop[j][(k + 1) % 28], hoop[(j + 1) % 4][(k + 1) % 28], hoop[(j + 1) % 4][k]))
    put(b, 'gun_steel', BLUED); tube([(0, .208, -.34), (0, .2365, -.34)], .0026, c=WORN)
    part = 'sight'; block(0, .19, .34, .04, .03, .05); b = bmesh.new(); ring = [[(r * math.cos(k * math.tau / 28), .238 + r * math.sin(k * math.tau / 28), z) for k in range(28)] for r, z in ((.026, .322), (.026, .352), (.0155, .352), (.0155, .322))]; ring = [[b.verts.new(v) for v in row] for row in ring]
    for j in range(4):
        for k in range(28): b.faces.new((ring[j][k], ring[j][(k + 1) % 28], ring[(j + 1) % 4][(k + 1) % 28], ring[(j + 1) % 4][k]))
    put(b, 'gun_steel', BLUED); pin(-.032, .032, .2, .337, .008); part = 'body'
    grip([(.275, .04), (.35, .04), (.37, .015), (.405, -.115), (.395, -.13), (.335, -.135), (.32, -.12), (.295, -.02)], .056); trigger(.225, .03)
    plate([(.42, .09), (.42, .16), (.47, .165), (.8, .16), (.83, .15), (.83, -.05), (.815, -.062), (.79, -.05), (.72, .06), (.5, .085)], .048, 'gun_poly', POLY, r=.012); plate([(.826, .152), (.842, .145), (.842, -.05), (.826, -.056)], .046, 'gun_poly', 0x111213, r=.005)
    part = 'magazine'; curved(.02, .06, .34, .072, .036, .3, 'gun_steel', BLUED, ribs=0, lean=.02); block(0, -.04, .012, .039, .15, .02, c=BLUED, tilt=.1)
    part = 'slide'; block(0, .172, -.23, .014, .012, .05, c=WORN); tube([(0, .172, -.235), (-.045, .19, -.235)], .007, c=WORN); pin(-.06, -.04, .194, -.235, .01, 'gun_poly', POLY)
    return -.77

def m110():
    global part, AXIS
    AXIS = .118; part = 'body'
    # Billet receivers: upper with its flat top, lower with magazine well
    plate([(-.13, .075), (-.13, .165), (.38, .165), (.4, .15), (.4, .1), (.37, .075)], .066, 'gun_steel', TAN, r=.006); plate([(-.09, .08), (-.09, .0), (-.075, -.012), (.085, -.012), (.1, .02), (.2, .022), (.36, .022), (.4, .06), (.4, .1), (.36, .08)], .06, 'gun_steel', TAN, r=.006)
    block(.0335, .125, .04, .003, .036, .15, c=0x0b0c0d, r=.001); block(.034, .1, .04, .006, .01, .15, 'gun_steel', TAN, tilt=.0); plate([(.13, .12), (.13, .15), (.165, .14), (.165, .125)], .02, 'gun_steel', TAN, x=.036, r=.003); pin(.03, .052, .132, .2, .013, c=BLUED)
    for z, y in ((-.06, .055), (.37, .06)): pin(-.034, .034, y, z, .009)
    pin(.029, .036, .04, .08, .011, c=BLUED); block(-.034, .045, .3, .005, .01, .035, c=BLUED, tilt=.6); block(-.033, .06, .06, .006, .028, .022, c=BLUED); rail(-.13, .37, .05, c=BLUED)
    # Free-floating tube with four rails, barrel, gas block and suppressor
    turn([(-.74, .036), (-.735, .042), (-.14, .042), (-.13, .045), (-.12, .045)], 0, AXIS, 'gun_steel', TAN, 40); rail(-.73, -.14, .041, c=BLUED)
    for q in (1, 2, 3): rail(-.7, -.5, .041, flip=q, c=BLUED)
    for i in range(7):
        for s in (-1, 1): block(s * .0405, AXIS, -.46 + i * .045, .006, .014, .028, c=0x0b0c0d, r=.003)
    turn([(-.98, .0165), (-.74, .0165)], 0, AXIS, c=BLUED); suppressor(-.88, AXIS, .36, .036, 0x6f6149)
    # Bipod folded forward under the rail
    block(0, .058, -.66, .05, .03, .06, c=BLUED)
    for s in (-1, 1): tube([(s * .03, .05, -.66), (s * .034, .045, -.98)], .0095, c=BLUED, sides=12); turn([(-1.0, .013), (-.97, .013)], s * .034, .045, 'gun_poly', POLY, 14); tube([(s * .03, .05, -.7), (s * .033, .047, -.88)], .013, c=BLUED, sides=12)
    # Scope: tube, bells, turrets and rings
    y = .262; turn([(-.21, .043), (-.205, .047), (-.13, .047), (-.07, .031), (.22, .031), (.25, .038), (.33, .04), (.338, .037)], 0, y, c=0x17191b, sides=48); turn([(-.2115, .041), (-.2, .041)], 0, y, 'gun_glass', GLASS, 40); turn([(.33, .034), (.3395, .034)], 0, y, 'gun_glass', GLASS, 40)
    for z, r in ((-.02, 0), (.18, 0)):
        turn([(z - .016, .0375), (z + .016, .0375)], 0, y, c=BLUED, sides=40); block(0, .208, z, .04, .046, .034, c=BLUED, r=.004)
        for s in (-1, 1): block(s * .039, y, z, .012, .016, .03, c=BLUED); screw(s * .045, y, z - .008, .0045); screw(s * .045, y, z + .008, .0045)
    block(0, y, .08, .07, .066, .05, c=0x17191b, r=.012)
    for m, flat in ((Matrix.Translation((0, y + .03, .08)) @ Matrix.Rotation(-math.pi / 2, 4, 'X'), 0), (Matrix.Translation((.03, y, .08)) @ Matrix.Rotation(math.pi / 2, 4, 'Y'), 1)):
        for h, r, sides in ((.024, .021, 28), (.034, .0185, 28)): b = bmesh.new(); bmesh.ops.create_cone(b, cap_ends=True, segments=sides, radius1=r, radius2=r * .94, depth=h); worn = finish_edges(b, .0015, 1); b.transform(m @ Matrix.Translation((0, 0, h / 2))); put(b, 'gun_steel', 0x17191b, worn)
    grip([(.28, .025), (.355, .025), (.375, .005), (.405, -.115), (.395, -.13), (.34, -.135), (.325, -.12), (.3, -.03)], .052); trigger(.225, .022)
    # Fixed stock with a raised cheek piece and rubber pad
    turn([(.4, .032), (.56, .032)], 0, AXIS + .005, c=BLUED); plate([(.5, .06), (.5, .165), (.56, .172), (.8, .172), (.82, .16), (.82, -.075), (.8, -.085), (.77, -.07), (.62, .05)], .056, 'gun_poly', TAN, r=.012); block(0, .186, .64, .05, .03, .2, 'gun_poly', POLY, r=.012); plate([(.816, .165), (.846, .155), (.846, -.07), (.816, -.082)], .054, 'gun_poly', 0x111213, r=.007)
    part = 'magazine'; plate([(-.07, .06), (.075, .06), (.06, -.2), (-.085, -.2)], .046, 'gun_steel', BLUED, r=.005); plate([(-.092, -.195), (.066, -.195), (.065, -.215), (-.094, -.215)], .056, 'gun_poly', POLY, r=.004)
    for i in range(3): block(0, .02 - i * .06, -.004 - i * .003, .049, .008, .11, 'gun_steel', BLUED, .002)
    part = 'slide'; block(0, .168, .39, .07, .012, .02, c=WORN); block(-.034, .168, .375, .016, .013, .03, c=WORN)
    return -1.24

def loaded(z0, y0, top, lean, width, depth, case, c=WORN):
    """The part of a pistol's magazine that the grip hides: a steel box from its base plate at (z0, y0) up to `top`, leaning forward by `lean` per unit, with feed lips and the top round (radius, length)."""
    at = lambda y, along: (z0 - lean * (y - y0) + along * depth / 2, y); neck = top - case[0] * 1.5; tilt = -math.atan(lean); r = case[0]
    plate([at(y0, -1), at(neck - .012, -1), at(neck, -.96), at(neck, .97), at(neck - .012, 1), at(y0, 1)], width, c=c, r=.005)
    plate([at(neck - .008, -.86), at(top - r * .9, -.8), at(top - r * .9, .94), at(neck - .008, .96)], r * 2 + .006, c=c, r=.002)
    # The lips hold the round over its rear half; its nose looks out in front.
    for s in (-1, 1): z, y = at(top - r * .75, .42); block(s * (r + .0012), y, z, .0028, r * 1.1, depth * .5, c=c, r=0, tilt=tilt, roll=s * .3)
    z, y = at(top - r, .9); l = case[1]; turn([(z - l, r * .3), (z - l * .95, r * .62), (z - l * .8, r * .9), (z - l * .68, r * .97)], 0, y, c=0x9a5a34, sides=12); turn([(z - l * .68, r), (z - l * .06, r), (z - l * .05, r * .85), (z - l * .02, r * .85), (z, r)], 0, y, c=BRASS, sides=12)
    for i in range(3):
        z, y = at(y0 + (neck - y0) * (.25 + .25 * i), .45)
        for s in (-1, 1): pin(s * (width / 2 - .002), s * (width / 2 + .0004), y, z, .0042, c=0x0b0c0d, sides=8)
    for s in (-1, 1): block(*[s * width / 2, (y0 + neck) / 2, at((y0 + neck) / 2, -.35)[0]], .0016, (neck - y0) * .72, .007, c=c, r=0, tilt=tilt)
def p226():
    """Only what its model lacks."""
    global part, AXIS
    AXIS = .098; part = 'magazine'; loaded(.1435, -.134, .052, .236, .036, .066, (.0103, .061))
    return -.196

def eagle():
    """A heavy gas-operated .50 pistol: a fixed barrel with a sighting rail, a short slide behind it, rubber grips."""
    global part, AXIS
    AXIS = .104; part = 'body'; NICKEL, SHADE = 0x74787c, 0x55595d
    # The fixed barrel: a flat-topped, slab-sided block with a gas cylinder underneath
    plate([(-.352, .078), (-.352, .13), (-.342, .143), (-.03, .143), (-.03, .078)], .05, c=NICKEL, r=.008); plate([(-.33, .042), (-.342, .052), (-.342, .082), (-.03, .082), (-.03, .042)], .042, c=SHADE, r=.007)
    turn([(-.3535, .0225), (-.345, .0235)], 0, AXIS, c=NICKEL); turn([(-.3548, .0165), (-.35, .0165)], 0, AXIS, c=0x030303, sides=28); rail(-.31, -.05, .038, w=.032, c=SHADE)
    for s in (-1, 1): block(s * .0252, .112, -.2, .0016, .012, .22, c=0x3a3d40, r=.0006); block(s * .0252, .094, -.2, .0016, .004, .24, c=0x3a3d40, r=.0006)
    block(0, .16, -.325, .008, .026, .024, c=BLUED, r=.002)
    # Frame, squared trigger guard and the pivot of the barrel lock
    plate([(-.2, .026), (-.21, .036), (-.21, .058), (.175, .058), (.2, .05), (.212, .034), (.19, .024), (.172, -.0), (.075, -.002), (-.05, .02)], .052, c=NICKEL, r=.007)
    trigger(.012, .022, .022); tube([(0, .02, -.05), (0, -.046, -.05), (0, -.052, -.04), (0, -.052, .05), (0, -.03, .078), (0, .01, .084)], .0065, c=NICKEL, sides=12)
    for z, y in ((-.13, .042), (.1, .036)): pin(-.0285, .0285, y, z, .008, c=SHADE)
    block(-.0295, .045, -.02, .005, .011, .075, c=BLUED, r=.002); block(-.032, .05, .012, .008, .014, .018, c=BLUED, r=.002); pin(-.036, -.026, .008, .098, .011, c=BLUED)
    # Grips with finger swells and chequered panels
    plate([(.078, .012), (.178, .014), (.176, -.02), (.19, -.075), (.198, -.138), (.19, -.146), (.098, -.146), (.09, -.138), (.092, -.1), (.082, -.075), (.086, -.045), (.075, -.02)], .062, 'gun_poly', POLY, r=.014)
    for s in (-1, 1):
        for i in range(7):
            for k in range(5): block(s * .0312, -.03 - i * .013, .108 + i * .0025 + k * .0125, .0022, .009, .0085, 'gun_poly', 0x141516, .0008)
        screw(s * .032, -.128, .145, .007)
    # Hammer and tang
    plate([(.185, .06), (.205, .064), (.222, .1), (.214, .108), (.2, .1), (.19, .085)], .014, c=BLUED, r=.003); plate([(.17, .03), (.2, .046), (.228, .04), (.225, .032), (.195, .012), (.172, .01)], .036, c=NICKEL, r=.006)
    part = 'slide'
    plate([(-.028, .06), (-.028, .134), (-.018, .146), (.176, .146), (.19, .132), (.19, .06)], .058, c=NICKEL, r=.008)
    for s in (-1, 1):
        for i in range(8): block(s * .0292, .1, .098 + i * .0098, .0026, .062, .0042, c=SHADE, r=.001, tilt=-.12)
        pin(s * .028, s * .037, .082, .172, .009, c=BLUED); block(s * .036, .087, .158, .005, .01, .03, c=BLUED, tilt=.25, r=.002)
    block(.0262, .128, .025, .007, .034, .082, c=0x0b0c0d, r=.001); block(.024, .118, .03, .006, .016, .05, c=BRASS, r=.004); block(.0298, .1, .05, .003, .012, .05, c=BLUED, r=.001)
    block(0, .15, .165, .036, .01, .022, c=BLUED, r=.002)
    for s in (-1, 1): block(s * .0115, .163, .165, .013, .018, .018, c=BLUED, r=.002); pin(s * .0115, s * .0115 + .001, .163, .1745, .002, c=0xd8d2b8)
    part = 'magazine'; block(0, -.152, .144, .05, .014, .104, c=BLUED, r=.004); loaded(.1435, -.147, .052, .146, .046, .086, (.0145, .078))
    return -.354

def m1014():
    """A gas-operated 12-gauge: a tube magazine under the barrel, a ribbed polymer fore-end, ghost-ring sights and shells on the side."""
    global part, AXIS
    AXIS = .15; part = 'body'
    plate([(-.13, .062), (-.13, .176), (-.11, .184), (.33, .184), (.385, .165), (.4, .13), (.4, .075), (.36, .055), (-.06, .055)], .07, r=.01)
    plate([(.1, .06), (.38, .06), (.37, .03), (.33, .022), (.14, .022)], .054, 'gun_poly', POLY, r=.007)
    block(.0355, .138, .045, .003, .046, .17, c=0x0b0c0d, r=.001); block(0, .056, -.02, .04, .006, .15, c=0x0b0c0d, r=.001)
    for z, y in ((.12, .045), (.34, .045)): pin(-.03, .03, y, z, .008)
    pin(-.034, .034, .036, .29, .009, c=BLUED); block(.0375, .092, -.07, .006, .012, .03, c=WORN)
    rail(-.1, .3, .034, c=BLUED)
    # Barrel over the magazine tube, held together by a clamp near the muzzle
    turn([(-1.0, .0205), (-.995, .024), (-.13, .027)], 0, AXIS, c=BLUED, sides=36); turn([(-1.0008, .0178), (-.99, .0178)], 0, AXIS, c=0x030303, sides=28)
    turn([(-.93, .02), (-.925, .028), (-.88, .028), (-.875, .025), (-.13, .025)], 0, .088, c=BLUED, sides=32); turn([(-.934, .012), (-.93, .017)], 0, .088, c=WORN)
    plate([(-.86, .06), (-.86, .178), (-.825, .178), (-.825, .06)], .034, r=.006); screw(.018, .12, -.842, .007)
    # Fore-end with grooves for the fingers
    plate([(-.62, .06), (-.63, .085), (-.62, .158), (-.14, .165), (-.13, .15), (-.13, .06), (-.16, .046), (-.58, .046)], .078, 'gun_poly', POLY, r=.016)
    for i in range(11):
        for s in (-1, 1): block(s * .0385, .098, -.57 + i * .036, .006, .062, .014, 'gun_poly', 0x131415, .003)
    # Ghost ring at the back, a post between two ears in front
    plate([(-.985, .168), (-.985, .182), (-.965, .2), (-.93, .2), (-.92, .182), (-.92, .168)], .03, r=.003); tube([(0, .195, -.95), (0, .248, -.95)], .0036, c=WORN, sides=10)
    for s in (-1, 1): plate([(-.965, .195), (-.97, .256), (-.95, .264), (-.935, .254), (-.93, .195)], .004, x=s * .0145, r=.0015)
    part = 'sight'; block(0, .204, .27, .036, .022, .05); b = bmesh.new(); ring = [[b.verts.new((r * math.cos(k * math.tau / 28), .243 + r * math.sin(k * math.tau / 28), z)) for k in range(28)] for r, z in ((.0225, .258), (.0225, .28), (.0135, .28), (.0135, .258))]
    for j in range(4):
        for k in range(28): b.faces.new((ring[j][k], ring[j][(k + 1) % 28], ring[(j + 1) % 4][(k + 1) % 28], ring[(j + 1) % 4][k]))
    put(b, 'gun_steel', BLUED); part = 'body'
    # Six shells in a carrier on the left
    block(-.0375, .118, .12, .005, .07, .19, 'gun_poly', 0x17191a, .002)
    for i in range(6):
        z = .045 + i * .03
        for y0, y1, r, c in ((.078, .092, .0112, BRASS), (.09, .158, .0104, 0x8e1d18)):
            b = bmesh.new(); bmesh.ops.create_cone(b, cap_ends=True, segments=14, radius1=r, radius2=r, depth=y1 - y0); worn = finish_edges(b, .0012, 1); b.transform(Matrix.Translation((-.0505, (y0 + y1) / 2, z)) @ Matrix.Rotation(math.pi / 2, 4, 'X')); put(b, 'gun_steel' if c == BRASS else 'gun_poly', c, worn)
    grip([(.275, .05), (.36, .05), (.38, .02), (.41, -.115), (.4, -.13), (.34, -.135), (.325, -.12), (.295, -.02)], .052); trigger(.225, .026)
    plate([(.385, .075), (.385, .162), (.46, .16), (.82, .15), (.836, .14), (.836, -.06), (.82, -.072), (.78, -.062), (.6, .045), (.46, .07)], .05, 'gun_poly', POLY, r=.013); plate([(.83, .15), (.856, .142), (.856, -.066), (.83, -.07)], .05, 'gun_poly', 0x0e0f10, r=.007)
    # The shell in the hand: at rest it sits inside the loading port
    part = 'magazine'; turn([(-.055, .0104), (-.015, .0104)], 0, .083, 'gun_poly', 0x8e1d18, 16); turn([(-.016, .0112), (.0, .0112), (.002, .0125), (.005, .0125)], 0, .083, c=BRASS, sides=16)
    part = 'slide'; block(.034, .14, .03, .006, .034, .13, c=WORN, r=.003); tube([(.036, .14, -.02), (.066, .14, -.022)], .0075, c=WORN, sides=12); pin(.06, .076, .14, -.022, .01)
    return -1.0

def m249():
    """A belt-fed machine gun: stamped receiver, hinged feed cover, a barrel with its handle, a folded bipod and a box of a hundred rounds."""
    global part, AXIS
    AXIS = .13; part = 'body'
    plate([(-.16, .045), (-.16, .165), (.4, .165), (.42, .15), (.42, .055), (.38, .035), (-.1, .035)], .078, r=.006)
    plate([(-.12, .16), (-.13, .182), (-.11, .202), (.2, .206), (.25, .196), (.262, .16)], .074, r=.008)
    for i in range(4): block(0, .2045, -.075 + i * .07, .058, .006, .012, c=BLUED, r=.002)
    for z, y in ((-.13, .07), (-.13, .14), (-.05, .06), (.2, .06), (.33, .06), (.4, .08), (.39, .14), (.28, .15)):
        for s in (-1, 1): pin(s * .037, s * .042, y, z, .0068)
    block(.0395, .13, .02, .003, .034, .13, c=0x0b0c0d, r=.001); block(-.0395, .145, -.01, .012, .03, .16, c=BLUED); pin(-.046, .046, .165, -.14, .009); pin(-.044, .044, .178, .245, .008)
    # Barrel with flutes near the gas block, a heat shield, a slotted flash hider and the carrying handle
    turn([(-1.02, .018), (-.6, .0195), (-.595, .024), (-.16, .026)], 0, AXIS, c=BLUED, sides=32); turn([(-1.12, .0235), (-1.115, .025), (-1.03, .025), (-1.02, .02)], 0, AXIS, c=STEEL, sides=28); turn([(-1.1208, .012), (-1.11, .012)], 0, AXIS, c=0x030303, sides=20)
    for k in range(6): a = k * math.tau / 6; block(.0245 * math.cos(a), AXIS + .0245 * math.sin(a), -1.075, .005, .007, .05, c=0x0b0c0d, r=.001, roll=a)
    turn([(-.72, .017), (-.715, .021), (-.2, .021)], 0, .078, c=BLUED, sides=24); plate([(-.74, .055), (-.74, .16), (-.71, .168), (-.66, .168), (-.65, .055)], .044, r=.005); turn([(-.76, .011), (-.735, .014)], 0, .078, c=WORN)
    plate([(-.6, .148), (-.6, .172), (-.18, .178), (-.18, .148)], .058, r=.007)
    for i in range(8): block(0, .1755, -.565 + i * .05, .03, .008, .024, c=0x0b0c0d, r=.002)
    tube([(.02, .172, -.3), (.062, .205, -.305), (.066, .212, -.32)], .0075, sides=12); tube([(.066, .212, -.31), (.066, .212, -.47)], .0165, 'gun_poly', POLY, 18)
    # Fore-end and the bipod folded beneath it
    plate([(-.6, .035), (-.61, .06), (-.6, .115), (-.17, .115), (-.16, .1), (-.16, .02), (-.2, .01), (-.56, .016)], .076, 'gun_poly', POLY, r=.012)
    for i in range(7):
        for s in (-1, 1): block(s * .038, .065, -.55 + i * .055, .005, .045, .02, 'gun_poly', 0x131415, .003)
    block(0, .045, -.7, .06, .032, .05, c=BLUED)
    for s in (-1, 1): tube([(s * .034, .04, -.69), (s * .046, .012, -.36)], .0095, sides=12); tube([(s * .046, .012, -.36), (s * .047, .01, -.3)], .0125, c=STEEL, sides=12); block(s * .047, .006, -.292, .022, .016, .026, 'gun_poly', POLY)
    # Sights
    plate([(-.725, .165), (-.72, .222), (-.7, .232), (-.68, .222), (-.665, .165)], .03, r=.003); tube([(0, .225, -.7), (0, .2575, -.7)], .0036, c=WORN, sides=10)
    for s in (-1, 1): plate([(-.715, .22), (-.718, .264), (-.7, .272), (-.685, .264), (-.68, .22)], .004, x=s * .0145, r=.0015)
    part = 'sight'; block(0, .213, .2, .05, .02, .05); b = bmesh.new(); ring = [[b.verts.new((r * math.cos(k * math.tau / 28), .2535 + r * math.sin(k * math.tau / 28), z)) for k in range(28)] for r, z in ((.024, .19), (.024, .21), (.0135, .21), (.0135, .19))]
    for j in range(4):
        for k in range(28): b.faces.new((ring[j][k], ring[j][(k + 1) % 28], ring[(j + 1) % 4][(k + 1) % 28], ring[(j + 1) % 4][k]))
    put(b, 'gun_steel', BLUED); pin(.024, .04, .24, .2, .009, c=BLUED); part = 'body'
    grip([(.28, .04), (.36, .04), (.38, .015), (.41, -.115), (.4, -.13), (.34, -.135), (.325, -.12), (.298, -.02)], .054); trigger(.225, .033)
    plate([(.415, .06), (.415, .16), (.47, .162), (.8, .158), (.82, .148), (.82, -.05), (.805, -.062), (.77, -.05), (.62, .035), (.47, .05)], .056, 'gun_poly', POLY, r=.013); plate([(.814, .158), (.838, .15), (.838, -.056), (.814, -.062)], .055, 'gun_poly', 0x0e0f10, r=.007)
    # The box with its belt
    part = 'magazine'; block(-.012, -.055, -.01, .105, .16, .2, 'gun_poly', 0x3d4230, .012); block(-.012, .028, -.01, .11, .014, .206, 'gun_poly', 0x33382a, .004); block(-.012, -.05, .092, .06, .09, .006, 'gun_poly', 0x33382a, .003)
    for i in range(4): block(-.012, -.1 + i * .032, -.111, .075, .008, .004, 'gun_poly', 0x33382a, .002)
    for i in range(6):
        x, y = -.052 - .02 * math.sin(i / 5 * math.pi), .04 + i * .0225
        turn([(-.058, .002), (-.036, .0068), (-.03, .0072)], x, y, c=0x9a5a34, sides=12); turn([(-.031, .0085), (.028, .0092), (.03, .0092)], x, y, c=BRASS, sides=12); block(x, y, .0, .021, .014, .014, c=BLUED, r=.002)
    part = 'slide'; block(.044, .1, .06, .012, .018, .05, c=WORN, r=.004); tube([(.046, .1, .06), (.078, .1, .062)], .008, c=WORN, sides=12); pin(.07, .09, .1, .062, .012, 'gun_poly', POLY)
    return -1.12

def optic():
    """A holographic sight that clamps onto the M4's rail; its window is centred on the aiming line."""
    global part, AXIS
    part = 'body'; y = .262; block(0, .165, .02, .046, .07, .12, c=0x1b1d1f, r=.004)
    block(0, .205, .02, .056, .026, .19, r=.005, c=0x1b1d1f); block(-.034, .206, .06, .014, .02, .045, c=BLUED); pin(-.05, -.04, .206, .06, .012); block(0, .222, .075, .05, .02, .07, 'gun_poly', POLY, r=.004)
    for s in (-1, 1): plate([(-.06, .21), (-.055, .305), (-.02, .312), (.03, .31), (.05, .29), (.055, .21)], .007, c=0x1b1d1f, x=s * .038, r=.0025)
    plate([(-.058, .302), (-.055, .314), (.03, .314), (.036, .302)], .083, c=0x1b1d1f, r=.0035)
    for s in (-1, 1): screw(s * .043, .222, -.02, .006); screw(s * .043, .222, .035, .006)
    for i in range(3): block(-.014 + i * .014, .224, .112, .009, .008, .004, 'gun_poly', 0x2b2d2e, .001)
    b = bmesh.new(); b.faces.new([b.verts.new(v) for v in ((-.0345, .219, -.03), (.0345, .219, -.03), (.0345, .303, -.03), (-.0345, .303, -.03))]); put(b, 'gun_lens', 0x9fc4d6)

def riser():
    """Under every sight: guns with a high front sight need it raised, and what is too long disappears inside the gun."""
    block(0, .165, .02, .046, .07, .12, c=0x1b1d1f, r=.004); block(-.03, .196, .02, .016, .018, .05, c=BLUED); pin(-.046, -.036, .196, .02, .01)
def hollow(z0, z1, r, inner, y, c=0x17191b, sides=40):
    """A tube one can look through."""
    b = bmesh.new(); rows = [[b.verts.new((q * math.cos(k * math.tau / sides), y + q * math.sin(k * math.tau / sides), z)) for k in range(sides)] for q, z in ((r - .002, z0), (r, z0 + .002), (r, z1 - .002), (r - .002, z1), (inner, z1), (inner, z0))]
    for i in range(6):
        for k in range(sides): b.faces.new((rows[i][k], rows[i][(k + 1) % sides], rows[(i + 1) % 6][(k + 1) % sides], rows[(i + 1) % 6][k]))
    bmesh.ops.recalc_face_normals(b, faces=b.faces); put(b, 'gun_steel', c)
def reddot():
    """A small tube sight with a red dot, on the same line as the holographic one."""
    global part
    part = 'body'; y = .262; riser(); block(0, .212, .02, .03, .04, .06, c=0x1b1d1f, r=.005)
    hollow(-.06, .1, .038, .033, y); hollow(-.075, -.05, .041, .034, y, BLUED); hollow(.085, .108, .0405, .034, y, BLUED)
    block(.045, y, .03, .02, .034, .04, c=0x1b1d1f, r=.005); pin(.05, .068, y, .03, .015); block(0, y + .042, .03, .026, .012, .036, c=0x1b1d1f, r=.004)
    for s in (-1, 1): screw(s * .023, .182, -.015, .006); screw(s * .023, .182, .055, .006)
    b = bmesh.new(); bmesh.ops.create_circle(b, cap_ends=True, segments=32, radius=.0332); b.transform(Matrix.Translation((0, y, -.045))); put(b, 'gun_lens', 0x9fc4d6)
def scope4():
    """A short combat scope of four powers."""
    global part
    part = 'body'; y = .262; riser(); block(0, .214, .02, .036, .04, .14, c=0x1b1d1f, r=.005)
    turn([(-.17, .042), (-.165, .046), (-.1, .046), (-.06, .034), (.08, .034), (.11, .038), (.165, .039), (.172, .036)], 0, y, c=0x17191b, sides=44); turn([(-.1715, .04), (-.16, .04)], 0, y, 'gun_glass', GLASS, 36); turn([(.166, .032), (.1735, .032)], 0, y, 'gun_glass', GLASS, 36)
    block(0, y, .01, .072, .07, .056, c=0x17191b, r=.012); turn([(-.012, .017), (.012, .017)], .044, y, c=BLUED, sides=20)
    b = bmesh.new(); bmesh.ops.create_cone(b, cap_ends=True, segments=24, radius1=.019, radius2=.0175, depth=.022); worn = finish_edges(b, .0015, 1); b.transform(Matrix.Translation((0, y + .044, .01)) @ Matrix.Rotation(-math.pi / 2, 4, 'X')); put(b, 'gun_steel', BLUED, worn)
    for i in range(9): block(0, y + .0385, -.155 + i * .006, .02, .002, .003, c=0x2b2d2e, r=.0005)
def compensator():
    """Three chambers that send the gas upwards and sideways. Runs forward from the muzzle."""
    global part
    part = 'body'; turn([(-.13, .024), (-.126, .0275), (.0, .0275), (.006, .02)], 0, 0, c=STEEL, sides=32); turn([(-.1308, .012), (-.12, .012)], 0, 0, c=0x030303, sides=20)
    for i in range(3):
        z = -.105 + i * .034; block(0, .024, z, .024, .01, .014, c=0x050606, r=.002)
        for s in (-1, 1): block(s * .0255, .004, z, .006, .024, .014, c=0x050606, r=.002)
    turn([(-.012, .0288), (-.002, .0288)], 0, 0, c=BLUED, sides=8)
def clamp(): block(0, .01, 0, .05, .03, .07, 'gun_poly', POLY, r=.005); pin(-.029, .029, .008, 0, .007)
def grip_v():
    """An upright fore-grip, hanging from where it is clamped on."""
    global part
    part = 'body'; clamp(); plate([(-.024, 0), (.026, 0), (.024, -.03), (.03, -.13), (.024, -.142), (-.016, -.142), (-.024, -.13), (-.02, -.03)], .046, 'gun_poly', POLY, r=.012)
    for i in range(7): block(0, -.035 - i * .013, .003 + i * .0008, .049, .005, .038, 'gun_poly', 0x131415, .002)
def grip_a():
    """A low wedge that the hand pushes against."""
    global part
    part = 'body'; clamp(); plate([(-.12, 0), (.07, 0), (.066, -.02), (.03, -.066), (.012, -.07), (-.03, -.04), (-.12, -.012)], .044, 'gun_poly', POLY, r=.009)
    for i in range(5): block(0, -.024 - i * .0085, .062 - i * .0085, .046, .004, .008, 'gun_poly', 0x131415, .001, tilt=.7)
def bracket(): block(.022, 0, .02, .02, .024, .05, c=BLUED, r=.003); screw(-.001 + .032, .0, .02, .005)
def light():
    """A lamp on the side of the gun; the gun is towards +X."""
    global part
    part = 'body'; bracket(); turn([(-.1, .0265), (-.096, .028), (-.06, .027), (-.045, .02), (.07, .02), (.074, .017), (.09, .0165)], 0, 0, c=0x1b1d1f, sides=32); turn([(-.1008, .0235), (-.09, .0235)], 0, 0, 'gun_glass', 0xd8e2ea, 28)
    for i in range(6): turn([(-.03 + i * .014, .0212), (-.024 + i * .014, .0212)], 0, 0, c=BLUED, sides=24)
def laser():
    """A box with two windows at the front."""
    global part
    part = 'body'; bracket(); block(0, 0, 0, .034, .044, .13, 'gun_poly', POLY, r=.005); block(0, .02, .01, .026, .01, .09, 'gun_poly', 0x131415, r=.002)
    for y, c in ((.009, 0x6b0d0a), (-.01, 0x0b0c0d)): turn([(-.069, .0085), (-.06, .0085)], 0, y, c=BLUED, sides=20); turn([(-.0697, .006), (-.066, .006)], 0, y, 'gun_glass', c, 16)

# --- finishes
def grain(size, cells, seed):
    """Tileable value noise."""
    g = np.random.default_rng(seed).random(cells); y, x = np.mgrid[0:size, 0:size] / size; fy, fx = y * cells[0], x * cells[1]; iy, ix = fy.astype(int), fx.astype(int); ty, tx = [t * t * (3 - 2 * t) for t in (fy - iy, fx - ix)]
    at = lambda a, b: g[a % cells[0], b % cells[1]]; return (at(iy, ix) * (1 - tx) + at(iy, ix + 1) * tx) * (1 - ty) + (at(iy + 1, ix) * (1 - tx) + at(iy + 1, ix + 1) * tx) * ty
def picture(name, rgb, colour=True):
    h, w = rgb.shape[:2]; i = bpy.data.images.new(name, w, h); i.colorspace_settings.name = 'sRGB' if colour else 'Non-Color'
    i.pixels.foreach_set(np.dstack([np.clip(rgb, 0, 1), np.ones((h, w))]).astype(np.float32).ravel()); i.pack(); return i
def bumps(h, power): dy, dx = [np.roll(h, -1, k) - np.roll(h, 1, k) for k in (0, 1)]; n = np.dstack([-dx * power, -dy * power, np.ones_like(h)]); return n / np.linalg.norm(n, axis=2, keepdims=True) * .5 + .5
def finishes():
    S = 512; grey = lambda a: np.dstack([a] * 3); fine = np.random.default_rng(3).random((S, S)); broad = grain(S, (6, 6), 1) * .5 + grain(S, (17, 17), 2) * .3 + grain(S, (48, 48), 4) * .2
    marks = np.zeros((S, S)); r = np.random.default_rng(9)
    for _ in range(90):
        y, x, a, n = r.integers(S), r.integers(S), r.normal(0, .5), r.integers(10, 90)
        for k in range(n): marks[int(y + math.sin(a) * k) % S, int(x + math.cos(a) * k) % S] = max(marks[int(y + math.sin(a) * k) % S, int(x + math.cos(a) * k) % S], r.random() * .8)
    looks = {
        'gun_steel': (grey(.74 + .2 * broad + .05 * fine + .3 * marks), .34 + .3 * broad - .12 * marks, broad * .4 + fine * .22 - marks * .6, 1.1, .75),
        'gun_poly': (grey(.8 + .14 * broad + .08 * fine), .62 + .2 * broad, fine * .7 + broad * .3, 1.6, 0),
        'gun_wood': (None, None, None, 1.2, 0)}
    rings = grain(S, (40, 3), 6) * .5 + grain(S, (90, 5), 7) * .3 + grain(S, (200, 9), 8) * .2; layer = (np.sin((np.mgrid[0:S, 0:S][0] / S) * math.tau * 9) > .2) * .12
    k = .45 + .75 * rings - layer; looks['gun_wood'] = (np.dstack([k, k * .93, k * .86]), .38 + .25 * rings, rings, 1.2, 0)
    for name, (base, rough, height, power, metal) in looks.items():
        m = bpy.data.materials.new(name); m.use_nodes = True; n, l = m.node_tree.nodes, m.node_tree.links; p = n['Principled BSDF']
        def tex(i): t = n.new('ShaderNodeTexImage'); t.image = i; return t
        paint = n.new('ShaderNodeVertexColor'); paint.layer_name = 'Color'; mix = n.new('ShaderNodeMix'); mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'; mix.inputs[0].default_value = 1
        l.new(tex(picture(name + '_color', base)).outputs[0], mix.inputs[6]); l.new(paint.outputs[0], mix.inputs[7]); l.new(mix.outputs[2], p.inputs['Base Color'])
        rm = tex(picture(name + '_rough', np.dstack([np.ones((S, S)), rough, np.full((S, S), metal)]), False)); split = n.new('ShaderNodeSeparateColor'); l.new(rm.outputs[0], split.inputs[0]); l.new(split.outputs[1], p.inputs['Roughness']); l.new(split.outputs[2], p.inputs['Metallic'])
        nm = n.new('ShaderNodeNormalMap'); nm.inputs[0].default_value = .5; l.new(tex(picture(name + '_normal', bumps(height, power), False)).outputs[0], nm.inputs[1]); l.new(nm.outputs[0], p.inputs['Normal'])
    m = bpy.data.materials.new('gun_glass'); m.use_nodes = True; p = m.node_tree.nodes['Principled BSDF']; p.inputs['Base Color'].default_value = (.02, .05, .09, 1); p.inputs['Roughness'].default_value = .05; p.inputs['Metallic'].default_value = .9
    m = bpy.data.materials.new('gun_lens'); m.use_nodes = True; p = m.node_tree.nodes['Principled BSDF']; p.inputs['Base Color'].default_value = (.3, .5, .6, 1); p.inputs['Alpha'].default_value = .06; p.inputs['Roughness'].default_value = .05; m.surface_render_method = 'BLENDED'
def make(name, bm, kind, parent=None):
    mesh = bpy.data.meshes.new(name); bm.to_mesh(mesh); bm.free(); mesh.materials.append(bpy.data.materials[kind]); o = bpy.data.objects.new(name, mesh); bpy.context.scene.collection.objects.link(o)
    bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o; w = o.modifiers.new('n', 'WEIGHTED_NORMAL'); w.keep_sharp = True; bpy.ops.object.modifier_apply(modifier='n')
    if parent: o.parent = parent; o.matrix_parent_inverse = parent.matrix_world.inverted()
    mesh.calc_loop_triangles(); print('GUN', name, len(mesh.loop_triangles)); return o
def export(name): bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, name + '.glb'), export_format='GLB', export_image_format='AUTO', export_tangents=True, export_vertex_color='ACTIVE', export_all_vertex_colors=True, export_yup=True)
def shoot(name, eye, at, fov=67, size=(1200, 675)):
    if not preview: return
    s = bpy.context.scene; cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); s.collection.objects.link(cam); s.camera = cam; cam.location = UP @ Vector(eye); cam.rotation_euler = (UP @ Vector(at) - cam.location).to_track_quat('-Z', 'Y').to_euler(); cam.data.sensor_fit = 'VERTICAL'; cam.data.angle = math.radians(fov); cam.data.clip_start = .01
    for turned, power in (((.8, .5, 2.2), 4), ((1.1, -.4, -1), 1.2)): sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sun.data.energy = power; sun.rotation_euler = turned; s.collection.objects.link(sun)
    s.world = s.world or bpy.data.worlds.new('w'); s.world.use_nodes = True; s.world.node_tree.nodes['Background'].inputs[0].default_value = (.55, .6, .68, 1)
    s.render.engine = 'BLENDER_EEVEE'; s.eevee.taa_render_samples = 24; s.render.resolution_x, s.render.resolution_y = size; s.render.image_settings.file_format = 'JPEG'; s.render.filepath = os.path.join(preview, name + '.jpg'); bpy.ops.render.render(write_still=True)

every = ['ak', 'mp5', 'm110', 'eagle', 'm1014', 'm249']; only = [n for n in [*every, 'p226'] if n in sys.argv] or ([] if 'fit' in sys.argv else every)
for name in only:
    # In the hands
    hands = 'p226' if name in ('eagle', 'p226') else 'm4a1'
    bpy.ops.wm.open_mainfile(filepath=os.path.join(HERE, 'blend', f'fp_{hands}.blend')); parts.clear(); muzzle = globals()[name](); [bpy.data.materials.remove(m) for m in list(bpy.data.materials) if m.name in ('gun_steel', 'gun_poly', 'gun_wood', 'gun_glass', 'gun_lens')]; finishes(); find = bpy.data.objects.get; bpy.context.view_layer.update()
    old = [o for o in find('Gun_' + hands).children_recursive if o.type == 'MESH' and (name != 'p226' or o.name.startswith('p226_'))]
    for o in old: bpy.data.objects.remove(o)
    # One gun carries both the hand-held model and the lighter one that lies in the world.
    world = {k: b.copy() for k, b in parts.items()}; home = {'body': 'Gun_' + hands, 'sight': 'Gun_' + hands, 'magazine': 'Magazine', 'slide': 'ChargingHandle'}
    for (where, kind), b in parts.items(): make(f'{name}_{where}_{kind}', b, kind, find(home[where]))
    socket = find('MuzzleSocket'); m = socket.matrix_world.copy(); m.translation = UP @ Vector((0, AXIS, muzzle)); socket.matrix_world = m
    find('FP_' + hands).name = 'FP_' + name; bpy.ops.file.pack_all(); bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, 'blend', f'fp_{name}.blend'), compress=True); export('fp_' + name)
    shoot('fp_' + name, (-.2, .28, .62), (-.2 + .19, .2, -.4)); shoot('side_' + name, (2.1, .5, -.2), (0, .05, -.1), 36)
    if name == 'p226': continue
    # Lying around or in someone else's hands
    bpy.ops.wm.read_factory_settings(use_empty=True); finishes()
    for where in ('body', 'magazine'):
        joined = []
        for (w, kind), b in list(world.items()):
            if w == where or (where == 'body' and w in ('slide', 'sight')): joined.append(make('t', b, kind))
        bpy.ops.object.select_all(action='DESELECT')
        for o in joined: o.select_set(True)
        bpy.context.view_layer.objects.active = joined[0]; len(joined) > 1 and bpy.ops.object.join(); o = bpy.context.view_layer.objects.active; o.name = o.data.name = 'rifle_' + where
        d = o.modifiers.new('fewer', 'DECIMATE'); d.ratio = .3; bpy.ops.object.modifier_apply(modifier='fewer'); print('GUN world', where, len(o.data.polygons))
    export('gun_' + name)
if only == every or 'fit' in sys.argv:
    for name, build in (('optic', optic), ('suppressor', lambda: suppressor(0, 0, .3)), ('reddot', reddot), ('scope4', scope4), ('compensator', compensator), ('grip_v', grip_v), ('grip_a', grip_a), ('light', light), ('laser', laser)):
        bpy.ops.wm.read_factory_settings(use_empty=True); parts.clear(); part = 'body'; build(); finishes()
        for (where, kind), b in list(parts.items()): make(f'{name}_{kind}', b, kind)
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, 'blend', name + '.blend'), compress=True); export(name)
        shoot(name, (-.55, (.45 if name in ('optic', 'reddot', 'scope4') else .2), .5), (0, .25 if name in ('optic', 'reddot', 'scope4') else 0, 0), 32, (600, 400))
