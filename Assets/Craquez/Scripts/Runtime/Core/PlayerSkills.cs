using System;

namespace Craquez
{
    /// <summary>Habilidades especiais de um jogador (lógica pura, sem UnityEngine).</summary>
    [Flags]
    public enum Habilidade
    {
        Nenhuma = 0,
        Trivela = 1,      // chute de três dedos com curva forte
        Chapeu = 2,       // cobertura sobre o goleiro adiantado
        Bomba = 4,        // chute de longa distância potente
        Voleio = 8,       // precisão em bolas no ar
        Frio1x1 = 16,     // frieza no mano a mano com o goleiro
        Driblador = 32    // fintas mais frequentes
    }

    public enum EspecialChute { Nenhum, Trivela, Chapeu, Bomba, Frio1x1 }

    /// <summary>Decisão de chute da IA: tipo base (mesma numeração de <c>TipoChute</c>) e modificadores físicos.</summary>
    public struct EscolhaChute
    {
        public bool usar;           // false = manter a escolha padrão do jogador
        public int tipo;            // 0 Forte, 1 Colocado, 2 Cavadinha, 3 Rasteiro
        public float velocidade;    // multiplicador de velocidade
        public float efeito;        // multiplicador do efeito (spin)
        public float erro;          // multiplicador do erro de pontaria (menor = mais preciso)
        public EspecialChute especial;
    }

    public struct ContextoChute
    {
        public float distanciaGol;
        public float goleiroAdiantado;   // metros do goleiro à linha de gol
        public Habilidade habilidades;
    }

    public static class PlayerSkills
    {
        /// <summary>Deriva as habilidades de forma determinística a partir dos atributos (0..1) e de uma semente (nome/número).</summary>
        public static Habilidade Derivar(float finalizacao, float drible, float forca, float criatividade, float compostura,
                                         float cabeceio, bool ofensivo, int semente)
        {
            float R(int salt) { unchecked { int h = (semente + salt) * 73856093 ^ salt * 19349663; return ((h & 0x7fffffff) % 1000) / 1000f * 0.14f; } }
            var h2 = Habilidade.Nenhuma;
            if (ofensivo && (finalizacao * 0.5f + criatividade * 0.5f) + R(1) > 0.74f) h2 |= Habilidade.Trivela;
            if (ofensivo && finalizacao > 0.6f && (criatividade + compostura) * 0.5f + R(2) > 0.72f) h2 |= Habilidade.Chapeu;
            if ((forca * 0.5f + finalizacao * 0.5f) + R(3) > 0.76f) h2 |= Habilidade.Bomba;
            if ((finalizacao * 0.6f + cabeceio * 0.4f) + R(4) > 0.76f) h2 |= Habilidade.Voleio;
            if (ofensivo && (compostura * 0.6f + finalizacao * 0.4f) + R(5) > 0.78f) h2 |= Habilidade.Frio1x1;
            if (drible + R(6) > 0.78f) h2 |= Habilidade.Driblador;
            return h2;
        }

        public static string Rotulo(Habilidade h)
        {
            if (h == Habilidade.Nenhuma) return "";
            var p = new System.Collections.Generic.List<string>();
            if ((h & Habilidade.Trivela) != 0) p.Add("Trivela");
            if ((h & Habilidade.Chapeu) != 0) p.Add("Chapéu");
            if ((h & Habilidade.Bomba) != 0) p.Add("Bomba");
            if ((h & Habilidade.Voleio) != 0) p.Add("Voleio");
            if ((h & Habilidade.Frio1x1) != 0) p.Add("Frieza");
            if ((h & Habilidade.Driblador) != 0) p.Add("Fintas");
            return string.Join(" • ", p.ToArray());
        }
    }

    public static class ShotChooser
    {
        /// <summary>
        /// Escolhe um chute especial conforme a situação. <paramref name="sorteio"/> é um número 0..1 (injetado para testes determinísticos).
        /// </summary>
        public static EscolhaChute Escolher(ContextoChute c, float sorteio)
        {
            var r = new EscolhaChute { usar = false, velocidade = 1f, efeito = 1f, erro = 1f, especial = EspecialChute.Nenhum };
            var h = c.habilidades;

            if ((h & Habilidade.Chapeu) != 0 && c.goleiroAdiantado > 5f && c.distanciaGol > 6f && c.distanciaGol < 24f && sorteio < 0.75f)
            {
                r.usar = true; r.tipo = 2; r.especial = EspecialChute.Chapeu; r.erro = 0.9f; return r;
            }
            if ((h & Habilidade.Frio1x1) != 0 && c.distanciaGol < 14f && sorteio < 0.8f)
            {
                r.usar = true; r.tipo = 3; r.especial = EspecialChute.Frio1x1; r.erro = 0.65f; return r;
            }
            if ((h & Habilidade.Trivela) != 0 && c.distanciaGol >= 12f && c.distanciaGol <= 28f && sorteio < 0.5f)
            {
                r.usar = true; r.tipo = 1; r.especial = EspecialChute.Trivela; r.efeito = 1.45f; r.erro = 0.95f; return r;
            }
            if ((h & Habilidade.Bomba) != 0 && c.distanciaGol >= 20f && sorteio < 0.7f)
            {
                r.usar = true; r.tipo = 0; r.especial = EspecialChute.Bomba; r.velocidade = 1.12f; r.erro = 1.15f; return r;
            }
            return r;
        }

        public static string Rotulo(EspecialChute e)
        {
            switch (e)
            {
                case EspecialChute.Trivela: return "TRIVELA!";
                case EspecialChute.Chapeu: return "CHAPÉU!";
                case EspecialChute.Bomba: return "BOMBA!";
                case EspecialChute.Frio1x1: return "FRIEZA!";
                default: return "";
            }
        }
    }
}
