import gzip, struct, numpy as np
def read(path):
    d=gzip.open(path,'rb').read(); o=0
    assert d[:4]==b'FLTG'; ver,n=struct.unpack_from('<II',d,4); o=12
    out=[]
    for k in range(n):
        (L,)=struct.unpack_from('<H',d,o); o+=2; name=d[o:o+L].decode(); o+=L
        flags=d[o]; o+=1; nv,ni=struct.unpack_from('<II',d,o); o+=8
        def f(c):
            nonlocal o
            a=np.frombuffer(d,np.float32,nv*c,o).reshape(nv,c) if c>1 else np.frombuffer(d,np.float32,nv,o); o+=nv*c*4; return a
        pos=f(3); nor=f(3); col=f(3); det=f(1)
        idx=np.frombuffer(d,np.uint32,ni,o).reshape(-1,3); o+=ni*4
        out.append(dict(name=name,flags=flags,pos=pos,nor=nor,col=col,det=det,idx=idx))
    return out
if __name__=='__main__':
    for m in read('Assets/FoilLab/Data/Baked/terrain-ground.bytes'):
        p=m['pos']
        print(m['name'],m['flags'],len(p),'x',p[:,0].min(),p[:,0].max(),'z',p[:,2].min(),p[:,2].max(),'y',p[:,1].min(),p[:,1].max(),'det mean',m['det'].mean(),'col mean',m['col'].mean(0))
