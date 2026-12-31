"""Rewrites the WebP pictures inside the exported models as JPEG, or PNG where they have see-through parts: the engine reads only those.
Also moves the painted vertex colours into the first slot, where Blender leaves a blank white layer.
What convert.py and people.py leave in `staged` goes to assets/models in one move, once it is finished.
At the end every gun gets its sockets back (`sockets.py`), which an export drops.
Run after convert.py, level.py or rifle.py: python native/art/textures.py"""
import glob, io, json, os, struct
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__))
for path in sorted(glob.glob(os.path.join(HERE, 'staged', '*.glb'))) + sorted(glob.glob(os.path.join(HERE, '..', 'assets', '*', '*.glb'))):
    staged = os.path.basename(os.path.dirname(path)) == 'staged'; home = os.path.join(HERE, '..', 'assets', 'models', os.path.basename(path)) if staged else path
    raw = open(path, 'rb').read(); size = struct.unpack_from('<I', raw, 12)[0]
    doc = json.loads(raw[20:20 + size]); blob = raw[28 + size:]
    images = doc.get('images', [])
    painted = [p['attributes'] for m in doc['meshes'] for p in m['primitives'] if 'COLOR_1' in p['attributes']]
    if not painted and not any(i['mimeType'] == 'image/webp' for i in images):
        if staged: os.replace(path, home)
        continue
    for a in painted: a['COLOR_0'] = a.pop('COLOR_1')
    views = doc['bufferViews']; data = [blob[v.get('byteOffset', 0):v.get('byteOffset', 0) + v['byteLength']] for v in views]
    for i in images:
        if i['mimeType'] != 'image/webp': continue
        picture = Image.open(io.BytesIO(data[i['bufferView']])); out = io.BytesIO()
        clear = 'A' in picture.getbands() and picture.getchannel('A').getextrema()[0] < 250
        if clear: picture.save(out, 'PNG')
        else: picture.convert('RGB').save(out, 'JPEG', quality=93, subsampling=0)
        i['mimeType'] = 'image/png' if clear else 'image/jpeg'; data[i['bufferView']] = out.getvalue()
    for t in doc.get('textures', []):
        webp = t.get('extensions', {}).pop('EXT_texture_webp', None)
        if webp: t['source'] = webp['source']
        if not t.get('extensions'): t.pop('extensions', None)
    for key in ('extensionsUsed', 'extensionsRequired'):
        doc[key] = [e for e in doc.get(key, []) if e != 'EXT_texture_webp']
        if not doc[key]: del doc[key]
    packed = bytearray()
    for v, d in zip(views, data):
        packed += b'\0' * (-len(packed) % 4); v['byteOffset'], v['byteLength'] = len(packed), len(d); packed += d
    packed += b'\0' * (-len(packed) % 4); doc['buffers'][0]['byteLength'] = len(packed)
    text = json.dumps(doc, separators=(',', ':')).encode(); text += b' ' * (-len(text) % 4)
    with open(home + '.new', 'wb') as f:
        f.write(struct.pack('<4sIIII', b'glTF', 2, 28 + len(text) + len(packed), len(text), 0x4E4F534A) + text + struct.pack('<II', len(packed), 0x004E4942) + packed)
    os.replace(home + '.new', home)
    if staged: os.remove(path)
    print(os.path.basename(path), len(raw) >> 10, '->', os.path.getsize(home) >> 10, 'KB')
import sockets; sockets.write()

def mend(path):
    """Blender leaves a few corners without a direction along the surface (a tangent of zero), and every triangle there turns black. Any direction across the normal will do."""
    raw = bytearray(open(path, 'rb').read()); size = struct.unpack_from('<I', raw, 12)[0]; doc = json.loads(raw[20:20 + size]); mended = 0
    where = lambda a, i, n: 28 + size + doc['bufferViews'][a['bufferView']].get('byteOffset', 0) + a.get('byteOffset', 0) + i * (doc['bufferViews'][a['bufferView']].get('byteStride') or n * 4)
    for p in (p['attributes'] for m in doc.get('meshes', []) for p in m['primitives'] if 'TANGENT' in p['attributes']):
        tangents, normals = doc['accessors'][p['TANGENT']], doc['accessors'][p['NORMAL']]
        for i in range(tangents['count']):
            at = where(tangents, i, 4); x, y, z = struct.unpack_from('<3f', raw, at)
            if x * x + y * y + z * z > .25: continue
            a, b, c = struct.unpack_from('<3f', raw, where(normals, i, 3)); x, y, z = (0, c, -b) if abs(a) < .7 else (-c, 0, a); d = (x * x + y * y + z * z) ** .5 or 1
            struct.pack_into('<3f', raw, at, x / d, y / d, z / d); mended += 1
    if mended: open(path, 'wb').write(raw); print(os.path.basename(path), mended, 'corners mended')
for path in glob.glob(os.path.join(HERE, '..', 'assets', 'models', '*.glb')): mend(path)
