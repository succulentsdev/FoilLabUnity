# shrink_glb_textures.py: downscales a .glb's embedded images whose longer side is over MAX (default 2048) to fit it, keeps their
# format (JPEG q92 / PNG), and rewrites the binary chunk with every bufferView repacked (4-byte aligned). Accessors are relative
# to their views, so geometry is untouched. glTFast uploads these as uncompressed RGB(A) with a CPU copy, so a 4096 image costs
# ~112 MB in the game and a 2048 one ~28 MB.
#   python shrink_glb_textures.py in.glb [out.glb] [--max 2048]      (out defaults to overwriting in)
import io, json, struct, sys
from PIL import Image

args = [a for a in sys.argv[1:] if not a.startswith('--')]
MAX = int(sys.argv[sys.argv.index('--max') + 1]) if '--max' in sys.argv else 2048
if '--max' in sys.argv: args.remove(str(MAX))
src = args[0]; dst = args[1] if len(args) > 1 else src

d = open(src, 'rb').read()
assert d[:4] == b'glTF', 'not a glb'
jl = struct.unpack_from('<I', d, 12)[0]; j = json.loads(d[20:20 + jl])
binoff = 20 + jl + 8
assert len(j['buffers']) == 1, 'one buffer expected'

views = j['bufferViews']
data = [d[binoff + v.get('byteOffset', 0): binoff + v.get('byteOffset', 0) + v['byteLength']] for v in views]

for im in j.get('images', []):
    vi = im['bufferView']; img = Image.open(io.BytesIO(data[vi])); w, h = img.size
    if max(w, h) <= MAX: continue
    s = MAX / max(w, h); nw, nh = max(1, round(w * s)), max(1, round(h * s))
    out = io.BytesIO()
    if im.get('mimeType') == 'image/png': img.resize((nw, nh), Image.LANCZOS).save(out, 'PNG', optimize=True)
    else: img.convert('RGB').resize((nw, nh), Image.LANCZOS).save(out, 'JPEG', quality=92, optimize=True)
    print(f"{im.get('name')}: {w}x{h} -> {nw}x{nh}, {len(data[vi]) / 1e6:.1f} -> {len(out.getvalue()) / 1e6:.1f} MB")
    data[vi] = out.getvalue()

blob = bytearray()
for v, b in zip(views, data):
    while len(blob) % 4: blob.append(0)
    v['byteOffset'] = len(blob); v['byteLength'] = len(b); blob += b
while len(blob) % 4: blob.append(0)
j['buffers'][0]['byteLength'] = len(blob)

js = json.dumps(j, separators=(',', ':')).encode()
while len(js) % 4: js += b' '
total = 12 + 8 + len(js) + 8 + len(blob)
with open(dst, 'wb') as f:
    f.write(struct.pack('<4sII', b'glTF', 2, total))
    f.write(struct.pack('<I4s', len(js), b'JSON')); f.write(js)
    f.write(struct.pack('<I4s', len(blob), b'BIN\x00')); f.write(blob)
print(f'{src} -> {dst}: {len(d) / 1e6:.1f} -> {total / 1e6:.1f} MB')
