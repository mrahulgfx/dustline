"""Puts artist-made people (art/source/people/<name>/model.glb) on the game's skeleton, with their own skin weights, and writes three levels of detail.
Run: blender --background --factory-startup --python native/art/operators.py -- [name ...], then textures.py. Credits: assets/CREDITS.txt."""
import re, bpy, bmesh, math, os, sys
import numpy as np
from mathutils import Matrix, Quaternion, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, 'staged'); os.makedirs(OUT, exist_ok=True)
only = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []

# name: whose model, parts to leave out, and for each material of theirs what it becomes: (ours, share of triangles kept, cell in the shared picture or None for a picture of its own).
# A cell is (x, y, size) in quarters of the picture.
TWIN = {'uniform': ('Body', 1., None), 'helmet': ('Gear', .55, (0, 0, 2)), 'mask': ('Gear', 1., (2, 0, 1)), 'night_vis': ('Gear', .6, (3, 0, 1)), 'pouch': ('Gear', .5, (2, 1, 1)), 'gloves': ('Gear', 1., (3, 1, 1)),
    'boots': ('Gear', .35, (0, 2, 1)), 'face': ('Gear', .6, (1, 2, 1)), 'lambert1': ('Gear', .5, (2, 2, 1)), 'eyes': ('Gear', .4, (3, 2, .5))}
# Full-detail gear tuple for upgraded characters (no LOD0 decimation on gear/pouches/gloves/boots)
HERO_TWIN = {k: (v[0], 1., v[2]) for k, v in TWIN.items()}
HI_SIZES = {'Body': (2048, 2048, 2048), 'Gear': (2048, 2048, 2048)}
CAST_SIZES = {'Body': (2048, 2048, 2048), 'Gear': (2048, 2048, 2048), 'Head': (1024, 1024, 512), 'Face': (2048, 2048, 1024)}
PEOPLE = {
    'guard': dict(source='swat4k', skip=('KSVR', 'Eyelashes'), parts={'Body': ('Body', 1., None), 'HeadGear': ('Gear', 1., None)}, sizes=HI_SIZES, no_goggles=True, polish='guard'),
    'meridian': dict(source='swat', skip=('patch',), parts=HERO_TWIN, sizes=HI_SIZES, palette='meridian', polish='soldier'),
    'seven': dict(source='fsb', skip=('patch',), parts=HERO_TWIN, sizes=HI_SIZES, palette='seven', polish='soldier'),
    'arctic': dict(source='fsb', skip=('patch',), parts=HERO_TWIN, sizes=HI_SIZES, snow=True, palette='arctic', polish='soldier'),
}
# Scanned people (Renderpeople): where the face sits in their picture (left, bottom, right, top); it gets a picture of its own at full detail.
FACES = {'eric': (.585, .64, .985, .99), 'carla': (.200, .120, .372, .296), 'claudia': (.772, .445, .943, .642),
         'nathan': (.765, .405, .922, .532), 'sophia': (.858, .017, .999, .262), 'manuel': (.885, .517, .994, .624)}
SCAN = dict(skip=(), parts={'rp_': ('Body', 1., None)}, sizes={'Body': (2048, 2048, 512), 'Face': (1024, 1024, 256)})
# Operators and story cast with scanned heads on tailored tactical/field bodies
BARE = dict(skip=('patch', 'mask', 'face', 'eyes', 'night_vis', 'lambert1'), parts=HERO_TWIN, sizes=CAST_SIZES, polish='hero')
BARE_HEADED = dict(BARE, skip=BARE['skip'] + ('helmet',))
SLEEK_FEMALE = dict(BARE_HEADED, skip=BARE_HEADED['skip'] + ('pouch',), slim=.76, build='female')
PEOPLE['kestrel'] = dict(BARE_HEADED, source='swat', head='eric', lift=.015, build='athletic', palette='kestrel')
PEOPLE['david'] = dict(BARE, source='swat', head='nathan', lift=.014, build='heavy', palette='david')
PEOPLE['tanya'] = dict(SLEEK_FEMALE, source='swat', head='carla', lift=.012, palette='tanya')
PEOPLE['elena'] = dict(SLEEK_FEMALE, source='swat', head='claudia', lift=.012, palette='elena')
PEOPLE['farah'] = dict(BARE_HEADED, source='fsb', head='sophia', lift=.010, slim=.76, build='female', palette='farah')
PEOPLE['noah'] = dict(BARE_HEADED, source='swat', head='manuel', lift=.012, palette='noah')
PEOPLE['hale'] = dict(BARE_HEADED, source='swat', head='nathan', lift=.013, grey=True, palette='hale')
# Renderpeople's bones in Mixamo's words
WORDS = dict(jaw='Jaw', eyelid_l='LeftLid', eyelid_r='RightLid', hip='Hips', spine_01='Spine', spine_02='Spine1', spine_03='Spine2', neck='Neck', head='Head', head_end='HeadTop_End')
for s, side in (('l', 'Left'), ('r', 'Right')):
    WORDS.update({f'{a}_{s}': side + b for a, b in dict(shoulder='Shoulder', upperarm='Arm', lowerarm='ForeArm', hand='Hand', upperleg='UpLeg', lowerleg='Leg', foot='Foot', ball='ToeBase', foot_end='Toe_End').items()})
    WORDS.update({f'{f}_{e}_{s}': f'{side}Hand{f.title()}{i}' for f in ('thumb', 'index', 'middle', 'ring', 'pinky') for i, e in ((1, '01'), (2, '02'), (3, '03'), (4, 'end'))})

# How far the corners of a mouth go down and in, in metres: these people smiled at the scanner
SOBER = {'eric': (.008, .002), 'nathan': (.006, .001), 'claudia': (.006, .002), 'sophia': (.004, 0)}
def short(bone): n = re.sub(r'^rp_[a-z]+_animated_\d+_[a-z]+_', '', bone.split(':')[-1].rsplit('_', 1)[0]); return WORDS.get(n, n)
def picture(material, socket):
    """The picture behind one input of a material."""
    link = material.node_tree.nodes['Principled BSDF'].inputs[socket].links; node = link[0].from_node if link else None
    while node and node.type != 'TEX_IMAGE': node = next((i.links[0].from_node for i in node.inputs if i.links), None)
    return node and node.image
def pixels(image, size, crop=None):
    """A picture, or a part of it, as numbers, brought to a size."""
    if not image: return None
    image = image.copy()
    if crop:
        w, h = image.size; p = np.empty(w * h * 4, np.float32); image.pixels.foreach_get(p); a, b, c, d = [round(v * k) for v, k in zip(crop, (w, h, w, h))]; p = p.reshape(h, w, 4)[b:d, a:c]
        bpy.data.images.remove(image); image = bpy.data.images.new('cut', c - a, d - b); image.pixels.foreach_set(p.ravel())
    if image.size[0] != size or image.size[1] != size: image.scale(size, size)
    p = np.empty(size * size * 4, np.float32); image.pixels.foreach_get(p); bpy.data.images.remove(image); return p.reshape(size, size, 4)
def snowy(p):
    """Winter white with grey blotches, keeping folds, seams and dirt."""
    grey = p[..., :3] @ np.array([.3, .59, .11], np.float32); v = np.clip((grey - np.percentile(grey, 4)) / max(np.percentile(grey, 96) - np.percentile(grey, 4), .05), 0, 1)[..., None]
    p = p.copy(); p[..., :3] = np.array([.46, .49, .53]) * (1 - v) + np.array([.90, .92, .94]) * v; return p
def aged(p, crop):
    """Dark hair and beard turn grey; the eyeballs, which lie beside them in Nathan's picture, stay."""
    v = p[..., :3] @ np.array([.3, .59, .11], np.float32); hair = np.clip((.36 - v) / .16, 0, 1) * .8; n = len(v)
    if crop: hair[:, int(n * .87):] = 0
    else: hair[:int(n * .06), int(n * .37):int(n * .46)] = 0
    p = p.copy(); p[..., :3] = p[..., :3] * (1 - hair[..., None]) + (v * 1.7 + .13)[..., None] * hair[..., None]; return p
def recolor_ramp(p, dark, light, gamma=1.0):
    """Maps source luminance onto a grounded dark->light fabric/gear ramp while keeping folds, seams and dirt."""
    grey = p[..., :3] @ np.array([.3, .59, .11], np.float32)
    lo, hi = np.percentile(grey, 4), np.percentile(grey, 96)
    v = np.power(np.clip((grey - lo) / max(hi - lo, .05), 0, 1), gamma)[..., None]
    out = p.copy(); out[..., :3] = np.array(dark, np.float32) * (1 - v) + np.array(light, np.float32) * v; return out
def palette_dye(p, part_name, pal):
    """Distinct, cohesive military & expedition palettes per character while preserving source folds and weathering."""
    if pal == 'kestrel':
        if 'uniform' in part_name:
            # Two-tone hero spec-ops kit: dark ranger-olive/charcoal combat shirt & pants + contrasting coyote-tan plate carrier & knee pads
            grey = p[..., :3] @ np.array([.3, .59, .11], np.float32)
            lo, hi = np.percentile(grey, 4), np.percentile(grey, 96)
            v = np.clip((grey - lo) / max(hi - lo, .05), 0, 1)
            plate = np.clip((v - .50) / .18, 0, 1)[..., None]
            cloth = np.array([.09, .095, .085], np.float32) * (1 - v[..., None]) + np.array([.28, .285, .24], np.float32) * v[..., None]
            coyote = np.array([.18, .145, .105], np.float32) * (1 - v[..., None]) + np.array([.48, .405, .305], np.float32) * v[..., None]
            out = p.copy(); out[..., :3] = cloth * (1 - plate) + coyote * plate; return out
        if 'pouch' in part_name or 'boots' in part_name: return recolor_ramp(p, (.13, .105, .078), (.44, .365, .27), .85)
        if 'gloves' in part_name: return recolor_ramp(p, (.07, .068, .064), (.22, .20, .175), .9)
    elif pal == 'david':
        if 'uniform' in part_name: return recolor_ramp(p, (.085, .095, .075), (.30, .31, .245), .88)  # heavy dark ranger-olive
        if 'pouch' in part_name or 'helmet' in part_name: return recolor_ramp(p, (.08, .082, .07), (.27, .255, .205), .88)
        if 'boots' in part_name or 'gloves' in part_name: return recolor_ramp(p, (.065, .062, .056), (.22, .205, .175), .9)
    elif pal == 'tanya':
        if 'uniform' in part_name: return recolor_ramp(p, (.065, .078, .105), (.23, .26, .32), .9)  # tailored covert dark slate-navy field jacket
        if 'boots' in part_name or 'gloves' in part_name: return recolor_ramp(p, (.055, .058, .065), (.17, .175, .19), .9)
    elif pal == 'elena':
        if 'uniform' in part_name:
            # Clean matte off-white/ice-grey Arctic expedition jacket & dark slate vest/trim (no camo!)
            grey = p[..., :3] @ np.array([.3, .59, .11], np.float32)
            lo, hi = np.percentile(grey, 4), np.percentile(grey, 96)
            v = np.clip((grey - lo) / max(hi - lo, .05), 0, 1)
            plate = np.clip((v - .50) / .18, 0, 1)[..., None]
            parka = np.array([.32, .35, .39], np.float32) * (1 - v[..., None]) + np.array([.64, .67, .70], np.float32) * v[..., None]
            vest = np.array([.14, .16, .19], np.float32) * (1 - v[..., None]) + np.array([.34, .37, .41], np.float32) * v[..., None]
            out = p.copy(); out[..., :3] = parka * (1 - plate) + vest * plate; return out
        if 'boots' in part_name or 'gloves' in part_name: return recolor_ramp(p, (.075, .082, .095), (.24, .255, .28), .9)
    elif pal == 'farah':
        if 'uniform' in part_name: return recolor_ramp(p, (.15, .125, .092), (.47, .395, .29), .88)  # weathered desert-ochre resistance fatigues
        if 'pouch' in part_name or 'boots' in part_name: return recolor_ramp(p, (.11, .088, .068), (.34, .27, .205), .88)
        if 'gloves' in part_name: return recolor_ramp(p, (.08, .072, .062), (.24, .21, .175), .9)
    elif pal == 'noah':
        if 'uniform' in part_name: return recolor_ramp(p, (.095, .12, .095), (.33, .375, .315), .9)  # sage-green military aviation flight suit
        if 'pouch' in part_name or 'boots' in part_name or 'gloves' in part_name: return recolor_ramp(p, (.06, .064, .068), (.20, .21, .215), .9)
    elif pal == 'hale':
        if 'uniform' in part_name: return recolor_ramp(p, (.11, .12, .115), (.34, .36, .33), .9)  # command slate-olive solid officer uniform
        if 'pouch' in part_name or 'boots' in part_name or 'gloves' in part_name: return recolor_ramp(p, (.065, .068, .068), (.21, .215, .215), .9)
    elif pal == 'arctic':
        if any(w in part_name for w in ('boots', 'gloves', 'night_vis')): return recolor_ramp(p, (.07, .075, .082), (.23, .24, .255), .9)
    elif pal == 'meridian':
        if 'uniform' in part_name: return recolor_ramp(p, (.075, .078, .082), (.22, .225, .235), .9)  # lifted charcoal so MOLLE & folds read
        if any(w in part_name for w in ('helmet', 'mask', 'pouch', 'gloves', 'boots')): return recolor_ramp(p, (.068, .07, .074), (.24, .245, .255), .9)
    elif pal == 'seven':
        if 'uniform' in part_name:
            # Deepen Directorate Seven pine-woodland camo contrast & subtle grit
            out = p.copy(); out[..., :3] = np.clip(p[..., :3] * np.array([.86, .92, .84], np.float32), 0, 1); return out
        if any(w in part_name for w in ('helmet', 'pouch')): return recolor_ramp(p, (.075, .085, .072), (.26, .275, .235), .9)
    return p
def diffuse_normal(col, size, strength=.42):
    """Synthesizes a multi-scale tangent-space normal map from an 8K/2K diffuse scan (for Nathan/Sophia/Manuel which ship without normal maps)."""
    if col.shape[0] != size:
        k = max(1, col.shape[0] // size); c = col[:size * k, :size * k, :3].reshape(size, k, size, k, 3).mean((1, 3))
    else: c = col[..., :3]
    luma = c @ np.array([.3, .59, .11], np.float32)
    # Fine + medium height gradients for beard bristles, brows, lips, hair strands and skin creases
    dx1 = np.roll(luma, -1, 1) - np.roll(luma, 1, 1); dy1 = np.roll(luma, -1, 0) - np.roll(luma, 1, 0)
    dx2 = np.roll(luma, -3, 1) - np.roll(luma, 3, 1); dy2 = np.roll(luma, -3, 0) - np.roll(luma, 3, 0)
    nx = np.clip(-(dx1 * 1.1 + dx2 * .55) * strength, -.65, .65)
    ny = np.clip(-(dy1 * 1.1 + dy2 * .55) * strength, -.65, .65)
    nz = np.sqrt(np.clip(1 - nx * nx - ny * ny, .1, 1))
    out = np.ones((size, size, 4), np.float32); out[..., 0] = nx * .5 + .5; out[..., 1] = ny * .5 + .5; out[..., 2] = nz * .5 + .5; return out
def polish_face_albedo(p, who=None):
    """Refines scanned face albedo: reduces synthetic orange cast, brightens sclera subtly and keeps natural skin tone."""
    c = p[..., :3].copy()
    luma = c @ np.array([.3, .59, .11], np.float32)[..., None]
    # Gentle saturation balance on skin (removes orange scanner warmth without washing out)
    skin = np.clip(((c[..., 0] - c[..., 2]) - .06) / .10, 0, 1)[..., None] * np.clip((luma - .10) / .14, 0, 1)
    c = c * (1 - .14 * skin) + luma * (.14 * skin)
    if who == 'eric':
        c = np.clip(c * np.array([.97, .99, 1.02], np.float32), 0, 1)
    out = p.copy(); out[..., :3] = np.clip(c, 0, 1); return out
def weave_normal(p, strength=.12, pitch=5):
    """Subtle ripstop fabric cross-weave blended into a tangent-space normal map."""
    h, w = p.shape[:2]; y, x = np.mgrid[0:h, 0:w]
    dx = np.cos(x * (math.tau / pitch)) * strength + np.cos(x * (math.tau / (pitch * 3))) * (strength * .4)
    dy = np.cos(y * (math.tau / pitch)) * strength + np.cos(y * (math.tau / (pitch * 3))) * (strength * .4)
    nx = (p[..., 0] - .5) * 2 + dx; ny = (p[..., 1] - .5) * 2 + dy
    nz = np.sqrt(np.clip(1 - nx * nx - ny * ny, .04, 1))
    out = p.copy(); out[..., 0] = np.clip(nx * .5 + .5, 0, 1); out[..., 1] = np.clip(ny * .5 + .5, 0, 1); out[..., 2] = nz * .5 + .5; return out
def pore_normal(p, seed=11, strength=.09):
    """Fine skin micro-pore / micro-grain tangent detail for close-up faces."""
    h, w = p.shape[:2]; g = np.random.default_rng(seed)
    n1 = g.normal(0, 1, (h // 2, w // 2)).astype(np.float32); n1 = np.repeat(np.repeat(n1, 2, 0), 2, 1)
    n2 = g.normal(0, 1, (h // 4, w // 4)).astype(np.float32); n2 = np.repeat(np.repeat(n2, 4, 0), 4, 1)
    hmap = (n1 * .65 + n2 * .35) * strength
    dx = np.roll(hmap, -1, 1) - np.roll(hmap, 1, 1); dy = np.roll(hmap, -1, 0) - np.roll(hmap, 1, 0)
    nx = (p[..., 0] - .5) * 2 + dx; ny = (p[..., 1] - .5) * 2 + dy
    nz = np.sqrt(np.clip(1 - nx * nx - ny * ny, .04, 1))
    out = p.copy(); out[..., 0] = np.clip(nx * .5 + .5, 0, 1); out[..., 1] = np.clip(ny * .5 + .5, 0, 1); out[..., 2] = nz * .5 + .5; return out
def skin_orm(col, size):
    """Anatomical roughness and subtle crevice AO derived from a scanned face's base colour."""
    if col.shape[0] != size:
        k = max(1, col.shape[0] // size); c = col[:size * k, :size * k, :3].reshape(size, k, size, k, 3).mean((1, 3))
    else: c = col[..., :3]
    luma = c @ np.array([.3, .59, .11], np.float32); red = c[..., 0] - c[..., 2]
    skin = np.clip((red - .06) / .10, 0, 1) * np.clip((luma - .12) / .14, 0, 1)
    # Bright low-saturation pixels inside the face crop are eye sclera -> subtle glossy cornea response
    sclera = np.clip((luma - .56) / .14, 0, 1) * np.clip((.09 - np.abs(red)) / .06, 0, 1)
    hair = np.clip(1 - skin - sclera, 0, 1)
    g = np.random.default_rng(17); grain = g.normal(0, .035, (size, size)).astype(np.float32)
    lips = skin * np.clip((red - .18) / .10, 0, 1) * np.clip((.48 - luma) / .15, 0, 1)
    rough = np.clip(skin * (.50 + grain) + hair * (.82 + grain * .5) + sclera * .14 - lips * .10, .12, .92)
    ao = np.clip(.76 + .24 * np.clip((luma - .08) / .35, 0, 1), .72, 1.0)
    out = np.ones((size, size, 4), np.float32); out[..., 0] = ao; out[..., 1] = rough; out[..., 2] = 0; return out
def gltf_ao_node(tree):
    """Creates or reuses the standard Blender glTF Material Output node for Occlusion export."""
    ng = bpy.data.node_groups.get('glTF Material Output')
    if not ng:
        ng = bpy.data.node_groups.new('glTF Material Output', 'ShaderNodeTree')
        ng.interface.new_socket('Occlusion', in_out='INPUT', socket_type='NodeSocketFloat')
    n = tree.nodes.new('ShaderNodeGroup'); n.node_tree = ng; return n
def painted(name, olds, sizes, snow, shade, crop=None, rough=.8, grey=False, palette=None, polish=None, who=None):
    """One material of three pictures for everything that hangs together: olds is [(their material, its cell)]."""
    m = bpy.data.materials.new(name); m.use_nodes = True; t = m.node_tree; b = t.nodes['Principled BSDF']; has_ao = False; base_ref = [None]
    def add(socket, size, data):
        nonlocal has_ao
        whole = np.zeros((size, size, 4), np.float32); whole[..., 3] = 1; whole[..., :3] = {'Base Color': (.2, .2, .2), 'Normal': (.5, .5, 1), 'Roughness': (1, rough, 0)}[socket]
        for old, cell in olds:
            x, y, k = [round(v * size / 4) for v in cell or (0, 0, 4)]; p = pixels(picture(old, socket), k, crop)
            if p is None:
                if socket == 'Normal' and name in ('Face', 'Head') and base_ref[0] is not None and polish:
                    p = diffuse_normal(base_ref[0][y:y + k, x:x + k], k, .45 if name == 'Face' else .32)
                    if name == 'Face': p = pore_normal(p, 11, .075)
                    whole[y:y + k, x:x + k, :3] = p[..., :3]
                elif socket == 'Roughness' and name in ('Face', 'Head') and base_ref[0] is not None and polish:
                    whole[y:y + k, x:x + k] = skin_orm(base_ref[0][y:y + k, x:x + k], k); has_ao = True
                continue
            if snow and socket == 'Base Color' and not any(w in old.name for w in ('face', 'eyes', 'night', 'lambert', 'boots', 'gloves')): p = snowy(p)
            if palette and socket == 'Base Color': p = palette_dye(p, old.name, palette)
            if grey and socket == 'Base Color': p = aged(p, crop)
            if name == 'Face' and socket == 'Base Color' and polish: p = polish_face_albedo(p, who)
            if polish == 'guard' and socket == 'Base Color':
                c = p[..., :3]
                if 'HeadGear' in old.name:
                    luma = c @ np.array([.3, .59, .11], np.float32)
                    dark = np.clip((.28 - luma) / .24, 0, 1)[..., None]
                    c = np.clip(c * (1 + .52 * dark) + .042 * dark * np.array([1.05, 1.0, .92], np.float32), 0, 1)
                    skin = np.clip((c[..., 0] - c[..., 2] - .09) / .08, 0, 1)[..., None]
                    c = c * (1 - .14 * skin)
                    p = p.copy(); p[..., :3] = c
                elif 'Body' in old.name:
                    luma = c @ np.array([.3, .59, .11], np.float32)[..., None]
                    c = np.clip(c * .96 + np.array([.03, .025, .016], np.float32) * (1 - luma) * .45, 0, 1)
                    p = p.copy(); p[..., :3] = c
            if socket == 'Roughness':
                if 'HeadGear' not in old.name: p[..., 2] = 0
                if polish == 'guard':
                    if p[..., 0].std() > .03:
                        floor = .58 if 'HeadGear' in old.name else .48
                        p[..., 0] = np.clip(floor + (1 - floor) * p[..., 0], floor, 1.0); has_ao = True
                    if 'Body' in old.name: p[..., 1] = np.clip(p[..., 1], .68, .96)
                    elif 'HeadGear' in old.name: p[..., 1] = np.clip(p[..., 1], .38, .94)
                elif polish in ('hero', 'soldier'):
                    if p[..., 0].std() > .03:
                        p[..., 0] = np.clip(.52 + .48 * p[..., 0], .52, 1.0); has_ao = True
                    if 'uniform' in old.name: p[..., 1] = np.clip(p[..., 1], .74, .96)
                    elif any(w in old.name for w in ('pouch', 'gloves', 'boots', 'mask')): p[..., 1] = np.clip(p[..., 1], .54, .90)
                    elif any(w in old.name for w in ('helmet', 'night_vis')): p[..., 1] = np.clip(p[..., 1], .36, .78)
                elif any(w in old.name for w in ('uniform', 'Body', 'mask', 'gloves', 'pouch')): p[..., 1] = np.clip(p[..., 1], .78, 1)
            if socket == 'Normal':
                if 'uniform' in old.name: p[..., :2] = .5 + (p[..., :2] - .5) * .68; p[..., 2] = .5 + np.sqrt(np.clip(1 - ((p[..., :2] - .5) * 2) ** 2 @ np.ones(2, np.float32), 0, 1)) / 2
                if polish and any(w in old.name for w in ('uniform', 'Body')): p = weave_normal(p, .08, 6)
                if polish and name == 'Face': p = pore_normal(p, 11, .075)
            whole[y:y + k, x:x + k, :3] = p[..., :3] * (shade.get(old.name.split('.')[0], shade.get('all', 1)) if socket == 'Base Color' else 1)
        if socket == 'Base Color': base_ref[0] = whole.copy()
        image = bpy.data.images.new(f'{name}_{socket}', size, size, alpha=False); image.colorspace_settings.name = 'Non-Color' if data else 'sRGB'; image.pixels.foreach_set(whole.ravel()); image.update(); image.pack()
        n = t.nodes.new('ShaderNodeTexImage'); n.image = image; return n
    if name != 'Gear': b.inputs['Specular IOR Level'].default_value = .15  # with the usual shine black cloth and dark hair turn tan in the sun
    elif polish: b.inputs['Specular IOR Level'].default_value = .25
    c = add('Base Color', sizes[0], False); t.links.new(c.outputs[0], b.inputs['Base Color'])
    if n := add('Normal', sizes[1], True): k = t.nodes.new('ShaderNodeNormalMap'); t.links.new(n.outputs[0], k.inputs['Color']); t.links.new(k.outputs[0], b.inputs['Normal'])
    if r := add('Roughness', sizes[2], True):
        s = t.nodes.new('ShaderNodeSeparateColor'); t.links.new(r.outputs[0], s.inputs[0]); t.links.new(s.outputs[1], b.inputs['Roughness']); t.links.new(s.outputs[2], b.inputs['Metallic'])
        if has_ao: ao = gltf_ao_node(t); t.links.new(s.outputs[0], ao.inputs['Occlusion'])
    return m

def spread(material, mesh, index, dim=None):
    """The colour at the rim of every patch runs on outwards: the scans' pictures have a pale ground, which would shine through at the seams."""
    image = next(n.image for n in material.node_tree.nodes if n.type == 'TEX_IMAGE' and n.image.name.split('.')[0].endswith('Base Color')); size = image.size[0]; mesh.calc_loop_triangles(); data = mesh.uv_layers.active.data
    uv = np.empty(len(data) * 2, np.float32); data.foreach_get('uv', uv); uv = uv.reshape(-1, 2) * size - .5; used = np.zeros((size, size), bool); inside = used.copy()
    for t in mesh.loop_triangles:
        if t.material_index != index: continue
        a, b, c = uv[list(t.loops)]; lo = np.maximum(np.ceil(np.minimum(np.minimum(a, b), c)), 0).astype(int); hi = np.minimum(np.floor(np.maximum(np.maximum(a, b), c)), size - 1).astype(int); area = (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])
        if (hi < lo).any() or abs(area) < 1e-6: continue
        x, y = np.meshgrid(np.arange(lo[0], hi[0] + 1), np.arange(lo[1], hi[1] + 1)); u = ((x - a[0]) * (c[1] - a[1]) - (y - a[1]) * (c[0] - a[0])) / area; v = ((b[0] - a[0]) * (y - a[1]) - (b[1] - a[1]) * (x - a[0])) / area; hit = (u >= 0) & (v >= 0) & (u + v <= 1); used[y, x] |= hit
        if dim is not None and dim[t.polygon_index]: inside[y, x] |= (u > -.3) & (v > -.3) & (u + v < 1.3)
    p = np.empty(size * size * 4, np.float32); image.pixels.foreach_get(p); p = p.reshape(size, size, 4); p[inside, :3] *= .22  # teeth, gums and tongue lie in the shade of the lips
    # The outermost ring of a patch is already mixed with the ground
    inner = used.copy()
    for _ in range(2): inner &= np.roll(inner, 1, 0) & np.roll(inner, -1, 0) & np.roll(inner, 1, 1) & np.roll(inner, -1, 1)
    for _ in range(18):
        total = np.zeros((size, size, 3), np.float32); count = np.zeros((size, size, 1), np.float32)
        for step, axis in ((1, 0), (-1, 0), (1, 1), (-1, 1)): near = np.roll(inner, step, axis)[..., None]; total += np.roll(p[..., :3], step, axis) * near; count += near
        new = ~inner & (count[..., 0] > 0); p[new, :3] = total[new] / count[new]; inner |= new
    image.pixels.foreach_set(p.ravel()); image.update(); image.pack()

def carried(ours, theirs, pattern=None):
    """For each bone: how a point at rest on our skeleton moves to where it is on theirs, stretched along the bone. Both are Mixamo's, so the bones' own axes agree."""
    ends = {}
    for b in ours.data.bones:
        kids = [c for c in b.children if 'Pad' not in c.name and 'Pouch' not in c.name]; name = short(b.name)
        ends[name] = {'Hips': 'Spine', 'Spine2': 'Neck', 'LeftHand': 'LeftHandMiddle1', 'RightHand': 'RightHandMiddle1'}.get(name) or (short(kids[0].name) if kids else None)
    R = {short(b.name): ours.matrix_world @ b.matrix_local for b in ours.data.bones}; T = {short(b.name): theirs.matrix_world @ b.matrix_local for b in theirs.data.bones}
    if 'Spine2' not in T: T['Spine2'] = Matrix.Translation((T['Neck'].translation - T['Spine1'].translation) * .4) @ T['Spine1']
    T.pop('HeadTop_End', None)  # a head is one stiff piece: what hangs on its last bone, often the eyes, goes with the head
    turn = lambda m: Matrix([c.normalized() for c in m.to_3x3().transposed()]).transposed(); moves = {}; swing = {}; parent = {short(b.name): b.parent and short(b.parent.name) for b in ours.data.bones}
    M = pattern and {short(b.name): pattern.matrix_world @ b.matrix_local for b in pattern.data.bones}
    def palm(B, side): a = (B[side + 'HandMiddle1'].translation - B[side + 'Hand'].translation).normalized(); b = B[side + 'HandIndex1'].translation - B[side + 'HandPinky1'].translation; c = a.cross(b).normalized(); return Matrix((a, c.cross(a), c)).transposed()
    for n in [short(b.name) for b in ours.data.bones]:
        if n not in T or M and n not in M and not parent[n]: continue
        end = ends.get(n); known = end in T and end in R; k = (R[end].translation - R[n].translation).length / max((T[end].translation - T[n].translation).length, 1e-6) if known else 1
        if M:
            # Their bones have other axes and hang in an A: first brought to Mixamo's T, bone by bone, then on as with the others. A face is never stretched.
            up = swing.get(parent[n], Matrix.Identity(3)); along = (T[end].translation - T[n].translation).normalized() if known else Vector((0, 0, 1))
            if n in ('LeftHand', 'RightHand'): swing[n] = palm(M, n[:-4]) @ palm(T, n[:-4]).transposed()
            else: swing[n] = (up @ along).rotation_difference(M[end].translation - M[n].translation).to_matrix() @ up if known and end in M and n in M else up
            q = (turn(R[n]) @ turn(M[n]).transposed() @ swing[n]).to_quaternion() if n in M else (turn(R[parent[n]]) @ turn(M[parent[n]]).transposed() @ swing[n]).to_quaternion()
            if n == 'Head': k = 1
        else: a, b, along = turn(T[n]), turn(R[n]), turn(T[n]).col[1]; q = (b @ a.transposed()).to_quaternion()
        q.normalize(); moves[n] = (np.array(T[n].translation), np.array(along), k, np.array(q), np.array(R[n].translation))
    return moves, R, T
def times(a, b):
    """Quaternions multiplied, row by row."""
    aw, ax, ay, az = a.T; bw, bx, by, bz = b.T
    return np.stack([aw * bw - ax * bx - ay * by - az * bz, aw * bx + ax * bw + ay * bz - az * by, aw * by - ax * bz + ay * bw + az * bx, aw * bz + ax * by - ay * bx + az * bw], 1)
def spun(q, v):
    """Directions turned by quaternions."""
    t = 2 * np.cross(q[:, 1:], v); return v + q[:, :1] * t + np.cross(q[:, 1:], t)
def shape_body(rest, w, column, build, R):
    """Refines torso & clothing silhouette in world rest space without shifting skeleton joints or breaking skin weights."""
    z = rest[:, 2]; cx = float(R['Hips'].translation.x); cy = float(R['Hips'].translation.y)
    torso = sum(w[:, column[b]] for b in ('Hips', 'Spine', 'Spine1', 'Spine2') if b in column)
    arms = sum(w[:, column[b]] for b in ('LeftArm', 'RightArm', 'LeftForeArm', 'RightForeArm') if b in column)
    legs = sum(w[:, column[b]] for b in ('LeftUpLeg', 'RightUpLeg', 'LeftLeg', 'RightLeg') if b in column)
    if build == 'athletic':
        # Athletic military V-taper: cleaner waist, defined upper chest/shoulders, trimmer boxy uniform puffiness
        waist = np.exp(-((z - 1.09) / .11) ** 2) * torso
        chest = np.exp(-((z - 1.38) / .11) ** 2) * torso
        rest[:, 0] = cx + (rest[:, 0] - cx) * (1 - .075 * waist + .035 * chest)
        rest[:, 1] = cy + (rest[:, 1] - cy) * (1 - .065 * waist + .025 * chest)
    elif build == 'heavy':
        # Broad, rugged field operator chest/shoulders
        chest = np.exp(-((z - 1.37) / .14) ** 2) * torso
        rest[:, 0] = cx + (rest[:, 0] - cx) * (1 + .04 * chest)
        rest[:, 1] = cy + (rest[:, 1] - cy) * (1 + .03 * chest)
    elif build == 'female':
        # Natural female anatomy: trimmer ribcage/waist, subtle bust contour, natural hip curve, less bulky limbs
        waist = np.exp(-((z - 1.11) / .12) ** 2) * torso
        bust = np.exp(-((z - 1.31) / .08) ** 2) * torso * (rest[:, 1] < cy)
        hips = np.exp(-((z - .94) / .08) ** 2) * (torso + legs * .5)
        upper = np.exp(-((z - 1.42) / .09) ** 2) * torso
        rest[:, 0] = cx + (rest[:, 0] - cx) * (1 - .11 * waist - .06 * upper + .045 * hips)
        rest[:, 1] = cy + (rest[:, 1] - cy) * (1 - .09 * waist + .045 * bust)
        # Gently slim oversized male sleeve & trouser volume toward limb bone axes
        for side, limb_z in (('Left', 1), ('Right', -1)):
            for bname, shrink in ((side + 'UpLeg', .065), (side + 'Leg', .06)):
                if bname in column and bname in R:
                    m = w[:, column[bname]]
                    bx, by = float(R[bname].translation.x), float(R[bname].translation.y)
                    rest[:, 0] -= (rest[:, 0] - bx) * (shrink * m)
                    rest[:, 1] -= (rest[:, 1] - by) * (shrink * m)
    return rest
def bent(points, best, share, bones):
    """Moves points from their skeleton to ours: stretched along the bones first, then turned with dual quaternions, which keep an elbow round where plain blending makes a spike. Returns the points and how each was turned."""
    out = np.zeros_like(points)
    for k in range(best.shape[1]):
        at, along, grow = (np.array([b[i] for b in bones])[best[:, k]] for i in (0, 1, 2)); out += share[:, k:k + 1] * (points + along * (((points - at) * along).sum(1) * (grow - 1))[:, None])
    Q = np.array([b[3] for b in bones]); shift = np.array([b[4] for b in bones]) - spun(Q, np.array([b[0] for b in bones])); D = .5 * times(np.c_[np.zeros(len(Q)), shift], Q)
    first = Q[best[:, 0]]; real, dual = np.zeros((len(points), 4)), np.zeros((len(points), 4))
    for k in range(best.shape[1]):
        q = Q[best[:, k]]; sign = np.where((q * first).sum(1) < 0, -1, 1)[:, None] * share[:, k:k + 1]; real += q * sign; dual += D[best[:, k]] * sign
    size = np.linalg.norm(real, axis=1, keepdims=True); real /= size; dual /= size; back = real * (1, -1, -1, -1)
    return spun(real, out) + 2 * times(dual, back)[:, 1:], real
def islands(mesh, q):
    """Which loose piece each point belongs to."""
    _, same = np.unique(np.round(q, 5), axis=0, return_inverse=True); same = same.ravel(); e = same[np.array([e.vertices for e in mesh.edges])]; mark = np.arange(same.max() + 1)
    while True:
        low = mark.copy(); np.minimum.at(low, e[:, 0], mark[e[:, 1]]); np.minimum.at(low, e[:, 1], mark[e[:, 0]]); low = low[low]
        if (low == mark).all(): return mark[same]
        mark = low

def rounder(o, longest):
    """Divides long edges and lets the cloth bulge between its points, so that sleeves and knees are round in outline."""
    b = bmesh.new(); b.from_mesh(o.data); bmesh.ops.remove_doubles(b, verts=b.verts, dist=1e-5)
    for _ in range(2):
        b.normal_update(); size = o.matrix_world.to_scale().x; long = [e for e in b.edges if e.calc_length() * size > longest and e.is_manifold and e.calc_face_angle(3) < 1.0]
        if not long: break
        bmesh.ops.subdivide_edges(b, edges=long, cuts=1, smooth=.75, use_grid_fill=False, use_single_edge=True); bmesh.ops.triangulate(b, faces=[f for f in b.faces if len(f.verts) > 3])
    mesh = bpy.data.meshes.new('rounder'); b.to_mesh(mesh); b.free()
    for m in o.data.materials: mesh.materials.append(m)
    mesh.shade_smooth(); mesh.set_sharp_from_angle(angle=1.05); return mesh

def fetch(source, arm):
    """Someone's model, stood upright, facing our way and as tall as ours by their own skeleton: some are stored lying down."""
    before = set(bpy.data.objects); bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, 'source', 'people', source, 'model.glb')); came = set(bpy.data.objects) - before
    theirs = next(o for o in came if o.type == 'ARMATURE'); theirs.data.pose_position = 'REST'; bpy.context.view_layer.update()
    spot = lambda a, n: a.matrix_world @ next(b for b in a.data.bones if short(b.name) == n).head_local; feet = lambda a: (spot(a, 'LeftFoot') + spot(a, 'RightFoot')) / 2
    hips = spot(theirs, 'Hips'); up = (spot(theirs, 'Neck') - hips).normalized(); side = spot(theirs, 'LeftArm') - spot(theirs, 'RightArm'); side = (side - up * side.dot(up)).normalized()
    stand = Matrix((side, up.cross(side), up)); top = 'Neck' if source in FACES else 'HeadTop_End'; k = (spot(arm, top) - feet(arm)).z / (spot(theirs, top) - feet(theirs)).dot(up)  # a scan's last head bone is not at the top
    grow = bpy.data.objects.new('grow', None); bpy.context.scene.collection.objects.link(grow)
    for o in [o for o in came if not o.parent]: o.parent = grow
    grow.matrix_world = Matrix.Translation((0, 0, feet(arm).z)) @ Matrix.Scale(k, 4) @ stand.to_4x4() @ Matrix.Translation(-(hips - up * (hips - feet(theirs)).dot(up)))
    bpy.context.view_layer.update(); return came | {grow}, theirs

def build(name):
    want = PEOPLE[name]; bpy.ops.wm.open_mainfile(filepath=os.path.join(HERE, 'blend', 'characters_soldier_tac.blend'))
    old = bpy.data.objects['soldier_lod0']; arm = old.find_armature(); world = old.matrix_world.copy(); back = np.array(world.inverted())
    for o in [o for o in bpy.data.objects if o.type == 'MESH']: bpy.data.objects.remove(o)  # his body and his eyes
    if want.get('slim'):
        # The skeleton is a broad man's: the arms move in towards the neck
        bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode='EDIT'); E = {short(b.name): b for b in arm.data.edit_bones}
        for side in ('Left', 'Right'):
            by = (E[side + 'Arm'].head - E[side + 'Shoulder'].head) * (want['slim'] - 1)
            for b in [E[side + 'Arm']] + list(E[side + 'Arm'].children_recursive): b.use_connect = False
            for b in [E[side + 'Arm']] + list(E[side + 'Arm'].children_recursive): b.head += by; b.tail += by
        bpy.ops.object.mode_set(mode='OBJECT')
    full = {short(b.name): b.name for b in arm.data.bones}; made = []; wear = {}; faces = {}; worst = 0; guests = set()
    layers = [(want, False)] + ([(dict(SCAN, source=want['head'], parts={'rp_': ('Head', 1., None)}), True)] if 'head' in want else [])
    pattern = None
    if any(l['source'] in FACES for l, _ in layers): came, pattern = fetch('swat', arm); guests |= came
    for layer, only_head in layers:
        came, theirs = fetch(layer['source'], arm); guests |= came; scan = layer['source'] in FACES
        moves, R, T = carried(arm, theirs, pattern if scan else None)
        if scan:
            # Jaw and eyelids: bones of our own, where the head puts theirs. They turn about the body's sideways axis, see `speak` in rig.rs.
            at, _, _, q, to = moves['Head']; ours = arm.matrix_world.inverted(); bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode='EDIT'); E = arm.data.edit_bones; head = next(b for b in E if short(b.name) == 'Head')
            for n in ('Jaw', 'LeftLid', 'RightLid'):
                p = Vector(Quaternion(q) @ (T[n].translation - Vector(at)) + Vector(to)); b = E.new(f'mixamorig:{n}_00'); b.head, b.tail = ours @ p, ours @ (p + Vector((0, -.03, 0))); b.parent = head
            bpy.ops.object.mode_set(mode='OBJECT'); bpy.context.view_layer.update(); full = {short(b.name): b.name for b in arm.data.bones}; moves, R, T = carried(arm, theirs, pattern)
        kinds = sorted(moves); bones = [moves[n] for n in kinds]; column = {n: i for i, n in enumerate(kinds)}
        def home(bone):
            """The column of a bone, or of the nearest one above it that we have: twists, jaws and eyelids."""
            b = theirs.data.bones.get(bone)
            while b and short(b.name) not in column: b = b.parent
            return column[short(b.name)] if b else column['Hips']
        for o in [o for o in came if o.type == 'MESH' and o.vertex_groups]:
            stuff = o.data.materials[0].name
            if any(s in stuff for s in layer['skip']): continue
            found = next((v for n, v in layer['parts'].items() if n in stuff), None)
            if not found: print('PART left out', stuff); continue
            part, keep, cell = found; mesh = rounder(o, .05) if part == 'Body' and not scan else o.data.copy(); n = len(mesh.vertices)
            q = np.array([o.matrix_world @ v.co for v in mesh.vertices]); w = np.zeros((n, len(kinds))); homes = [home(g.name) for g in o.vertex_groups]
            corner = np.zeros((n, 3))
            for v in mesh.vertices:
                for g in v.groups:
                    w[v.index, homes[g.group]] += g.weight; m = re.search(r'mouth_([lr])_', o.vertex_groups[g.group].name)
                    if m and scan: d, i = SOBER.get(layer['source'], (0, 0)); corner[v.index] += g.weight * np.array((-i if m[1] == 'l' else i, 0, -d))
            gone = np.zeros(n, bool)
            if only_head:
                # Not their own shirt, collar or tie: strip pale shirt and non-skin dark neckwear below the jaw
                p = pixels(picture(o.data.materials[0], 'Base Color'), 512); at = np.empty(len(mesh.loops), np.int32); mesh.loops.foreach_get('vertex_index', at); uv = np.empty(len(at) * 2, np.float32); mesh.uv_layers.active.data.foreach_get('uv', uv)
                c = np.clip((uv.reshape(-1, 2) * 512).astype(int), 0, 511); col = np.zeros((n, 3), np.float32); col[at] = p[c[:, 1], c[:, 0], :3]
                white = col.min(1) > .55; cloth = (col.max(1) < .24) | ((col[:, 0] - col[:, 2]) < .035)
                up = w[:, [column[c] for c in ('Head', 'Jaw', 'LeftLid', 'RightLid')]].sum(1)
                low_neck = q[:, 2] < T['Neck'].translation.z + .018
                gone = (up + w[:, column['Neck']] < .35) | (white & (up < .6)) | (cloth & low_neck & (up < .75))
            if want.get('no_goggles') and part == 'Gear':
                # Night vision stands in the sights by day: every loose piece in front of the helmet's mount goes
                piece = islands(mesh, q)
                for i in np.unique(piece):
                    own = piece == i; lo, hi = q[own].min(0), q[own].max(0); gone |= own & (hi[1] < -.112 and lo[2] > 1.69 and (lo[1] < -.155 or hi[2] < 1.785))
            if 'eyes' in stuff:
                # The clear shell over the eye is painted from the picture's corner; without real glass it would hide the iris
                for f in mesh.polygons:
                    if all(mesh.uv_layers.active.data[i].uv.x > .86 and mesh.uv_layers.active.data[i].uv.y > .87 for i in f.loop_indices): gone[list(f.vertices)] = True
            if gone.any():
                b = bmesh.new(); b.from_mesh(mesh); b.verts.ensure_lookup_table(); bmesh.ops.delete(b, geom=[b.verts[i] for i in np.flatnonzero(gone)], context='VERTS'); b.to_mesh(mesh); b.free(); q, w, corner, n = q[~gone], w[~gone], corner[~gone], int((~gone).sum())
            data = mesh.uv_layers.active.data; uv = np.empty(len(data) * 2, np.float32); data.foreach_get('uv', uv); uv = uv.reshape(-1, 2)
            if cell: uv = (np.clip(uv, .002, .998) * cell[2] + np.array(cell[:2])) / 4
            if scan:
                l, d, r, t = FACES[layer['source']]; inside = (uv[:, 0] > l) & (uv[:, 0] < r) & (uv[:, 1] > d) & (uv[:, 1] < t); start = np.array([p.loop_start for p in mesh.polygons])
                face = np.logical_and.reduceat(inside, start); loops = np.repeat(face, np.diff(np.append(start, len(uv)))); uv[loops] = (uv[loops] - (l, d)) / (r - l, t - d)
            data.foreach_set('uv', uv.ravel().astype(np.float32))
            # Their chest is one bone where ours has two
            if not any(short(b.name) == 'Spine2' for b in theirs.data.bones):
                t = np.clip((q[:, 2] - T['Spine2'].translation.z + .06) / .12, 0, 1); a, b = column['Spine1'], column['Spine2']; w[:, b] = w[:, a] * t; w[:, a] *= 1 - t
            if any(s in stuff for s in ('helmet', 'night_vis', 'pouch')):
                # Hard gear does not bend: what sits on the head follows only the head, and every loose pouch the one joint it hangs on most
                piece = islands(mesh, q)
                for i in np.unique(piece):
                    own = piece == i; big = np.ptp(q[own], 0).max(); j = column['Head'] if 'pouch' not in stuff else int(w[own].sum(0).argmax())
                    if big > .35: print('STIFF not, too big', stuff, round(float(big), 2)); continue
                    w[own] = 0; w[own, j] = 1
            assert (w.sum(1) > .5).all(), (o.name, 'has points on no bone'); best = np.argsort(-w, 1)[:, :4]; share = np.take_along_axis(w, best, 1); share /= share.sum(1, keepdims=True)
            rest, spin = bent(q, best, share, bones); rest += corner
            if not only_head and want.get('build') and part in ('Body', 'Gear'):
                rest = shape_body(rest, w, column, want['build'], R)
            if only_head: rest[:, 2] += want.get('lift', 0)
            # The artist's own shading goes along: a direction turns with the inverse of what moves the points
            lean = np.empty(len(mesh.loops) * 3, np.float32); mesh.corner_normals.foreach_get('vector', lean); at = np.empty(len(mesh.loops), np.int32); mesh.loops.foreach_get('vertex_index', at)
            into = np.array(o.matrix_world.to_3x3().inverted().transposed()); lean = lean.reshape(-1, 3) @ into.T; lean = spun(spin[at], lean) @ np.array(world.to_3x3()); lean /= np.linalg.norm(lean, axis=1, keepdims=True)
            mesh.vertices.foreach_set('co', (np.c_[rest, np.ones(n)] @ back.T)[:, :3].ravel().astype(np.float32))
            mesh.update(); mesh.normals_split_custom_set([tuple(v) for v in lean])
            p = bpy.data.objects.new(part, mesh); bpy.context.scene.collection.objects.link(p); p.parent = arm; p.matrix_world = world
            p.vertex_groups.clear()
            for b in kinds: p.vertex_groups.new(name=full[b])
            for i in range(n):
                for b, s in zip(best[i], share[i]):
                    if s > .001: p.vertex_groups[b].add([i], float(s), 'REPLACE')
            for old_name in [a.name for a in mesh.color_attributes]: mesh.color_attributes.remove(mesh.color_attributes[old_name])
            wear.setdefault(part, {})[stuff] = (o.data.materials[0], cell); mesh.materials.clear()
            if scan:
                # What is inside the mouth: loose pieces between the lips and the throat
                piece = islands(mesh, q); mid = T['Jaw'].translation; lid = (T['LeftLid'].translation + T['RightLid'].translation) / 2; mouth = np.zeros(n, bool)
                for i in np.unique(piece):
                    own = piece == i; c = q[own].mean(0); wide = np.ptp(q[own], 0).max()
                    if own.sum() > 20 and wide < .09 and c[2] < lid.z - .035 and abs(c[0] - lid.x) < .02 and w[own][:, [column['Head'], column['Jaw']]].sum(1).mean() > .9: mouth |= own; print('PART inside the mouth', int(own.sum()), c.round(3))
                if mouth.any():
                    # And the skin behind the teeth and lips: only what other skin lies in front of, or the cheeks turn dark too
                    lo, hi = q[mouth].min(0), q[mouth].max(0); near = np.flatnonzero((np.abs(q[:, 0] - (lo[0] + hi[0]) / 2) < .034) & (q[:, 1] < hi[1] + .04) & (q[:, 2] > lo[2] - .004) & (q[:, 2] < hi[2] + .006) & ~mouth)
                    gap = q[near][:, None] - q[near][None]; mouth[near] = ((np.hypot(gap[..., 0], gap[..., 2]) < .004) & (gap[..., 1] > .006)).any(1)
                p['mouth'] = [bool(mouth[list(f.vertices)].all()) for f in mesh.polygons]
            if scan: faces[p.name] = (face, o.data.materials[0], FACES[layer['source']])
            long = [np.linalg.norm(rest[e.vertices[0]] - rest[e.vertices[1]]) for e in mesh.edges]; made.append((p, keep)); worst = max(worst, max(long))
    for part, olds in wear.items():
        m = painted(part, list(olds.values()), want['sizes'][part], want.get('snow'), want.get('shade', {}), grey=part == 'Head' and want.get('grey', False), palette=want.get('palette') if part in ('Body', 'Gear') else None, polish=want.get('polish'), who=want.get('head') or want.get('source'))
        for p, _ in made:
            if p.name.split('.')[0] == part: p.data.materials.append(m)
    for p, _ in made:
        if p.name in faces:
            face, theirs, crop = faces[p.name]; p.data.materials.append(painted('Face', [(theirs, None)], want['sizes']['Face'], False, want.get('shade', {}), crop, .55, want.get('grey', False), polish=want.get('polish'), who=want.get('head') or want.get('source'))); p.data.polygons.foreach_set('material_index', face.astype(np.int32))
            for i, m in enumerate(p.data.materials): spread(m, p.data, i, p.get('mouth'))
    for o in guests: bpy.data.objects.remove(o)
    def join(ratio, title):
        copies = []
        for p, keep in made:
            c = p.copy(); c.data = p.data.copy(); bpy.context.scene.collection.objects.link(c); bpy.ops.object.select_all(action='DESELECT'); c.select_set(True); bpy.context.view_layer.objects.active = c
            if keep * ratio < 1: d = c.modifiers.new('fewer', 'DECIMATE'); d.ratio = keep * ratio; bpy.ops.object.modifier_apply(modifier='fewer')
            copies.append(c)
        bpy.ops.object.select_all(action='DESELECT')
        for c in copies: c.select_set(True)
        bpy.context.view_layer.objects.active = copies[0]
        if len(copies) > 1: bpy.ops.object.join()
        o = copies[0]; o.name = o.data.name = title; o.modifiers.new('Armature', 'ARMATURE').object = arm; o.data.calc_loop_triangles(); return len(o.data.loop_triangles)
    count = [join(r, f'soldier_lod{i}') for i, r in enumerate((1, .4, .13))]
    for p, _ in made: bpy.data.objects.remove(p)
    print('BODY', name, count, 'longest edge', round(float(worst), 2), [m.name for m in bpy.data.objects['soldier_lod0'].data.materials]); bpy.ops.outliner.orphans_purge(do_recursive=True); bpy.ops.file.pack_all()
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, 'blend', f'characters_{name}.blend'), compress=True)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, f'characters_{name}.glb'), export_format='GLB', export_image_format='AUTO', export_tangents=True, export_yup=True)

for name in only or PEOPLE: build(name)
