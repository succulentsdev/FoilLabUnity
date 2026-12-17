# Where Unity work goes (read first)

- **HDRP is the main line.** All Unity work, features and realism, happens in `C:\Users\Grant\Desktop\FoilLabUnity\FoilLab-hdrp\` (branch `hdrp-migration`, GitHub `succulentsdev/FoilLabUnity`, HDRP, desktop/Steam). Treat it as the project's main branch: edit, commit and push there. Its paths (Assets, Packages, ProjectSettings) are relative to that folder; follow `FoilLab-hdrp\AGENTS.md`. Don't ask whether to use HDRP; assume it.
- The repo root `C:\Users\Grant\Desktop\FoilLabUnity` (branch `main`) is the old built-in-pipeline port. Don't put new work there unless told to. The old `FoilLab` and `FoilLab-webgl` folders were deleted (2026-12-13); the WebGL track is dropped.
- `C:\Users\Grant\Desktop\foil-lab-src` (GitHub `succulentsdev/foil-lab`) is the three.js sim and the LIVE WEBSITE. Never commit, merge or push Unity work there. Reading it for reference (constants.js, areas.js, etc.) is fine.
- `foil-lab-src/unity/FoilLab` and its branches `unity-port` / `unity-compile-fixes` are a stale copy of the port. Do not edit, sync to or push them.
