"""Offline gsplat CUDA training check. No venue pixels or downloads."""

import json
import sys
import time
from pathlib import Path

import gsplat
import torch
from PIL import Image


def masked_mse(pred, target, mask):
    if not mask.any():
        raise ValueError("empty supervision")
    return (pred[mask] - target[mask]).square().mean()


def main(out):
    out.mkdir(parents=True, exist_ok=True)
    torch.manual_seed(42)
    device = "cuda"
    torch.cuda.reset_peak_memory_stats()
    start = time.perf_counter()

    def tensor(data):
        return torch.tensor(data, device=device, dtype=torch.float32)

    views = torch.eye(4, device=device).repeat(3, 1, 1)
    views[:, 0, 3] = tensor([-0.22, 0.22, 0])
    K = tensor([[190, 0, 96], [0, 190, 64], [0, 0, 1]]).repeat(3, 1, 1)
    centers = tensor([[-0.55, -0.25, 3], [0.36, -0.18, 3.8], [0.13, 0.47, 3.3]])
    scales = tensor([[0.24, 0.12, 0.07], [0.12, 0.31, 0.14], [0.37, 0.09, 0.12]])
    colors = tensor([[0.92, 0.24, 0.07], [0.08, 0.75, 0.39], [0.18, 0.32, 0.94]])
    quats = tensor([[1, 0, 0, 0], [0.96, 0, 0, 0.28], [1, 0, 0, 0]])
    alpha = tensor([0.93, 0.85, 0.89])

    def render(args, idx):
        return gsplat.rasterization(
            *args, views[idx], K[idx], 192, 128, packed=False, render_mode="RGB+ED"
        )[:2]

    with torch.no_grad():
        goal, _ = render((centers, quats, scales, alpha, colors), slice(None))
    params = [
        torch.nn.Parameter(v.detach().clone())
        for v in (
            centers + 0.055,
            quats,
            scales.log() - 0.2,
            alpha.logit() - 0.2,
            colors.logit() * 0.4,
        )
    ]

    def values():
        m, q, s, a, c = params
        return (
            m,
            torch.nn.functional.normalize(q, dim=-1),
            s.exp(),
            a.sigmoid(),
            c.sigmoid(),
        )

    opt = torch.optim.Adam(params, lr=0.03)
    mask = torch.ones_like(goal[:2, :, :, 0], dtype=torch.bool)
    mask[:, :12, :] = False
    mask[:, :, 84:98] = False
    target = goal[:2, :, :, :3]
    for step in range(121):
        opt.zero_grad(set_to_none=True)
        img, _ = render(values(), slice(0, 2))
        rgb = img[..., :3]
        loss = masked_mse(rgb, target, mask)
        if step == 0:
            initial = loss.item()
            altered = target.clone()
            altered[~mask] = 1 - altered[~mask]
            other = masked_mse(rgb, altered, mask)
            g1 = torch.autograd.grad(loss, rgb, retain_graph=True)[0]
            g2 = torch.autograd.grad(other, rgb, retain_graph=True)[0]
            assert (
                torch.equal(g1, g2) and not g1[~mask].any() and g1[mask].abs().sum() > 0
            )
        if step == 120:
            break
        loss.backward()
        assert all(p.grad is not None and p.grad.isfinite().all() for p in params)
        opt.step()
    with torch.no_grad():
        final, coverage = render(values(), slice(2, 3))
        err = (goal[2:, ..., :3] - final[..., :3]).square().mean()
        assert (
            final.isfinite().all()
            and loss.item() < initial * 0.2
            and coverage.max() > 0.3
        )

        def save(im, name):
            Image.fromarray((im.clamp(0, 1) * 255).byte().cpu().numpy()).save(
                out / name
            )

        save(final[0, ..., :3], "rgb.png")
        save(coverage[0, ..., 0], "alpha.png")
        save(final[0, ..., 3] / 5, "depth.png")
        torch.save(
            dict(
                zip(
                    ["means", "quats_wxyz", "scales", "opacities", "rgb"],
                    [v.cpu() for v in values()],
                )
            ),
            out / "fixture.pt",
        )
        metrics = dict(
            gpu=torch.cuda.get_device_name(),
            torch=torch.__version__,
            cuda=torch.version.cuda,
            gsplat=gsplat.__version__,
            peak_allocated_MiB=torch.cuda.max_memory_allocated() / 2**20,
            elapsed_s=time.perf_counter() - start,
            seed=42,
            steps=120,
            initial_mse=initial,
            train_mse=loss.item(),
            heldout_psnr_db=-10 * err.log10().item(),
            mask_gradient_test=True,
        )
        print(metrics)
        (out / "metrics.json").write_text(json.dumps(metrics, indent=2))


if __name__ == "__main__":
    main(Path(sys.argv[1]))
