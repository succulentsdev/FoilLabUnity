"""SYNTHETIC Gaussian-splat calibration asset + pure-numpy reference rasterizer.

Everything produced here is synthetic test data (not captured, not San Diego, not
rights-bearing). It exists so any splat renderer (UnityGaussianSplatting, a trainer's
viewer, our own bake tools) can be checked against known orientation, handedness,
scale, opacity, quaternion-order and SH interpretation.

Format: Inria 3DGS point_cloud.ply, binary_little_endian, all-float vertex props in the
Inria order: x y z nx ny nz f_dc_0..2 f_rest_0..M-1 opacity scale_0..2 rot_0..3.
  opacity   = logit (activate with sigmoid)
  scale_i   = log   (activate with exp)
  rot       = quaternion (w,x,y,z) = (rot_0,rot_1,rot_2,rot_3), normalised on use
  f_dc      = SH degree-0 coefficients, colour = 0.5 + C0*f_dc
  f_rest    = channel-major: f_rest[c*(K-1) + (k-1)] = coefficient k (1..K-1) of channel c

World frame of the asset: right-handed, Z up, metres-ish. Cameras use the COLMAP/OpenCV
convention (x right, y down, z forward), world-to-camera x_c = R X + t, camera centre -R^T t.
Pixel (i, j) has its centre at continuous coords (i + 0.5, j + 0.5); principal point is the
image centre.

Usage:
  python splat_calibration.py generate --out <dir> [--sh-degree 1] [--ply-comment]
  python splat_calibration.py render   --ply <file> --out <dir>
Outputs refuse to land under Assets/ or StreamingAssets/.
"""
from __future__ import annotations

import argparse
import json
import struct
import sys
import zlib
from dataclasses import dataclass
from pathlib import Path

import numpy as np

SYNTHETIC_NOTICE = "SYNTHETIC calibration asset: generated test data, not captured imagery or venue data."
C0 = 0.28209479177387814
C1 = 0.4886025119029199
C2 = (1.0925484305920792, -1.0925484305920792, 0.31539156525252005, -1.0925484305920792, 0.5462742152960396)
C3 = (-0.5900435899266435, 2.890611442640554, -0.4570457994644658, 0.3731763325901154,
      -0.4570457994644658, 1.445305721320277, -0.5900435899266435)
FORBIDDEN_DIRS = ("assets", "streamingassets")

# --------------------------------------------------------------------------- PLY


@dataclass
class Splats:
    """Raw (pre-activation) Inria attributes. sh has shape (N, K, 3), K=(degree+1)^2; sh[:,0]=f_dc."""
    xyz: np.ndarray        # (N,3)
    sh: np.ndarray         # (N,K,3)
    opacity_logit: np.ndarray  # (N,)
    log_scale: np.ndarray  # (N,3)
    rot_wxyz: np.ndarray   # (N,4) as stored (rot_0..rot_3)

    @property
    def n(self):
        return len(self.xyz)

    @property
    def degree(self):
        return int(round(np.sqrt(self.sh.shape[1]))) - 1


def check_output_dir(path) -> Path:
    p = Path(path).resolve()
    if any(part.lower() in FORBIDDEN_DIRS for part in p.parts):
        raise ValueError(f"refusing to write synthetic splat data under Assets/StreamingAssets: {p}")
    return p


def ply_property_names(degree: int):
    k = (degree + 1) ** 2
    return (["x", "y", "z", "nx", "ny", "nz"] + [f"f_dc_{i}" for i in range(3)]
            + [f"f_rest_{i}" for i in range(3 * (k - 1))]
            + ["opacity"] + [f"scale_{i}" for i in range(3)] + [f"rot_{i}" for i in range(4)])


def write_ply(path, s: Splats, comment: bool = False):
    path = Path(path)
    check_output_dir(path.parent)
    k = s.sh.shape[1]
    rest = s.sh[:, 1:, :].transpose(0, 2, 1).reshape(s.n, 3 * (k - 1))  # channel-major
    cols = [s.xyz, np.zeros((s.n, 3)), s.sh[:, 0, :], rest, s.opacity_logit[:, None], s.log_scale, s.rot_wxyz]
    data = np.concatenate(cols, axis=1).astype("<f4")
    names = ply_property_names(s.degree)
    assert data.shape[1] == len(names)
    head = ["ply", "format binary_little_endian 1.0"]
    if comment:
        head.append("comment " + SYNTHETIC_NOTICE)
    head += [f"element vertex {s.n}"] + [f"property float {n}" for n in names] + ["end_header"]
    path.write_bytes(("\n".join(head) + "\n").encode("ascii") + data.tobytes())


def read_ply(path) -> Splats:
    raw = Path(path).read_bytes()
    end = raw.index(b"end_header\n") + len(b"end_header\n")
    lines = raw[:end].decode("ascii").split("\n")
    if lines[0] != "ply" or "format binary_little_endian 1.0" not in lines:
        raise ValueError("not a binary_little_endian PLY")
    n, names = 0, []
    for ln in lines:
        if ln.startswith("element vertex"):
            n = int(ln.split()[2])
        elif ln.startswith("property"):
            t, name = ln.split()[1:3]
            if t != "float":
                raise ValueError(f"non-float property {name}")
            names.append(name)
    data = np.frombuffer(raw, dtype="<f4", count=n * len(names), offset=end).reshape(n, len(names))
    idx = {nm: i for i, nm in enumerate(names)}
    nrest = sum(1 for nm in names if nm.startswith("f_rest_"))
    if nrest not in (0, 9, 24, 45):
        raise ValueError(f"f_rest count {nrest} not in 0/9/24/45")
    k = nrest // 3 + 1
    col = lambda ns: data[:, [idx[x] for x in ns]].astype(np.float64)
    sh = np.zeros((n, k, 3))
    sh[:, 0, :] = col([f"f_dc_{i}" for i in range(3)])
    if nrest:
        sh[:, 1:, :] = col([f"f_rest_{i}" for i in range(nrest)]).reshape(n, 3, k - 1).transpose(0, 2, 1)
    return Splats(col(["x", "y", "z"]), sh, col(["opacity"])[:, 0], col([f"scale_{i}" for i in range(3)]),
                  col([f"rot_{i}" for i in range(4)]))

# --------------------------------------------------------------------------- scene


def quat_axis_angle(axis, deg):
    a = np.asarray(axis, float)
    a /= np.linalg.norm(a)
    h = np.radians(deg) / 2
    return np.array([np.cos(h), *(a * np.sin(h))])  # (w,x,y,z)


def logit(p):
    p = np.asarray(p, float)
    return np.log(p / (1 - p))


def build_scene(sh_degree: int = 1):
    """Return (Splats, landmarks dict name->world point). All attributes are stored pre-activation."""
    if not 0 <= sh_degree <= 3:
        raise ValueError("sh_degree must be 0..3")
    k = (sh_degree + 1) ** 2
    xyz, rgb, op, sc, q, shextra = [], [], [], [], [], []

    def add(p, color, opacity, scale, quat=(1, 0, 0, 0), sh=None):
        xyz.append(p); rgb.append(color); op.append(opacity)
        sc.append(scale if np.size(scale) == 3 else [scale] * 3)
        q.append(quat); shextra.append(sh)

    # axis arrows: different lengths (X 3.0, Y 2.0, Z 1.2); shaft along the splat's local x, rotated by quaternion
    arrows = [("x", (1, 0, 0), (0.9, 0.1, 0.1), 3.0, (1, 0, 0, 0)),
              ("y", (0, 1, 0), (0.1, 0.8, 0.1), 2.0, quat_axis_angle((0, 0, 1), 90)),
              ("z", (0, 0, 1), (0.15, 0.3, 0.95), 1.2, quat_axis_angle((0, 1, 0), -90))]
    landmarks = {}
    for name, d, c, length, qq in arrows:
        d = np.array(d, float)
        n_seg = int(length / 0.25)
        for i in range(n_seg):
            add(d * (i + 0.5) * length / n_seg, c, 0.95, (length / n_seg * 0.55, 0.035, 0.035), qq)
        add(d * (length + 0.12), c, 0.98, 0.11)  # round tip marks the +end
        landmarks[f"{name}_mid"] = tuple(d * length / 2)
        landmarks[f"{name}_tip"] = tuple(d * (length + 0.12))
    add((0, 0, 0), (0.95, 0.95, 0.95), 0.98, 0.09)
    landmarks["origin"] = (0.0, 0.0, 0.0)

    # L-shaped anisotropic cluster: two bars, rotated 30 deg about Z, orange long bar + magenta short bar
    base = np.array([-2.5, 1.5, 0.5])
    qz = quat_axis_angle((0, 0, 1), 30)
    rz = quat_to_rot(qz[None])[0]
    for i in range(5):  # long leg along local +x
        add(base + rz @ [0.28 * i, 0, 0], (1.0, 0.55, 0.05), 0.95, (0.22, 0.05, 0.05), qz)
    for i in range(1, 3):  # short leg along local +y
        add(base + rz @ [0, 0.28 * i, 0], (0.85, 0.1, 0.85), 0.95, (0.05, 0.22, 0.05), qz)
    landmarks["L_corner"] = tuple(base)
    landmarks["L_long_end"] = tuple(base + rz @ [1.12, 0, 0])
    landmarks["L_short_end"] = tuple(base + rz @ [0, 0.56, 0])

    # right-handed helix about +Z (1.5 turns), colour ramp yellow -> purple
    hc = np.array([2.0, 2.0, 0.0])
    for i in range(30):
        t = i / 29
        a = 2 * np.pi * 1.5 * t
        add(hc + [0.5 * np.cos(a), 0.5 * np.sin(a), 1.2 * t / 1.0 * 1.5], (1 - 0.6 * t, 0.9 - 0.7 * t, 0.1 + 0.8 * t), 0.95, 0.07)
    landmarks["helix_start"] = tuple(hc + [0.5, 0, 0])

    # opacity ramp (equal size, same colour)
    ops = [0.05, 0.25, 0.5, 0.75, 0.95]
    for i, o in enumerate(ops):
        add((-2 + i, 3.5, 3.2), (1, 1, 1), o, 0.35)
        landmarks[f"opacity_{o}"] = (-2.0 + i, 3.5, 3.2)

    # scale ramp (isotropic)
    for i, s in enumerate([0.05, 0.10, 0.15, 0.20]):
        add((-3.0 + 2 * i, -1.5, 2.0), (0.2, 0.8, 0.8), 0.95, s)
        landmarks[f"scale_{s}"] = (-3.0 + 2 * i, -1.5, 2.0)

    # directional (SH) marker: grey at SH0, degree-1 x-term: red seen from +X, cyan seen from -X
    if sh_degree >= 1:
        add((0, 4.5, 1.5), (0.5, 0.5, 0.5), 0.97, 0.4, sh={3: (1.0, -1.0, -1.0)})
        landmarks["sh_marker"] = (0.0, 4.5, 1.5)

    n = len(xyz)
    sh = np.zeros((n, k, 3))
    sh[:, 0, :] = (np.array(rgb) - 0.5) / C0
    for i, e in enumerate(shextra):
        if e:
            for kk, v in e.items():
                sh[i, kk, :] = v
    quats = np.array(q, float)
    quats /= np.linalg.norm(quats, axis=1, keepdims=True)
    return Splats(np.array(xyz, float), sh, logit(op), np.log(np.array(sc, float)), quats), landmarks

SH_ODD_IN_X = (3, 4, 7, 10, 13, 15)  # real-SH basis indices (Inria order) whose basis function is odd in x


def mirror_x(s: Splats) -> Splats:
    """Reflect the whole splat set across the YZ plane (x -> -x), the handedness flip needed to go
    between a right-handed 3DGS frame and a left-handed one (e.g. Unity) when no negative-scale
    object transform is used. Positions: x negated. Rotation: R' = M R M gives quaternion
    (w,x,y,z) -> (w,x,-y,-z). Scales unchanged. SH: coefficients of x-odd basis functions negate.
    Verified numerically by test_mirror_x_equals_mirrored_view."""
    q = s.rot_wxyz * [1, 1, -1, -1]
    sh = s.sh.copy()
    for k in SH_ODD_IN_X:
        if k < sh.shape[1]:
            sh[:, k] *= -1
    return Splats(s.xyz * [-1, 1, 1], sh, s.opacity_logit.copy(), s.log_scale.copy(), q)


# --------------------------------------------------------------------------- reference rasterizer


def quat_to_rot(q_wxyz):
    q = np.asarray(q_wxyz, float)
    q = q / np.linalg.norm(q, axis=1, keepdims=True)
    w, x, y, z = q.T
    r = np.empty((len(q), 3, 3))
    r[:, 0, 0] = 1 - 2 * (y * y + z * z); r[:, 0, 1] = 2 * (x * y - w * z); r[:, 0, 2] = 2 * (x * z + w * y)
    r[:, 1, 0] = 2 * (x * y + w * z); r[:, 1, 1] = 1 - 2 * (x * x + z * z); r[:, 1, 2] = 2 * (y * z - w * x)
    r[:, 2, 0] = 2 * (x * z - w * y); r[:, 2, 1] = 2 * (y * z + w * x); r[:, 2, 2] = 1 - 2 * (x * x + y * y)
    return r


@dataclass
class Camera:
    name: str
    R: np.ndarray   # world->camera rotation (rows: right, down, forward)
    t: np.ndarray
    fx: float
    fy: float
    width: int
    height: int

    @property
    def center(self):
        return -self.R.T @ self.t

    def project(self, p):
        """World point -> (u, v, depth) in continuous pixel coords (centre of pixel i is i+0.5)."""
        c = self.R @ np.asarray(p, float) + self.t
        return (self.fx * c[0] / c[2] + self.width / 2, self.fy * c[1] / c[2] + self.height / 2, c[2])


def look_at(name, eye, target, up=(0, 0, 1), fx=300.0, width=320, height=240) -> Camera:
    eye, target, up = (np.asarray(v, float) for v in (eye, target, up))
    f = target - eye
    f /= np.linalg.norm(f)
    right = np.cross(f, up)
    right /= np.linalg.norm(right)
    down = np.cross(f, right)
    R = np.stack([right, down, f])
    return Camera(name, R, -R @ eye, fx, fx, width, height)


def standard_cameras(width=320, height=240, fx=300.0):
    spec = [("front_from_-Y", (0, -9, 2), (0, 0, 1), (0, 0, 1)),
            ("back_from_+Y", (0, 9, 2), (0, 0, 1), (0, 0, 1)),
            ("side_from_+X", (9, 0, 2), (0, 0, 1), (0, 0, 1)),
            ("side_from_-X", (-9, 0, 2), (0, 0, 1), (0, 0, 1)),
            ("top_down", (0, 0, 10), (0, 0, 0), (0, 1, 0)),
            ("iso", (6, -7, 5), (0, 0, 0.8), (0, 0, 1))]
    return [look_at(n, e, t, u, fx, width, height) for n, e, t, u in spec]


def eval_sh(sh, dirs, degree):
    """Inria eval_sh: sh (N,K,3), dirs (N,3) unit view directions (splat position - camera centre)."""
    x, y, z = dirs.T[:, :, None]
    res = C0 * sh[:, 0]
    if degree >= 1:
        res = res - C1 * y * sh[:, 1] + C1 * z * sh[:, 2] - C1 * x * sh[:, 3]
    if degree >= 2:
        xx, yy, zz, xy, yz, xz = x * x, y * y, z * z, x * y, y * z, x * z
        res = (res + C2[0] * xy * sh[:, 4] + C2[1] * yz * sh[:, 5] + C2[2] * (2 * zz - xx - yy) * sh[:, 6]
               + C2[3] * xz * sh[:, 7] + C2[4] * (xx - yy) * sh[:, 8])
        if degree >= 3:
            res = (res + C3[0] * y * (3 * xx - yy) * sh[:, 9] + C3[1] * xy * z * sh[:, 10]
                   + C3[2] * y * (4 * zz - xx - yy) * sh[:, 11] + C3[3] * z * (2 * zz - 3 * xx - 3 * yy) * sh[:, 12]
                   + C3[4] * x * (4 * zz - xx - yy) * sh[:, 13] + C3[5] * z * (xx - yy) * sh[:, 14]
                   + C3[6] * x * (xx - 3 * yy) * sh[:, 15])
    return np.maximum(res + 0.5, 0.0)


def render(s: Splats, cam: Camera, bg=0.1, dilate=0.3, scale_is_log=True, opacity_is_logit=True,
           quat_order="wxyz", sh_degree=None, near=0.2):
    """Reference render -> (rgb float (H,W,3) in 0..1, accumulated alpha (H,W)).

    The interpretation switches exist to demonstrate what a *wrong* reading looks like:
    scale_is_log=False (treat stored value as linear), opacity_is_logit=False, quat_order="xyzw"
    (treat rot_0..3 as x,y,z,w). Defaults are the Inria-correct reading. dilate is the 0.3 px^2
    low-pass term added to the screen covariance by the original rasterizer (0 disables it).
    """
    deg = s.degree if sh_degree is None else min(sh_degree, s.degree)
    scale = np.exp(s.log_scale) if scale_is_log else s.log_scale
    opac = 1 / (1 + np.exp(-s.opacity_logit)) if opacity_is_logit else s.opacity_logit
    q = s.rot_wxyz if quat_order == "wxyz" else s.rot_wxyz[:, [3, 0, 1, 2]]  # xyzw misread
    rot = quat_to_rot(q)
    cov = rot @ (scale[:, :, None] ** 2 * np.eye(3)) @ rot.transpose(0, 2, 1)
    pc = s.xyz @ cam.R.T + cam.t
    d = s.xyz - cam.center
    d /= np.linalg.norm(d, axis=1, keepdims=True)
    col = eval_sh(s.sh, d, deg)
    H, W = cam.height, cam.width
    C = np.zeros((H, W, 3)); T = np.ones((H, W))
    for i in np.argsort(pc[:, 2]):
        x, y, z = pc[i]
        if z < near:
            continue
        J = np.array([[cam.fx / z, 0, -cam.fx * x / z ** 2], [0, cam.fy / z, -cam.fy * y / z ** 2]])
        A = J @ cam.R @ cov[i] @ cam.R.T @ J.T + dilate * np.eye(2)
        det = A[0, 0] * A[1, 1] - A[0, 1] ** 2
        if det <= 0:
            continue
        inv = np.array([[A[1, 1], -A[0, 1]], [-A[0, 1], A[0, 0]]]) / det
        u, v = cam.fx * x / z + W / 2, cam.fy * y / z + H / 2
        rad = 3 * np.sqrt(np.linalg.eigvalsh(A).max())
        x0, x1 = max(int(np.floor(u - rad)), 0), min(int(np.ceil(u + rad)), W)
        y0, y1 = max(int(np.floor(v - rad)), 0), min(int(np.ceil(v + rad)), H)
        if x0 >= x1 or y0 >= y1:
            continue
        px, py = np.meshgrid(np.arange(x0, x1) + 0.5 - u, np.arange(y0, y1) + 0.5 - v)
        power = -0.5 * (inv[0, 0] * px ** 2 + 2 * inv[0, 1] * px * py + inv[1, 1] * py ** 2)
        alpha = np.minimum(0.99, opac[i] * np.exp(power))
        alpha[(alpha < 1 / 255) | (power > 0)] = 0
        t = T[y0:y1, x0:x1]
        C[y0:y1, x0:x1] += (t * alpha)[:, :, None] * col[i]
        T[y0:y1, x0:x1] = t * (1 - alpha)
    return np.clip(C + T[:, :, None] * bg, 0, 1), 1 - T

# --------------------------------------------------------------------------- output


def _png_chunk(tag, body):
    return struct.pack(">I", len(body)) + tag + body + struct.pack(">I", zlib.crc32(tag + body) & 0xFFFFFFFF)


def write_png(path, rgb):
    a = (np.clip(rgb, 0, 1) * 255 + 0.5).astype(np.uint8)
    h, w, _ = a.shape
    raw = b"".join(b"\x00" + a[r].tobytes() for r in range(h))
    out = (b"\x89PNG\r\n\x1a\n" + _png_chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0))
           + _png_chunk(b"tEXt", b"Comment\x00" + SYNTHETIC_NOTICE.encode("latin-1"))
           + _png_chunk(b"IDAT", zlib.compress(raw)) + _png_chunk(b"IEND", b""))
    Path(path).write_bytes(out)


def read_png(path):
    b = Path(path).read_bytes()
    pos, idat, w = 8, b"", 0
    while pos < len(b):
        n, tag = struct.unpack(">I4s", b[pos:pos + 8])
        body = b[pos + 8:pos + 8 + n]
        if tag == b"IHDR":
            w, h = struct.unpack(">II", body[:8])
        elif tag == b"IDAT":
            idat += body
        pos += 12 + n
    raw = np.frombuffer(zlib.decompress(idat), np.uint8).reshape(h, 1 + w * 3)
    return raw[:, 1:].reshape(h, w, 3) / 255.0


def generate(out_dir, sh_degree=1, ply_comment=False, width=320, height=240):
    out = check_output_dir(out_dir)
    out.mkdir(parents=True, exist_ok=True)
    scene, landmarks = build_scene(sh_degree)
    ply = out / "SYNTHETIC_calibration.ply"
    write_ply(ply, scene, comment=ply_comment)
    cams = standard_cameras(width, height)
    info = {"synthetic": True, "notice": SYNTHETIC_NOTICE, "ply": ply.name, "splat_count": scene.n,
            "sh_degree": sh_degree, "world": "right-handed, Z up", "camera_convention": "OpenCV x right, y down, z forward; x_c = R X + t",
            "pixel_convention": "pixel centre = (i+0.5, j+0.5); principal point = image centre",
            "landmarks_world": landmarks, "cameras": []}
    for cam in cams:
        rgb, alpha = render(scene, cam)
        write_png(out / f"SYNTHETIC_{cam.name}.png", rgb)
        info["cameras"].append({"name": cam.name, "R": cam.R.tolist(), "t": cam.t.tolist(), "fx": cam.fx, "fy": cam.fy,
                                "width": cam.width, "height": cam.height,
                                "landmark_pixels": {k: [round(float(c), 2) for c in cam.project(p)] for k, p in landmarks.items()}})
    (out / "SYNTHETIC_calibration.json").write_text(json.dumps(info, indent=1))
    return ply


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    sub = ap.add_subparsers(dest="cmd", required=True)
    g = sub.add_parser("generate"); g.add_argument("--out", required=True)
    g.add_argument("--sh-degree", type=int, default=1, choices=range(4))
    g.add_argument("--ply-comment", action="store_true", help="add a SYNTHETIC comment line to the PLY header (unverified with upstream's header parser)")
    r = sub.add_parser("render"); r.add_argument("--ply", required=True); r.add_argument("--out", required=True)
    a = ap.parse_args(argv)
    if a.cmd == "generate":
        print(generate(a.out, a.sh_degree, a.ply_comment))
    else:
        out = check_output_dir(a.out); out.mkdir(parents=True, exist_ok=True)
        s = read_ply(a.ply)
        for cam in standard_cameras():
            write_png(out / f"SYNTHETIC_ref_{cam.name}.png", render(s, cam)[0])
    return 0


if __name__ == "__main__":
    sys.exit(main())
