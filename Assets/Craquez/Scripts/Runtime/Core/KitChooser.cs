using System;
using System.Collections.Generic;

namespace Craquez
{
    public struct ConfrontoKits
    {
        public KitDesign casa, visitante;
        public Rgb goleiroCasa, goleiroVisitante;
        public bool visitanteUsaReserva;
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

        /// <summary>O mandante veste o uniforme da casa; o visitante usa o reserva só quando as cores se confundem.</summary>
        public static ConfrontoKits Escolher(TeamData mandante, TeamData visitante)
        {
            var r = new ConfrontoKits { casa = mandante.casa };
            bool confunde = Confunde(mandante.casa.principal, visitante.casa.principal);
            r.visitante = confunde ? visitante.fora : visitante.casa;
            if (confunde && Confunde(mandante.casa.principal, visitante.fora.principal)) r.visitante = visitante.casa; // reserva também confunde
            r.visitanteUsaReserva = confunde;
            r.goleiroCasa = EscolherGoleiro(r.casa.principal, r.visitante.principal);
            r.goleiroVisitante = EscolherGoleiro(r.visitante.principal, r.casa.principal, r.goleiroCasa);
            return r;
        }
    }
}
