import bpy, bmesh, sys, os, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import web
out=sys.argv[sys.argv.index("--")+1]
me=bpy.data.objects["Buildings"].data
bm=bmesh.new(); bm.from_mesh(me)
seen=set(); res=[]
for v in bm.verts:
    if v.index in seen: continue
    st=[v]; seen.add(v.index); pts=[]
    while st:
        c=st.pop(); pts.append(c.co[:])
        for e in c.link_edges:
            o=e.other_vert(c)
            if o.index not in seen: seen.add(o.index); st.append(o)
    xs=[p[0] for p in pts]; ys=[p[1] for p in pts]; zs=[p[2] for p in pts]
    cx=(min(xs)+max(xs))/2; cy=(min(ys)+max(ys))/2
    wx,wz=web(cx,cy)
    if -320<wx<760 and -700<wz<80: res.append(dict(E=[min(xs),max(xs)],N=[min(ys),max(ys)],z=[min(zs),max(zs)],web=[round(wx),round(wz)]))
json.dump(res,open(out,"w")); print("ISL",len(res))
