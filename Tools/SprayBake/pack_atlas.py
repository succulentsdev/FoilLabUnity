"""Stage 3b: pack the six-way-lit renders into the two 2048 atlases + .meta + preview contact sheet.
System python (numpy, scipy, PIL).  python pack_atlas.py"""
import os, uuid, numpy as np
from PIL import Image
from scipy import ndimage

OUT = r"D:\FoilLabSprayBake"
RES_DIR = os.path.join(OUT, "deliver", "Assets", "FoilLab", "Resources")
NFR, CELL, GUT = 64, 256, 3
LIGHTS = ["right", "left", "top", "bottom", "back", "front"]

def load(f, n):
    p = f"{OUT}/render/f{f:02d}_{n}.npy"
    if not os.path.exists(p): return np.zeros((512, 512, 4), np.float32)
    return np.load(p)
def down2(x): return x.reshape(256, 2, 256, 2, -1).mean((1, 3))

cells = {}
for f in range(NFR):
    d = {n: down2(load(f, n)) for n in LIGHTS}
    a = np.mean([d[n][..., 3] for n in LIGHTS], 0)
    tp = f"{OUT}/thick/f{f:02d}.npy"
    th = np.load(tp).T[::-1] if os.path.exists(tp) else np.zeros((256, 256), np.float32)
    cells[f] = (d, a, th.astype(np.float32))

vals = []
for f, (d, a, th) in cells.items():
    for n in LIGHTS:
        m = d[n][..., 3] > 0.5
        if m.any(): vals.append((d[n][..., :3].mean(-1) / d[n][..., 3].clip(1e-4))[m])
scale = 1.0 / np.percentile(np.concatenate(vals), 99.5)
tmax = max(c[2].max() for c in cells.values())
print("light scale", scale, "thickness max (m)", tmax)

border = np.ones((CELL, CELL), bool); border[GUT:-GUT, GUT:-GUT] = False
def prep_light(px, a):
    al = np.where(border, 0, a)
    rgb = np.clip(px[..., :3] / np.maximum(px[..., 3:4], 1e-4) * scale, 0, 1)
    hole = al < 0.02
    if hole.any() and (~hole).any():   # bleed colour into transparent surround
        dist, idx = ndimage.distance_transform_edt(hole, return_indices=True)
        rgb = rgb[idx[0], idx[1]]
        rgb = np.where((dist < 10)[..., None], rgb, 0)
    return rgb, al

A1 = np.zeros((2048, 2048, 4), np.uint8); A2 = np.zeros((2048, 2048, 4), np.uint8)
for f in range(NFR):
    d, a, th = cells[f]
    ch = {n: prep_light(d[n], a)[0].mean(-1) for n in LIGHTS}
    al = np.where(border, 0, a)
    thk = np.where(border, 0, np.clip(th / tmax, 0, 1))
    c1 = np.stack([ch["right"], ch["left"], ch["top"], al], -1)
    c2 = np.stack([ch["bottom"], ch["back"], ch["front"], thk], -1)
    r, c = divmod(f, 8)
    A1[r * CELL:(r + 1) * CELL, c * CELL:(c + 1) * CELL] = (np.clip(c1, 0, 1) * 255 + 0.5).astype(np.uint8)
    A2[r * CELL:(r + 1) * CELL, c * CELL:(c + 1) * CELL] = (np.clip(c2, 0, 1) * 255 + 0.5).astype(np.uint8)
os.makedirs(RES_DIR, exist_ok=True)
p1 = os.path.join(RES_DIR, "FoilLabSprayClumps_RLT.png"); p2 = os.path.join(RES_DIR, "FoilLabSprayClumps_BBF.png")
Image.fromarray(A1, "RGBA").save(p1); Image.fromarray(A2, "RGBA").save(p2)

META = """fileFormatVersion: 2
guid: {guid}
TextureImporter:
  internalIDToNameTable: []
  externalObjects: {{}}
  serializedVersion: 13
  mipmaps:
    mipMapMode: 0
    enableMipMap: 1
    sRGBTexture: 0
    linearTexture: 0
    fadeOut: 0
    borderMipMap: 0
    mipMapsPreserveCoverage: 0
    alphaTestReferenceValue: 0.5
    mipMapFadeDistanceStart: 1
    mipMapFadeDistanceEnd: 3
  bumpmap:
    convertToNormalMap: 0
    externalNormalMap: 0
    heightScale: 0.25
    normalMapFilter: 0
    flipGreenChannel: 0
  isReadable: 0
  streamingMipmaps: 0
  streamingMipmapsPriority: 0
  vTOnly: 0
  ignoreMipmapLimit: 0
  grayScaleToAlpha: 0
  generateCubemap: 6
  cubemapConvolution: 0
  seamlessCubemap: 0
  textureFormat: 1
  maxTextureSize: 2048
  textureSettings:
    serializedVersion: 2
    filterMode: 2
    aniso: 4
    mipBias: 0
    wrapU: 1
    wrapV: 1
    wrapW: 1
  nPOTScale: 0
  lightmap: 0
  compressionQuality: 50
  spriteMode: 0
  spriteExtrude: 1
  spriteMeshType: 1
  alignment: 0
  spritePivot: {{x: 0.5, y: 0.5}}
  spritePixelsToUnits: 100
  spriteBorder: {{x: 0, y: 0, z: 0, w: 0}}
  spriteGenerateFallbackPhysicsShape: 1
  alphaUsage: 0
  alphaIsTransparency: 0
  spriteTessellationDetail: -1
  textureType: 0
  textureShape: 1
  singleChannelComponent: 0
  flipbookRows: 1
  flipbookColumns: 1
  maxTextureSizeSet: 0
  compressionQualitySet: 0
  textureFormatSet: 0
  ignorePngGamma: 0
  applyGammaDecoding: 0
  swizzle: 50462976
  cookieLightType: 0
  platformSettings: []
  spriteSheet:
    serializedVersion: 2
    sprites: []
    outline: []
    customData:
    physicsShape: []
    bones: []
    spriteID:
    internalID: 0
    vertices: []
    indices:
    edges: []
    weights: []
    secondaryTextures: []
    spriteCustomMetadata:
      entries: []
    nameFileIdTable: {{}}
  mipmapLimitGroupName:
  pSDRemoveMatte: 0
  userData:
  assetBundleName:
  assetBundleVariant:
"""
for p in (p1, p2):
    mp = p + ".meta"
    if not os.path.exists(mp):
        open(mp, "w", newline="\n").write(META.format(guid=uuid.uuid4().hex))

pf = [6, 14, 22, 30, 40, 52]
rows = []
for f in pf:
    r, c = divmod(f, 8)
    t1 = A1[r * CELL:(r + 1) * CELL, c * CELL:(c + 1) * CELL] / 255.0
    t2 = A2[r * CELL:(r + 1) * CELL, c * CELL:(c + 1) * CELL] / 255.0
    a = t1[..., 3:]
    tiles = [np.repeat(t1[..., i:i + 1], 3, -1) * a + (1 - a) * .2 for i in range(3)]
    tiles += [np.repeat(t2[..., i:i + 1], 3, -1) * a + (1 - a) * .2 for i in range(3)]
    tiles += [np.repeat(a, 3, -1), np.repeat(t2[..., 3:], 3, -1)]
    rows.append(np.concatenate([np.clip(t, 0, 1) ** (1 / 1.4) for t in tiles], 1))
Image.fromarray((np.concatenate(rows, 0) * 255).astype(np.uint8)).save(os.path.join(OUT, "preview.png"))
print("wrote", p1, p2)
