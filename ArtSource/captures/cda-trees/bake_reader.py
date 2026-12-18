"""Reads FLTB terrain/landmark bakes (TerrainBake.cs) and returns web-frame tree instance positions."""
import gzip, struct, numpy as np, io
ET = {0: ('f4', 4), 1: ('u1', 1), 2: ('<u2', 2), 3: ('<u4', 4), 4: ('i1', 1), 5: ('<i2', 2), 6: ('<i4', 4)}
def trees(path):
    b = gzip.open(path).read(); o = 0
    def u16():
        nonlocal o; v = struct.unpack_from('<H', b, o)[0]; o += 2; return v
    def u32():
        nonlocal o; v = struct.unpack_from('<I', b, o)[0]; o += 4; return v
    def u8():
        nonlocal o; v = b[o]; o += 1; return v
    def s():
        nonlocal o; n = u16(); v = b[o:o+n].decode(); o += n; return v
    assert b[:4] == b'FLTB'; o = 4; ver = u32(); s(); n = u32(); out = []
    for _ in range(n):
        name = s(); kind = u8(); flags = u32(); o += 4
        mat = np.frombuffer(b, '<f4', 16, o).reshape(4, 4).T; o += 64   # column-major
        o += 2; na = u8()
        for _ in range(na):
            s(); t = u8(); isz = u8(); o += 2; cnt = u32(); o += cnt * isz * ET[t][1]
        it = u8(); ni = u32()
        if it in (2, 3): o += ni * ET[it][1]
        ng = u32(); o += ng * 12; im = None
        if kind == 1:
            ic = u32(); im = np.frombuffer(b, '<f4', 16 * ic, o).reshape(ic, 16); o += 64 * ic
            if u8(): o += 12 * ic
        if ver >= 2:
            ln = u16(); o += ln
        if kind == 1 and im is not None and ('tree' in name.lower() or name in ('landmarks.pines', 'landmarks.firs', 'landmarks.decid', 'landmarks.shrubs')):
            p = im[:, 12:15]; w = p @ mat[:3, :3].T + mat[:3, 3]
            out.append((name, w[:, [0, 2]], w[:, 1], im[:, 5]))
    return out
