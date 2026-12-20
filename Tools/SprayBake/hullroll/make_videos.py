"""Review clips from the final atlases: loop_front.mp4 and loop_sweep.mp4 (1080x1080, 30 fps, 4 loops, real speed).
System python (numpy, PIL, imageio_ffmpeg)."""
import os, subprocess, sys, numpy as np
from PIL import Image
import imageio_ffmpeg
RES = r"C:\Users\Grant\Desktop\FoilLabUnity\FoilLab-hdrp\Assets\FoilLab\Resources"
OUT = os.path.join(r"D:\FoilLabHullRollBake", "deliver")
DUR = 1.28; NFR = 64; CELL = 256; H = 1080; FPS = 30; LOOPS = 4
A1 = np.asarray(Image.open(f"{RES}/FoilLabHullRoll_RLT.png").convert("RGBA"), np.float32) / 255
A2 = np.asarray(Image.open(f"{RES}/FoilLabHullRoll_BBF.png").convert("RGBA"), np.float32) / 255
def cell(f):
    r, c = divmod(f % NFR, 8)
    return np.concatenate([A1[r*CELL:(r+1)*CELL, c*CELL:(c+1)*CELL], A2[r*CELL:(r+1)*CELL, c*CELL:(c+1)*CELL]], -1)
bg = np.array([20, 70, 80], np.float32) / 255
def relight(px, L):
    L = np.asarray(L, np.float32); L = L / np.linalg.norm(L); w = L * L
    R, G, B, a, Bo, Ba, Fr, th = [px[..., i] for i in range(8)]
    lit = w[0] * (R if L[0] > 0 else G) + w[1] * (B if L[1] > 0 else Bo) + w[2] * (Fr if L[2] > 0 else Ba)
    amb = 0.2 * (R + G) + 0.4 * B + 0.1 * Bo + 0.1 * Fr
    back = max(-L[2], 0.0)
    trans = Ba * back * back * 0.5 * (1 - 0.45 * th)
    alb = np.array([0.96, 0.98, 1.0]) * (1 - np.clip(th * 0.5, 0, 1))[..., None] + np.array([0.78, 0.90, 0.98]) * np.clip(th * 0.5, 0, 1)[..., None]
    col = alb * (lit[..., None] * 1.25 + amb[..., None] * np.array([0.30, 0.38, 0.46])) + trans[..., None] * np.array([0.88, 0.97, 1.0])
    return np.clip(col, 0, 1), a
def up(x): return np.asarray(Image.fromarray(x).resize((H, H), Image.LANCZOS))
def render(path, lightfn):
    ff = imageio_ffmpeg.get_ffmpeg_exe()
    p = subprocess.Popen([ff, "-y", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", f"{H}x{H}", "-r", str(FPS), "-i", "-",
                          "-c:v", "libx264", "-pix_fmt", "yuv420p", "-crf", "16", path], stdin=subprocess.PIPE, stderr=subprocess.DEVNULL)
    n = int(round(LOOPS * DUR * FPS))
    for i in range(n):
        ph = (i / FPS) / DUR * NFR
        f0 = int(np.floor(ph)); fr = ph - f0
        px = cell(f0) * (1 - fr) + cell(f0 + 1) * fr
        col, a = relight(px, lightfn(i / n))
        pm = np.concatenate([col * a[..., None], a[..., None]], -1)
        U = np.stack([up(pm[..., k].astype(np.float32)) for k in range(4)], -1)
        al = np.clip(U[..., 3:], 0, 1)
        rgb = np.clip(U[..., :3], 0, 1)                     # premultiplied linear
        lin = rgb + bg ** 2.2 * (1 - al)
        srgb = np.clip(lin, 0, 1) ** (1 / 2.2)
        p.stdin.write((srgb * 255 + 0.5).astype(np.uint8).tobytes())
    p.stdin.close(); p.wait(); print("wrote", path, n, "frames")
render(os.path.join(OUT, "loop_front.mp4"), lambda u: (-0.45, 0.55, 0.70))
def sweep(u):
    phi = 2 * np.pi * u
    return (0.8 * np.cos(phi), 0.8 * np.sin(phi) + 0.15, 0.62 * np.cos(0.5 * phi) + 0.05)
render(os.path.join(OUT, "loop_sweep.mp4"), sweep)
