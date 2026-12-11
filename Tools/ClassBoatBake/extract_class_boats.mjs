// extract_class_boats.mjs — bake classBoats.js's procedural class models for FoilLab Unity (ClassBoatView), one
// Data/Baked/boat/class-<id>.bytes (FLTB v2, TerrainBake.cs) per class. Reconstruction of the original unity/tools script.
// Run from a folder holding the web build's classBoats.js + constants.js with three@0.160 resolvable:
//   node extract_class_boats.mjs <webDir> <outDir> [id ...]
// Node tree: the class root plus every object whose local matrix moves with one sim input (A mainAngle, J jibAngle,
// R rudder, M crew mode tramp/hike/trapeze, D crew side +1/-1); each moving node gets a track of its matrix relative to
// its nearest node ancestor sampled over that input, the others held at the rest state. Meshes hang off their nearest node.
// Sail cloth (classBoats.js sailMat) is drawn with @napi-rs/canvas standing in for the DOM and baked as RGBA textures;
// a two-sided sail becomes a front and a back mesh entry ("face": 0 / 1 in its extra) so ClassBoatView can swap the
// lettering maps on the other tack the way setTack does.
import { pathToFileURL } from 'node:url';
import { writeFileSync, mkdirSync, readFileSync } from 'node:fs';
import { gzipSync } from 'node:zlib';
import path from 'node:path';

const [webDir, outDir, ...only] = process.argv.slice(2);
const useCanvas = !process.env.NO_CANVAS;
if (useCanvas) {
  const { createCanvas } = await import('@napi-rs/canvas');
  globalThis.document = { createElement: (t) => { if (t !== 'canvas') throw new Error(t); const c = createCanvas(1, 1); return c; } };
}
const THREE = await import('three');
const { createClassBoats } = await import(pathToFileURL(path.resolve(webDir, 'classBoats.js')).href);
const { BOAT_CLASSES } = await import(pathToFileURL(path.resolve(webDir, 'constants.js')).href);

const MODES = ['tramp', 'hike', 'trapeze'];
const lin = (a, b, n) => Array.from({ length: n }, (_, i) => a + (b - a) * i / (n - 1));
const DRIVERS = { A: lin(-1.6, 1.6, 64), J: lin(-1.6, 1.6, 64), R: lin(-0.6, 0.6, 25), D: [1, -1], M: [0, 1, 2] };
const REST = { A: 0.3, J: 0.2, R: 0, D: 1, M: 0 };
const r6 = (v) => { const x = Math.round(v * 1e6) / 1e6; return x === 0 ? 0 : x; };
// The crew are posed with the physics' crew lever held at 0.6 m (constants.js CREW.lever.tramp), as the Dec 9 bakes were: update(S)
// then places them by mode against the rack / beam alone. LEVER=class uses each class's own BOAT_CLASSES crew.lever instead.
const LV = process.env.LEVER || '0.6';
// The crew side's smoothing time constant (ClassBoatView tau) as measured for the Dec 9 bakes; classBoats.js's side smoothing has not
// changed since, so these stand unless a class is missing (then it is measured). TAU_JSON=<file> overrides.
const TAUS = process.env.TAU_JSON ? JSON.parse(readFileSync(process.env.TAU_JSON, 'utf8')) : { '49er': 0.4, ac40: 0.46344, ac50: 0.8, ac72: 0.8,
  ac75: 1.657446, corsairF27: 0.4, f50: 0.8, gitana17: 0.4, hobie16: 0.4, ilca: 0.4, imoca: 0.4, jclass: 0.4, nacra17: 0.4, persico69f: 0.4, skiff18: 0.4 };
function leverOf(id, mode, lev) {
  if (LV === 'class') return lev ? lev[mode] : 0;
  return Number(LV);
}
function stateOf(id, v, dt = 1e3) {
  const mode = MODES[v.M], lev = BOAT_CLASSES[id].crew && BOAT_CLASSES[id].crew.lever;
  return { dt, sail: { mainAngle: v.A, jibAngle: v.J }, rudder: v.R, helm: v.R,
    crew: { side: v.D, mode, lever: leverOf(id, mode, lev) } };
}

// A sail face pair's map a (unmirrored lettering) reads right from the side its uv frame faces (du x dv), map b from the other.
// swapAt: the sign of the mesh's own z scale (setTack's tack) on which face 0 (front) must show map b and face 1 map a,
// from the front faces' winding (CCW) against their uv frame, as three draws a mirrored mesh (front stays front).
function swapAt(g, gr) {
  const P = g.attributes.position, U = g.attributes.uv, I = g.index;
  const v = (k) => new THREE.Vector3().fromBufferAttribute(P, k), t = (k) => new THREE.Vector2().fromBufferAttribute(U, k);
  let dot = 0;
  for (let i = gr.start; i < gr.start + gr.count; i += 3) {
    const a = I ? I.getX(i) : i, b = I ? I.getX(i + 1) : i + 1, c = I ? I.getX(i + 2) : i + 2;
    const e1 = v(b).sub(v(a)), e2 = v(c).sub(v(a)), n = e1.clone().cross(e2);
    const t1 = t(b).sub(t(a)), t2 = t(c).sub(t(a)), det = t1.x * t2.y - t2.x * t1.y;
    if (Math.abs(det) < 1e-12) continue;
    const du = e1.clone().multiplyScalar(t2.y).addScaledVector(e2, -t1.y).divideScalar(det);
    const dv = e2.clone().multiplyScalar(t1.x).addScaledVector(e1, -t2.x).divideScalar(det);
    dot += Math.sign(n.dot(du.cross(dv)));
  }
  return dot < 0 ? 1 : -1;
}

function bake(id, model) {
  const root = model.group, all = [];
  root.traverse((o) => all.push(o));
  const pose = (v, dt) => { model.update(stateOf(id, v, dt)); root.updateMatrixWorld(true); };
  const snap = () => all.map((o) => o.matrix.clone());
  // the sails' own [front, back] maps as sailMat made them (setTack swaps them as the model is posed: keep the originals)
  const origMap = new Map();
  all.forEach((o) => { if (o.isMesh && Array.isArray(o.material)) for (const m of o.material) if (!origMap.has(m)) origMap.set(m, m.map); });
  pose(REST); pose(REST);
  const rest = snap();
  const driven = new Map();   // object index -> driver
  for (const [d, xs] of Object.entries(DRIVERS)) {
    for (const x of xs) {
      pose({ ...REST, [d]: x });
      all.forEach((o, i) => { if (i && !o.matrix.equals(rest[i]) && !o.matrix.toArray().every((e, k) => Math.abs(e - rest[i].elements[k]) < 1e-9)) {
        if (!driven.has(i)) driven.set(i, d); else if (driven.get(i) !== d) driven.set(i, driven.get(i) + d);
      } });
    }
    pose(REST);
  }
  for (const [i, d] of driven) if (d.length > 1) console.warn(id, 'node', all[i].name, 'moves with', d);
  // nodes in traversal order
  const nodeOf = new Map(); const nodes = [];
  const parentNode = (o) => { for (let q = o.parent; q; q = q.parent) if (nodeOf.has(q)) return nodeOf.get(q); return -1; };
  all.forEach((o, i) => { if (i === 0 || driven.has(i)) { nodeOf.set(o, nodes.length); nodes.push({ o, i, name: o.name || o.type, parent: parentNode(o) }); } });
  const relTo = (o, nodeIdx) => {   // matrix of o relative to node nodeIdx's frame (from current pose)
    const nw = nodes[nodeIdx].o.matrixWorld, inv = new THREE.Matrix4().copy(nw).invert();
    return new THREE.Matrix4().multiplyMatrices(inv, o.matrixWorld);
  };
  pose(REST);
  const nodeJson = nodes.map((n) => ({ name: n.name, parent: n.parent,
    rest: (n.parent < 0 ? new THREE.Matrix4() : relTo(n.o, n.parent)).toArray().map(r6) }));
  const tracks = [];
  nodes.forEach((n, k) => {
    if (k === 0) return;
    const d = driven.get(n.i)[0], xs = DRIVERS[d], ms = [];
    for (const x of xs) { pose({ ...REST, [d]: x }); ms.push(relTo(n.o, n.parent).toArray().map(r6)); }
    pose(REST);
    tracks.push({ node: k, driver: d, xs: xs.map(r6), ms });
  });
  // tau: the crew side's crossing (63 %) timed with small steps, read off the D-driven nodes' z scale
  let tau = 0.4;
  const dn = nodes.findIndex((n, k) => k && driven.get(n.i)[0] === 'D');
  if (dn > 0) {
    pose(REST); pose(REST);
    const o = nodes[dn].o, z0 = relTo(o, nodes[dn].parent).elements[10], h = 1 / 2000;
    let t = 0, z = z0;
    while (t < 20 && (z0 - z) / (z0 * 2) < 1 - Math.exp(-1)) { pose({ ...REST, D: -1 }, h); t += h; z = relTo(o, nodes[dn].parent).elements[10]; }
    tau = r6(t);
  }
  if (TAUS && TAUS[id] != null) tau = TAUS[id];   // the side smoothing is unchanged since the last bake, so keep its measured tau
  pose(REST); pose(REST);
  // meshes and materials
  const mats = [], matIdx = new Map(), texs = [], texIdx = new Map(), meshes = [];
  const texOf = (t) => {
    if (!t) return -1;
    if (texIdx.has(t)) return texIdx.get(t);
    const cv = t.image, W = cv.width, H = cv.height, px = cv.getContext('2d').getImageData(0, 0, W, H).data;
    const data = Buffer.alloc(W * H * 4);   // row 0 = v 0 (bottom), as Unity's LoadRawTextureData
    for (let y = 0; y < H; y++) Buffer.from(px.buffer, px.byteOffset + (H - 1 - y) * W * 4, W * 4).copy(data, y * W * 4);
    texIdx.set(t, texs.length); texs.push({ name: `sail${texs.length}`, w: W, h: H, c: 4, srgb: 1, rep: 0, mip: 1, data });
    return texIdx.get(t);
  };
  const matOf = (m) => {
    if (matIdx.has(m)) return matIdx.get(m);
    const j = { type: m.type, name: m.name || '', key: '', color: m.color ? m.color.toArray() : [1, 1, 1], roughness: m.roughness ?? 1,
      metalness: m.metalness ?? 0, envMapIntensity: m.envMapIntensity ?? 1, side: m.side, vertexColors: !!m.vertexColors, flatShading: !!m.flatShading,
      transparent: !!m.transparent, opacity: m.opacity, depthWrite: m.depthWrite, blending: m.blending };
    const map = origMap.has(m) ? origMap.get(m) : m.map;
    if (map) j.map = texOf(map);
    matIdx.set(m, mats.length); mats.push(JSON.stringify(j));
    return matIdx.get(m);
  };
  const visibleUpTo = (o) => { for (let q = o; q && q !== root; q = q.parent) if (!q.visible) return false; return true; };
  all.forEach((o) => {
    if (!o.isMesh || !visibleUpTo(o)) return;
    let k = -1; for (let q = o; q; q = q.parent) if (nodeOf.has(q)) { k = nodeOf.get(q); break; }
    const M = relTo(o, k).toArray();
    const g = o.geometry, extraBase = { hull: /^hull/.test(o.name), isFoil: false, node: k };
    const flags = (o.frustumCulled ? 1 : 0) | (o.castShadow ? 2 : 0) | (o.receiveShadow ? 4 : 0);
    const attrs = Object.entries(g.attributes).map(([name, a]) => ({ name, a }));
    if (Array.isArray(o.material)) {
      // one entry per group material; a [front, back] sail pair is tagged so the view can swap its maps on the other tack
      const pair = o.material.length === 2 && o.material[0].side === THREE.FrontSide && o.material[1].side === THREE.BackSide;
      g.groups.forEach((gr, gi) => {
        const m = o.material[gr.materialIndex];
        const ix = g.index ? g.index.array.slice(gr.start, gr.start + gr.count) : null;
        meshes.push({ name: o.name, flags, ro: o.renderOrder, M, mat: matOf(m), attrs, index: ix, groups: [],
          extra: pair ? { ...extraBase, face: gr.materialIndex, swapAt: swapAt(g, gr) } : extraBase });
      });
    } else {
      meshes.push({ name: o.name, flags, ro: o.renderOrder, M, mat: matOf(o.material), attrs, index: g.index ? g.index.array : null,
        groups: g.groups.map((gr) => [gr.start, gr.count, matOf(o.material)]), extra: extraBase });
    }
  });
  const rootJson = { source: `classBoats.js ${id}`, nodes: nodeJson, tracks, tau };
  return write(id, meshes, mats, texs, rootJson);
}

function write(q, meshes, mats, texs, rootJson) {
  const parts = []; let n = 0;
  const push = (b) => { parts.push(b); n += b.length; };
  const u8 = (v) => push(Buffer.from([v])), u16 = (v) => { const b = Buffer.alloc(2); b.writeUInt16LE(v); push(b); };
  const u32 = (v) => { const b = Buffer.alloc(4); b.writeUInt32LE(v); push(b); }, i32 = (v) => { const b = Buffer.alloc(4); b.writeInt32LE(v); push(b); };
  const str = (s) => { const b = Buffer.from(s, 'utf8'); if (b.length > 65535) throw new Error('string too long'); u16(b.length); push(b); };
  const f32 = (arr) => push(Buffer.from(new Float32Array(arr).buffer));
  const TYPE = (a) => a instanceof Float32Array ? 0 : a instanceof Uint8Array ? 1 : a instanceof Uint16Array ? 2 : a instanceof Uint32Array ? 3 : a instanceof Int8Array ? 4 : a instanceof Int16Array ? 5 : a instanceof Int32Array ? 6 : -1;
  push(Buffer.from('FLTB')); u32(2); str(q); u32(meshes.length);
  for (const m of meshes) {
    str(m.name); u8(0); u32(m.flags); i32(m.ro); f32(m.M); u16(m.mat); u8(m.attrs.length);
    for (const { name, a } of m.attrs) {
      const t = TYPE(a.array); if (t < 0) throw new Error('attr type ' + name);
      str(name); u8(t); u8(a.itemSize); u8(a.normalized ? 1 : 0); u8(a.meshPerAttribute || 0); u32(a.count);
      push(Buffer.from(a.array.buffer, a.array.byteOffset, a.count * a.itemSize * a.array.BYTES_PER_ELEMENT));
    }
    if (m.index) {
      const ix = m.index, t = TYPE(ix);
      u8(t); u32(ix.length); push(Buffer.from(ix.buffer, ix.byteOffset, ix.byteLength));
    } else { u8(255); u32(0); }
    u32(m.groups.length); for (const g of m.groups) { u32(g[0]); u32(g[1]); u32(g[2]); }
    str(JSON.stringify(m.extra));
  }
  u16(mats.length); for (const j of mats) str(j);
  u16(texs.length);
  for (const t of texs) { str(t.name); u16(t.w); u16(t.h); u8(t.c); u8(t.srgb); u8(t.rep); u8(t.mip); push(t.data); }
  str(JSON.stringify(rootJson));
  const raw = Buffer.concat(parts, n);
  return gzipSync(raw, { level: 9 });
}

const { models } = createClassBoats(new THREE.Group());
mkdirSync(outDir, { recursive: true });
for (const [id, model] of Object.entries(models)) {
  if (only.length && !only.includes(id)) continue;
  model.group.visible = true;
  const gz = bake(id, model);
  writeFileSync(path.join(outDir, `class-${id}.bytes`), gz);
  console.log(id, gz.length);
}
