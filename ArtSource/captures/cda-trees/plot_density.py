"""Top-down tree density, CDA: before (Astra scatter only) vs after (scatter + web-bake forest outside the scatter coverage mask).
Reproduces CdaAstra.CoversTrees (50 m cells; own>=2 or own>=1 and 3x3 sum>=6) and CdaBakeFilter's rule. Run from the project root."""
import sys, struct, os; sys.path.insert(0, os.path.dirname(__file__))
import numpy as np, bake_reader as br
import matplotlib; matplotlib.use('Agg'); import matplotlib.pyplot as plt
b = open('Assets/StreamingAssets/landmarks/cda-astra/cda-astra-scatter.bytes', 'rb').read(); n = struct.unpack('<i', b[8:12])[0]
a = np.frombuffer(b[12:12+n*20], dtype=np.dtype([('x','<f4'),('z','<f4'),('h','<f4'),('r','<f4'),('v','<u4')])); sx, sz = a['x'], a['z']
CC = 50.0; x0 = sx.min()-2*CC; z0 = sz.min()-2*CC; W = int(np.ceil((sx.max()-x0)/CC))+3; H = int(np.ceil((sz.max()-z0)/CC))+3
cnt = np.zeros((H, W), int); np.add.at(cnt, (((sz-z0)/CC).astype(int), ((sx-x0)/CC).astype(int)), 1)
s3 = sum(np.roll(np.roll(cnt, dj, 0), di, 1) for dj in (-1,0,1) for di in (-1,0,1)); cov = (cnt >= 2) | ((cnt >= 1) & (s3 >= 6))
def covered(p):
    i = np.floor((p[:,0]-x0)/CC).astype(int); j = np.floor((p[:,1]-z0)/CC).astype(int); ok = (i>=0)&(j>=0)&(i<W)&(j<H); r = np.zeros(len(p), bool); r[ok] = cov[j[ok], i[ok]]; return r
T = br.trees('Assets/FoilLab/Data/Baked/terrain/terrain-high.bytes'); L = br.trees('Assets/FoilLab/Data/Baked/landmarks/landmarks-high.bytes')
bake = np.vstack([xz for nm, xz, y, s in T + L if 'shrubs' not in nm]); keep = bake[~covered(bake)]
print('scatter', n, 'bake total', len(bake), 'bake kept outside coverage', len(keep), 'removed (inside coverage)', len(bake)-len(keep))
# doubling check: kept bake trees inside covered cells must be zero by construction; nearest-scatter distance for kept trees
from scipy.spatial import cKDTree
d, _ = cKDTree(np.c_[sx, sz]).query(keep, k=1); print('kept bake trees within 10 m of a scatter tree:', int((d < 10).sum()), 'within 25 m:', int((d < 25).sum()))
final = np.vstack([np.c_[sx, sz], keep])
ed = [np.arange(-4500, 4500, 100), np.arange(-3000, 3400, 100)]
fig, ax = plt.subplots(1, 3, figsize=(27, 8))
for k, (pts, t) in enumerate([(np.c_[sx, sz], 'BEFORE: Astra scatter only (%d trees)' % n), (bake, 'old web-bake forest (%d)' % len(bake)), (final, 'AFTER: scatter + bake outside coverage (%d)' % len(final))]):
    h = ax[k].hist2d(pts[:,0], pts[:,1], bins=ed, cmap='YlGn', vmin=0, vmax=60); ax[k].set_title(t); ax[k].set_aspect('equal'); ax[k].invert_yaxis()
    if k == 2: ax[k].contour(np.arange(x0, x0+W*CC, CC)+CC/2, np.arange(z0, z0+H*CC, CC)+CC/2, cov.astype(float), levels=[0.5], colors='r', linewidths=.6)
fig.suptitle('CDA tree density per 1 ha (web-frame metres, +z down). Red = scatter coverage seam'); plt.tight_layout(); plt.savefig('ArtSource/captures/cda-trees/density_before_after.png', dpi=60)
