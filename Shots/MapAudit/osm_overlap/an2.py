import sys, math, pickle, struct, numpy as np
sys.path.insert(0, r"C:\Users\Grant\AppData\Local\Temp\claude\s\723582778679\scratchpad\skycompare")
import load
from load import *
def heroes2(path=None):
    path = path or P + r"\Assets\StreamingAssets\baked\landmarks\sandiego-heroes.bytes"
    d = open(path, "rb").read()
    p = 4; ver, n = struct.unpack_from("<IB", d, p); p += 5
    out = []
    for i in range(n):
        (nl,) = struct.unpack_from("<H", d, p); p += 2
        name = d[p:p + nl].decode(); p += nl
        lat, lon, hd, kx, ky, w = struct.unpack_from("<ddfffB", d, p); p += 29
        (ng,) = struct.unpack_from("<B", d, p); p += 1
        Vs, Is = [], []; off = 0
        for g in range(ng):
            (gl,) = struct.unpack_from("<H", d, p); p += 2
            p += gl
            (nv,) = struct.unpack_from("<I", d, p); p += 4
            V = np.frombuffer(d, "<f4", nv * 6, p).reshape(nv, 6).copy(); p += nv * 24
            (ni,) = struct.unpack_from("<I", d, p); p += 4
            I = np.frombuffer(d, "<u4", ni, p).astype(np.int64).reshape(-1, 3) + off; p += ni * 4
            Vs.append(V); Is.append(I); off += nv
        V = np.concatenate(Vs); I = np.concatenate(Is)
        e0, n0 = ll2enu(lat, lon); h = math.radians(hd)
        fx, fy = math.sin(h), math.cos(h); lx, ly = -math.cos(h), math.sin(h)
        E = e0 + V[:, 0]*fx + V[:, 1]*lx; N = n0 + V[:, 0]*fy + V[:, 1]*ly
        out.append(dict(name=name, lat=lat, lon=lon, hd=hd, kx=kx, ky=ky, water=w, e0=e0, n0=n0, f=(fx,fy), l=(lx,ly),
                        E=E, N=N, Z=V[:,2], idx=I, lx_=V[:,0], ly_=V[:,1]))
    return out
def inkeep(h, e, n, kx=None, ky=None):
    d0 = e - h['e0']; d1 = n - h['n0']
    a = d0*h['f'][0] + d1*h['f'][1]; b = d0*h['l'][0] + d1*h['l'][1]
    return (np.abs(a) < (h['kx'] if kx is None else kx)) & (np.abs(b) < (h['ky'] if ky is None else ky))
def anyin(hs, e, n):
    m = np.zeros(len(e), bool)
    for h in hs: m |= inkeep(h, e, n)
    return m
