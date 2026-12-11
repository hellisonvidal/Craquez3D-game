using UnityEngine;

namespace Craquez
{
    /// <summary>Converte os dados puros dos clubes (Core) para os tipos da Unity.</summary>
    public static class TeamBridge
    {
        public static Color ToColor(Rgb c) { return new Color(c.r, c.g, c.b, 1f); }

        /// <summary>Atributos do elenco; <paramref name="ajuste"/> soma/subtrai (dificuldade da IA).</summary>
        public static Atributos ToAtributos(AtributosData d, float ajuste)
        {
            Atributos a = new Atributos
            {
                velocidade = d.velocidade, aceleracao = d.aceleracao, resistencia = d.resistencia, forca = d.forca, equilibrio = d.equilibrio,
                drible = d.drible, passe = d.passe, finalizacao = d.finalizacao, desarme = d.desarme, cabeceio = d.cabeceio,
                visao = d.visao, posicionamento = d.posicionamento
            };
            if (Mathf.Abs(ajuste) > 0.0001f)
            {
                a.velocidade += ajuste; a.aceleracao += ajuste; a.resistencia += ajuste; a.forca += ajuste; a.equilibrio += ajuste;
                a.drible += ajuste; a.passe += ajuste; a.finalizacao += ajuste; a.desarme += ajuste; a.cabeceio += ajuste;
                a.visao += ajuste; a.posicionamento += ajuste;
            }
            Clamp(a);
            return a;
        }

        static void Clamp(Atributos a)
        {
            a.velocidade = C(a.velocidade); a.aceleracao = C(a.aceleracao); a.resistencia = C(a.resistencia); a.forca = C(a.forca);
            a.equilibrio = C(a.equilibrio); a.drible = C(a.drible); a.passe = C(a.passe); a.finalizacao = C(a.finalizacao);
            a.desarme = C(a.desarme); a.cabeceio = C(a.cabeceio); a.visao = C(a.visao); a.posicionamento = C(a.posicionamento);
        }
        static float C(float v) { return Mathf.Clamp(v, 0.2f, 0.98f); }

        public static Mentalidade ToMentalidade(MentalidadeData d)
        {
            return new Mentalidade
            {
                ofensividade = d.ofensividade, criatividade = d.criatividade, disciplina = d.disciplina, agressividade = d.agressividade,
                espiritoEquipe = d.espiritoEquipe, compostura = d.compostura, lideranca = d.lideranca
            };
        }

        /// <summary>Texto de apoio da seleção de clube (perfil, formação e estrelas).</summary>
        public static string Resumo(TeamData t)
        {
            return t.nome + "  " + new string('★', t.estrelas) + new string('☆', 5 - t.estrelas);
        }

        public static string Detalhe(TeamData t)
        {
            return t.cidade + " • perfil " + t.perfil.ToString().ToLower() + " • " + t.formacao + " • camisa " + t.casa.padrao.ToString().ToLower();
        }
    }
}
