"""Gerador de uniformes PBR HD do Craquez 3D a partir dos assets 3D originais do Meshy.

Uso:  /usr/bin/python3 -I tools/uniformes.py CORPO_JOGADOR.npz CORPO_GOLEIRO.npz tools/uniformes_ref/Tecido_Fabric026_NormalGL.jpg

Combina as dobras têxteis reais, iluminação ambiente (AO), costuras, chuteiras 3D com cadarços/travas e luvas
acolchoadas dos assets originais (Jogador_Albedo.png e Goleiro_Albedo.png) com os desenhos oficiais de cada
uniforme, relevo normal-map de costura nas bainhas/punhos/gola e mapas MetallicSmoothness foscos no tecido
(eliminando o brilho plástico de "roupa pintada na pele").
"""
import sys, os
import numpy as np
from PIL import Image
from scipy import ndimage

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from raster import raster

ROOT = os.path.join(HERE, '..', 'Assets', 'Craquez')
TEX = os.path.join(ROOT, 'Textures')
OUT = os.path.join(TEX, 'Uniformes')
VIS = os.path.join(ROOT, 'Resources', 'Visuais')
N = 2048


def hexc(h):
    h = h.lstrip('#')
    return np.array([int(h[i:i + 2], 16) for i in (0, 2, 4)], np.float32) / 255.0


def rgb2hsv(im):
    r, g, b = im[..., 0], im[..., 1], im[..., 2]
    mx = im.max(-1)
    mn = im.min(-1)
    d = mx - mn
    s = np.where(mx > 0, d / np.maximum(mx, 1e-6), 0.0)
    dd = np.maximum(d, 1e-6)
    h = np.where(mx == r, ((g - b) / dd) % 6, np.where(mx == g, (b - r) / dd + 2, (r - g) / dd + 4)) * 60.0
    return np.where(d < 1e-6, 0.0, h), s, mx


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def extract_real_cloth_relief(albedo_asset, mask, X, Y, Z, is_gk):
    """Extrai o relevo fotográfico real de dobras, vincos, costuras e AO do asset Meshy, removendo 100% dos números/logos impressos."""
    lum = (0.299 * albedo_asset[..., 0] + 0.587 * albedo_asset[..., 1] + 0.114 * albedo_asset[..., 2]).astype(np.float32)
    h, s, v = rgb2hsv(albedo_asset)

    ax = np.abs(X)
    if is_gk:
        logo_zone = (
            ((Y < -0.01) & (Z > 1.22) & (Z < 1.50) & (ax < 0.14) & ((v > 0.55) | (v < 0.24) | (s < 0.25))) |  # peito (escudo/marca/número)
            ((Z > 0.78) & (Z < 1.04) & (ax > 0.05) & ((v > 0.54) | (v < 0.22) | (s < 0.22))) |                 # número 1 / escudo na coxa
            ((Z > 0.26) & (Z < 0.52) & ((v > 0.54) | (v < 0.18) | (s < 0.25)))                                 # marca/faixa preta do meião
        )
        logo_zone = ndimage.binary_dilation(logo_zone, iterations=4)
    else:
        logo_zone = (
            ((Z > 1.14) & (Z < 1.50) & (ax < 0.16) & ((s < 0.30) & (v > 0.32))) |   # número 10 / marca / escudo frente e costas
            ((Z > 0.72) & (Z < 1.00) & (ax > 0.04) & ((v > 0.30) & ((s < 0.32) | (h < 42)))) |  # escudo/número 10 no calção
            ((Z > 0.22) & (Z < 0.60) & (((v > 0.32) & (s < 0.32)) | (s > 0.30)))                # logo/listras antigas no meião
        )
        logo_zone = ndimage.binary_dilation(logo_zone, iterations=5)

    clean_lum = lum.copy()
    # Inpainting gaussiano suave sobre zonas de logos/números para zerar 100% de fantasmas mantendo o gradiente de volume
    valid_cloth = (~logo_zone).astype(np.float32)
    num_l = ndimage.gaussian_filter(clean_lum * valid_cloth, 11.0)
    den_l = np.maximum(ndimage.gaussian_filter(valid_cloth, 11.0), 1e-3)
    inpainted = num_l / den_l
    clean_lum = np.where(logo_zone, inpainted, clean_lum)

    if not is_gk:
        # Remove degrau cromático das listras vermelhas vs pretas dividindo pela média local de 14 px (mantém 100% das dobras 3D!)
        red_w = np.clip((s - 0.18) / 0.25, 0.0, 1.0) * ((h < 45) | (h > 325))
        red_mask = mask & (red_w > 0.2) & ~logo_zone
        dark_mask = mask & (red_w <= 0.05) & ~logo_zone
        if red_mask.sum() > 300 and dark_mask.sum() > 300:
            med_red = float(np.median(clean_lum[red_mask]))
            med_dark = float(np.median(clean_lum[dark_mask]))
            rw_smooth = ndimage.gaussian_filter(red_w.astype(np.float32), 1.6)
            equalized = clean_lum / np.maximum(med_dark * (1.0 - rw_smooth) + med_red * rw_smooth, 0.06)
            # Remove resíduo fino de borda de listra preservando as dobras naturais da malha
            low_eq = ndimage.gaussian_filter(equalized, 18.0)
            fold_ratio = equalized / np.maximum(low_eq, 0.15)
        else:
            local_mean = ndimage.gaussian_filter(clean_lum, 20.0)
            fold_ratio = clean_lum / np.maximum(local_mean, 0.08)
    else:
        med_gk = float(np.median(clean_lum[mask & ~logo_zone])) if (mask & ~logo_zone).any() else 0.42
        fold_ratio = clean_lum / max(med_gk, 0.08)

    fold_ratio = ndimage.gaussian_filter(fold_ratio, 0.75)
    fold_ratio = np.clip(0.46 + 0.54 * fold_ratio, 0.68, 1.24).astype(np.float32)
    return fold_ratio


def corpo(npz, asset_albedo_path, ref_normal, modelo):
    """Mapa por texel: posição 3D, osso, normais, regiões exatas das peças e relevo real do asset Meshy."""
    d = np.load(npz)
    nomes = list(d['nomes'])
    J = dict(zip(d['juntas_nomes'], d['juntas']))
    uvpx = np.stack([d['uv'][..., 0] * N, (1.0 - d['uv'][..., 1]) * N], -1)
    bmaj = np.array([np.bincount(b).argmax() for b in d['bone']], np.float32)
    nrm = np.cross(d['pos'][:, 1] - d['pos'][:, 0], d['pos'][:, 2] - d['pos'][:, 0])
    nrm /= np.linalg.norm(nrm, axis=1, keepdims=True) + 1e-9
    vals = np.concatenate([d['pos'], np.repeat(bmaj[:, None, None], 3, 1), np.repeat(nrm[:, None, :], 3, 1)], -1)
    P, M = raster(uvpx, vals, N, N)
    idx = ndimage.distance_transform_edt(~M, return_distances=False, return_indices=True)
    P = P[idx[0], idx[1]]

    X, Y, Z = P[..., 0], P[..., 1], P[..., 2]
    B = np.rint(P[..., 3]).astype(int)
    NX, NY, NZ = P[..., 4], P[..., 5], P[..., 6]
    bone = lambda *ns: np.isin(B, [nomes.index(n) for n in ns if n in nomes])

    R = np.asarray(Image.open(asset_albedo_path).convert('RGB').resize((N, N), Image.LANCZOS)).astype(np.float32) / 255.0
    Nb = np.asarray(Image.open(ref_normal).convert('RGB').resize((N, N), Image.LANCZOS)).astype(np.float32) / 255.0
    nb = Nb * 2.0 - 1.0

    zq, zj, zt, zo = J['LeftUpLeg'][2], J['LeftLeg'][2], J['LeftFoot'][2], J['LeftArm'][2]
    z_neck = J['Neck'][2]
    ax = np.abs(X)

    is_gk = (modelo == 'goleiro')
    leg_bones = bone('LeftUpLeg', 'RightUpLeg', 'LeftLeg', 'RightLeg', 'LeftFoot', 'RightFoot', 'LeftToeBase', 'RightToeBase')
    arm_bones = bone('LeftShoulder', 'RightShoulder', 'LeftArm', 'RightArm', 'LeftForeArm', 'RightForeArm', 'LeftHand', 'RightHand')

    neck_y = J['Neck'][1]
    r_neck = np.sqrt(X ** 2 + ((Y - neck_y) * 0.92) ** 2)

    if is_gk:
        pe = leg_bones & (Z < 0.146)
        sock_top = 0.600
        meiao = leg_bones & (Z >= 0.146) & (Z <= sock_top)
        bainha = 1.078
        shorts_z0 = 0.784
        calcao = (Z >= shorts_z0) & (Z <= bainha) & (ax < 0.29) & ~arm_bones
        luva = arm_bones & (ax > 0.624)
        in_collar = (Z <= z_neck + 0.015) & ((Z <= z_neck - 0.028) | (r_neck >= 0.062))
        tronco_cam = (Z > bainha) & in_collar & ~leg_bones & ~luva & (ax <= 0.24)
        cuff_end = 0.624
        manga_cam = (Z > 1.25) & (ax > 0.14) & (ax <= cuff_end) & ~luva & ~leg_bones
        camisa = tronco_cam | manga_cam
    else:
        pe = leg_bones & (Z < 0.144)
        sock_top = 0.594
        meiao = leg_bones & (Z >= 0.144) & (Z <= sock_top)
        bainha = 1.028
        shorts_z0 = 0.734
        calcao = (Z >= shorts_z0) & (Z <= bainha) & (ax < 0.29) & ~arm_bones
        luva = np.zeros((N, N), dtype=bool)
        in_collar = (Z <= z_neck + 0.018) & ((Z <= z_neck - 0.025) | (r_neck >= 0.061))
        tronco_cam = (Z > bainha) & in_collar & ~leg_bones & (ax <= 0.24)
        cuff_end = 0.415
        manga_cam = (Z > 1.24) & (Z <= z_neck + 0.03) & (ax > 0.14) & (ax <= cuff_end) & ~leg_bones
        camisa = tronco_cam | manga_cam

    pele = ~(camisa | calcao | meiao | pe | luva)

    # Limpa qualquer mancha vermelha/preta/colorida residual da roupa original nas bordas da pele (joelho, bíceps, pescoço)!
    h_r, s_r, v_r = rgb2hsv(R)
    non_skin_stain = pele & (
        ((h_r > 52) & (h_r < 342) & (s_r > 0.18)) |
        (((h_r < 12) | (h_r > 342)) & (s_r > 0.42)) |
        ((s_r < 0.12) & (v_r > 0.72)) |
        (v_r < 0.26)
    )
    good_skin = pele & ~non_skin_stain & (v_r > 0.34) & (v_r < 0.85) & (s_r > 0.15) & (s_r < 0.44) & (h_r >= 10) & (h_r <= 44)
    if good_skin.sum() > 200 and non_skin_stain.any():
        med_skin = np.median(R[good_skin], axis=0)
        R_clean = R.copy()
        shade_p = np.clip(0.92 + 0.09 * (-NY) + 0.05 * nb[..., 1], 0.78, 1.10)[..., None]
        R_clean[non_skin_stain] = np.clip(med_skin * shade_p[non_skin_stain], 0.0, 1.0)
        R = R_clean

    pano = camisa | calcao | meiao
    real_folds = extract_real_cloth_relief(R, pano, X, Y, Z, is_gk)

    # Sombras de contato físicas 3D (AO sob a barra da camisa no calção, sob a barra do calção na coxa, sob a gola/punhos/meião!)
    under_shirt_ao = np.where(calcao, 1.0 - 0.24 * np.exp(-np.maximum(0.0, bainha - Z) / 0.022), 1.0)
    under_shorts_ao = np.where(pele & leg_bones & (Z < shorts_z0) & (Z > shorts_z0 - 0.05),
                               1.0 - 0.20 * np.exp(-np.maximum(0.0, shorts_z0 - Z) / 0.016), 1.0)
    under_cuff_ao = np.where(pele & arm_bones & (ax > cuff_end) & (ax < cuff_end + 0.045),
                             1.0 - 0.16 * np.exp(-np.maximum(0.0, ax - cuff_end) / 0.014), 1.0)
    under_sock_ao = np.where(pele & leg_bones & (Z > sock_top) & (Z < sock_top + 0.035),
                             1.0 - 0.14 * np.exp(-np.maximum(0.0, Z - sock_top) / 0.012), 1.0)
    skin_contact_ao = (under_shorts_ao * under_cuff_ao * under_sock_ao).astype(np.float32)

    geom_shade = 0.96 + 0.06 * (-NY) + 0.04 * NZ + 0.07 * (nb[..., 1] * 0.6 + (nb[..., 2] - 0.85))
    groin_ao = np.where(calcao & (ax < 0.055), 0.88, 1.0)
    armpit_ao = np.where(camisa & (ax > 0.11) & (ax < 0.22) & (Z < zo - 0.03), 0.90, 1.0)
    sombra_pano = np.clip(real_folds * geom_shade * under_shirt_ao * groin_ao * armpit_ao, 0.58, 1.24).astype(np.float32)

    return dict(
        P=P, X=X, Y=Y, Z=Z, NX=NX, NY=NY, NZ=NZ, B=B, bone=bone, J=J, R=R, valid=M,
        camisa=camisa, calcao=calcao, meiao=meiao, pe=pe, luva=luva, pele=pele,
        sombra=sombra_pano, skin_ao=skin_contact_ao, bainha=bainha, shorts_z0=shorts_z0,
        sock_top=sock_top, cuff_end=cuff_end, zj=zj, zt=zt, zo=zo,
        z_neck=z_neck, r_neck=r_neck, is_gk=is_gk
    )


def pintar(c, kit):
    """Compõe o uniforme sobre as dobras reais, chuteiras 3D e luvas reais do asset Meshy."""
    X, Y, Z = c['X'], c['Y'], c['Z']
    ax = np.abs(X)
    out = c['R'].copy()

    # Sombra de contato real da roupa projetada na pele logo abaixo das mangas, calção e gola!
    sk = c['pele']
    out[sk] = np.clip(out[sk] * c['skin_ao'][sk, None], 0.0, 1.0)

    # Preserva 100% da luva 3D real do goleiro (palma de látex branca, munhequeira preta, dorso colorido recolorido pro uniforme)
    if c['is_gk'] and c['luva'].any():
        hl, sl, vl = rgb2hsv(out)
        green_glove = c['luva'] & (hl > 65) & (hl < 185) & (sl > 0.18)
        if green_glove.any():
            sh = np.clip(vl / max(float(np.median(vl[green_glove])), 1e-3), 0.60, 1.30)[..., None]
            out[green_glove] = np.clip(kit['camisa'] * sh[green_glove], 0.0, 1.0)

    # ---- Camisa
    cam = np.zeros((N, N, 3), np.float32) + kit['camisa']
    manga = c['camisa'] & (ax > (0.175 if c['is_gk'] else 0.195))
    tronco = c['camisa'] & ~manga

    # Micro-trama esportiva respirável (dry-fit / piquet)
    jacq = 1.0 + 0.025 * np.sin(X * 310.0) * np.sin(Z * 310.0)
    cam *= jacq[..., None]

    if kit.get('listras'):
        lar, per, cor = kit['listras']
        phase = np.abs(np.mod(X + per * 0.5, per) - per * 0.5)
        w = (1.0 - smooth(lar * 0.44, lar * 0.56, phase))[..., None]
        cam = np.where(tronco[..., None], cam * (1.0 - w) + cor * w, cam)
        # Costura sutil nas bordas das listras
        edge_s = tronco & (np.abs(phase - lar * 0.5) < 0.0022)
        cam[edge_s] *= 0.94

    if kit.get('faixa'):
        cor, lar = kit['faixa']
        x0, z0, x1, z1 = -0.17, c['zo'] - 0.01, 0.15, c['bainha'] + 0.03
        k = (z1 - z0) / (x1 - x0)
        dist = np.abs((Z - z0) - k * (X - x0)) / np.sqrt(1.0 + k * k)
        w = (1.0 - smooth(lar * 0.45, lar * 0.53, dist))[..., None]
        # Debrum marinho fino ladeando a faixa diagonal celeste
        piping = (1.0 - smooth(lar * 0.53, lar * 0.59, dist)) * smooth(lar * 0.46, lar * 0.52, dist)
        cam = np.where(tronco[..., None], cam * (1.0 - w) + cor * w, cam)
        if kit.get('faixa_borda') is not None:
            cam = np.where(tronco[..., None], cam * (1.0 - piping[..., None] * 0.7) + kit['faixa_borda'] * (piping[..., None] * 0.7), cam)

    if kit.get('ombros') is not None:
        raglan_line = c['zo'] + 0.045 - 0.55 * (ax - 0.11)
        raglan = c['camisa'] & ((ax > 0.195) | ((ax > 0.11) & (Z > raglan_line)))
        w_rag = ndimage.gaussian_filter(raglan.astype(np.float32), 0.8)[..., None]
        cam = cam * (1.0 - w_rag) + kit['ombros'] * w_rag
        seam_rag = c['camisa'] & (ax > 0.105) & (ax < 0.205) & (np.abs(Z - raglan_line) < 0.0045)
        cam[seam_rag] *= 0.82

    if kit.get('lateral') is not None:
        side = tronco & (np.abs(c['NX']) > 0.74) & (Z < c['zo'] - 0.055)
        cam[side] = kit['lateral']
        seam_side = tronco & (np.abs(np.abs(c['NX']) - 0.74) < 0.035) & (Z < c['zo'] - 0.055)
        cam[seam_side] *= 0.86

    # Escudo bordado multicamadas em alto-relevo no peito esquerdo (+X, frente NY < -0.35)
    if kit.get('escudo') is not None:
        cor_esc, borda_esc = kit['escudo']
        cx_e = 0.068
        cz_e = c['zo'] - 0.048
        dx_e = (X - cx_e) / 0.023
        dz_e = (Z - cz_e) / 0.027
        # Formato clássico de brasão de futebol (arco superior + ponta inferior)
        r_crest = np.hypot(dx_e * np.where(dz_e < 0.0, 1.0 + 0.50 * (-dz_e), 1.0), dz_e)
        front_chest = tronco & (c['NY'] < -0.35) & (dz_e <= 1.05) & (dz_e >= -1.12)
        sh_drop = front_chest & (r_crest <= 1.08) & (r_crest > 0.98)
        sh_outer = front_chest & (r_crest <= 0.98)
        sh_inner = front_chest & (r_crest <= 0.76)
        sh_diag = sh_inner & (np.abs(dx_e + dz_e * 0.55) < 0.22)
        sh_center = front_chest & (np.hypot(dx_e, dz_e - 0.04) <= 0.24)
        cam[sh_drop] *= 0.72  # sombra 3D da borda bordada do escudo
        cam[sh_outer] = borda_esc
        cam[sh_inner] = cor_esc
        cam[sh_diag] = borda_esc * 0.92 + cor_esc * 0.08
        cam[sh_center] = borda_esc

    # Insígnia do fornecedor esportivo bordada no peito direito (-X)
    if kit.get('marca') is not None:
        cx_m = -0.068
        cz_m = c['zo'] - 0.046
        front_m = tronco & (c['NY'] < -0.35)
        wing1 = front_m & (np.abs(X - cx_m) < 0.016) & (np.abs((Z - cz_m) - 0.30 * (X - cx_m)) < 0.0040)
        wing2 = front_m & (np.abs(X - cx_m + 0.003) < 0.012) & (np.abs((Z - cz_m + 0.008) - 0.30 * (X - cx_m)) < 0.0034)
        cam[wing1 | wing2] = kit['marca']

    # Gola olímpica/V canelada com costura dupla e sombra interna
    gola = c['camisa'] & (Z > c['z_neck'] - 0.056) & (c['r_neck'] < 0.091)
    gola_seam = c['camisa'] & (Z > c['z_neck'] - 0.060) & (Z <= c['z_neck'] - 0.054) & (c['r_neck'] < 0.095)
    rib_g = 0.94 + 0.06 * np.sin(np.arctan2(Y, X) * 48.0)
    cam[gola] = kit['gola'] * rib_g[gola, None]
    cam[gola_seam] *= 0.76

    # Punhos canelados nas mangas com pesponto duplo
    cuff_end = c['cuff_end']
    punho = manga & (ax > cuff_end - 0.023)
    punho_seam = manga & (ax > cuff_end - 0.028) & (ax <= cuff_end - 0.023)
    rib_p = 0.95 + 0.05 * np.sin(np.arctan2(Y - c['J']['LeftArm'][1], Z - c['zo']) * 42.0)
    cam[punho] = kit['gola'] * rib_p[punho, None]
    cam[punho_seam] *= 0.78

    # Bainha costurada na barra inferior da camisa (com linha de pesponto a 1.1 cm da borda)
    barra_cam = c['camisa'] & (Z < c['bainha'] + 0.014)
    pesponto_cam = c['camisa'] & (Z >= c['bainha'] + 0.011) & (Z <= c['bainha'] + 0.015)
    cam[barra_cam] *= 0.93
    cam[pesponto_cam] *= 0.80

    out[c['camisa']] = cam[c['camisa']]

    # ---- Calção
    cal = (np.zeros((N, N, 3), np.float32) + kit['calcao']) * (1.0 + 0.016 * np.sin(X * 320.0) * np.sin(Z * 320.0))[..., None]
    reg = c['calcao']
    if reg.any() and kit.get('calcao_faixa') is not None:
        lado = reg & (ax > 0.152) & (np.abs(c['NX']) > 0.72)
        cal[lado] = kit['calcao_faixa']
        barra = reg & (Z < c['shorts_z0'] + 0.018)
        barra_seam = reg & (Z >= c['shorts_z0'] + 0.018) & (Z <= c['shorts_z0'] + 0.022)
        cal[barra] = kit['calcao_faixa']
        cal[barra_seam] *= 0.78
    # Escudo pequeno na perna direita do calção (-X, frente)
    if reg.any() and kit.get('escudo') is not None:
        cor_esc, borda_esc = kit['escudo']
        dx_s = (X - (-0.105)) / 0.017
        dz_s = (Z - (c['shorts_z0'] + 0.058)) / 0.020
        r_sc = np.hypot(dx_s, dz_s)
        sh_s = reg & (c['NY'] < -0.35) & (r_sc <= 1.0)
        sh_si = reg & (c['NY'] < -0.35) & (r_sc <= 0.72)
        cal[sh_s] = borda_esc
        cal[sh_si] = cor_esc

    # Cós elástico frisado no topo do calção
    cos = reg & (Z > c['bainha'] - 0.018)
    rib_cos = 0.86 + 0.06 * np.sin(X * 420.0)
    cal[cos] *= rib_cos[cos, None]
    out[reg] = cal[reg]

    # ---- Meiões canelados com dobra superior estruturada
    mei = (np.zeros((N, N, 3), np.float32) + kit['meiao']) * (1.0 + 0.024 * np.sin(Z * 380.0))[..., None]
    reg = c['meiao']
    if reg.any():
        top = c['sock_top']
        for a, b in kit.get('meiao_barras', []):
            mei[reg & (Z < top - a) & (Z > top - b)] = kit['meiao_barra']
        cuff_fold = reg & (Z < top - 0.068) & (Z > top - 0.074)
        mei[cuff_fold] *= 0.80
    out[reg] = mei[reg]

    # ---- Chuteiras: preserva 100% os cadarços, costuras do cabedal, língua e travas 3D reais do asset Meshy!
    reg = c['pe']
    if reg.any():
        cor, detalhe = kit['chuteira']
        boot_orig = c['R']
        hb, sb, vb = rgb2hsv(boot_orig)
        # No asset original, o cabedal é couro escuro com detalhes/listras coloridas (vermelho no Jogador, branco no Goleiro)
        accent_orig = reg & (((sb > 0.28) & (vb > 0.22)) | ((vb > 0.52) & (Z > 0.022)))
        leather_orig = reg & ~accent_orig
        med_l = float(np.median(vb[leather_orig])) if leather_orig.any() else 0.16
        # Preserva cada cadarço, relevo do couro e brilho das costuras multiplicando pelo contraste real do asset!
        leather_rel = np.clip(vb / max(med_l, 0.05), 0.35, 1.85)[..., None]
        boot_col = np.clip(cor * leather_rel * 0.92 + (leather_rel - 1.0) * 0.06, 0.0, 1.0)
        if accent_orig.any():
            acc_rel = np.clip(vb / max(float(np.median(vb[accent_orig])), 0.15), 0.55, 1.35)[..., None]
            boot_col = np.where(accent_orig[..., None], np.clip(detalhe * acc_rel, 0.0, 1.0), boot_col)
        # Sola e travas inferiores
        sole_mask = reg & (Z < 0.022)
        boot_col = np.where(sole_mask[..., None], np.clip(detalhe * 0.75 * leather_rel, 0.0, 1.0), boot_col)
        out[reg] = boot_col[reg]

    # Aplica as dobras fotográficas reais do asset Meshy + AO físico nas peças de tecido!
    pano = c['camisa'] | c['calcao'] | c['meiao']
    out = np.where(pano[..., None], out * c['sombra'][..., None], out)

    # Preenche margens fora das ilhas UV pelo vizinho válido mais próximo (zero sangramento nos mipmaps!)
    idx = ndimage.distance_transform_edt(~c['valid'], return_distances=False, return_indices=True)
    out = out[idx[0], idx[1]]
    return np.clip(out, 0.0, 1.0)


def recolor_pele(img, c, alvo):
    """Troca o tom da pele (braços, mãos, joelhos, pescoço) preservando poros, músculos e sombra das roupas."""
    if alvo is None:
        return img
    sk = c['pele']
    if not sk.any():
        return img
    med = np.median(img[sk], axis=0) + 1e-3
    ratio = np.clip(img / med, 0.35, 1.65)
    novo = np.clip(np.array(alvo, np.float32)[None, None, :] * ratio, 0.0, 1.0)
    m = ndimage.gaussian_filter(sk.astype(np.float32), 1.0)[..., None]
    return img * (1.0 - m) + novo * m


def tecido_normal_e_pbr(ref_normal, base_normal, pbr_out, c, tecido, periodo=44):
    """Gera Normal Map com trama têxtil + relevo 3D de bainhas/costuras e MetallicSmoothness PBR fosco no tecido."""
    Nb = np.asarray(Image.open(ref_normal).convert('RGB').resize((N, N), Image.LANCZOS)).astype(np.float32) / 255.0
    T0 = np.asarray(Image.open(tecido).convert('RGB').resize((periodo, periodo), Image.LANCZOS)).astype(np.float32) / 255.0
    reps = int(np.ceil(N / periodo))
    Tt = np.tile(T0, (reps, reps, 1))[:N, :N]

    pano = c['camisa'] | c['calcao'] | c['meiao']
    nb = Nb * 2.0 - 1.0
    nt = Tt * 2.0 - 1.0

    # Acrescenta degrau tangente nas bordas das roupas (gola, punhos, barra da camisa, barra do calção e topo do meião)
    hem_height = (
        c['camisa'].astype(np.float32) * 0.55 +
        c['calcao'].astype(np.float32) * 0.42 +
        c['meiao'].astype(np.float32) * 0.45 +
        c['luva'].astype(np.float32) * 0.60
    )
    hem_smooth = ndimage.gaussian_filter(hem_height, 1.4)
    gx_h = (np.roll(hem_smooth, -1, axis=1) - np.roll(hem_smooth, 1, axis=1)) * 3.4
    gy_h = (np.roll(hem_smooth, -1, axis=0) - np.roll(hem_smooth, 1, axis=0)) * 3.4

    weave_w = np.where(pano, 0.62, 0.0)
    nx = nb[..., 0] + nt[..., 0] * weave_w - gx_h
    ny = nb[..., 1] + nt[..., 1] * weave_w + gy_h
    nz = nb[..., 2] * np.where(pano, nt[..., 2], 1.0)
    n = np.stack([nx, ny, nz], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True) + 1e-6
    out_n = n * 0.5 + 0.5
    Image.fromarray((np.clip(out_n, 0.0, 1.0) * 255.0 + 0.5).astype(np.uint8)).save(base_normal)
    print('normal map com tecido e bainhas 3D:', os.path.relpath(base_normal))

    # Gera MetallicSmoothness (2048x2048): tecido esportivo FOSCO (0.17..0.22), pele natural (0.33), couro/luva semi-brilho (0.58)
    sm = np.full((N, N), 0.20, np.float32)
    sm[c['camisa']] = 0.19
    sm[c['calcao']] = 0.18
    sm[c['meiao']] = 0.16
    sm[c['pele']] = 0.34
    sm[c['pe']] = 0.60
    if c['is_gk']:
        sm[c['luva']] = 0.52
    # Variação micro-têxtil sutil da rugosidade acompanhando os fios
    sm = np.clip(sm + np.where(pano, (nt[..., 0] * 0.025), 0.0), 0.08, 0.85)
    sm = ndimage.gaussian_filter(sm, 0.6)
    idx = ndimage.distance_transform_edt(~c['valid'], return_distances=False, return_indices=True)
    sm = sm[idx[0], idx[1]]
    zeros = np.zeros((N, N), np.uint8)
    pbr_rgba = np.dstack([zeros, zeros, zeros, (sm * 255.0 + 0.5).astype(np.uint8)])
    Image.fromarray(pbr_rgba, mode='RGBA').save(pbr_out)
    print('metallic/smoothness PBR calibrado:', os.path.relpath(pbr_out))


def salvar(img, path, size=None, q=94):
    im = Image.fromarray((np.clip(img, 0.0, 1.0) * 255.0 + 0.5).astype(np.uint8))
    if size:
        im = im.resize((size, size), Image.LANCZOS)
    im.save(path, quality=q, subsampling=0)
    print('ok', os.path.relpath(path))


PELES = [None, (0.27, 0.175, 0.125), (0.86, 0.68, 0.55), (0.80, 0.60, 0.45), None, (0.45, 0.30, 0.21), (0.86, 0.68, 0.55), (0.62, 0.44, 0.32)]
CHUTEIRAS = [('#141518', '#e11d2a'), ('#f0f2f5', '#141518'), ('#e8f31c', '#181a1e'), ('#ff6a13', '#181a1e'),
             ('#16171a', '#e2b024'), ('#1f6fff', '#f2f4f7'), ('#c8102e', '#f2f4f7'), ('#2dd4bf', '#181a1e')]

BRANCO, PRETO, OURO = hexc('#f3f4f6'), hexc('#15171b'), hexc('#f5c842')
KITS = {
    # Craquez FC: azul royal clássico com listras alvas, ombros marinhos, escudo bordado dourado, calção marinho
    'A_Casa': dict(camisa=hexc('#1b4fd4'), listras=(0.014, 0.056, BRANCO), ombros=hexc('#13389e'),
                   gola=BRANCO, lateral=hexc('#112f88'),
                   escudo=(hexc('#0e1e54'), OURO), marca=OURO,
                   calcao=hexc('#0f1f56'), calcao_faixa=BRANCO,
                   meiao=hexc('#1b4fd4'), meiao_barras=[(0.024, 0.041), (0.053, 0.068)], meiao_barra=BRANCO),
    # Atlético Celeste: branco gelo com faixa diagonal celeste ladeada em marinho, ombros gelo e escudo celeste/marinho
    'A_Visitante': dict(camisa=hexc('#f1f3f5'), faixa=(hexc('#3fa9e6'), 0.088), faixa_borda=hexc('#0f2e52'),
                        gola=hexc('#3fa9e6'), lateral=hexc('#dce9f5'),
                        escudo=(hexc('#3fa9e6'), hexc('#0f2e52')), marca=hexc('#0f2e52'),
                        calcao=hexc('#0f2e52'), calcao_faixa=hexc('#3fa9e6'),
                        meiao=hexc('#eef2f6'), meiao_barras=[(0.028, 0.054)], meiao_barra=hexc('#3fa9e6')),
    # Arbitragem oficial: grafite/preto com ombros estruturados e vivos amarelo-limão
    'A_Arbitro': dict(camisa=hexc('#181a20'), gola=hexc('#e8f31c'), ombros=hexc('#242830'), lateral=hexc('#111317'),
                      escudo=(hexc('#181a20'), hexc('#e8f31c')), marca=hexc('#e8f31c'),
                      calcao=hexc('#15171b'), calcao_faixa=hexc('#e8f31c'),
                      meiao=hexc('#15171b'), meiao_barras=[(0.026, 0.046)], meiao_barra=hexc('#e8f31c'),
                      chuteira=(PRETO, hexc('#2c3038'))),
}
KITS_GK = {
    # Goleiro Casa: verde esmeralda sobre o jacquard/acolchoado real do Goleiro_Albedo + luvas reais com látex branco
    'B_GoleiroCasa': dict(camisa=hexc('#1b994b'), ombros=hexc('#116330'), gola=PRETO, lateral=hexc('#126c35'),
                          escudo=(hexc('#0f1f56'), OURO), marca=BRANCO,
                          calcao=hexc('#136f37'), calcao_faixa=BRANCO,
                          meiao=hexc('#1b994b'), meiao_barras=[(0.028, 0.052)], meiao_barra=PRETO,
                          chuteira=(PRETO, BRANCO)),
    # Goleiro Visitante: laranja vibrante com mangas/calção grafite sobre o acolchoado real do Goleiro_Albedo + luvas reais
    'B_GoleiroVisitante': dict(camisa=hexc('#ef6c12'), ombros=hexc('#20232a'), gola=PRETO, lateral=hexc('#c2530a'),
                               escudo=(hexc('#3fa9e6'), PRETO), marca=PRETO,
                               calcao=hexc('#191c22'), calcao_faixa=hexc('#ef6c12'),
                               meiao=hexc('#ef6c12'), meiao_barras=[(0.028, 0.052)], meiao_barra=PRETO,
                               chuteira=(PRETO, hexc('#ef6c12'))),
}

if __name__ == '__main__':
    npz_j, npz_g, tecido = sys.argv[1:4]
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(VIS, exist_ok=True)
    REF = os.path.join(HERE, 'uniformes_ref')
    jog_asset = os.path.join(TEX, 'Jogador_Albedo.png')
    gk_asset = os.path.join(REF, 'Goleiro_Albedo_ref.png')
    if not os.path.exists(gk_asset):
        gk_asset = os.path.join(TEX, 'Goleiro_Albedo.png')

    cj = corpo(npz_j, jog_asset, os.path.join(REF, 'Jogador_Normal_ref.png'), 'jogador')
    for nome, kit in KITS.items():
        k = dict(kit)
        k.setdefault('chuteira', (hexc(CHUTEIRAS[0][0]), hexc(CHUTEIRAS[0][1])))
        base = pintar(cj, k)
        salvar(base, os.path.join(OUT, nome + '.jpg'))
        if nome == 'A_Arbitro':
            continue
        for v in range(1, 8):
            kv = dict(kit)
            kv['chuteira'] = (hexc(CHUTEIRAS[v][0]), hexc(CHUTEIRAS[v][1]))
            img = recolor_pele(pintar(cj, kv), cj, PELES[v])
            salvar(img, os.path.join(VIS, '%s_%d.jpg' % (nome, v)), 1024, 92)

    cg = corpo(npz_g, gk_asset, os.path.join(REF, 'Goleiro_Normal_ref.png'), 'goleiro')
    for nome, kit in KITS_GK.items():
        salvar(pintar(cg, kit), os.path.join(OUT, nome + '.jpg'))

    tecido_normal_e_pbr(
        os.path.join(REF, 'Jogador_Normal_ref.png'),
        os.path.join(TEX, 'Jogador_Normal.png'),
        os.path.join(TEX, 'Jogador_MetallicSmoothness.png'),
        cj, tecido
    )
    tecido_normal_e_pbr(
        os.path.join(REF, 'Goleiro_Normal_ref.png'),
        os.path.join(TEX, 'Goleiro_Normal.png'),
        os.path.join(TEX, 'Goleiro_MetallicSmoothness.png'),
        cg, tecido
    )
