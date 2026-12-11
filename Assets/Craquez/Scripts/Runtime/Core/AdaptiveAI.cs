using System;

namespace Craquez
{
    /// <summary>Ajustes táticos sugeridos para a IA (somados aos valores base do time).</summary>
    public struct AdaptiveTactics
    {
        public float pressao, linhaDefensiva, largura;
    }

    /// <summary>
    /// IA que se adapta ao estilo do usuário: observa como ele ataca (passes longos, jogo pelas pontas,
    /// finalizações de longe, posse) e sugere pequenos ajustes táticos para o time adversário.
    /// Lógica pura (sem UnityEngine), testável fora da Unity.
    /// </summary>
    public class AdaptiveAI
    {
        public const int MinAmostras = 8;      // observações mínimas antes de reagir
        public const float MaxAjuste = 0.18f;  // limite de cada ajuste tático

        public int passesCurtos, passesLongos, finalizacoesLonge, finalizacoesPerto;
        public float tempoPosseUsuario, tempoPosseTotal, tempoPelasPontas, tempoNoCentro;

        public int AmostrasPasses { get { return passesCurtos + passesLongos; } }
        public int AmostrasFinalizacoes { get { return finalizacoesLonge + finalizacoesPerto; } }

        public void RegistrarPasse(float distancia) { if (distancia >= 22f) passesLongos++; else passesCurtos++; }

        public void RegistrarFinalizacao(float distanciaDoGol)
        {
            if (distanciaDoGol >= 22f) finalizacoesLonge++; else finalizacoesPerto++;
        }

        /// <summary>Chamar a cada frame/amostra. |z| = distância da linha central do campo; larguraCampo = meia largura.</summary>
        public void RegistrarPosse(bool usuarioComBola, float dt, float zAbs, float meiaLargura)
        {
            tempoPosseTotal += dt;
            if (!usuarioComBola) return;
            tempoPosseUsuario += dt;
            if (zAbs > meiaLargura * 0.55f) tempoPelasPontas += dt; else tempoNoCentro += dt;
        }

        public float ParticipacaoPassesLongos { get { return AmostrasPasses == 0 ? 0f : passesLongos / (float)AmostrasPasses; } }
        public float ParticipacaoPontas
        {
            get { float t = tempoPelasPontas + tempoNoCentro; return t < 1f ? 0.5f : tempoPelasPontas / t; }
        }
        public float ParticipacaoPosse { get { return tempoPosseTotal < 1f ? 0.5f : tempoPosseUsuario / tempoPosseTotal; } }
        public float ParticipacaoChutesLonge
        {
            get { return AmostrasFinalizacoes == 0 ? 0f : finalizacoesLonge / (float)AmostrasFinalizacoes; }
        }

        /// <summary>
        /// Calcula ajustes (positivos ou negativos) para a IA conforme o estilo observado.
        /// forca 0..1 vem de <see cref="DifficultyProfile.ForcaAdaptacao"/>.
        /// </summary>
        public AdaptiveTactics Sugerir(float forca)
        {
            var r = new AdaptiveTactics();
            forca = Math.Max(0f, Math.Min(1f, forca));
            if (forca <= 0f) return r;

            if (AmostrasPasses >= MinAmostras)
            {
                // muita bola longa: recuar a linha defensiva para cobrir as costas da zaga
                r.linhaDefensiva -= (ParticipacaoPassesLongos - 0.4f) * 0.6f;
            }
            if (tempoPosseTotal > 30f)
            {
                // usuário joga com posse e passes curtos: pressionar mais alto
                r.pressao += (ParticipacaoPosse - 0.5f) * 0.5f + (0.5f - ParticipacaoPassesLongos) * 0.2f;
                // jogo pelas pontas: alargar o time para fechar os lados; pelo meio: compactar
                r.largura += (ParticipacaoPontas - 0.5f) * 0.6f;
            }
            if (AmostrasFinalizacoes >= 3)
            {
                // chuta de longe: fechar mais o espaço do chutador
                r.pressao += (ParticipacaoChutesLonge - 0.4f) * 0.25f;
            }

            r.pressao = Limitar(r.pressao * forca);
            r.linhaDefensiva = Limitar(r.linhaDefensiva * forca);
            r.largura = Limitar(r.largura * forca);
            return r;
        }

        static float Limitar(float v) { return Math.Max(-MaxAjuste, Math.Min(MaxAjuste, v)); }

        public void Reiniciar()
        {
            passesCurtos = passesLongos = finalizacoesLonge = finalizacoesPerto = 0;
            tempoPosseUsuario = tempoPosseTotal = tempoPelasPontas = tempoNoCentro = 0f;
        }
    }
}
