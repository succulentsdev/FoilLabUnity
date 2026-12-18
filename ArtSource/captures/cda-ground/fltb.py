import gzip, struct, numpy as np, json
ET={0:('f',4),1:('B',1),2:('H',2),3:('I',4),4:('b',1),5:('h',2),6:('i',4)}
class R:
    def __init__(s,d): s.d=d; s.o=0
    def u8(s): v=s.d[s.o]; s.o+=1; return v
    def u16(s): v=struct.unpack_from('<H',s.d,s.o)[0]; s.o+=2; return v
    def u32(s): v=struct.unpack_from('<I',s.d,s.o)[0]; s.o+=4; return v
    def i32(s): v=struct.unpack_from('<i',s.d,s.o)[0]; s.o+=4; return v
    def st(s): n=s.u16(); v=s.d[s.o:s.o+n].decode(); s.o+=n; return v
    def f(s,n): v=np.frombuffer(s.d,np.float32,n,s.o).copy(); s.o+=n*4; return v
def read(path):
    r=R(gzip.open(path,'rb').read()); assert r.d[:4]==b'FLTB'; r.o=4
    ver=r.u32(); q=r.st(); n=r.u32(); meshes=[]
    for k in range(n):
        m={}; m['name']=r.st(); m['kind']=r.u8(); m['flags']=r.u32(); r.i32(); m['matrix']=r.f(16); m['mat']=r.u16()
        m['attrs']={}
        for a in range(r.u8()):
            nm=r.st(); t=r.u8(); isz=r.u8(); r.u8(); mpa=r.u8(); cnt=r.u32(); c,b=ET[t]
            arr=np.frombuffer(r.d,np.dtype('<'+c),cnt*isz,r.o).reshape(cnt,isz).copy(); r.o+=cnt*isz*b; m['attrs'][nm]=arr
        it=r.u8(); ni=r.u32()
        if it in (2,3):
            c,b=ET[it]; m['index']=np.frombuffer(r.d,np.dtype('<'+c),ni,r.o).astype(np.uint32); r.o+=ni*b
        else: m['index']=None
        ng=r.u32(); m['groups']=[(r.u32(),r.u32(),r.u32()) for _ in range(ng)]
        if m['kind']==1:
            ic=r.u32(); m['imat']=r.f(16*ic).reshape(ic,16)
            if r.u8(): r.f(3*ic)
        if ver>=2: m['extra']=r.st()
        meshes.append(m)
    return meshes
if __name__=='__main__':
    import sys
    for m in read(sys.argv[1]):
        p=m['attrs'].get('position'); 
        print('%-34s kind%d verts=%7d tris=%7d inst=%s mat=%d'%(m['name'],m['kind'],0 if p is None else len(p),0 if m['index'] is None else len(m['index'])//3,len(m['imat']) if 'imat' in m else '-',m['mat']))
