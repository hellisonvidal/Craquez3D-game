using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Craquez
{
    public class EstadoJogador
    {
        public string nome;
        public float cansaco;      // 0..1 (acumulado entre jogos)
        public int lesionado;      // jogos que ainda perde
        public int suspenso;       // jogos que ainda perde
        public int amarelos;       // amarelos acumulados (3 = suspensão)
    }

    public class ResultadoJogador
    {
        public string nome;
        public float staminaFinal = 1f;
        public int amarelos;
        public bool expulso;
        public float lesao;
    }

    /// <summary>Estado físico/disciplinar do elenco do usuário ao longo de uma competição (cansaço, lesões, cartões).</summary>
    public class SquadCondition
    {
        public const int AmarelosParaSuspensao = 3;
        public const float LesaoMinima = 0.45f;
        public readonly Dictionary<string, EstadoJogador> estados = new Dictionary<string, EstadoJogador>();

        public EstadoJogador Obter(string nome)
        {
            EstadoJogador e;
            if (!estados.TryGetValue(nome, out e)) { e = new EstadoJogador { nome = nome }; estados[nome] = e; }
            return e;
        }

        public bool Disponivel(string nome)
        {
            EstadoJogador e;
            return !estados.TryGetValue(nome, out e) || (e.lesionado <= 0 && e.suspenso <= 0);
        }

        /// <summary>Stamina inicial na próxima partida (descansado = 1).</summary>
        public float StaminaInicial(string nome)
        {
            EstadoJogador e;
            return estados.TryGetValue(nome, out e) ? 1f - e.cansaco * 0.4f : 1f;
        }

        /// <summary>Atualiza o estado depois de um jogo: quem jogou acumula cartões/cansaço/lesão; quem ficou de fora cumpre pena e descansa.</summary>
        public void AposJogo(IEnumerable<ResultadoJogador> jogaram)
        {
            var jogou = new HashSet<string>();
            foreach (var r in jogaram) jogou.Add(r.nome);
            foreach (var e in estados.Values)
            {
                if (jogou.Contains(e.nome)) continue;
                if (e.suspenso > 0) e.suspenso--;
                if (e.lesionado > 0) e.lesionado--;
                e.cansaco *= 0.4f;
            }
            foreach (var r in jogaram)
            {
                var e = Obter(r.nome);
                e.cansaco = Math.Max(0f, Math.Min(1f, e.cansaco * 0.5f + (1f - r.staminaFinal) * 0.6f));
                if (r.expulso) { e.suspenso += 1; e.amarelos = 0; }
                else
                {
                    e.amarelos += r.amarelos;
                    if (e.amarelos >= AmarelosParaSuspensao) { e.suspenso += 1; e.amarelos = 0; }
                }
                if (r.lesao >= LesaoMinima) e.lesionado = Math.Max(e.lesionado, 1 + (int)((r.lesao - LesaoMinima) * 6f));
            }
        }

        public List<string> Indisponiveis()
        {
            var l = new List<string>();
            foreach (var e in estados.Values)
            {
                if (e.suspenso > 0) l.Add(e.nome + " (suspenso)");
                else if (e.lesionado > 0) l.Add(e.nome + " (lesão, " + e.lesionado + ")");
            }
            l.Sort(StringComparer.Ordinal);
            return l;
        }

        public string Serializar()
        {
            var ci = CultureInfo.InvariantCulture;
            var itens = new List<string>();
            foreach (var e in estados.Values)
                itens.Add(e.nome.Replace("|", " ").Replace(",", " ") + "," + e.cansaco.ToString("0.###", ci) + "," + e.lesionado + "," + e.suspenso + "," + e.amarelos);
            itens.Sort(StringComparer.Ordinal);
            return string.Join("|", itens.ToArray());
        }

        public static SquadCondition Carregar(string texto)
        {
            var c = new SquadCondition();
            if (string.IsNullOrEmpty(texto)) return c;
            foreach (var it in texto.Split('|'))
            {
                var p = it.Split(',');
                if (p.Length < 5) continue;
                float f; int a, b, d;
                if (!float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out f)) continue;
                if (!int.TryParse(p[2], out a) || !int.TryParse(p[3], out b) || !int.TryParse(p[4], out d)) continue;
                c.estados[p[0]] = new EstadoJogador { nome = p[0], cansaco = f, lesionado = a, suspenso = b, amarelos = d };
            }
            return c;
        }
    }
}
