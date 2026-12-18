"""Extra textures for seaport-north (system python): dark Spanish-colonial tile, sand stucco, cream precast with panel joints. Writes into ../seaport-village/textures (shared)."""
import numpy as np
from PIL import Image
from pathlib import Path
T = Path(__file__).parent.parent / "seaport-village" / "textures"
rng = np.random.default_rng(5)
im = np.array(Image.open(T / "tile_roof.png").convert("RGB"), float)
lum = im.mean(2, keepdims=True)
dark = np.concatenate([lum * 0.55 + 14, lum * 0.42 + 10, lum * 0.36 + 8], 2) * np.array([1.0, 1.0, 1.0])
Image.fromarray(np.clip(dark, 0, 255).astype(np.uint8)).save(T / "tile_dark.png")
Image.open(T / "tile_roof_n.png").save(T / "tile_dark_n.png")
S = 512
def up(c, amp):
    n = rng.normal(0, 1, (c, c)); u = np.kron(n, np.ones((S // c, S // c)))
    for _ in range(2): u = (u + np.roll(u, S // c // 2, 0) + np.roll(u, S // c // 2, 1) + np.roll(np.roll(u, S // c // 2, 0), S // c // 2, 1)) / 4
    return u * amp
base = np.array((226, 190, 148), float)
a = np.ones((S, S, 3)) * base + up(64, 3)[..., None] + up(8, 3.5)[..., None] + rng.normal(0, 2.5, (S, S, 1))
Image.fromarray(np.clip(a, 0, 255).astype(np.uint8)).save(T / "stucco_sand.png")
Image.open(T / "stucco_cream_n.png").save(T / "stucco_sand_n.png")
# precast: warm cream panels 2.4 x 2.4 m (tile 4.8 m => 2x2 panels), thin dark joints
p = np.ones((S, S, 3)) * np.array((218, 204, 176), float) + up(32, 3)[..., None] + up(4, 2.5)[..., None] + rng.normal(0, 2, (S, S, 1))
h = np.zeros((S, S))
for k in (0, S // 2):
    p[k:k + 3, :] *= 0.72; p[:, k:k + 3] *= 0.72; h[k:k + 3, :] = -1; h[:, k:k + 3] = -1
Image.fromarray(np.clip(p, 0, 255).astype(np.uint8)).save(T / "precast.png")
dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5 * 1.5; dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 0.5 * 1.5
n = np.dstack([-dx, dy, np.ones_like(h)]); n /= np.linalg.norm(n, axis=2, keepdims=True)
Image.fromarray(((n * 0.5 + 0.5) * 255).astype(np.uint8)).save(T / "precast_n.png")
print("ok")
