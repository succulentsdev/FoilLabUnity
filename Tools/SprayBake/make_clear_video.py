"""Review clip clear_front.mp4: the cell composited over a dark teal background (sRGB 20,70,80). Clear pixels (NCM.B) are drawn as clear water
(mostly background through, plus fresnel sky and a small sun glint from the NCM normal); white pixels as the six-way-lit foam (same relight as hullroll/make_videos.py).
1080x1080, real speed (60 fps). Reads the three atlases from Assets/FoilLab/Resources. System python (numpy, PIL, imageio_ffmpeg).  python make_clear_video.py spray|hull"""
import os, subprocess, sys, numpy as np
from PIL import Image
import imageio_ffmpeg
KIND = sys.argv[1]
OUT, PREFIX, DUR, LOOPS = {"spray": (r"D:\FoilLabSprayBake", "FoilLabSprayClumps", 0.77 * 64 / 63, 4), "hull": (r"D:\FoilLabHullRollBake", "FoilLabHullRoll", 1.28, 4)}[KIND]
RES = r"C:\Users\Grant\Desktop\FoilLabUnity\FoilLab-hdrp\Assets\FoilLab\Resources"
NFR, CELL, H, FPS = 64, 256, 1080, 60
ld = lambda s: np.asarray(Image.open(f"{RES}/{PREFIX}_{s}.png").convert("RGBA"), np.float32) / 255
A1, A2, A3 = ld("RLT"), ld("BBF"), ld("NCM")
def cell(f):
    f = f % NFR if KIND == "hull" else min(f, NFR - 1)
    r, c = divmod(f, 8); s = (slice(r * CELL, (r + 1) * CELL), slice(c * CELL, (c + 1) * CELL))
    return np.concatenate([A1[s], A2[s], A3[s]], -1)
bg = (np.array([20, 70, 80], np.float32) / 255) ** 2.2
LT = np.array([-0.45, 0.55, 0.70], np.float32); LT /= np.linalg.norm(LT)       # toward the light (screen x, up, toward camera)
def foam(px):
    L = LT; w = L * L
    R, G, B, a, Bo, Ba, Fr, th = [px[..., i] for i in range(8)]
    lit = w[0] * (R if L[0] > 0 else G) + w[1] * (B if L[1] > 0 else Bo) + w[2] * (Fr if L[2] > 0 else Ba)
    amb = 0.2 * (R + G) + 0.4 * B + 0.1 * Bo + 0.1 * Fr
    alb = np.array([0.96, 0.98, 1.0]) * (1 - np.clip(th * 0.5, 0, 1))[..., None] + np.array([0.78, 0.90, 0.98]) * np.clip(th * 0.5, 0, 1)[..., None]
    return np.clip(alb * (lit[..., None] * 1.25 + amb[..., None] * np.array([0.30, 0.38, 0.46])), 0, 1)
SKY = np.array([0.50, 0.68, 0.85], np.float32); SUN = np.array([1.0, 0.95, 0.85], np.float32)
def clear(n3):
    nz = n3[..., 2]
    F = 0.04 + 0.96 * (1 - nz) ** 4
    hv = LT + np.array([0, 0, 1.0], np.float32); hv /= np.linalg.norm(hv)
    g = np.clip((n3 * hv).sum(-1), 0, 1) ** 260 * 2.5
    return bg * 0.92 + SKY * F[..., None] * 0.85 + SUN * g[..., None]
def up(x): return np.asarray(Image.fromarray(np.ascontiguousarray(x, np.float32)).resize((H, H), Image.BICUBIC))
def frame(px):
    U = np.stack([up(px[..., k]) for k in range(12)], -1)
    a = np.clip(U[..., 3], 0, 1)
    c = np.clip(U[..., 10], 0, 1)
    n = np.stack([U[..., 8] * 2 - 1, U[..., 9] * 2 - 1, np.zeros_like(a)], -1)
    n[..., 2] = np.sqrt(np.clip(1 - n[..., 0] ** 2 - n[..., 1] ** 2, 0, 1))
    n /= np.linalg.norm(n, axis=-1, keepdims=True) + 1e-6
    fc = foam(U[..., :8])
    wc = (a * c)[..., None]; wf = (a * (1 - c))[..., None]
    lin = bg * (1 - wc - wf) + clear(n) * wc + fc * wf
    return (np.clip(lin, 0, 1) ** (1 / 2.2) * 255 + 0.5).astype(np.uint8)
os.makedirs(os.path.join(OUT, "deliver"), exist_ok=True)
path = os.path.join(OUT, "deliver", "clear_front.mp4")
p = subprocess.Popen([imageio_ffmpeg.get_ffmpeg_exe(), "-y", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", f"{H}x{H}", "-r", str(FPS), "-i", "-",
                      "-c:v", "libx264", "-pix_fmt", "yuv420p", "-crf", "16", path], stdin=subprocess.PIPE, stderr=subprocess.DEVNULL)
n = int(round(LOOPS * DUR * FPS))
for i in range(n):
    ph = (i / FPS) % DUR / DUR * NFR if KIND == "hull" else ((i / FPS) % DUR) / DUR * NFR
    f0 = int(np.floor(ph)); fr = ph - f0
    px = cell(f0) * (1 - fr) + cell(f0 + 1) * fr
    p.stdin.write(frame(px).tobytes())
p.stdin.close(); p.wait(); print("wrote", path, n, "frames")
if os.environ.get("STILL"):
    ph = float(os.environ["STILL"]); f0 = int(ph); Image.fromarray(frame(cell(f0))).save(os.path.join(OUT, "deliver", f"clear_still_{f0}.png"))
