using System;

namespace Craquez
{
    /// <summary>
    /// Repinta a textura do jogador com o uniforme de um clube (cores, padrão, escudo), usando a máscara 3D do modelo.
    /// Lógica pura: opera sobre bytes RGBA, para ser testada fora da Unity.
    /// </summary>
    public static class KitPainter
    {
        // posição do escudo no peito (lado do coração), em unidades do referencial do modelo
        public const float EscudoX = 0.095f, EscudoZ = -0.165f, EscudoMeio = 0.082f;

        /// <summary>Kit liso de goleiro a partir de uma cor (calção mais escuro, gola e punhos levemente mais escuros).</summary>
        public static KitDesign DesenhoGoleiro(Rgb cor)
        {
            Rgb escuro = new Rgb(cor.r * 0.55f, cor.g * 0.55f, cor.b * 0.55f);
            return new KitDesign { principal = cor, secundaria = cor, detalhe = new Rgb(cor.r * 0.8f, cor.g * 0.8f, cor.b * 0.8f), calcao = escuro, meiao = cor, padrao = PadraoKit.Liso };
        }

        public static bool Secundaria(PadraoKit p, float x, float z, bool manga)
        {
            switch (p)
            {
                case PadraoKit.ListrasVerticais:
                    if (manga) return false;
                    return (((int)Math.Floor((Math.Abs(x) + 0.017f) / 0.034f)) & 1) == 1;
                case PadraoKit.ListrasHorizontais:
                    return (((int)Math.Floor((z + 0.9f) / 0.045f)) & 1) == 1;
                case PadraoKit.Metades:
                    return x > 0f;
                case PadraoKit.Faixa:
                    return !manga && z <= -0.145f && z >= -0.205f;
                case PadraoKit.FaixaDiagonal:
                    return !manga && Math.Abs(x + 0.9f * (z + 0.2f)) < 0.04f;
                case PadraoKit.Quadriculado:
                    return ((((int)Math.Floor(x / 0.045f)) + ((int)Math.Floor(z / 0.045f))) & 1) != 0;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Pinta <paramref name="px"/> (RGBA da textura, w x h). <paramref name="linhaZeroEmbaixo"/> = true para o layout da Unity (GetPixels32).
        /// <paramref name="escudo"/> é opcional (aplicado só nas camisas de linha, na frente do peito).
        /// </summary>
        public static void Pintar(byte[] px, int w, int h, bool linhaZeroEmbaixo, KitMask m, KitDesign kit, ImagemRgba escudo)
        {
            float contraste = Rgb.Distancia(kit.principal, kit.secundaria);
            for (int r = 0; r < h; r++)
            {
                int topo = linhaZeroEmbaixo ? h - 1 - r : r;
                int mr = (int)((long)topo * m.altura / h);
                int rowBase = r * w * 4;
                for (int c = 0; c < w; c++)
                {
                    int mc = (int)((long)c * m.largura / w);
                    int mi = (mr * m.largura + mc) * 4;
                    int cb = m.dados[mi + 2];
                    int cls = cb & 0x3f;
                    if (cls == 0) continue;
                    bool frente = (cb & KitMask.BitFrente) != 0;
                    float x = m.dados[mi] / 255f - 0.5f;
                    float z = m.dados[mi + 1] / 255f * 1.02f - 0.9f;
                    float sombra = m.dados[mi + 3] / 128f;

                    Rgb cor;
                    switch (cls)
                    {
                        case KitMask.Calcao:
                            cor = (Math.Abs(x) > 0.145f && contraste > 0.15f) ? kit.secundaria : kit.calcao; break;
                        case KitMask.Meiao:
                            cor = (z > -0.665f && z < -0.625f && contraste > 0.15f) ? kit.secundaria : kit.meiao; break;
                        case KitMask.Gola:
                            cor = kit.detalhe; break;
                        case KitMask.Manga:
                            if (Math.Abs(x) > 0.205f) cor = kit.detalhe;
                            else cor = Secundaria(kit.padrao, x, z, true) ? kit.secundaria : kit.principal;
                            break;
                        default:
                            cor = Secundaria(kit.padrao, x, z, false) ? kit.secundaria : kit.principal; break;
                    }

                    float k = Math.Min(1.05f, (1f + (sombra - 1f) * 0.45f) * 0.97f);
                    float rr = cor.r * k, gg = cor.g * k, bb = cor.b * k;

                    if (escudo != null && frente && cls == KitMask.Camisa)
                    {
                        float u = (x - EscudoX) / (2f * EscudoMeio) + 0.5f;
                        float v = (z - EscudoZ) / (2f * EscudoMeio) + 0.5f;
                        if (u >= 0f && u < 1f && v >= 0f && v < 1f)
                        {
                            int ex = (int)(u * escudo.largura), ey = (int)((1f - v) * escudo.altura);
                            int ei = (ey * escudo.largura + ex) * 4;
                            float a = escudo.pixels[ei + 3] / 255f;
                            if (a > 0f)
                            {
                                rr = rr * (1f - a) + escudo.pixels[ei] / 255f * a;
                                gg = gg * (1f - a) + escudo.pixels[ei + 1] / 255f * a;
                                bb = bb * (1f - a) + escudo.pixels[ei + 2] / 255f * a;
                            }
                        }
                    }

                    int i = rowBase + c * 4;
                    px[i] = To8(rr); px[i + 1] = To8(gg); px[i + 2] = To8(bb);
                }
            }
        }

        static byte To8(float v) { return (byte)(v <= 0f ? 0 : (v >= 1f ? 255 : (int)(v * 255f + 0.5f))); }
    }
}
