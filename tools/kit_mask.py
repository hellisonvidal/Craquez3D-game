"""Gera a máscara de uniforme usada para repintar as camisas dos 32 clubes em tempo de execução.

Uso: python3 tools/kit_mask.py [saida_dir] [--debug pasta]

Para cada modelo (Jogador e Goleiro) lê:
  tools/face_regions/{Modelo}.png e {Modelo}_pos.npz   rótulos do rosto e posição 3D (referencial da cabeça) de cada pixel da UV
  Assets/Craquez/Textures/Uniformes/{A_Casa|B_GoleiroCasa}.jpg   textura base (para separar pele de roupa)

e grava Assets/Craquez/Resources/Kits/KitMask_{Modelo}.bytes (gzip):
  int32 largura, int32 altura, depois largura*altura*4 bytes RGBA, uma linha de cada vez, de cima para baixo (como a Texture2D lida na Unity
  em y invertido: a linha 0 do arquivo é o TOPO da imagem; o C# converte):
    R = x (lateral)  : (x + 0.5)         * 255   (-0,5 .. +0,5)
    G = z (altura)   : (z + 0.9) / 1.02  * 255   (-0,9 .. +0,12)
    B = classe       : 0 fora (pele, cabelo, chuteira, vazio) | 1 camisa | 2 manga | 3 calção | 4 meião | 5 gola
    A = sombreado    : 128 = sem alteração; recompõe as dobras do tecido original sobre a cor nova
  y (profundidade) não é gravado: a frente é y > 0, e o escudo é aplicado pela classe/posição x,z e por um bit no B (0x40 = frente).
"""
import gzip, os, struct, sys
import numpy as np
from PIL import Image
from scipy import ndimage

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.join(HERE, '..')
SIZE = 1024
FRONT_BIT = 0x40


def rgb2hsv(im):
    r, g, b = im[..., 0], im[..., 1], im[..., 2]
    mx = im.max(-1); mn = im.min(-1); d = mx - mn
    s = np.where(mx > 0, d / np.maximum(mx, 1e-6), 0); v = mx
    dd = np.maximum(d, 1e-6)
    h = np.where(mx == r, ((g - b) / dd) % 6, np.where(mx == g, (b - r) / dd + 2, (r - g) / dd + 4)) * 60
    h = np.where(d < 1e-6, 0, h)
    return h, s, v


def smooth(x, a, b):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def skin_mask(h, s, v):
    hue = smooth(h, 2, 9) * (1 - smooth(h, 40, 50))
    return hue * smooth(s, 0.10, 0.18) * (1 - smooth(s, 0.62, 0.75)) * smooth(v, 0.18, 0.3)


def build(model, tex_name, keep_details):
    pos = np.load(os.path.join(HERE, 'face_regions', model + '_pos.npz'))['pos'].astype(np.float32)
    if pos.shape[0] != SIZE:
        k = SIZE // pos.shape[0]
        pos = pos.repeat(k, 0).repeat(k, 1)
    lab = np.asarray(Image.open(os.path.join(HERE, 'face_regions', model + '.png')).resize((SIZE, SIZE), Image.NEAREST))
    base = np.asarray(Image.open(os.path.join(ROOT, 'Assets', 'Craquez', 'Textures', 'Uniformes', tex_name)).convert('RGB').resize((SIZE, SIZE), Image.LANCZOS)).astype(np.float32) / 255
    valid = ~np.isnan(pos[..., 0])
    x = np.nan_to_num(pos[..., 0]); y = np.nan_to_num(pos[..., 1]); z = np.nan_to_num(pos[..., 2], nan=9)
    h, s, v = rgb2hsv(base)
    skin = skin_mask(h, s, v) > 0.5
    head = (z > -0.03) | np.isin(lab, [1, 2, 3])
    cloth = valid & ~skin & ~head & (z > -0.80)

    cls = np.zeros((SIZE, SIZE), np.uint8)
    shirt = cloth & (z > -0.40)
    shorts = cloth & (z <= -0.385) & (z > -0.565)
    socks = cloth & (z <= -0.58) & (z > -0.80)
    cls[shirt] = 1
    cls[shirt & (np.abs(x) >= 0.17)] = 2
    cls[shirt & (z > -0.09) & (np.abs(x) < 0.11)] = 5
    cls[shorts] = 3
    cls[socks] = 4

    # cor dominante de cada classe (mediana) e sombreado = luminância relativa; pixels "de detalhe" (listras, logos) saem lisos
    lum = base @ np.array([0.2126, 0.7152, 0.0722], np.float32)
    shade = np.full((SIZE, SIZE), 1.0, np.float32)
    for c in (1, 2, 3, 4, 5):
        m = cls == c
        if not m.any():
            continue
        dom = np.median(base[m], axis=0)
        dist = np.linalg.norm(base - dom, axis=-1)
        near = m & (dist < 0.22)
        dl = max(float(lum[near].mean()) if near.any() else float(lum[m].mean()), 0.05)
        shade[near] = np.clip(lum[near] / dl, 0.55, 1.3)
        if keep_details:
            cls[m & ~near] = 0  # goleiro: luvas, logos e costuras originais ficam como estão
        print(model, 'classe', c, 'pixels', int(m.sum()), 'dominante', np.round(dom, 2))

    # preenche 4 pixels em volta das ilhas (sem vazar a cor antiga nos mipmaps) com o vizinho de roupa mais próximo
    cl = cls > 0
    dist, (iy, ix) = ndimage.distance_transform_edt(~cl, return_indices=True)
    fill = (~cl) & (dist <= 4.0) & ~valid
    cls2 = cls.copy(); xs = x.copy(); zs = z.copy(); ys = y.copy(); shd = shade.copy()
    cls2[fill] = cls[iy[fill], ix[fill]]; xs[fill] = x[iy[fill], ix[fill]]; zs[fill] = z[iy[fill], ix[fill]]
    ys[fill] = y[iy[fill], ix[fill]]; shd[fill] = shade[iy[fill], ix[fill]]
    cls = cls2

    out = np.zeros((SIZE, SIZE, 4), np.uint8)
    out[..., 0] = np.clip((xs + 0.5) * 255 + 0.5, 0, 255).astype(np.uint8)
    out[..., 1] = np.clip((zs + 0.9) / 1.02 * 255 + 0.5, 0, 255).astype(np.uint8)
    out[..., 2] = cls | np.where((ys > 0.0) & (cls > 0), FRONT_BIT, 0).astype(np.uint8)
    out[..., 3] = np.clip(shd * 128 + 0.5, 0, 255).astype(np.uint8)
    return out, pos, base


def save(model, out, dest):
    os.makedirs(dest, exist_ok=True)
    path = os.path.join(dest, 'KitMask_%s.bytes' % model)
    payload = struct.pack('<ii', SIZE, SIZE) + out.tobytes()
    with gzip.GzipFile(path, 'wb', compresslevel=9, mtime=0) as f:
        f.write(payload)
    print('ok', os.path.relpath(path, ROOT), os.path.getsize(path) // 1024, 'KB')


if __name__ == '__main__':
    dest = os.path.join(ROOT, 'Assets', 'Craquez', 'Resources', 'Kits')
    args = [a for a in sys.argv[1:] if not a.startswith('--')]
    if args:
        dest = args[0]
    for model, tex, keep in (('Jogador', 'A_Casa.jpg', False), ('Goleiro', 'B_GoleiroCasa.jpg', True)):
        out, pos, base = build(model, tex, keep)
        save(model, out, dest)
