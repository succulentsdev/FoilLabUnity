// extract_fantasy_look.mjs — per fantasy map, the Ultra and Stylized looks' resolved uniforms (core.js ultraOf / applyUltra, stylizedOf / applyStylized,
// materials.js applyWaterUltra) as a sidecar <assets>/Data/Baked/fantasy/fantasy-<id>-look.json, read by FantasyMapView when the player picks a look:
//   { ultra: { u: [{n,v}], w: [{n,v}], exposure, bloom, particles }, stylized: { u, w, exposure, bloom, grain, ... } }
// u = shader globals (HFog, caustics, HDR boost / fog ramp, shadow tint, rim), w = the water material's own. Run from the repo root (a scratch archive of web main
// with unity/tools overlaid):  node --import ./unity/tools/stub/register-terrain.mjs unity/tools/extract_fantasy_look.mjs [id]
import { writeFileSync, mkdirSync } from 'node:fs';
import { fileURLToPath, pathToFileURL } from 'node:url';
import path from 'node:path';
import * as THREE from 'three';

const here = path.dirname(fileURLToPath(import.meta.url));
const repo = path.resolve(here, '..', '..');
const outDir = path.join(repo, 'unity', 'FoilLab', 'Assets', 'FoilLab', 'Data', 'Baked', 'fantasy');
mkdirSync(outDir, { recursive: true });
const F = (rel) => import(pathToFileURL(path.join(repo, 'src', 'maps', 'fantasy', rel)).href);
const core = await F('core.js'), mats = await F('materials.js'), idx = await F('index.js');
const only = process.argv[2];
const arr = (v) => (typeof v === 'number' ? [v] : v.toArray());
const pick = (U, names) => names.map((n) => ({ n, v: arr(U[n].value) }));
const hex = (c) => '#' + new THREE.Color(c).getHexString();
for (const entry of idx.FANTASY_MAPS) {
  if (only && entry.id !== only) continue;
  if (entry.voyage) continue;
  const d = (await entry.load()).default;
  const W = d.waterUniforms || {};
  // ---- ultra ----
  const Ux = core.createSharedUniforms(); core.applyAtmosphere(Ux, d.atmosphere || {});
  const X = core.ultraOf(d); core.applyUltra(Ux, X);
  const wmU = mats.waterMaterial(Ux, null); mats.applyWater(wmU, W); mats.applyWaterUltra(wmU, X, W);
  const ultra = { u: pick(Ux, ['uHFog', 'uCaus', 'uUltra']), w: pick(wmU.uniforms, ['uUltraW', 'uAbsorb', 'uBed']),
    exposure: X.exposure ?? (d.atmosphere && d.atmosphere.exposure) ?? 1, bloom: X.bloom, particles: X.particles, sailSSS: X.sailSSS, wake: X.wake };
  // ---- stylized ----
  const Us = core.createSharedUniforms(); core.applyAtmosphere(Us, d.atmosphere || {});
  const S = core.stylizedOf(d); core.applyStylized(Us, S); core.applyUltra(Us, X);
  const wmS = mats.waterMaterial(Us, null); mats.applyWater(wmS, W); mats.applyWaterUltra(wmS, X, W);
  const stylized = { u: pick(Us, ['uFogNear', 'uFogMid', 'uFogFar', 'uFogHor', 'uFogRange', 'uShadowTint', 'uStyl', 'uWShallow', 'uWMid', 'uWDeep', 'uStylW', 'uHorizon', 'uHFog', 'uCaus', 'uUltra']),
    w: pick(wmS.uniforms, ['uUltraW', 'uAbsorb', 'uBed']), exposure: S.exposure, bloom: S.bloom, grain: S.grain, split: S.split, edge: S.edge, key: hex(S.key) };
  writeFileSync(path.join(outDir, `fantasy-${d.id}-look.json`), JSON.stringify({ id: d.id, ultra, stylized }));
  console.log('look', d.id);
}
