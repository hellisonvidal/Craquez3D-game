# Gera texturas procedurais do Craquez 3D (grama, chuva, respingo, poça, rede, nuvens).
import numpy as np, sys
from PIL import Image
OUT=sys.argv[1]
rng=np.random.default_rng(7)
def fbm(n, octaves=5, base=4, seed=0):
    r=np.random.default_rng(seed); acc=np.zeros((n,n)); amp=1; tot=0
    for o in range(octaves):
        f=base*2**o; g=r.random((f+1,f+1)); g[-1,:]=g[0,:]; g[:,-1]=g[:,0]
        x=np.linspace(0,f,n,endpoint=False); i=x.astype(int); t=x-i; t=t*t*(3-2*t)
        a=g[i][:,i]; b=g[i][:,i+1]; c=g[i+1][:,i]; d=g[i+1][:,i+1]
        tx=t[None,:]; ty=t[:,None]
        acc+=amp*((a*(1-tx)+b*tx)*(1-ty)+(c*(1-tx)+d*tx)*ty); tot+=amp; amp*=0.5
    return acc/tot
def save(a,name): Image.fromarray(np.clip(a,0,255).astype(np.uint8)).save(OUT+'/'+name)
def normal_from_height(h,strength):
    gx=(np.roll(h,-1,1)-np.roll(h,1,1))*strength; gy=(np.roll(h,-1,0)-np.roll(h,1,0))*strength
    n=np.dstack([-gx,-gy,np.ones_like(h)]); n/=np.linalg.norm(n,axis=2,keepdims=True)
    return (n*0.5+0.5)*255
N=2048
# grama: blades (ruido de alta frequencia alongado) + manchas (2048x2048 de alta definicao)
blades=rng.random((N,N)); blades=(blades+np.roll(blades,1,0)+np.roll(blades,2,0)+np.roll(blades,3,0))/4
patch=fbm(N,5,4,1); fine=fbm(N,4,64,2)
v=0.55*blades+0.25*fine+0.20*patch
col=np.dstack([42+46*v, 82+72*v, 24+28*v])
save(col,'Grama_Albedo.png')
save(normal_from_height(blades*0.6+fine*0.4,3.2),'Grama_Normal.png')
# bola: relevo de costuras dos gomos + micro-textura sintetica nos paineis a partir de Bola_Albedo.jpg
try:
    ba = np.asarray(Image.open(OUT+'/Bola_Albedo.jpg').convert('RGB').resize((1024,1024), Image.LANCZOS)).astype(np.float32)/255.0
    lum = ba.mean(-1)
    gx_b = np.roll(lum,-1,1)-np.roll(lum,1,1)
    gy_b = np.roll(lum,-1,0)-np.roll(lum,1,0)
    seam = np.clip(np.hypot(gx_b, gy_b)*3.5, 0, 1)
    grain = fbm(1024, 4, 128, 17)*0.08
    h_ball = -seam*0.45 + grain*(1.0 - seam)
    save(normal_from_height(h_ball, 2.2), 'Bola_Normal.png')
    # Metallic=0, Smoothness no canal Alpha: gomos sinteticos brilhantes (0.76) e costuras foscas (0.28)
    sm = np.clip((0.76 - 0.48*seam)*255, 0, 255)
    save(np.dstack([np.zeros((1024,1024)), np.zeros((1024,1024)), np.zeros((1024,1024)), sm]), 'Bola_MetallicSmoothness.png')
    print('bola pbr ok')
except Exception as e:
    print('bola pbr skip:', e)
# ondulacao da poça (normal tileavel)
h=np.zeros((512,512)); yy,xx=np.mgrid[0:512,0:512]
for i in range(40):
    cx,cy=rng.random(2)*512; r0=rng.random()*60+10
    for ox in (-512,0,512):
        for oy in (-512,0,512):
            d=np.hypot(xx-cx-ox,yy-cy-oy); h+=np.sin(d*0.35)*np.exp(-((d-r0)/14)**2)
h+=fbm(512,4,8,3)*2
save(normal_from_height(h,0.6),'Poca_Normal.png')
# gota de chuva (streak) RGBA
W,H=32,256; a=np.zeros((H,W)); x=np.abs(np.linspace(-1,1,W))[None,:]; y=np.linspace(0,1,H)[:,None]
a=np.exp(-(x/0.18)**2)*np.sin(np.pi*y)**0.6
save(np.dstack([np.full((H,W),220),np.full((H,W),230),np.full((H,W),255),a*255]),'Chuva_Gota.png')
# respingo: anel + pontos
S=128; yy,xx=np.mgrid[0:S,0:S]; d=np.hypot(xx-S/2,yy-S/2)/(S/2)
a=np.exp(-((d-0.55)/0.12)**2)*0.9
for i in range(14):
    ang=rng.random()*6.283; rr=0.6+rng.random()*0.3; px=S/2+np.cos(ang)*rr*S/2; py=S/2+np.sin(ang)*rr*S/2
    a+=np.exp(-((xx-px)**2+(yy-py)**2)/(2*2.2**2))
a=np.clip(a,0,1)*(d<1)
save(np.dstack([np.full((S,S),235),np.full((S,S),240),np.full((S,S),255),a*255]),'Respingo.png')
# rede: malha 512x512 de cordão trançado branco com nós nas junções (RGB 255 em toda a textura para não escurecer no mipmap)
S=512; yy,xx=np.mgrid[0:S,0:S].astype(np.float32); cell=64.0
dx=np.minimum(xx%cell, cell-(xx%cell))
dy=np.minimum(yy%cell, cell-(yy%cell))
cord_r=4.6
cord=np.maximum(np.clip(1.35 - dx/cord_r, 0.0, 1.0), np.clip(1.35 - dy/cord_r, 0.0, 1.0))
knot=np.clip(1.45 - np.hypot(dx, dy)/(cord_r*1.55), 0.0, 1.0)
alpha_net=np.clip(np.maximum(cord, knot), 0.0, 1.0)
twist=0.92 + 0.08*np.sin((xx+yy)*0.45)
rgb_net=np.clip(242 + 13*twist, 238, 255)
save(np.dstack([rgb_net, rgb_net, np.full((S,S),255), alpha_net*255]),'Rede.png')
# nuvens: alpha fbm
S=1024; c=fbm(S,6,3,9); c=np.clip((c-0.35)*2.2,0,1)
save(np.dstack([np.full((S,S),255)]*3+[c*255]),'Nuvens.png')
# vinheta de gota na lente / gradiente de UI
S=64; yy,xx=np.mgrid[0:S,0:S]; d=np.hypot(xx-S/2+0.5,yy-S/2+0.5)/(S/2)
save(np.dstack([np.full((S,S),255)]*3+[np.clip(1-d,0,1)**0.5*255]),'UI_Circulo.png')
print('ok')
# anel de pingo de chuva (marca na poça)
S=128; yy,xx=np.mgrid[0:S,0:S]; d=np.hypot(xx-S/2+0.5,yy-S/2+0.5)/(S/2)
a=np.exp(-((d-0.78)/0.07)**2)*0.9+np.exp(-((d-0.5)/0.06)**2)*0.35
a=np.clip(a,0,1)*(d<1)
save(np.dstack([np.full((S,S),235),np.full((S,S),242),np.full((S,S),255),a*255]),'Anel.png')
print('anel ok')
