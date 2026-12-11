# Usage: python -I bake_chart.py <worldMapData.js from foil-lab> <out dir>  -> chart-*.png for Assets/StreamingAssets/menu (WorldMapStage)
# Rasterise foil-lab's worldMapData.js LAYERS into chart PNGs (ocean #0a1727, land #1f2e3e, coast rgba(237,232,220,.38)).
import re, json, sys, math
from PIL import Image, ImageDraw, ImageChops
src, out = sys.argv[1], sys.argv[2]
s = open(src, encoding='utf-8').read()
j = s[s.index('=', s.index('LAYERS')) + 1:]; j = j[:j.rindex(']') + 1]
L = json.loads(j)
OCEAN, LAND, COAST = (10, 23, 39), (34, 50, 68), (237, 232, 220)   # paintChart: #0a1727, #223244, rgba(237,232,220,.42)
ROUTE = [(48.117, -122.76), (48.428, -123.365), (50.135, -125.352), (52.16, -128.146), (55.342, -131.646)]
X = lambda lon: (lon + 180) / 360 * 1000
Y = lambda lat: 1000 / (2 * math.pi) * (math.pi - math.log(math.tan(math.pi / 4 + lat * math.pi / 360)))

def rings(d):
    out = []; cur = None
    for cmd, args in re.findall(r'([MlzZ])([^MlzZ]*)', d):
        n = [int(v) for v in re.findall(r'-?\d+', args)]
        if cmd == 'M': cur = [(n[0] / 100, n[1] / 100)]; out.append(cur); n = n[2:]; cmd = 'l'
        if cmd == 'l':
            for k in range(0, len(n) - 1, 2): x, y = cur[-1]; cur.append((x + n[k] / 100, y + n[k + 1] / 100))
    return [r for r in out if len(r) > 2]

def bake(name, li, box, W, ss=2):
    x0, y0, x1, y1 = box; H = round(W * (y1 - y0) / (x1 - x0)); w, h = W * ss, H * ss
    sx = w / (x1 - x0)
    P = lambda x, y: ((x - x0) * sx, (y - y0) * sx)
    mask = Image.new('1', (w, h), 0)
    rs = rings(L[li]['d']); offs = [-1000, 0, 1000] if L[li]['box'] is None else [0]
    polys = []; raws = []
    for r in rs:
        for o in offs:
            pts = [P(x + o, y) for x, y in r]
            bx0 = max(0, int(min(p[0] for p in pts))); bx1 = min(w, int(max(p[0] for p in pts)) + 2)
            by0 = max(0, int(min(p[1] for p in pts))); by1 = min(h, int(max(p[1] for p in pts)) + 2)
            if bx1 <= bx0 or by1 <= by0: continue
            m = Image.new('1', (bx1 - bx0, by1 - by0), 0)
            ImageDraw.Draw(m).polygon([(px - bx0, py - by0) for px, py in pts], fill=1)
            region = mask.crop((bx0, by0, bx1, by1))
            mask.paste(ImageChops.logical_xor(region, m), (bx0, by0))   # even-odd: lakes stay water
            polys.append(pts); raws.append(r)
    acc = [Image.new('RGBA', (w, h), OCEAN + (255,))]
    lw = max(1, round(1.2 * ss))
    def layer(draw_fn):
        o = Image.new('RGBA', (w, h), (0, 0, 0, 0)); draw_fn(ImageDraw.Draw(o)); acc[0] = Image.alpha_composite(acc[0], o)
    # graticule in whole degrees (paintChart: 30 on the world, finer as the span shrinks); the equator brighter
    span = (x1 - x0) * 0.36
    step = next((q for q in [30, 10, 5, 2, 1, 0.5, 0.25, 0.1] if span / q >= 3), 0.1)
    def grat(d):
        lo = math.ceil((x0 * 0.36 - 180) / step) * step
        while lo <= x1 * 0.36 - 180:
            px = P(X(lo), 0)[0]; d.line([(px, 0), (px, h)], fill=COAST + (14,), width=ss); lo += step
        la = -80.0
        while la <= 80.0001:
            yy = Y(la)
            if y0 <= yy <= y1: py = P(0, yy)[1]; d.line([(0, py), (w, py)], fill=COAST + (31 if abs(la) < 1e-6 else 14,), width=ss)
            la += step
    layer(grat)
    # shallow-water halo off the coast: two soft strokes under the land
    # a boxed (finer) layer's rings run along its box: those edges are not coast
    lb = L[li]['box']
    edge = (lambda a, b: False) if lb is None else (lambda a, b: any(abs(a[k] - v) < 1e-3 and abs(b[k] - v) < 1e-3 for k, v in ((0, lb[0]), (0, lb[2]), (1, lb[1]), (1, lb[3]))))
    rawr = raws
    def runs(i):   # the ring's coast runs (screen points), split where it follows the box
        r = rawr[i]; cur = [polys[i][0]]; out = []
        for k in range(1, len(r) + 1):
            a, b = r[k - 1], r[k % len(r)]
            if edge(a, b):
                if len(cur) > 1: out.append(cur)
                cur = [polys[i][k % len(r)]]
            else: cur.append(polys[i][k % len(r)])
        if len(cur) > 1: out.append(cur)
        return out
    coast = [seg for i in range(len(polys)) for seg in runs(i)] if lb is not None else [pts + [pts[0]] for pts in polys]
    layer(lambda d: [d.line(c, fill=(72, 150, 200, 23), width=lw * 7, joint='curve') for c in coast])
    layer(lambda d: [d.line(c, fill=(96, 176, 222, 36), width=lw * 3, joint='curve') for c in coast])
    img = acc[0]; img.paste(Image.new('RGBA', (w, h), LAND + (255,)), (0, 0), mask.convert('L'))
    over = Image.new('RGBA', (w, h), (0, 0, 0, 0)); dr = ImageDraw.Draw(over)
    for c in coast: dr.line(c, fill=COAST + (107,), width=lw, joint='curve')
    # the r2ak route, dashed orange
    rp = [P(X(lo), Y(la)) for la, lo in ROUTE]; dash = 7 * ss
    for a, b in zip(rp, rp[1:]):
        dx, dy = b[0] - a[0], b[1] - a[1]; ln = math.hypot(dx, dy); t = 0
        while t < ln:
            t2 = min(ln, t + dash); dr.line([(a[0] + dx * t / ln, a[1] + dy * t / ln), (a[0] + dx * t2 / ln, a[1] + dy * t2 / ln)], fill=(230, 126, 34, 255), width=max(2, round(1.6 * ss))); t += 2 * dash
    img = Image.alpha_composite(img, over).convert('RGB').resize((W, H), Image.LANCZOS)
    img.save(f'{out}/{name}.png', optimize=True); print(name, W, H, len(rs))

import os
def patch(name, box, W):
    # every layer that touches the box, finer ones pasted over inside their own boxes (paintChart's clip + ocean fill)
    x0, y0, x1, y1 = box
    base = None
    for li, l in enumerate(L):
        b = l['box']
        if b and (b[2] <= x0 or b[0] >= x1 or b[3] <= y0 or b[1] >= y1): continue
        bake('_tmp', li, box, W)
        im = Image.open(f'{out}/_tmp.png').convert('RGB')
        if base is None: base = im; continue
        sx = W / (x1 - x0)
        ax, ay = max(0, round((b[0] - x0) * sx)), max(0, round((b[1] - y0) * sx))
        bx, by = min(im.width, round((b[2] - x0) * sx)), min(im.height, round((b[3] - y0) * sx))
        base.paste(im.crop((ax, ay, bx, by)), (ax, ay))
    base.save(f'{out}/{name}.png', optimize=True); os.remove(f'{out}/_tmp.png'); print('patch', name, box)

X = lambda lon: (lon + 180) / 360 * 1000
Y = lambda lat: 1000 / (2 * math.pi) * (math.pi - math.log(math.tan(math.pi / 4 + lat * math.pi / 360)))
bake('chart-world', 0, (0, 0, 1000, 1000), 4096)
patch('chart-na', tuple(L[1]['box']), 4096)
patch('chart-europe', (450, 250, 560, 350), 4096)
patch('chart-oceania', (880, 560, 1000, 680), 2048)
V = {'cda': (47.67, -116.78), 'tahoe': (39.17, -120.14), 'hoodriver': (45.676, -121.896), 'sfbay': (37.84, -122.4), 'r2ak': (48.12, -122.76),
     'garda': (45.65, 10.70), 'sydney': (-33.86, 151.22), 'sandiego': (32.70, -117.19), 'newport': (41.49, -71.34), 'solent': (50.78, -1.30),
     'kiel': (54.42, 10.20), 'auckland': (-36.84, 174.80), 'ocean': (36.0, -128.0)}
for k, (la, lo) in V.items():
    cx, cy, hw = X(lo), Y(la), 8
    patch('chart-v-' + k, (cx - hw, cy - hw, cx + hw, cy + hw), 2048)
