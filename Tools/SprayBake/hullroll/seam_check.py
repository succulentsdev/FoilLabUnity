"""Loop-seam metric: mean |thickness diff| consecutive frames vs frame 63 -> 0 (thick maps from sim_mesh)."""
import numpy as np
OUT = r"D:\FoilLabHullRollBake"
T = [np.load(f"{OUT}/thick/f{f:02d}.npy") for f in range(64)]
d = [np.abs(T[(i + 1) % 64] - T[i]).mean() for i in range(64)]
cons = np.mean(d[:63]); seam = d[63]
print(f"consecutive mean |dT| = {cons*1000:.4f} mm (min {min(d[:63])*1000:.4f}, max {max(d[:63])*1000:.4f}); seam 63->0 = {seam*1000:.4f} mm; ratio {seam/cons:.3f}")
print(f"mean thickness {np.mean([t.mean() for t in T])*1000:.3f} mm")
