from an2 import *
f,cov,pos,tri = pickle.load(open("raw.pkl","rb"))
q = np.round(pos*10).astype(np.int64)   # 10 cm
_,inv = np.unique(q, axis=0, return_inverse=True)
inv = inv.ravel()
nv = inv.max()+1
par = np.arange(nv)
def find(x):
    r=x
    while par[r]!=r: r=par[r]
    while par[x]!=r: par[x],x=r,par[x]
    return r
T = inv[tri]
# vectorised-ish: iterate label propagation
lab = np.arange(nv)
for it in range(60):
    m = np.minimum(np.minimum(lab[T[:,0]],lab[T[:,1]]),lab[T[:,2]])
    new = lab.copy()
    for k in range(3): np.minimum.at(new, T[:,k], m)
    if (new==lab).all(): break
    lab = new
print("iters",it)
cl = lab[T[:,0]]
u,ci = np.unique(cl, return_inverse=True)
print("components", len(u))
np.save("comp.npy", ci)
