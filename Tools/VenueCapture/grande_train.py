"""Frozen proxy patch test. Compare direct photo projection, gsplat and its orthographic bake."""

import json
import sys
import time
from pathlib import Path

import gsplat
import numpy as np
import torch
import torch.nn.functional as F
from PIL import Image

torch.manual_seed(42)
p = Path(sys.argv[1])
out = p / sys.argv[2]
out.mkdir(exist_ok=False)
d = np.load(p / "cameras.npz")
depth = float((p / "depth.txt").read_text())
device = "cuda"


def gpu(v):
    return torch.as_tensor(v, dtype=torch.float32, device=device)


V = gpu(d["views"])
K = gpu(d["K"])
I = gpu(d["rgb"]) / 255.0
N, H, W, _ = I.shape
assert N == 30
# Local sampling coordinates in ENU, camera looks east. Positive y (north) is screen left.
# Restrict to the central west-facing panel, above the foreground roof.
top, bottom = 25.0, -14.0
h, w = 117, 36


def grid(rows, cols):
    y, x = torch.meshgrid(
        torch.arange(rows, device=device) + 0.5,
        torch.arange(cols, device=device) + 0.5,
        indexing="ij",
    )
    return x, y


u, v = grid(h, w)
base = torch.stack([torch.full_like(u, depth), 6 - u / 3, top - v / 3], -1).reshape(
    -1, 3
)


def project(xyz):
    q = (K[:27] @ V[:27, :3]) @ F.pad(xyz, (0, 1), value=1).T
    uv = (q[:, :2] / q[:, 2:]).transpose(1, 2)
    norm = 2 * uv / gpu([W, H]) - 1
    return F.grid_sample(
        I[:27].permute(0, 3, 1, 2), norm.reshape(27, h, w, 2), align_corners=False
    ).permute(0, 2, 3, 1)


def linear(x):
    return torch.where(x <= 0.04045, x / 12.92, ((x + 0.055) / 1.055) ** 2.4)


def srgb(x):
    return torch.where(
        x <= 0.0031308, x * 12.92, 1.055 * x.clamp_min(0) ** (1 / 2.4) - 0.055
    )


def direct_surface(pts):
    samples = linear(project(pts))
    center = samples.median(0).values
    valid = ((samples - center).abs().mean(-1, keepdim=True) < 0.035).float()
    return srgb((samples * valid).sum(0) / valid.sum(0).clamp_min(1))


direct = direct_surface(base)
# Ray-plane intersections supply the exact evaluation mask and source UVs.
xx, yy = grid(H, W)
rays = (
    torch.stack((xx, yy, torch.ones_like(xx)), -1).reshape(-1, 3)
    @ torch.linalg.inv(K).transpose(1, 2)
    @ V[:, :3, :3]
)
eye = -V[:, :3, :3].transpose(1, 2) @ V[:, :3, 3:]
eye = eye.transpose(1, 2)
pos = eye + rays * ((depth - eye[:, :, 0:1]) / rays[:, :, 0:1])
uv = torch.stack([-pos[:, :, 1] / 6, 2 * (top - pos[:, :, 2]) / 39 - 1], -1).reshape(
    N, H, W, 2
)
mask = (uv.abs() < gpu([0.88, 0.96])).all(-1)
assert mask.flatten(1).sum(1).min() > 1700


def bake_views(tex):
    return F.grid_sample(
        tex.permute(2, 0, 1).expand(N, -1, -1, -1), uv, align_corners=False
    ).permute(0, 2, 3, 1)


def save(img, name):
    Image.fromarray((img.clamp(0, 1) * 255).round().byte().cpu().numpy()).save(
        out / name
    )


save(direct, "direct.png")
# Separate optimization from the direct texture. Initialize color from patch mean only.
mean = I[:27][mask[:27]].mean(0)
logits = torch.nn.Parameter(mean.expand(len(base), 3).clone().logit())
delta = torch.nn.Parameter(torch.zeros_like(base))
logscale = torch.nn.Parameter(gpu([0.09, 0.23, 0.23]).log().repeat(len(base), 1))
quat = gpu([1, 0, 0, 0]).repeat(len(base), 1)
opacity = torch.full((len(base),), 0.87, device=device)


def params():
    return (
        base + delta.tanh() * gpu([0.18, 0.1, 0.1]),
        quat,
        logscale.exp().clamp(0.075, 0.45),
        opacity,
        logits.sigmoid(),
    )


def render(v, k, width=W, height=H, model="pinhole"):
    return gsplat.rasterization(
        *params(),
        v,
        k,
        width,
        height,
        packed=False,
        camera_model=model,
        render_mode="RGB+ED",
    )[:2]


opt = torch.optim.Adam(
    [dict(params=[logits], lr=0.05), dict(params=[delta, logscale], lr=0.004)]
)
torch.cuda.reset_peak_memory_stats()
start = time.perf_counter()
losses = []
for step in range(480):
    ids = torch.randint(0, 27, (3,), device=device)
    opt.zero_grad(set_to_none=True)
    rendered, alpha = render(V[ids], K[ids])
    m = mask[ids]
    loss = (
        F.smooth_l1_loss(rendered[..., :3][m], I[ids][m], beta=0.03)
        + 0.08 * (1 - alpha[m]).mean()
        + 0.001 * delta.square().mean()
    )
    loss.backward()
    opt.step()
    if step % 80 == 0 or step == 479:
        losses.append([step, loss.item()])
with torch.no_grad():
    test, alpha = render(V[27:], K[27:])
    # Ortho export. Positive view Z is east. Use the exact panel texel centers.
    B = gpu(
        [
            [0, -1, 0, 0],
            [0, 0, -1, (top + bottom) / 2],
            [1, 0, 0, 10 - depth],
            [0, 0, 0, 1],
        ]
    )[None]
    C = gpu([[3, 0, w / 2], [0, 3, h / 2], [0, 0, 1]])[None]
    ortho, cov = render(B, C, w, h, "ortho")
    baked = (ortho[0, :, :, :3] / cov[0].clamp_min(0.05)).clamp(0, 1)
    baked = torch.where(cov[0] > 0.8, baked, direct)
    save(baked, "gaussian.png")
    save(cov[0, :, :, 0], "coverage.png")
    save(test[1, :, :, :3], "test_rgb.png")
    save(alpha[1, :, :, 0], "test_alpha.png")
    save(test[1, :, :, 3] / 1000, "test_depth.png")
    torch.save(
        dict(
            zip(
                ["means", "quats_wxyz", "scales", "opacity", "rgb"],
                [v.cpu() for v in params()],
            )
        ),
        out / "panel.pt",
    )
    metrics = dict(
        steps=480,
        seed=42,
        train_views=27,
        test_views=3,
        gaussians=len(base),
        sampling_offset=depth,
        loss=losses,
        mask_px=mask[27:].sum((1, 2)).tolist(),
        gpu=torch.cuda.get_device_name(),
        seconds=time.perf_counter() - start,
        peak_allocated_MiB=torch.cuda.max_memory_allocated() / 2**20,
        bake_fallback_fraction=float((cov <= 0.8).float().mean()),
    )
    methods = {
        "flat": mean.expand_as(I[27:]),
        "direct": bake_views(direct)[27:],
        "splat": test[..., :3],
        "baked": bake_views(baked)[27:],
    }
    M = mask[27:]
    for name, pred in methods.items():
        err = (pred - I[27:]).square().mean(-1)
        metrics[name] = (-10 * ((err * M).sum((1, 2)) / M.sum((1, 2))).log10()).tolist()
        metrics[name + "_psnr_db"] = float(-10 * err[M].mean().log10())
        assert torch.isfinite(pred).all()
    print(metrics)
    (out / "metrics.json").write_text(json.dumps(metrics, indent=2))
    # A local test quad at the original OSM location, no vertical or depth stretch.
    for name in ["direct", "gaussian"]:
        (out / (name + ".mtl")).write_text(
            "newmtl West\nKd 1 1 1\nmap_Kd " + name + ".png\n"
        )
        (out / (name + ".obj")).write_text(
            "mtllib "
            + name
            + ".mtl\n# Local ENU m. Add [1053,930.5,73] for approximate venue ENU.\no GrandeSouthPanel\nv 0 6 -14\nv 0 -6 -14\nv 0 -6 25\nv 0 6 25\nvt 0 0\nvt 1 0\nvt 1 1\nvt 0 1\nusemtl West\nf 1/1 2/2 3/3 4/4\n"
        )
