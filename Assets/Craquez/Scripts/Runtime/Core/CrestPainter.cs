using System;

namespace Craquez
{
    /// <summary>Desenha o escudo de um clube (forma, padrão e símbolo) proceduralmente. Lógica pura, com suavização 3x3.</summary>
    public static class CrestPainter
    {
        public static ImagemRgba Pintar(CrestDesign d, int tamanho)
        {
            var img = new ImagemRgba { largura = tamanho, altura = tamanho, pixels = new byte[tamanho * tamanho * 4] };
            const int ss = 3;
            for (int y = 0; y < tamanho; y++)
                for (int x = 0; x < tamanho; x++)
                {
                    float ar = 0, ag = 0, ab = 0, aa = 0;
                    for (int sy = 0; sy < ss; sy++)
                        for (int sx = 0; sx < ss; sx++)
                        {
                            float u = ((x + (sx + 0.5f) / ss) / tamanho) * 2f - 1f;
                            float v = 1f - ((y + (sy + 0.5f) / ss) / tamanho) * 2f;
                            Rgb c; float a;
                            Amostra(d, u, v, out c, out a);
                            ar += c.r * a; ag += c.g * a; ab += c.b * a; aa += a;
                        }
                    int i = (y * tamanho + x) * 4;
                    float n = ss * ss;
                    if (aa > 0f) { img.pixels[i] = B(ar / aa); img.pixels[i + 1] = B(ag / aa); img.pixels[i + 2] = B(ab / aa); }
                    img.pixels[i + 3] = B(aa / n);
                }
            return img;
        }

        static byte B(float v) { return (byte)(v <= 0f ? 0 : (v >= 1f ? 255 : (int)(v * 255f + 0.5f))); }

        static void Amostra(CrestDesign d, float u, float v, out Rgb cor, out float alfa)
        {
            cor = d.borda; alfa = 0f;
            if (!Dentro(d.forma, u, v)) return;
            alfa = 1f;
            // Moldura externa + friso interno de contraste para dar acabamento de emblema esportivo
            if (!Dentro(d.forma, u * 1.11f, v * 1.11f))
            {
                float bevel = 1f + (-u * 0.14f + v * 0.16f);
                cor = Escalar(d.borda, bevel);
                return;
            }
            if (!Dentro(d.forma, u * 1.16f, v * 1.16f))
            {
                cor = Escalar(d.borda, 0.58f);
                return;
            }

            float iu = u * 1.16f, iv = v * 1.16f;
            bool segunda = false;
            switch (d.padrao)
            {
                case PadraoEscudo.Faixas: segunda = Math.Abs(iu) < 0.3f; break;
                case PadraoEscudo.Metades: segunda = iu > 0f; break;
                case PadraoEscudo.Diagonal: segunda = iu + iv > 0f; break;
                case PadraoEscudo.Cruzado: segunda = Math.Abs(iu) < 0.17f || Math.Abs(iv - 0.05f) < 0.17f; break;
            }
            cor = segunda ? d.fundo2 : d.fundo;

            float sy = iv - 0.02f;
            if (Simbolo(d.simbolo, iu, sy))
            {
                cor = d.simboloCor;
            }
            else if (Simbolo(d.simbolo, iu * 0.92f, sy * 0.92f))
            {
                // Sombra/contorno sutil ao redor do símbolo central para legibilidade sobre qualquer padrão
                cor = Escalar(cor, 0.62f);
            }

            // Relevo suave (brilho diagonal superior-esquerdo e sombra na ponta inferior)
            float luz = 1f + (-u * 0.10f + v * 0.12f);
            float brilhoFaixa = (u + v > 0.15f && u + v < 0.45f) ? 0.06f : 0f;
            cor = Escalar(cor, luz + brilhoFaixa);
        }

        static Rgb Escalar(Rgb c, float k)
        {
            float r = c.r * k, g = c.g * k, b = c.b * k;
            return new Rgb(r < 0f ? 0f : (r > 1f ? 1f : r), g < 0f ? 0f : (g > 1f ? 1f : g), b < 0f ? 0f : (b > 1f ? 1f : b));
        }

        static bool Dentro(FormaEscudo f, float u, float v)
        {
            switch (f)
            {
                case FormaEscudo.Redondo: return u * u + v * v <= 0.9f * 0.9f;
                case FormaEscudo.Hexagono: { float au = Math.Abs(u), av = Math.Abs(v); return av <= 0.88f && 1.732f * au + av <= 1.76f; }
                case FormaEscudo.Losango: return Math.Abs(u) + Math.Abs(v) <= 0.95f;
                case FormaEscudo.Brasao:
                    {
                        if (v > 0.88f || Math.Abs(u) > 0.82f) return false;
                        if (v >= 0.05f) return !(v > 0.7f && Math.Abs(u) < 0.12f);  // pequena reentrância no topo
                        float t = (v - 0.05f) / 0.95f;
                        return (u * u) / (0.82f * 0.82f) + t * t <= 1f;
                    }
                default: // Clássico: topo reto e ponta embaixo
                    {
                        if (v > 0.9f || v < -0.95f) return false;
                        float w = v >= 0f ? 0.84f : 0.84f * (float)Math.Sqrt(Math.Max(0f, (v + 0.95f) / 0.95f));
                        return Math.Abs(u) <= w;
                    }
            }
        }

        static bool Simbolo(SimboloEscudo s, float u, float v)
        {
            switch (s)
            {
                case SimboloEscudo.Estrela: return Poligono(Estrela, u, v, 1f);
                case SimboloEscudo.Raio: return Poligono(RaioPts, u, v, 1f);
                case SimboloEscudo.Coroa: return Poligono(CoroaPts, u, v, 1f);
                case SimboloEscudo.Montanha: return Poligono(Pico1, u, v, 1f) || Poligono(Pico2, u, v, 1f);
                case SimboloEscudo.Chama: return Poligono(ChamaPts, u, v, 1f);
                case SimboloEscudo.Cruz: return (Math.Abs(u) < 0.14f && Math.Abs(v) < 0.5f) || (Math.Abs(v) < 0.14f && Math.Abs(u) < 0.5f);
                case SimboloEscudo.Anel: { float r = (float)Math.Sqrt(u * u + v * v); return r > 0.27f && r < 0.5f; }
                case SimboloEscudo.Lua: { float a = u * u + v * v; float b = (u - 0.22f) * (u - 0.22f) + (v - 0.06f) * (v - 0.06f); return a < 0.42f * 0.42f && b > 0.36f * 0.36f; }
                case SimboloEscudo.Folha:
                    {
                        float a = (u - 0.28f) * (u - 0.28f) + v * v, b = (u + 0.28f) * (u + 0.28f) + v * v;
                        float rr = 0.52f * 0.52f;
                        bool lente = a < rr && b < rr;
                        return lente;
                    }
                case SimboloEscudo.Onda:
                    {
                        float w = 0.1f * (float)Math.Sin(u * 7f);
                        return Math.Abs(u) < 0.55f && (Math.Abs(v - 0.2f - w) < 0.075f || Math.Abs(v + 0.08f - w) < 0.075f || Math.Abs(v + 0.36f - w) < 0.075f);
                    }
                case SimboloEscudo.Sol:
                    {
                        float r = (float)Math.Sqrt(u * u + v * v);
                        if (r < 0.26f) return true;
                        if (r > 0.58f || r < 0.34f) return false;
                        float ang = (float)Math.Atan2(v, u);
                        float seg = (float)(Math.PI / 4.0);
                        float t = (ang % seg + seg) % seg;
                        return Math.Min(t, seg - t) < 0.2f;
                    }
                case SimboloEscudo.Bola:
                    {
                        float r = (float)Math.Sqrt(u * u + v * v);
                        if (r > 0.5f) return false;
                        if (r > 0.43f) return true;
                        return r < 0.17f || (Math.Abs(u) < 0.03f && v > 0.17f) || (Math.Abs(v - 0.0f) < 0.03f && Math.Abs(u) > 0.17f);
                    }
                default: return false;
            }
        }

        static readonly float[] Estrela = EstrelaPts();
        static float[] EstrelaPts()
        {
            var p = new float[20];
            for (int i = 0; i < 10; i++)
            {
                double a = Math.PI / 2 + i * Math.PI / 5;
                double r = i % 2 == 0 ? 0.56 : 0.23;
                p[i * 2] = (float)(Math.Cos(a) * r); p[i * 2 + 1] = (float)(Math.Sin(a) * r) - 0.03f;
            }
            return p;
        }
        static readonly float[] RaioPts = { 0.12f, 0.58f, -0.26f, -0.04f, -0.02f, -0.04f, -0.14f, -0.58f, 0.28f, 0.06f, 0.04f, 0.06f };
        static readonly float[] CoroaPts = { -0.5f, -0.3f, -0.5f, 0.3f, -0.25f, 0.02f, 0f, 0.4f, 0.25f, 0.02f, 0.5f, 0.3f, 0.5f, -0.3f };
        static readonly float[] Pico1 = { -0.6f, -0.4f, -0.2f, 0.4f, 0.2f, -0.4f };
        static readonly float[] Pico2 = { -0.05f, -0.4f, 0.3f, 0.22f, 0.62f, -0.4f };
        static readonly float[] ChamaPts = { 0f, 0.6f, 0.3f, 0.15f, 0.34f, -0.25f, 0.12f, -0.52f, -0.12f, -0.52f, -0.34f, -0.25f, -0.3f, 0.1f, -0.1f, 0.25f };

        static bool Poligono(float[] p, float u, float v, float escala)
        {
            bool dentro = false;
            int n = p.Length / 2;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                float xi = p[i * 2] * escala, yi = p[i * 2 + 1] * escala, xj = p[j * 2] * escala, yj = p[j * 2 + 1] * escala;
                if (((yi > v) != (yj > v)) && (u < (xj - xi) * (v - yi) / (yj - yi) + xi)) dentro = !dentro;
            }
            return dentro;
        }
    }
}
