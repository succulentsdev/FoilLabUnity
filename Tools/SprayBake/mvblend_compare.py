"""Review media: mvblend_compare.mp4 (left plain crossfade, right flow-warped blend, front light over sRGB (20,70,80), 1080 px panels, 60 fps, real speed
at the in-game playback rate: spray 40 frames over 1.0 s x4 bursts; hull roll 64 frames over 1.28 s x4 loops), mvblend_compare_slow.mp4 (same at 0.25x, 1 cycle),
and fullres_crop.png (old 2048 vs new 4096 cell, 1:1 and magnified).  Venv python (numpy PIL cv2 imageio_ffmpeg).   python mvblend_compare.py spray|hull"""
import os, subprocess, sys, numpy as np, cv2
from PIL import Image, ImageDraw
import imageio_ffmpeg
KIND = sys.argv[1]
OUT, PREFIX, NPLAY, DUR, WRAP = {"spray": (r"D:\FoilLabSprayBake", "FoilLabSprayClumps", 40, 1.0, False), "hull": (r"D:\FoilLabHullRollBake", "FoilLabHullRoll", 64, 1.28, True)}[KIND]
RES = r"C:\Users\Grant\Desktop\FoilLabUnity\FoilLab-hdrp\Assets\FoilLab\Resources"
CELL, H, FPS, RNG = 512, 1080, 60, 0.125
ld = lambda p, s: np.asarray(Image.open(p.format(s)).convert("RGBA"))
RLT, BBF, MV = (ld(f"{RES}/{PREFIX}_{{}}.png", s) for s in ("RLT", "BBF", "MV"))
def sl(f): r, c = divmod(f, 8); return (slice(r * CELL, (r + 1) * CELL), slice(c * CELL, (c + 1) * CELL))
ALB = np.array([0.96, 0.98, 1.0], np.float32)
def premult(f):
    s = sl(f); a = RLT[s][..., 3].astype(np.float32) / 255; lit = BBF[s][..., 2].astype(np.float32) / 255
    col = np.clip(lit[..., None] * 1.25 * ALB, 0, 1)
    return np.concatenate([col * a[..., None], a[..., None]], -1)
def flow(f):   # px, x right, y down (decoded from the atlas)
    s = sl(f); e = MV[s][..., :2].astype(np.float32) / 255
    d = (e - 0.5) * 2 * RNG
    return np.stack([d[..., 0] * CELL, -d[..., 1] * CELL], -1)
P = [premult(f) for f in range(64)]; F = [flow(f) for f in range(64)]
X, Y = np.meshgrid(np.arange(CELL, dtype=np.float32), np.arange(CELL, dtype=np.float32))
wb = lambda img, fl: cv2.remap(img, X - fl[..., 0], Y - fl[..., 1], cv2.INTER_LINEAR, borderMode=cv2.BORDER_CONSTANT)
bg = (np.array([20, 70, 80], np.float32) / 255) ** 2.2
def show(px):
    U = cv2.resize(px, (H, H), interpolation=cv2.INTER_CUBIC)
    a = np.clip(U[..., 3:], 0, 1)
    lin = np.clip(U[..., :3], 0, 1) + bg * (1 - a)
    return (np.clip(lin, 0, 1) ** (1 / 2.2) * 255 + 0.5).astype(np.uint8)
def both(ph):
    f0 = int(np.floor(ph)); fr = ph - f0; n = (f0 + 1) % 64
    if not WRAP and f0 + 1 > 63: n = f0
    cf = P[f0] * (1 - fr) + P[n] * fr
    fl = F[f0]
    fw = wb(P[f0], fl * fr) * (1 - fr) + wb(P[n], -fl * (1 - fr)) * fr
    return show(cf), show(fw)
def label(img, t):
    im = Image.fromarray(img); ImageDraw.Draw(im).text((16, 12), t, fill=(255, 255, 255)); return np.asarray(im)
def video(path, speed, cycles):
    p = subprocess.Popen([imageio_ffmpeg.get_ffmpeg_exe(), "-y", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", f"{2*H}x{H}", "-r", str(FPS), "-i", "-",
                          "-c:v", "libx264", "-pix_fmt", "yuv420p", "-crf", "16", path], stdin=subprocess.PIPE, stderr=subprocess.DEVNULL)
    n = int(round(cycles * DUR * FPS / speed))
    for i in range(n):
        ph = ((i / FPS) * speed % DUR) / DUR * NPLAY
        l, r = both(ph)
        p.stdin.write(np.concatenate([label(l, "plain crossfade"), label(r, "flow-warped blend")], 1).tobytes())
    p.stdin.close(); p.wait(); print("wrote", path, n)
dl = f"{OUT}/deliver"; os.makedirs(dl, exist_ok=True)
video(f"{dl}/mvblend_compare.mp4", 1.0, 4)
video(f"{dl}/mvblend_compare_slow.mp4", 0.25, 1)

# fullres crop: old 2048 (256 cell) vs new 4096 (512 cell), same frame, front-lit over bg
FR = 20
def cellimg(rlt, bbf, cs, f):
    r, c = divmod(f, 8); s = (slice(r * cs, (r + 1) * cs), slice(c * cs, (c + 1) * cs))
    a = rlt[s][..., 3:].astype(np.float32) / 255; lit = bbf[s][..., 2:3].astype(np.float32) / 255
    lin = np.clip(lit * 1.25 * ALB, 0, 1) * a + bg * (1 - a)
    return (np.clip(lin, 0, 1) ** (1 / 2.2) * 255 + 0.5).astype(np.uint8)
bk = f"{OUT}/backup_2048/{PREFIX}"
ORLT, OBBF = ld(bk + "_{}.png", "RLT"), ld(bk + "_{}.png", "BBF")
old, new = cellimg(ORLT, OBBF, 256, FR), cellimg(RLT, BBF, 512, FR)
canvas = np.zeros((512 + 384 + 8, 256 + 512 + 8, 3), np.uint8); canvas[:] = 40
canvas[:256, :256] = old; canvas[:512, 264:] = new
# magnified: same physical region (centre-ish): old 96 px at 4x, new 192 px at 2x (nearest) -> 384 each
cy, cx = 90, 80
mo = old[cy:cy + 96, cx:cx + 96].repeat(4, 0).repeat(4, 1); mn = new[2 * cy:2 * cy + 192, 2 * cx:2 * cx + 192].repeat(2, 0).repeat(2, 1)
canvas[520:904, :384] = mo
canvas = np.concatenate([canvas, np.full((canvas.shape[0], 384 + 8 - 0, 3), 40, np.uint8)], 1) if False else canvas
wide = np.full((904, 768 + 392, 3), 40, np.uint8); wide[:, :canvas.shape[1]] = canvas
wide[520:904, 392:776] = mn
Image.fromarray(wide).save(f"{dl}/fullres_crop.png"); print("wrote crop")
