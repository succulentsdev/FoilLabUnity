import bpy,bmesh,math
from mathutils import Vector
from mathutils.bvhtree import BVHTree
BL="C:/Users/Grant/Desktop/FoilLabUnity/FoilLab-hdrp/ArtSource/blend/corsair-f27/F27_master.blend"
bpy.ops.wm.open_mainfile(filepath=BL)
OB=bpy.data.objects
def ss(t): t=min(max(t,0.0),1.0); return t*t*(3-2*t)
h=OB["Hull"]; mw=h.matrix_world
dg=bpy.context.evaluated_depsgraph_get(); bvh=BVHTree.FromObject(h,dg)
X0,X1=1.72,4.05
# measured hull half-beam at the sheer, per x (then smoothed)
xs=[X0+(X1-X0)*i/40 for i in range(41)]
hbh=[]
for x in xs:
    ys=[abs((mw@v.co).y) for v in h.data.vertices if abs((mw@v.co).x-x)<0.06 and (mw@v.co).z>0.85]
    hbh.append(max(ys) if ys else 0.05)
for _ in range(6): hbh=[(hbh[max(i-1,0)]+2*hbh[i]+hbh[min(i+1,40)])/4 for i in range(41)]
hbh[-1]=0.02
def zc(x): return max(1.25-0.17*(x-2.0),1.085)
NY=17
def old_z(x,y):
    r=bvh.ray_cast(Vector((x,y,3.0)),Vector((0,0,-1))); return r[0].z if r[0] is not None else None
grid=[]; 
for i,x in enumerate(xs):
    hb=max(hbh[i]*0.985,0.02); row=[]
    for j in range(NY):
        s=-1+2*j/(NY-1); y=hb*s
        z0=old_z(x,y); row.append([x,y,z0 if z0 is not None else 1.0, hb])
    grid.append(row)
# smoothed old surface (box blur on the grid, 4 passes) as the floor the skin must clear
oz=[[c[2] for c in r] for r in grid]
for _ in range(4):
    oz=[[ (oz[max(i-1,0)][j]+oz[min(i+1,40)][j]+oz[i][max(j-1,0)]+oz[i][min(j+1,NY-1)]+2*oz[i][j])/6 for j in range(NY)] for i in range(41)]
raw=[[c[2] for c in r] for r in grid]
rimz=[max(oz[i][0],oz[i][NY-1])+0.012 for i in range(41)]
for _ in range(5): rimz=[(rimz[max(i-1,0)]+2*rimz[i]+rimz[min(i+1,40)])/4 for i in range(41)]
bm=bmesh.new(); V=[]
for i,r in enumerate(grid):
    row=[]
    for j,c in enumerate(r):
        x,y,_,hb=c; u=abs(y)/hb
        zcx=max(zc(x),rimz[i]+0.02)
        g=zcx-(zcx-rimz[i])*u*u                      # crown that lands exactly on the sheer
        w=ss((x-1.72)/0.40)
        nb=max(raw[min(max(i+di,0),40)][min(max(j+dj,0),NY-1)] for di in (-1,0,1) for dj in (-1,0,1))
        floor=nb+0.006 if u<=0.6 else oz[i][j]
        z=max(g,floor) if u<=0.6 else floor+(g-floor)*w
        if u<=0.6 and w<1: z=max(z,floor)
        row.append(bm.verts.new((x,y,z)))
    V.append(row)
for i in range(40):
    for j in range(NY-1):
        f=bm.faces.new((V[i][j],V[i][j+1],V[i+1][j+1],V[i+1][j])); f.smooth=True
# skirt: drop the outer edge down onto the old rim so there is no gap
for side in (0,NY-1):
    for i in range(40):
        a,b=V[i][side],V[i+1][side]
        a2=bm.verts.new((a.co.x,a.co.y*1.0,a.co.z-0.16)); b2=bm.verts.new((b.co.x,b.co.y*1.0,b.co.z-0.16))
        f=bm.faces.new((a,b,b2,a2) if side==0 else (b,a,a2,b2)); f.smooth=True
bmesh.ops.recalc_face_normals(bm,faces=bm.faces)
for f in bm.faces:
    if f.normal.z<0 and f in [ff for ff in bm.faces if abs(ff.normal.z)>0.7]: f.normal_flip()
me=bpy.data.meshes.new("Foredeck_Skin"); bm.to_mesh(me); bm.free()
me.materials.append(bpy.data.materials["F27_WhiteGelcoat"]); me.shade_smooth()
sk=bpy.data.objects.new("Foredeck_Skin",me); bpy.context.scene.collection.objects.link(sk)
sk.parent=OB["CorsairF27"]; sk.matrix_parent_inverse=OB["CorsairF27"].matrix_world.inverted()
# drop the old hull deck under the skin (no z-fight): upward faces, x>=1.78, well inside the sheer
hb_of=lambda x: hbh[min(max(int(round((x-X0)/(X1-X0)*40)),0),40)]
bmh=bmesh.new(); bmh.from_mesh(h.data); kill=[]
for f in bmh.faces:
    c=f.calc_center_median()
    if c.x>=1.78 and c.z>0.9 and f.normal.z>0.4 and abs(c.y)<hb_of(c.x)*0.90 and c.x<4.1: kill.append(f)
print("old deck faces removed",len(kill)); bmesh.ops.delete(bmh,geom=kill,context="FACES"); bmh.to_mesh(h.data); bmh.free(); h.data.update()
# pad + hatch ride the skin
_b=bmesh.new(); _b.from_mesh(sk.data); _b.transform(sk.matrix_world); bvh2=BVHTree.FromBMesh(_b)
def sz(x,y):
    r=bvh2.ray_cast(Vector((x,y,3.0)),Vector((0,0,-1))); return r[0].z if r[0] is not None else None
pad=OB["NonSkid_Foredeck"]; pw=pad.matrix_world; pwi=pw.inverted(); n=0
for v in pad.data.vertices:
    p=pw@v.co; z=sz(p.x,p.y)
    if z is not None: p.z=z+0.004; v.co=pwi@p; n+=1
pad.data.update(); print("pad",n)
old=OB.get("Foredeck_Hatch")
if old: bpy.data.objects.remove(old,do_unlink=True)
CX,A,B,R=2.45,0.28,0.23,0.055
def rr(a,b,r,seg=6):
    pts=[]
    for cx,cy,a0 in ((a-r,b-r,0),(-(a-r),b-r,90),(-(a-r),-(b-r),180),(a-r,-(b-r),270)):
        for i in range(seg+1):
            t=math.radians(a0+90*i/seg); pts.append((cx+r*math.cos(t),cy+r*math.sin(t)))
    return pts
bm=bmesh.new(); rings=[]
spec=[(0.0,0.003),(0.012,0.018),(0.045,0.024),(0.053,0.012),(0.080,0.016)]
for d,hh in spec:
    rings.append([bm.verts.new((CX+x,y,(sz(CX+x,y) or 1.1)+hh)) for x,y in rr(A-d,B-d,max(R-d,0.012))])
for i in range(len(rings)-1):
    for j in range(len(rings[i])):
        k=(j+1)%len(rings[i]); f=bm.faces.new((rings[i][j],rings[i][k],rings[i+1][k],rings[i+1][j])); f.material_index=0 if i<3 else 1
bm.faces.new(rings[-1]).material_index=1
bmesh.ops.recalc_face_normals(bm,faces=bm.faces)
for f in bm.faces:
    if f.normal.z<0: f.normal_flip()
hm=bpy.data.meshes.new("Foredeck_Hatch"); bm.to_mesh(hm); bm.free()
hm.materials.append(bpy.data.materials["F27_WhiteGelcoat"]); hm.materials.append(bpy.data.materials["F27_TintedGlass"]); hm.shade_smooth()
ho=bpy.data.objects.new("Foredeck_Hatch",hm); bpy.context.scene.collection.objects.link(ho)
ho.parent=OB["CorsairF27"]; ho.matrix_parent_inverse=OB["CorsairF27"].matrix_world.inverted()
bpy.ops.file.pack_all(); bpy.ops.wm.save_as_mainfile(filepath=BL,compress=True)
