using System;

namespace Craquez
{
    /// <summary>
    /// Dificuldade da IA adversária. Lógica pura (sem UnityEngine) para poder ser testada fora da Unity.
    /// Níveis 0..2 mantêm o comportamento antigo (Amador, Profissional, Lenda); 3 = Lendário; 4 = Ajustável (slider).
    /// </summary>
    public static class DifficultyProfile
    {
        public const int Amador = 0, Profissional = 1, Lenda = 2, Lendario = 3, Ajustavel = 4;
        public const int NivelMax = 4;
        public const int AjusteMin = 0, AjusteMax = 10, AjustePadrao = 5;

        public static readonly string[] Nomes = { "Amador", "Profissional", "Lenda", "Lendário", "Ajustável" };

        public static int ClampNivel(int nivel) { return Math.Max(0, Math.Min(NivelMax, nivel)); }
        public static int ClampAjuste(int ajuste) { return Math.Max(AjusteMin, Math.Min(AjusteMax, ajuste)); }

        /// <summary>
        /// Escala de habilidade da IA: valores MENORES = IA melhor (reage mais rápido e erra menos),
        /// compatível com <c>TimeInfo.habilidade</c> (1 = Profissional).
        /// </summary>
        public static float Habilidade(int nivel, int ajuste)
        {
            switch (ClampNivel(nivel))
            {
                case Amador: return 1.35f;
                case Profissional: return 1f;
                case Lenda: return 0.8f;
                case Lendario: return 0.62f;
                default:
                    float t = (ClampAjuste(ajuste) - AjusteMin) / (float)(AjusteMax - AjusteMin); // 0 = fácil, 1 = difícil
                    return 1.5f + (0.55f - 1.5f) * t;
            }
        }

        /// <summary>Qualidade média dos atributos do elenco adversário (0..1).</summary>
        public static float QualidadeElenco(float habilidade)
        {
            float t = (1.5f - Clamp(habilidade, 0.5f, 1.5f)) / 1.0f; // 0 = mais fácil, 1 = mais difícil
            return 0.58f + 0.2f * t;
        }

        /// <summary>Intensidade (0..1) com que a IA adaptativa pode reagir ao estilo do usuário.</summary>
        public static float ForcaAdaptacao(int nivel, int ajuste)
        {
            switch (ClampNivel(nivel))
            {
                case Amador: return 0f;
                case Profissional: return 0.5f;
                case Lenda: return 0.8f;
                case Lendario: return 1f;
                default: return ClampAjuste(ajuste) / (float)AjusteMax;
            }
        }

        public static string Rotulo(int nivel, int ajuste)
        {
            nivel = ClampNivel(nivel);
            return nivel == Ajustavel ? Nomes[nivel] + " (" + ClampAjuste(ajuste) + "/" + AjusteMax + ")" : Nomes[nivel];
        }

        static float Clamp(float v, float a, float b) { return v < a ? a : (v > b ? b : v); }
    }
}
