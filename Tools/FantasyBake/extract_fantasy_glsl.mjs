// extract_fantasy_glsl.mjs — the fantasy maps' shared GLSL (core.js NOISE / SKY / FOG, materials.js fx fragment shader) for Unity (phase 7d-2):
//   <out>/FA_SKY_FS.glsl    noise + sky + fog as written (skyColor, fogFactor ...)
//   <out>/FA_FX_FS.glsl     fxMaterial's fragment shader with its feature defines turned into run-time tests: `#ifdef BARK` -> `if (FA_F(BARK)) {` ...
//                           (so one Unity shader serves all 52 feature sets; the mask is the material's _Feat), the three.js #includes removed
//   Runtime/Presentation/Generated/FantasyFeatures.cs   the feature -> bit table (FantasyFeatures.Mask(names))
// Run from the repo root (build_fantasy_shaders.sh does):  node --import ./unity/tools/stub/register-terrain.mjs unity/tools/extract_fantasy_glsl.mjs <out>
import { writeFileSync, mkdirSync, readFileSync } from 'node:fs';
import { fileURLToPath, pathToFileURL } from 'node:url';
import path from 'node:path';
import os from 'node:os';
import * as THREE from 'three';

const here = path.dirname(fileURLToPath(import.meta.url));
const repo = path.resolve(here, '..', '..');
const out = path.resolve(process.argv[2] || path.join(os.tmpdir(), 'foillab-fantasy-glsl'));
mkdirSync(out, { recursive: true });
const gen = path.join(repo, 'unity', 'FoilLab', 'Assets', 'FoilLab', 'Runtime', 'Presentation', 'Generated');
mkdirSync(gen, { recursive: true });
const F = (rel) => import(pathToFileURL(path.join(repo, 'src', 'maps', 'fantasy', rel)).href);
const core = await F('core.js'), mats = await F('materials.js');
const kwRaw = (x) => x.replace(/\b(ifdef|ifndef)\s+(ULTRA|STYLIZED)\b/g, '$1 FA_$2').replace(/defined\(\s*(ULTRA|STYLIZED)\s*\)/g, 'defined(FA_$1)');   // global keywords, as in runtimeIf
writeFileSync(path.join(out, 'FA_SKY_FS.glsl'), kwRaw(core.NOISE_GLSL + '\n' + core.SKY_GLSL + '\n' + core.FOG_GLSL));   // skyColor() with its noise, and the fog

import { FEATURES } from './fantasy_features.mjs';
const m = mats.fxMaterial(core.createSharedUniforms(), { features: [] });
let fs = m.fragmentShader.split('\n');
const bit = (n) => { const i = FEATURES.indexOf(n); if (i < 0) throw new Error('unknown feature ' + n); return i; };
// ULTRA / STYLIZED are global quality / style keywords, not per-material feature bits: shader keywords FA_ULTRA / FA_STYLIZED
// (FantasyMapView toggles them globally). A condition made only of them stays a real preprocessor test, so the default path compiles
// to exactly what it did before; one mixed with material features becomes a run-time test with FA_U / FA_S (constants per variant).
const KW = { ULTRA: 'FA_ULTRA', STYLIZED: 'FA_STYLIZED' };
const kwOnly = (c) => { const names = [...c.matchAll(/defined\(\s*(\w+)\s*\)/g)].map((m) => m[1]); return names.length > 0 && names.every((n) => KW[n]) && !/[^\s!&|()\w]/.test(c.replace(/defined\(\s*\w+\s*\)/g, '')); };
const kwPP = (c) => c.replace(/defined\(\s*(\w+)\s*\)/g, (_, n) => `defined(${KW[n]})`);
const test = (c) => c.replace(/defined\(\s*(\w+)\s*\)/g, (_, n) => n === 'ULTRA' ? 'FA_U' : n === 'STYLIZED' ? 'FA_S' : `FA_F(${bit(n)})`);
// `#ifdef X` / `#if defined(..)` / `#elif` / `#else` / `#endif` -> run-time tests of FA_F(bit); keyword-only ones stay preprocessor
function runtimeIf(lines) {
  const o = [], stack = [];   // stack of 'pp' | 'rt'
  for (const line of lines) {
    const t = line.trim();
    let r;
    if ((r = /^#ifdef\s+(\w+)/.exec(t))) { if (KW[r[1]]) { stack.push('pp'); o.push(`#if defined(${KW[r[1]]})`); } else { stack.push('rt'); o.push(`if (FA_F(${bit(r[1])})) {`); } }
    else if ((r = /^#ifndef\s+(\w+)/.exec(t))) { if (KW[r[1]]) { stack.push('pp'); o.push(`#if !defined(${KW[r[1]]})`); } else { stack.push('rt'); o.push(`if (!FA_F(${bit(r[1])})) {`); } }
    else if ((r = /^#if\s+(.*)$/.exec(t))) { if (kwOnly(r[1])) { stack.push('pp'); o.push(`#if ${kwPP(r[1])}`); } else { stack.push('rt'); o.push(`if (${test(r[1])}) {`); } }
    else if ((r = /^#elif\s+(.*)$/.exec(t))) { if (stack[stack.length - 1] === 'pp') o.push(`#elif ${kwPP(r[1])}`); else o.push(`} else if (${test(r[1])}) {`); }
    else if (t === '#else') o.push(stack[stack.length - 1] === 'pp' ? '#else' : '} else {');
    else if (t === '#endif') o.push(stack.pop() === 'pp' ? '#endif' : '}');
    else if (/^#include\s+</.test(t)) continue;                         // three's tonemapping / colour-space chunks: the Unity wrapper does them
    else if (/isnan\(gl_FragColor\)/.test(t)) continue;                 // the wrapper's guard
    else if (/^#/.test(t)) throw new Error('unhandled directive: ' + t);
    else o.push(line);
  }
  return o;
}
const strip = (x) => x.replace(/\buniform\s+\w+\s+\w+\s*;/g, '').replace(/\bvarying\s+\w+\s+\w+\s*;/g, '').replace(/\battribute\s+\w+\s+\w+\s*;/g, '');
const o = runtimeIf(fs);
let s = o.join('\n');
// uniforms the shared set owns (declared once by FantasyCommon.hlsl): drop their GLSL declarations here
s = strip(s);
writeFileSync(path.join(out, 'FA_FX_FS.glsl'), s);
// the water: its fragment stage (14-wave Gerstner normal, sky reflection, glow effects), the three.js chunks dropped; the vertex stage is by hand (FantasyWater.shader)
const wfs = mats.waterMaterial(core.createSharedUniforms(), null).fragmentShader.split('\n')
  .filter((l) => !/^\s*#include\s*</.test(l) && !/isnan\(gl_FragColor\)/.test(l)).join('\n')
  .replace(/\bvarying\s+\w+\s+\w+\s*;/g, '').replace(/\bvarying\s+\w+\s+\w+\s*;/g, '');
writeFileSync(path.join(out, 'FA_WATER_FS.glsl'), kwRaw(wfs));
// the wind particles and the boat trail: fragment stages (their vertex stages are by hand: quads for points, the ribbon), ADDITIVE as a run-time test too
for (const [name, m2] of [['FA_PARTICLE_FS', mats.particleMaterial(core.createSharedUniforms(), {})], ['FA_TRAIL_FS', mats.trailMaterial(core.createSharedUniforms(), {})]])
  writeFileSync(path.join(out, name + '.glsl'), strip(runtimeIf(m2.fragmentShader.split('\n')).join('\n'))
    // mat2(cos, -sin, sin, cos) * p (column-major) written out: the converter only takes literal matrices
    .replace('mat2(cos(ang), -sin(ang), sin(ang), cos(ang)) * p', 'vec2(cos(ang) * p.x + sin(ang) * p.y, -sin(ang) * p.x + cos(ang) * p.y)'));
// mat2(a, b, c, d) * v (core.js caustics, the water's micro-normals): written out, as the particle's rotation above (the converter only takes literal matrices of a named vector); column-major
for (const n of ['FA_SKY_FS', 'FA_FX_FS', 'FA_WATER_FS', 'FA_PARTICLE_FS', 'FA_TRAIL_FS']) {
  const f = path.join(out, n + '.glsl'), t = readFileSync(f, 'utf8');
  writeFileSync(f, t.replace(/mat2\(\s*([-\d.]+)\s*,\s*([-\d.]+)\s*,\s*([-\d.]+)\s*,\s*([-\d.]+)\s*\)\s*\*\s*(\w+)\b/g, (_, a, b, c, d, v) => `(vec2(${a} * ${v}.x + ${c} * ${v}.y, ${b} * ${v}.x + ${d} * ${v}.y))`));
}
writeFileSync(path.join(gen, 'FantasyFeatures.cs'),
`// GENERATED by unity/tools/extract_fantasy_glsl.mjs — do not edit. Bit i of a fantasy fx material's _Feat is feature i (the shader tests FA_F(i)).
namespace FoilLab
{
    public static class FantasyFeatures
    {
        public static readonly string[] Names = { ${FEATURES.map((f) => `"${f}"`).join(', ')} };
        public static int Mask(System.Collections.Generic.IEnumerable<string> features, bool additive)
        {
            int m = 0;
            if (features != null) foreach (var f in features) { int i = System.Array.IndexOf(Names, f); if (i >= 0) m |= 1 << i; }
            return additive ? m | (1 << ${bit('ADDITIVE')}) : m;
        }
    }
}
`);
console.log('fantasy glsl:', out, `${o.length} fx lines`);
