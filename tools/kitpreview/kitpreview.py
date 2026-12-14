"""Monta uma folha de contato (frente e costas) dos uniformes pintados por tools/kitpreview (usa a posição 3D de cada pixel da UV).

Uso: python3 tools/kitpreview/kitpreview.py PASTA_SAIDA_DO_KITPREVIEW ARQUIVO.png [ids separados por vírgula] [casa|fora]
"""
import os, sys
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
pos = np.load(os.path.join(HERE, '..', 'face_regions', 'Jogador_pos.npz'))['pos'].astype(np.float32)
SIZE = pos.shape[0]
if SIZE != 1024:
    k = 1024 // SIZE; pos = pos.repeat(k, 0).repeat(k, 1)
valid = ~np.isnan(pos[..., 0])
ys, xs = np.nonzero(valid)
P = pos[ys, xs]
W, H = 250, 500


def render(tex, sign):
    img = np.zeros((H, W, 3), np.uint8) + 34
    ok = P[:, 1] * sign >= -0.02
    order = np.argsort(P[ok, 1] * sign)
    yy = ys[ok][order]; xx = xs[ok][order]; p = P[ok][order]
    px = ((p[:, 0] * sign + 0.5) * W * 0.98).astype(int)
    pz = ((0.12 - p[:, 2]) / 1.02 * H).astype(int)
    m = (px >= 0) & (px < W) & (pz >= 0) & (pz < H)
    img[pz[m], px[m]] = tex[yy[m], xx[m], :3]
    return img


def main():
    d, out = sys.argv[1], sys.argv[2]
    ids = [int(i) for i in sys.argv[3].split(',')] if len(sys.argv) > 3 else list(range(1, 33))
    kind = sys.argv[4] if len(sys.argv) > 4 else 'casa'
    cols = 8
    sheet = np.zeros((((len(ids) + cols - 1) // cols) * H, cols * W * 2 // 1, 3), np.uint8)
    for n, i in enumerate(ids):
        tex = np.frombuffer(open(os.path.join(d, 'kit_%02d_%s.rgba' % (i, kind)), 'rb').read(), np.uint8).reshape(1024, 1024, 4)
        f = render(tex, 1)
        r, c = divmod(n, cols)
        sheet[r * H:(r + 1) * H, c * W:(c + 1) * W] = f
    Image.fromarray(sheet[:, :cols * W]).save(out)
    print('ok', out)


if __name__ == '__main__':
    main()
