using System.Collections.Generic;
using UnityEngine;

namespace Craquez
{
    /// <summary>
    /// Gera em tempo de execução as texturas de uniforme (a partir das texturas-base de pele/rosto) e os escudos
    /// dos clubes, usando o código puro de Core (KitPainter, CrestPainter). Tudo é cacheado e liberado em Limpar().
    /// </summary>
    public static class KitFactory
    {
        static KitMask maskJogador, maskGoleiro;
        static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();
        static readonly Dictionary<int, Texture2D> escudos = new Dictionary<int, Texture2D>();

        static KitMask Mask(bool goleiro)
        {
            if (goleiro ? maskGoleiro != null : maskJogador != null) return goleiro ? maskGoleiro : maskJogador;
            var ta = Resources.Load<TextAsset>(goleiro ? "Kits/KitMask_Goleiro" : "Kits/KitMask_Jogador");
            if (ta == null) return null;
            var m = KitMask.LerGzip(ta.bytes);
            if (goleiro) maskGoleiro = m; else maskJogador = m;
            return m;
        }

        /// <summary>Lê os pixels (RGBA, linha 0 = embaixo) de qualquer textura, sem precisar de Read/Write.</summary>
        static byte[] Ler(Texture2D src, int w, int h)
        {
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var ant = RenderTexture.active;
            Graphics.Blit(src, rt);
            RenderTexture.active = rt;
            var tmp = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            tmp.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tmp.Apply(false);
            RenderTexture.active = ant;
            RenderTexture.ReleaseTemporary(rt);
            var bytes = tmp.GetRawTextureData();
            Object.Destroy(tmp);
            return bytes;
        }

        /// <summary>Uniforme pintado. Retorna a própria base se a máscara não existir.</summary>
        public static Texture2D Uniforme(Texture2D baseTex, string chave, KitDesign kit, int clubId, bool goleiro)
        {
            if (baseTex == null) return null;
            string key = (goleiro ? "G" : "J") + clubId + "_" + chave + "_" + baseTex.name;
            Texture2D t;
            if (cache.TryGetValue(key, out t) && t != null) return t;
            var m = Mask(goleiro);
            if (m == null) return baseTex;
            var px = Ler(baseTex, m.largura, m.altura);
            var esc = goleiro ? null : CrestPainter.Pintar(TeamCatalog.Obter(clubId).escudo, 256);
            KitPainter.Pintar(px, m.largura, m.altura, true, m, kit, esc);
            t = new Texture2D(m.largura, m.altura, TextureFormat.RGBA32, true, false);
            t.name = "Kit_" + key;
            t.LoadRawTextureData(px);
            t.Apply(true, true);
            cache[key] = t;
            return t;
        }

        /// <summary>Escudo do clube (para placar e menus).</summary>
        public static Texture2D Escudo(int clubId)
        {
            Texture2D t;
            if (escudos.TryGetValue(clubId, out t) && t != null) return t;
            var img = CrestPainter.Pintar(TeamCatalog.Obter(clubId).escudo, 128);
            t = new Texture2D(img.largura, img.altura, TextureFormat.RGBA32, false, false);
            // Core grava a linha 0 no topo; a Unity espera a linha 0 embaixo
            var dst = new byte[img.pixels.Length];
            int row = img.largura * 4;
            for (int y = 0; y < img.altura; y++)
                System.Buffer.BlockCopy(img.pixels, (img.altura - 1 - y) * row, dst, y * row, row);
            t.LoadRawTextureData(dst);
            t.Apply(false, true);
            t.wrapMode = TextureWrapMode.Clamp;
            escudos[clubId] = t;
            return t;
        }

        public static void Limpar()
        {
            foreach (var t in cache.Values) if (t != null) Object.Destroy(t);
            cache.Clear();
        }
    }
}
