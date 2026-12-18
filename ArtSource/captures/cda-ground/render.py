import sys, numpy as np
from PIL import Image
sys.path.insert(0,'ArtSource/captures/cda-ground')
import dem_check as D
S=D.S
ortho=np.array(Image.open('ArtSource/captures/cda-ground/near-albedo.jpg').convert('RGB')).astype(np.float32)/255
OW=ortho.shape[0]
Hg=D.Hg.astype(np.float32); W=D.W; half=D.half; px=D.px
def render(cam,yaw_deg,out,w=800,h=300,fov=70,cam_h=1.6,far=1800):
    cx,cz=cam; fy=np.tan(np.radians(fov/2)); aspect=w/h
    u=(np.arange(w)+.5)/w*2-1; v=(np.arange(h)+.5)/h*2-1
    U,V=np.meshgrid(u*fy*aspect,-V if False else -v*fy)
    yaw=np.radians(yaw_deg) # 0 = toward -z (north), + toward +x
    fwd=np.array([np.sin(yaw),0,-np.cos(yaw)]); right=np.array([np.cos(yaw),0,np.sin(yaw)])
    dirs=fwd[None,None,:]+U[...,None]*right+V[...,None]*np.array([0,1,0])
    dirs/=np.linalg.norm(dirs,axis=2,keepdims=True)
    y0=cam_h
    img=np.zeros((h,w,3),np.float32)
    # sky
    t=np.clip(dirs[...,1]*2,0,1)[...,None]
    img[:]=(1-t)*np.array([0.80,0.86,0.92])+t*np.array([0.35,0.58,0.88])
    done=np.zeros((h,w),bool)
    prev_above=np.ones((h,w),bool)
    ts=np.concatenate([np.arange(1,200,1.0),np.arange(200,far,2.0)])
    watercol=np.array([0.10,0.20,0.22],np.float32)
    for t_ in ts:
        P=np.array([cx,y0,cz])[None,None,:]+dirs*t_
        x=P[...,0]; z=P[...,2]
        inb=(np.abs(x)<half-1)&(np.abs(z)<half-1)
        fx=np.clip((x+half)/px-0.5,0,W-1.0001); fz=np.clip((z+half)/px-0.5,0,W-1.0001)
        ix=fx.astype(int); iz=fz.astype(int); tx=fx-ix; tz=fz-iz
        a=Hg
        ht=(a[iz,ix]*(1-tx)+a[iz,ix+1]*tx)*(1-tz)+(a[iz+1,ix]*(1-tx)+a[iz+1,ix+1]*tx)*tz
        hit=(~done)&inb&(P[...,1]<=ht+0.0)
        # water hit
        whit=(~done)&inb&(P[...,1]<=0)&(~hit)
        if hit.any():
            ox=np.clip(((x+half)/(2*half)*OW).astype(int),0,OW-1); oz=np.clip(((z+half)/(2*half)*OW).astype(int),0,OW-1)
            col=ortho[oz,ox]
            # lambert from DEM slope
            gx=(a[iz,np.minimum(ix+1,W-1)]-a[iz,np.maximum(ix-1,0)])/(2*px); gz=(a[np.minimum(iz+1,W-1),ix]-a[np.maximum(iz-1,0),ix])/(2*px)
            n=np.stack([-gx,np.ones_like(gx),-gz],-1); n/=np.linalg.norm(n,axis=2,keepdims=True)
            sun=np.array([0.4,0.7,0.5]); sun/=np.linalg.norm(sun)
            l=np.clip((n*sun).sum(-1),0,1)[...,None]
            img[hit]=(col*(0.35+0.75*l))[hit]
            done|=hit
        if whit.any():
            img[whit]=watercol; done|=whit
        if done.all(): break
    Image.fromarray((np.clip(img,0,1)**(1/1.0)*255).astype(np.uint8)).save(out)
if __name__=='__main__':
    render((850,450),20,'ArtSource/captures/cda-ground/view_nic_before.png')
    render((850,450),-10,'ArtSource/captures/cda-ground/view_citybeach.png')
