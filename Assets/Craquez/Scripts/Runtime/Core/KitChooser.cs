using System;
using System.Collections.Generic;

namespace Craquez
{
    public struct ConfrontoKits
    {
        public KitDesign casa, visitante;
        public Rgb goleiroCasa, goleiroVisitante;
        public bool visitanteUsaReserva;
        public int indiceCasa, indiceVisitante;
    }

    /// <summary>Escolhe uniformes sem confusão de cores entre os dois times (e entre goleiros e árbitro preto).</summary>
    public static class KitChooser
    {
        public const float LimiteConfusao = 0.42f;

        static readonly Rgb[] PaletaGoleiro =
        {
            Rgb.Hex("2E9E4F"), Rgb.Hex("F28C28"), Rgb.Hex("E91E63"), Rgb.Hex("7E57C2"),
            Rgb.Hex("FFEB3B"), Rgb.Hex("4FC3F7"), Rgb.Hex("90A4AE"), Rgb.Hex("212121")
        };

        public static bool Confunde(Rgb a, Rgb b) { return Rgb.Distancia(a, b) < LimiteConfusao; }

        /// <summary>Primeira cor da paleta suficientemente diferente de todas as cores a evitar (senão a mais distante).</summary>
        public static Rgb EscolherGoleiro(params Rgb[] evitar)
        {
            Rgb melhor = PaletaGoleiro[0]; float melhorD = -1f;
            foreach (var c in PaletaGoleiro)
            {
                float d = float.MaxValue;
                foreach (var e in evitar) d = Math.Min(d, Rgb.Distancia(c, e));
                if (d >= LimiteConfusao + 0.1f) return c;
                if (d > melhorD) { melhorD = d; melhor = c; }
            }
            return melhor;
        }

        public static void PreencherGoleiros(TeamData t)
        {
            t.goleiroCasa = EscolherGoleiro(t.casa.principal, t.casa.calcao);
            t.goleiroFora = EscolherGoleiro(t.fora.principal, t.fora.calcao, t.goleiroCasa);
        }

        /// <summary>Sugere o melhor índice de uniforme (0..2) de <paramref name="clube"/> que não confunda com <paramref name="contra"/>.</summary>
        public static int MelhorIndiceSemConflito(TeamData clube, KitDesign contra, int preferido = 0)
        {
            int pref = preferido < 0 ? 0 : (preferido >= TeamData.TotalUniformes ? 0 : preferido);
            if (!Confunde(contra.principal, clube.Uniforme(pref).principal)) return pref;
            for (int i = 0; i < TeamData.TotalUniformes; i++)
                if (!Confunde(contra.principal, clube.Uniforme(i).principal)) return i;
            int melhor = pref;
            float maiorDist = -1f;
            for (int i = 0; i < TeamData.TotalUniformes; i++)
            {
                float d = Rgb.Distancia(contra.principal, clube.Uniforme(i).principal);
                if (d > maiorDist) { maiorDist = d; melhor = i; }
            }
            return melhor;
        }

        /// <summary>O mandante veste o uniforme da casa; o visitante usa reserva ou alternativo só quando as cores se confundem.</summary>
        public static ConfrontoKits Escolher(TeamData mandante, TeamData visitante)
        {
            return Escolher(mandante, visitante, 0, -1);
        }

        /// <summary>
        /// Monta o confronto com índices de uniforme explícitos (0..2) para mandante e visitante.
        /// Índice negativo (-1) escolhe automaticamente um uniforme sem conflito de cores.
        /// </summary>
        public static ConfrontoKits Escolher(TeamData mandante, TeamData visitante, int indiceMandante, int indiceVisitante)
        {
            int ic = (indiceMandante >= 0 && indiceMandante < TeamData.TotalUniformes) ? indiceMandante : 0;
            KitDesign kCasa = mandante.Uniforme(ic);

            int iv;
            if (indiceVisitante >= 0 && indiceVisitante < TeamData.TotalUniformes)
            {
                iv = indiceVisitante;
            }
            else if (indiceMandante < 0)
            {
                // ambos automáticos: mandante titular, visitante titular/reserva/alternativo sem conflito
                iv = MelhorIndiceSemConflito(visitante, kCasa, 0);
            }
            else
            {
                iv = MelhorIndiceSemConflito(visitante, kCasa, 0);
            }

            // se mandante era automático (-1) e visitante foi fixado manualmente, ajusta mandante caso confunda
            if (indiceMandante < 0 && indiceVisitante >= 0 && indiceVisitante < TeamData.TotalUniformes)
            {
                ic = MelhorIndiceSemConflito(mandante, visitante.Uniforme(iv), 0);
                kCasa = mandante.Uniforme(ic);
            }

            KitDesign kVis = visitante.Uniforme(iv);
            var r = new ConfrontoKits
            {
                casa = kCasa,
                visitante = kVis,
                indiceCasa = ic,
                indiceVisitante = iv,
                visitanteUsaReserva = iv != 0,
                goleiroCasa = EscolherGoleiro(kCasa.principal, kVis.principal),
            };
            r.goleiroVisitante = EscolherGoleiro(kVis.principal, kCasa.principal, r.goleiroCasa);
            return r;
        }
    }
}
