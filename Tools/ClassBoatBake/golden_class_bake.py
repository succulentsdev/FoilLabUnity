# Golden/ClassBake-<id>.txt writer, in the format TerrainParityTests.Check reads
import sys, gzip, struct, json
def fnv(b):
    h = 0x811c9dc5
    for x in b: h = ((h ^ x) * 16777619) & 0xffffffff
    return h
def golden(path, id):
    raw = gzip.decompress(open(path, 'rb').read()); o = [0]
    def rd(f):
        v = struct.unpack_from('<' + f, raw, o[0]); o[0] += struct.calcsize('<' + f); return v if len(v) > 1 else v[0]
    def s(): n = rd('H'); v = raw[o[0]:o[0] + n].decode(); o[0] += n; return v
    def take(n): v = raw[o[0]:o[0] + n]; o[0] += n; return v
    SZ = {0: 4, 1: 1, 2: 2, 3: 4, 4: 1, 5: 2, 6: 4}
    assert take(4) == b'FLTB'; ver = rd('I'); q = s(); nm = rd('I'); lines = []
    for _ in range(nm):
        name = s(); kind = rd('B'); rd('I'); rd('i'); take(64); rd('H'); na = rd('B'); parts = []
        for _ in range(na):
            an = s(); t = rd('B'); isz = rd('B'); rd('B'); rd('B'); cnt = rd('I'); d = take(cnt * isz * SZ[t])
            parts.append(f'{an}:{t}:{isz}:{cnt}:{fnv(d)}')
        it = rd('B'); ni = rd('I')
        if it in (2, 3): ix = take(ni * SZ[it]); ixs = f'index:{ni}:{fnv(ix)}'
        else: ixs = f'index:0:0'
        ng = rd('I'); take(12 * ng)
        inst = ''
        if kind == 1:
            ic = rd('I'); m = take(64 * ic); hc = rd('B'); c = take(12 * ic) if hc else b''
            inst = f' | inst:{ic}:{fnv(m)}:{fnv(c) if hc else 0}'
        ex = s() if ver >= 2 else ''
        lines.append(f'{name} {kind} | {" ".join(parts)} | {ixs}{inst} | {ex}')
    mats = ['material ' + s() for _ in range(rd('H'))]
    texs = []
    if ver >= 2:
        for _ in range(rd('H')):
            n = s(); w = rd('H'); h = rd('H'); c = rd('B'); rd('B'); rd('B'); rd('B'); d = take(w * h * c)
            texs.append(f'texture {n} {w}x{h}x{c} {fnv(d)}')
        root = 'root ' + s()
    assert o[0] == len(raw) and q == id, (o[0], len(raw), q)
    head = [f'# class-{id}: classBoats.js model bake, {nm} meshes. name kind | attr:type:itemSize:count:fnv ... | index:count:fnv | inst:count:fnvM:fnvC',
            f'# total bytes {len(raw)} fnv {fnv(raw)}']
    return '\n'.join(head + lines + mats + texs + ([root] if ver >= 2 else [])) + '\n'
if __name__ == '__main__':
    sys.stdout.write(golden(sys.argv[1], sys.argv[2]))
