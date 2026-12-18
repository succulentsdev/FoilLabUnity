"""system python: procedural tileable 256 px albedo textures for the cda-west buildings -> textures/*.png (re-runnable)."""
import numpy as np
from PIL import Image
from pathlib import Path
OUT=Path(__file__).parent/"textures"; OUT.mkdir(exist_ok=True)
rng=np.random.default_rng(7)
S=256
def save(name,arr): Image.fromarray(np.clip(arr,0,255).astype(np.uint8)).save(OUT/(name+".png"))
def noise(sc,amp):
    n=rng.normal(0,1,(S//sc,S//sc)); n=np.kron(n,np.ones((sc,sc))); return n*amp
def col(c): return np.array(c,float)[None,None,:]
SIDING={"cream":(222,205,160),"white":(232,230,222),"sage":(150,165,128),"slate":(108,128,150),"yellow":(214,186,104),"tan":(184,160,122),
        "brown":(108,82,62),"grey":(150,152,152),"blue":(96,126,158),"barn":(140,64,52),"olive":(122,120,84),"gray_dark":(84,88,92)}
def siding(name,c):
    a=np.ones((S,S,3))*col(c); y=np.arange(S)[:,None,None]
    board=(y%32)/32.0; a=a*(0.93+0.07*board)
    a[(y[:,0,0]%32)<2]*=0.62                    # shadow line each board (8 boards / m)
    a=a+noise(4,2.5)[...,None]+ rng.normal(0,1.5,(S,S,1)); return a
def brick(name,c):
    a=np.ones((S,S,3))*col(c); mort=np.array([188,182,170.]) 
    ch=16; bw=32
    for r in range(S//ch):
        off=(r%2)*bw//2; tint=rng.normal(1,0.07,(S//bw+1)); 
        for k in range(S//bw+1):
            x0=(k*bw+off)%S
            for dx in range(bw):
                x=(x0+dx)%S; a[r*ch:(r+1)*ch,x,:]*=tint[k]
        a[r*ch:r*ch+2,:,:]=mort
        for k in range(S//bw+1):
            x=(k*bw+off)%S; a[r*ch:(r+1)*ch,x:x+2 if x+2<=S else S,:]=mort
    a=a+rng.normal(0,3,(S,S,1)); return a
def stucco(name,c):
    a=np.ones((S,S,3))*col(c)+noise(2,3.5)[...,None]+noise(8,3)[...,None]; return a
def shingle(name,c):
    a=np.ones((S,S,3))*col(c); ch=20
    for r in range(S//ch+1):
        off=(r*37)%S; row=rng.normal(1,0.09,(S//20+1))
        for k in range(S//20+1):
            x0=(k*20+off)%S; a[r*ch:(r+1)*ch, x0:min(x0+20,S),:]*=row[k]
        a[r*ch:r*ch+2,:,:]*=0.55
    a=a+rng.normal(0,3,(S,S,1)); return a
def standing(name,c):
    a=np.ones((S,S,3))*col(c); x=np.arange(S)[None,:,None]
    a[:, (x[0,:,0]%32)<3,:]*=0.7; a[:,(x[0,:,0]%32)==3,:]*=1.15; a=a+noise(16,2)[...,None]; return a
def concrete(name,c):
    a=np.ones((S,S,3))*col(c)+noise(4,4)[...,None]+noise(32,3)[...,None]
    a[::64,:,:]*=0.8; a[:,::128,:]*=0.85; return a
def gravel(name,c):
    return np.ones((S,S,3))*col(c)+rng.normal(0,9,(S,S,1))
def deck(name,c):
    a=np.ones((S,S,3))*col(c); y=np.arange(S)[:,None]
    for r in range(S//24+1): a[r*24:(r+1)*24,:,:]*=rng.normal(1,0.08); 
    a[(y[:,0]%24)<2]*=0.55; a=a+noise(4,3)[...,None]
    # grain streaks
    a*=1+0.04*np.sin(np.arange(S)[None,:,None]*0.9+rng.normal(0,1,(S,1,1))*3); return a
for k,c in SIDING.items(): save("siding_"+k,siding(k,c))
for k,c in {"red":(150,78,58),"brown":(128,92,70),"tan":(178,140,104),"dark":(100,70,60)}.items(): save("brick_"+k,brick(k,c))
for k,c in {"cream":(222,208,176),"tan":(196,176,140),"white":(228,226,218),"grey":(172,170,164),"terracotta":(200,150,110)}.items(): save("stucco_"+k,stucco(k,c))
for k,c in {"grey":(98,98,100),"charcoal":(66,66,70),"brown":(98,72,56),"weathered":(120,112,104),"green":(70,92,70),"red":(130,60,50),"black":(48,48,52)}.items(): save("shingle_"+k,shingle(k,c))
for k,c in {"green":(60,100,76),"red":(140,60,52),"grey":(146,150,154),"brown":(100,76,62),"blue":(70,92,120),"charcoal":(66,68,72)}.items(): save("metal_"+k,standing(k,c))
for k,c in {"light":(190,188,182),"warm":(196,186,168),"dark":(128,126,122)}.items(): save("concrete_"+k,concrete(k,c))
save("gravel_grey",gravel("g",(122,120,116))); save("gravel_dark",gravel("g",(80,80,80)))
for k,c in {"cedar":(150,112,80),"weathered":(140,126,110),"grey":(112,108,102)}.items(): save("deck_"+k,deck(k,c))
print("textures",len(list(OUT.glob('*.png'))))
# white TPO / EPDM membrane (the NIC campus roofs read near-white in the ortho): faint sheet seams every ~1.5 m on the 3 m tile, light soiling
def membrane(c):
    r2 = np.random.default_rng(31); a = np.ones((S, S, 3)) * col(c); y = np.arange(S)
    a[(y % 128) < 2] *= 0.9; a = a + r2.normal(0, 1.2, (S, S, 1))
    n = np.kron(r2.normal(0, 1, (8, 8)), np.ones((32, 32))); a = a - np.abs(n)[..., None] * 3; return a
save("gravel_membrane", membrane((214, 214, 210)))
# steel sheet piling (Education Corridor seawall, per J-U-B / user photos): rusty dark brown Z-pile corrugation, ~0.6 m pans on the 2 m metal tile
def sheetpile(c):
    r3 = np.random.default_rng(41); a = np.ones((S, S, 3)) * col(c); x = np.arange(S)
    ph = (x % 77) / 77.0; shade = np.where(ph < 0.35, 1.08, np.where(ph < 0.5, 0.72, np.where(ph < 0.85, 0.92, 0.6)))
    a = a * shade[None, :, None]; a = a + r3.normal(0, 3, (S, S, 1))
    streak = np.kron(r3.normal(0, 1, (1, 32)), np.ones((S, 8))); a[..., 0] += streak * 6; a[..., 1] += streak * 3
    y = np.arange(S)[:, None]; a = a * (0.85 + 0.15 * (y / S))[..., None]      # darker toward the waterline
    return a
save("metal_sheetpile", sheetpile((92, 58, 40)))
# Cougar Bay (cougar_prep / cougar_build): reed wall (u along the edge, v up: 0 = waterline, 1 = tips), reed bed top, weathered piling wood
def reeds_side():
    r4 = np.random.default_rng(55); a = np.zeros((S, S, 3)); y = (np.arange(S)[::-1] / (S - 1))[:, None]   # row 0 = top of image = tips
    base = np.array([70, 98, 44.]); tip = np.array([168, 160, 104.]); dark = np.array([28, 40, 22.])
    for _ in range(900):                       # individual blades: random column, height, lean, shade
        x0 = r4.integers(0, S); h = r4.uniform(0.55, 1.0); lean = r4.normal(0, 6); w = r4.integers(1, 3); sh = r4.uniform(0.75, 1.2)
        for row in range(S):
            v = 1 - row / (S - 1)
            if v > h: continue
            x = int(x0 + lean * v * v) % S; t = v / h
            c = (base * (1 - t ** 3) + tip * t ** 3) * sh
            a[row, x:x + w] = c
    gap = (a.sum(2) == 0); a[gap] = dark * (0.7 + 0.6 * y.repeat(S, 1)[gap][:, None] * 0)   # the shadowed stand behind the front blades
    a[gap] = dark
    a = a * (0.75 + 0.25 * y)[..., None] ** 0.5 + r4.normal(0, 4, (S, S, 1))
    return a
_rs = reeds_side(); _a = np.full((S, S), 255.0); _yy = np.arange(S)[:, None].repeat(S, 1)
_gap = (np.abs(_rs - np.array([28, 40, 22.])).sum(2) < 30)     # shadow between blades: see-through in the top 45 %, dark green below
_a[_gap & (_yy < S * 0.45)] = 0
_rs[_gap] = np.array([44, 62, 30.])
Image.fromarray(np.dstack([np.clip(_rs, 0, 255), _a]).astype(np.uint8), "RGBA").save(OUT / "reeds_side.png")
def reeds_top():
    r5 = np.random.default_rng(56); a = np.ones((S, S, 3)) * col((104, 112, 62)); a = a + noise(8, 10)[..., None]
    for _ in range(2500):
        x, y_ = r5.integers(0, S, 2); a[y_, x] = col((170, 160, 108))[0, 0] * r5.uniform(0.8, 1.1)
    for _ in range(1200):
        x, y_ = r5.integers(0, S, 2); a[y_, x] = col((40, 56, 30))[0, 0]
    return a
save("reeds_top", reeds_top())
def wood_grey():
    r6 = np.random.default_rng(57); a = np.ones((S, S, 3)) * col((118, 110, 98)); x = np.arange(S)[None, :]
    grain = np.kron(r6.normal(0, 1, (1, 64)), np.ones((S, 4))); a = a + grain[..., None] * 9
    a = a + noise(16, 6)[..., None] + r6.normal(0, 4, (S, S, 1))
    for _ in range(40):                        # checks / cracks along the grain
        c = r6.integers(0, S); y0 = r6.integers(0, S); a[y0:y0 + r6.integers(20, 90), c] *= 0.55
    return a
save("wood_grey", wood_grey())
# grass blade gradient (Cougar Bay tall grass: v = height up the blade): dark wet base -> marsh green -> dry tan tips
def grass_blade():
    v = np.linspace(0, 1, S)[::-1][:, None]          # image row 0 = v 1 = tips
    base, mid, tip = np.array([38, 58, 26.]), np.array([96, 128, 52.]), np.array([186, 170, 112.])
    c = np.where(v[..., None] < 0.55, base + (mid - base) * (v[..., None] / 0.55), mid + (tip - mid) * ((v[..., None] - 0.55) / 0.45) ** 1.6)
    return np.repeat(c, S, axis=1) + np.random.default_rng(58).normal(0, 3, (S, S, 1))
save("grass_blade", grass_blade())
