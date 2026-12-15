"""AC75 lifting-foil wing/flap/bulb fix, 2026-12-15 (master edit).

Grant ref workspace/ac75/refs/grant-ac75-arm.jpg (raised Luna Rossa foil)
plus refs/foil_arm_wing.jpg and Class Rule Fig 10.1/10.2.
Traced shape: slender long-span wing, strong taper to pointed tips,
small upturned tip fences/winglets, flattened torpedo bulb with extreme
pointed nose forward of the wing, wing set aft on the bulb, one flap
along the full span including the tip bends. Old wing was a straight
diagonal slab, chord 0.95->0.65 m, t/c 0.14, blunt capped tips, small
round bulb (r=0.155) centred on the chord.

Preserved: cant pivots, inboard/outboard tip stations (y 0.85 / 3.911),
draft -5.210, bulb station (y 3.224, z -4.745, s=0.78 per Fig 10.2 box),
arm/trunnion islands incl. exact arm crest (beam 8.434 state), PBR
materials (indices unchanged), UV0 on every new face.
Run: blender -b AC75_master.blend --python fix_foil_wing_2026_12_15.py
"""
import bpy, math
from collections import defaultdict
from mathutils import Vector

# --- traced planform control points (s: 0 inboard tip -> 1 outboard tip)
CHORD = [(0.00,0.16),(0.06,0.30),(0.20,0.47),(0.40,0.60),(0.60,0.70),
         (0.78,0.78),(0.88,0.62),(0.95,0.38),(1.00,0.15)]
X_LE  = [(0.00,0.08),(0.20,0.24),(0.40,0.31),(0.60,0.35),(0.78,0.36),
         (0.88,0.24),(1.00,-0.02)]          # LE sweep, bulb nose ahead
# centreline deviation normal to span chord (gull/flat-spline form)
DEV   = [(0.00,0.00),(0.25,0.055),(0.50,0.045),(0.78,0.00),(0.90,-0.015),(1.00,0.00)]
BULB_S, BULB_Y, BULB_Z = 0.78, 3.224, -4.745
Y0, Z0 = 0.80, -3.27      # base inboard centre (winglet bend reaches tip)
Y1, Z1 = 3.82, -5.347      # base outboard centre (bend reaches y3.911/z-5.21)

def interp(pts, s):
    if s <= pts[0][0]: return pts[0][1]
    if s >= pts[-1][0]: return pts[-1][1]
    for (a,va),(b,vb) in zip(pts, pts[1:]):
        if a <= s <= b:
            t=(s-a)/(b-a); t=t*t*(3-2*t)
            return va+(vb-va)*t
    return pts[-1][1]

def winglet(s):
    """Upturned tip bend along wing normal, last 12% each end."""
    w=0.0
    if s<0.12: w=max(w,0.10*(1-s/0.12)**2)
    if s>0.88: w=max(w,0.14*((s-0.88)/0.12)**2)
    return w

def centre(s):
    y=Y0+s*(Y1-Y0); z=Z0+s*(Z1-Z0)
    # force exact bulb station
    y+= (BULB_Y-(Y0+BULB_S*(Y1-Y0)))*math.exp(-((s-BULB_S)/0.18)**2)
    z+= (BULB_Z-(Z0+BULB_S*(Z1-Z0)))*math.exp(-((s-BULB_S)/0.18)**2)
    ty,tz=(Y1-Y0),(Z1-Z0); m=math.hypot(ty,tz); ny,nz=-tz/m,ty/m
    d=interp(DEV,s)+winglet(s)
    return y+d*ny, z+d*nz, ny, nz

def naca(chord, tr, n=28):
    pts=[]
    for i in range(n//2+1):            # upper LE->TE
        x=i/(n//2)
        yt=5*tr*(0.2969*math.sqrt(x)-0.1260*x-0.3516*x*x+0.2843*x**3-0.1036*x**4)
        pts.append((x*chord, yt*chord))
    for i in range(n//2-1,0,-1):       # lower TE->LE
        x=i/(n//2)
        yt=5*tr*(0.2969*math.sqrt(x)-0.1260*x-0.3516*x*x+0.2843*x**3-0.1036*x**4)
        pts.append((x*chord, -yt*chord))
    return pts

class Builder:
    def __init__(self, inv):
        self.inv=inv; self.verts=[]; self.faces=[]; self.mats=[]; self.uvs=[]
    def v(self, world, uv):
        self.verts.append(tuple(self.inv@Vector(world))); self.uvs.append(uv)
        return len(self.verts)-1
    def face(self, idx, mat):
        self.faces.append(tuple(idx)); self.mats.append(mat)
    def loft(self, rings, ring_uv, mat_fn, cap=True, flip_winding=False):
        ids=[[self.v(p,uv) for p,uv in zip(ring,uvs)] for ring,uvs in zip(rings,ring_uv)]
        for i in range(len(rings)-1):
            for j in range(len(rings[i])):
                j2=(j+1)%len(rings[i])
                f=(ids[i][j],ids[i+1][j],ids[i+1][j2],ids[i][j2])
                self.face(f[::-1] if flip_winding else f, mat_fn(i,j))
        if cap:
            for ring,ids_r,flip in ((rings[0],ids[0],True),(rings[-1],ids[-1],False)):
                c=tuple(sum(p[k] for p in ring)/len(ring) for k in range(3))
                ci=self.v(c,(0.5,0.5))
                for j in range(len(ring)):
                    j2=(j+1)%len(ring)
                    f=(ci,ids_r[j2],ids_r[j]) if flip else (ci,ids_r[j],ids_r[j2])
                    self.face(f[::-1] if flip_winding else f,
                              mat_fn(0 if flip else len(rings)-2,j))
        return ids

def wing_rings(sign, flap=False):
    rings=[]; uvs=[]; ss=[]
    n=57
    for i in range(n):
        s=i/(n-1); ss.append(s)
        y,z,ny,nz=centre(s)
        chord=interp(CHORD,s); x_le=interp(X_LE,s)
        tr=0.085+0.03*math.exp(-((s-BULB_S)/0.25)**2)
        if flap:
            x_le=x_le-0.70*chord-0.012; chord*=0.30; tr=0.10
            y-=0.010*ny; z-=0.010*nz
        else:
            chord*=0.70
        prof=naca(chord,tr)
        ring=[(x_le-cx, sign*(y+cz*ny), z+cz*nz) for cx,cz in prof]
        rings.append(ring)
        uvs.append([(s*4.0, j/(len(prof)-1)) for j in range(len(prof))])
    return rings,uvs,ss

def bulb_rings(sign):
    # flattened torpedo, extreme pointed nose fwd, wing aft on bulb
    stations=[(0.88,0.012,0.010),(0.68,0.085,0.065),(0.42,0.150,0.115),
              (0.12,0.175,0.135),(-0.18,0.165,0.128),(-0.45,0.120,0.095),
              (-0.64,0.060,0.048),(-0.74,0.012,0.010)]
    rings=[];uvs=[]
    for x,ry,rz in stations:
        ring=[];uv=[]
        for j in range(28):
            a=2*math.pi*j/28
            ring.append((x, sign*(BULB_Y+ry*math.cos(a)), BULB_Z+rz*math.sin(a)))
            uv.append(((x+0.74)/1.62, j/28))
        rings.append(ring);uvs.append(uv)
    return rings,uvs

def kept_islands(ob):
    """Arm + trunnion islands of FoilArm_* (discard old wing/bulb)."""
    me=ob.data; adj=defaultdict(set)
    for e in me.edges:
        a,b=e.vertices; adj[a].add(b); adj[b].add(a)
    seen=set(); keep=set()
    for v in range(len(me.vertices)):
        if v in seen: continue
        stack=[v];seen.add(v);comp=[]
        while stack:
            c=stack.pop();comp.append(c)
            for nb in adj[c]:
                if nb not in seen: seen.add(nb);stack.append(nb)
        vs=[ob.matrix_world@me.vertices[i].co for i in comp]
        if max(v.z for v in vs)>0.0:      # arm + trunnion only
            keep.update(comp)
    return keep

def rebuild(ob, sign, with_arm):
    inv=ob.matrix_world.inverted()
    b=Builder(inv)
    if with_arm:
        me=ob.data; keep=kept_islands(ob)
        uv_layer=me.uv_layers.active.data if me.uv_layers.active else None
        remap={}
        for p in me.polygons:
            if not all(v in keep for v in p.vertices): continue
            idx=[]
            for li in p.loop_indices:
                v=me.loops[li].vertex_index
                uv=tuple(uv_layer[li].uv) if uv_layer else (0,0)
                key=(tuple(round(c,6) for c in ob.matrix_world@me.vertices[v].co),uv)
                if key not in remap: remap[key]=b.v(key[0],uv)
                idx.append(remap[key])
            b.face(idx, p.material_index)
        rings,uvs=bulb_rings(sign)
        b.loft(rings,uvs,lambda i,j:1,flip_winding=sign<0)
        rings,uvs,ss=wing_rings(sign,flap=False)
        b.loft(rings,uvs,lambda i,j:2 if (ss[i]<0.05 or ss[i]>0.94) else 1,flip_winding=sign<0)
    else:
        rings,uvs,ss=wing_rings(sign,flap=True)
        b.loft(rings,uvs,lambda i,j:0,flip_winding=sign<0)
        # small streamlined hinge fairings, seated in the hinge gap
        for s in (0.12,0.32,0.52,0.72,0.90):
            y,z,ny,nz=centre(s); chord=interp(CHORD,s)
            xh=interp(X_LE,s)-0.70*chord
            rings2=[];uvs2=[]
            for dx,r in ((0.07,0.004),(0.02,0.020),(-0.05,0.016),(-0.10,0.004)):
                ring=[(xh+dx, sign*(y+r*math.cos(2*math.pi*j/12)),
                       z+r*math.sin(2*math.pi*j/12)) for j in range(12)]
                rings2.append(ring);uvs2.append([(s*4,j/12) for j in range(12)])
            b.loft(rings2,uvs2,lambda i,j:0,flip_winding=sign<0)
    me=bpy.data.meshes.new(ob.name+"_Mesh")
    me.from_pydata(b.verts,[],b.faces); me.update()
    for m in ob.data.materials: me.materials.append(m)
    for p,mi in zip(me.polygons,b.mats):
        p.material_index=mi; p.use_smooth=True
    uv=me.uv_layers.new(name="UVMap")
    for loop in me.loops:
        uv.data[loop.index].uv=b.uvs[loop.vertex_index]
    old=ob.data; ob.data=me
    if old.users==0: bpy.data.meshes.remove(old)
    vs=[ob.matrix_world@v.co for v in me.vertices]
    print(ob.name,"verts",len(vs),"polys",len(me.polygons),
          "y",round(min(v.y for v in vs),3),round(max(v.y for v in vs),3),
          "z",round(min(v.z for v in vs),3),round(max(v.z for v in vs),3),
          "x",round(min(v.x for v in vs),3),round(max(v.x for v in vs),3))

for side,sign in (("Port",1.0),("Stbd",-1.0)):
    rebuild(bpy.data.objects[f"FoilArm_{side}"],sign,True)
    rebuild(bpy.data.objects[f"FoilFlap_{side}"],sign,False)
bpy.ops.wm.save_mainfile()
print("saved",bpy.data.filepath)
