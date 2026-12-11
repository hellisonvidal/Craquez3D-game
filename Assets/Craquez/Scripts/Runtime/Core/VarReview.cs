using System.Collections.Generic;

namespace Craquez
{
    /// <summary>Falta que o árbitro não viu, guardada para eventual revisão do VAR. Lógica pura (testável fora da Unity).</summary>
    public struct VarIncident
    {
        public float tempo;        // instante da falta (segundos)
        public int timeInfrator;   // índice do time do infrator
        public bool naArea;        // dentro da área do infrator
        public float gravidade;    // 0..1
        public int id;             // identificador do incidente
    }

    public enum VarDecisao { Nenhuma, Penalti, VermelhoDireto, FaltaAnulaGol }

    public static class VarReview
    {
        public const float JanelaGol = 12f;        // faltas até 12 s antes do gol podem anulá-lo
        public const float GravidadeMinima = 0.45f;
        public const float GravidadeVermelho = 0.92f;
        public const float AtrasoRevisao = 2.5f;   // espera para revisar incidente sem gol

        /// <summary>Procura falta do time que marcou na janela anterior ao gol. Retorna o índice na lista ou -1.</summary>
        public static int FaltaQueAnulaGol(IList<VarIncident> incidentes, float tempoGol, int timeQueMarcou)
        {
            int melhor = -1;
            float gMax = 0f;
            for (int i = 0; i < incidentes.Count; i++)
            {
                var f = incidentes[i];
                float dt = tempoGol - f.tempo;
                if (f.timeInfrator != timeQueMarcou || dt < 0f || dt > JanelaGol || f.gravidade < GravidadeMinima) continue;
                if (f.gravidade > gMax) { gMax = f.gravidade; melhor = i; }
            }
            return melhor;
        }

        /// <summary>Decisão para incidente sem gol: pênalti (área), vermelho direto (muito grave) ou nada.</summary>
        public static VarDecisao Revisar(VarIncident f)
        {
            if (f.gravidade < GravidadeMinima) return VarDecisao.Nenhuma;
            if (f.naArea) return VarDecisao.Penalti;
            if (f.gravidade >= GravidadeVermelho) return VarDecisao.VermelhoDireto;
            return VarDecisao.Nenhuma;
        }

        /// <summary>Índice de um incidente pendente já maduro para revisão (sem gol), ou -1.</summary>
        public static int ProximoPendente(IList<VarIncident> incidentes, float agora)
        {
            for (int i = 0; i < incidentes.Count; i++)
                if (agora - incidentes[i].tempo >= AtrasoRevisao && Revisar(incidentes[i]) != VarDecisao.Nenhuma) return i;
            return -1;
        }

        /// <summary>Remove incidentes velhos (fora da janela), mantendo a lista pequena.</summary>
        public static void Limpar(List<VarIncident> incidentes, float agora)
        {
            incidentes.RemoveAll(i => agora - i.tempo > 20f);
        }
    }
}
