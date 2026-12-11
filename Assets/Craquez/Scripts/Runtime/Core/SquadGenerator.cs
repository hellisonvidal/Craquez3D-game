using System;
using System.Collections.Generic;

namespace Craquez
{
    /// <summary>Mesma ordem de <c>Funcao</c> (converter com cast de int).</summary>
    public enum Posicao { Goleiro, Zagueiro, Lateral, Volante, Meia, MeiaAberto, Ponta, Atacante }

    [Serializable]
    public class AtributosData
    {
        public float velocidade, aceleracao, resistencia, forca, equilibrio;
        public float drible, passe, finalizacao, desarme, cabeceio, visao, posicionamento;

        public float Media
        {
            get { return (velocidade + aceleracao + resistencia + forca + equilibrio + drible + passe + finalizacao + desarme + cabeceio + visao + posicionamento) / 12f; }
        }
    }

    [Serializable]
    public class MentalidadeData
    {
        public float ofensividade, criatividade, disciplina, agressividade, espiritoEquipe, compostura, lideranca;
    }

    [Serializable]
    public class PlayerData
    {
        public string nome;
        public int numero;
        public Posicao posicao;
        public AtributosData atr = new AtributosData();
        public MentalidadeData men = new MentalidadeData();
        public bool craque;   // destaque do elenco
    }

    /// <summary>
    /// Gera o elenco fixo de cada clube a partir do seu perfil. Determinístico (mesmo time = mesmos jogadores),
    /// com atributos e mentalidade diferentes entre os times (perfil de jogo, força e craques próprios).
    /// </summary>
    public static class SquadGenerator
    {
        // 1 goleiro + 21 de linha: cobre qualquer slot das formações e o banco (camisas padrão de cada posição)
        static readonly Posicao[] Plano =
        {
            Posicao.Goleiro,
            Posicao.Zagueiro, Posicao.Zagueiro, Posicao.Zagueiro, Posicao.Zagueiro,
            Posicao.Lateral, Posicao.Lateral, Posicao.Lateral, Posicao.Lateral,
            Posicao.Volante, Posicao.Volante, Posicao.Volante,
            Posicao.Meia, Posicao.Meia, Posicao.Meia,
            Posicao.MeiaAberto, Posicao.MeiaAberto, Posicao.MeiaAberto,
            Posicao.Ponta, Posicao.Ponta, Posicao.Ponta,
            Posicao.Atacante, Posicao.Atacante, Posicao.Atacante
        };

        static readonly Dictionary<Posicao, int[]> Camisas = new Dictionary<Posicao, int[]>
        {
            { Posicao.Goleiro, new[] { 1 } },
            { Posicao.Zagueiro, new[] { 3, 4, 13, 15 } },
            { Posicao.Lateral, new[] { 2, 6, 14, 16 } },
            { Posicao.Volante, new[] { 5, 8, 17 } },
            { Posicao.Meia, new[] { 10, 18, 20 } },
            { Posicao.MeiaAberto, new[] { 7, 21, 22 } },
            { Posicao.Ponta, new[] { 11, 19, 23 } },
            { Posicao.Atacante, new[] { 9, 24, 25 } },
        };

        static float G(Random rng)
        {
            double u1 = Math.Max(1e-9, rng.NextDouble()), u2 = rng.NextDouble();
            return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2));
        }

        static float C(float v) { return Math.Max(0.2f, Math.Min(0.98f, v)); }

        public static List<PlayerData> Gerar(TeamData t)
        {
            var rng = new Random(t.id * 7919 + 104729);
            var usados = new HashSet<string>();
            var lista = new List<PlayerData>();
            var contagem = new Dictionary<Posicao, int>();
            foreach (var pos in Plano)
            {
                int k; contagem.TryGetValue(pos, out k); contagem[pos] = k + 1;
                var p = new PlayerData { posicao = pos, nome = NameBank.Gerar(rng, t.regiaoNomes, usados) };
                p.numero = Camisas[pos][Math.Min(k, Camisas[pos].Length - 1)];
                p.atr = Atributos(t, pos, rng, k);
                p.men = Mentalidade(t, pos, rng);
                lista.Add(p);
            }
            // craques do time: um atacante/ponta/meia ofensivo e um defensor ganham destaque
            MarcarCraque(lista, rng, 0.11f, Posicao.Atacante, Posicao.Ponta, Posicao.Meia);
            MarcarCraque(lista, rng, 0.09f, Posicao.Zagueiro, Posicao.Volante, Posicao.Goleiro);
            return lista;
        }

        static void MarcarCraque(List<PlayerData> l, Random rng, float bonus, params Posicao[] pref)
        {
            var cand = l.FindAll(p => Array.IndexOf(pref, p.posicao) >= 0 && !p.craque);
            if (cand.Count == 0) return;
            var c = cand[rng.Next(cand.Count)];
            c.craque = true;
            var a = c.atr;
            a.velocidade = C(a.velocidade + bonus * 0.5f); a.aceleracao = C(a.aceleracao + bonus * 0.5f);
            a.drible = C(a.drible + bonus); a.passe = C(a.passe + bonus); a.finalizacao = C(a.finalizacao + bonus);
            a.desarme = C(a.desarme + bonus * 0.6f); a.visao = C(a.visao + bonus); a.posicionamento = C(a.posicionamento + bonus * 0.8f);
            a.cabeceio = C(a.cabeceio + bonus * 0.6f); a.forca = C(a.forca + bonus * 0.5f);
            c.men.lideranca = C(c.men.lideranca + 0.15f);
        }

        public static AtributosData Atributos(TeamData t, Posicao f, Random rng, int ordemNaPosicao)
        {
            float b = t.forca - (ordemNaPosicao >= 2 ? 0.03f : 0f); // reservas um pouco abaixo
            Func<float, float, float> R = (centro, espalho) => C(centro + G(rng) * espalho);
            var a = new AtributosData
            {
                velocidade = R(b, 0.09f), aceleracao = R(b, 0.09f), resistencia = R(b, 0.07f), forca = R(b, 0.09f), equilibrio = R(b, 0.08f),
                drible = R(b - 0.05f, 0.09f), passe = R(b, 0.07f), finalizacao = R(b - 0.08f, 0.09f), desarme = R(b - 0.05f, 0.09f),
                cabeceio = R(b - 0.05f, 0.09f), visao = R(b - 0.02f, 0.09f), posicionamento = R(b, 0.07f)
            };
            switch (f)
            {
                case Posicao.Zagueiro: a.desarme += 0.18f; a.forca += 0.15f; a.cabeceio += 0.16f; a.posicionamento += 0.1f; a.drible -= 0.12f; a.finalizacao -= 0.15f; a.velocidade -= 0.05f; break;
                case Posicao.Lateral: a.velocidade += 0.12f; a.resistencia += 0.12f; a.desarme += 0.06f; a.passe += 0.03f; break;
                case Posicao.Volante: a.desarme += 0.14f; a.passe += 0.08f; a.resistencia += 0.1f; a.posicionamento += 0.08f; a.forca += 0.06f; break;
                case Posicao.Meia: a.passe += 0.16f; a.visao += 0.18f; a.drible += 0.1f; a.desarme -= 0.06f; break;
                case Posicao.MeiaAberto: a.velocidade += 0.08f; a.passe += 0.08f; a.drible += 0.1f; a.resistencia += 0.06f; break;
                case Posicao.Ponta: a.velocidade += 0.16f; a.aceleracao += 0.14f; a.drible += 0.16f; a.finalizacao += 0.06f; a.desarme -= 0.12f; break;
                case Posicao.Atacante: a.finalizacao += 0.2f; a.cabeceio += 0.1f; a.forca += 0.05f; a.posicionamento += 0.1f; a.desarme -= 0.15f; break;
                case Posicao.Goleiro: a.posicionamento += 0.12f; a.equilibrio += 0.06f; a.passe -= 0.05f; break;
            }
            AplicarPerfil(a, t.perfil);
            Limitar(a);
            return a;
        }

        /// <summary>O perfil do clube desloca atributos, tornando cada time diferente do outro.</summary>
        static void AplicarPerfil(AtributosData a, PerfilTime p)
        {
            switch (p)
            {
                case PerfilTime.Ofensivo: a.finalizacao += 0.07f; a.drible += 0.05f; a.velocidade += 0.03f; a.desarme -= 0.05f; a.posicionamento -= 0.02f; break;
                case PerfilTime.Defensivo: a.desarme += 0.07f; a.posicionamento += 0.06f; a.forca += 0.03f; a.finalizacao -= 0.05f; a.drible -= 0.03f; break;
                case PerfilTime.Posse: a.passe += 0.07f; a.visao += 0.06f; a.equilibrio += 0.03f; a.velocidade -= 0.03f; a.forca -= 0.02f; break;
                case PerfilTime.Contra: a.velocidade += 0.06f; a.aceleracao += 0.06f; a.finalizacao += 0.03f; a.passe -= 0.02f; a.visao -= 0.02f; break;
                case PerfilTime.Fisico: a.forca += 0.08f; a.resistencia += 0.07f; a.cabeceio += 0.05f; a.drible -= 0.05f; a.aceleracao -= 0.03f; break;
                case PerfilTime.Tecnico: a.drible += 0.08f; a.passe += 0.05f; a.visao += 0.05f; a.forca -= 0.05f; a.resistencia -= 0.02f; break;
                case PerfilTime.Velocista: a.velocidade += 0.08f; a.aceleracao += 0.08f; a.drible += 0.03f; a.forca -= 0.04f; a.cabeceio -= 0.03f; break;
            }
        }

        static void Limitar(AtributosData a)
        {
            a.velocidade = C(a.velocidade); a.aceleracao = C(a.aceleracao); a.resistencia = C(a.resistencia); a.forca = C(a.forca);
            a.equilibrio = C(a.equilibrio); a.drible = C(a.drible); a.passe = C(a.passe); a.finalizacao = C(a.finalizacao);
            a.desarme = C(a.desarme); a.cabeceio = C(a.cabeceio); a.visao = C(a.visao); a.posicionamento = C(a.posicionamento);
        }

        public static MentalidadeData Mentalidade(TeamData t, Posicao f, Random rng)
        {
            bool def = f == Posicao.Zagueiro || f == Posicao.Lateral || f == Posicao.Volante || f == Posicao.Goleiro;
            bool meio = f == Posicao.Meia || f == Posicao.MeiaAberto || f == Posicao.Ponta;
            Func<float, float, float> R = (centro, espalho) => C(centro + G(rng) * espalho);
            var m = new MentalidadeData
            {
                ofensividade = R(def ? 0.35f : (meio ? 0.55f : 0.7f), 0.14f),
                criatividade = R(def ? 0.4f : (meio ? 0.6f : 0.55f), 0.16f),
                disciplina = R(def ? 0.7f : (meio ? 0.55f : 0.5f), 0.14f),
                agressividade = R(def ? 0.65f : (meio ? 0.5f : 0.55f), 0.16f),
                espiritoEquipe = R(def ? 0.7f : (meio ? 0.65f : 0.55f), 0.16f),
                compostura = R(def ? 0.55f : (meio ? 0.55f : 0.6f), 0.14f),
                lideranca = R(def ? 0.55f : (meio ? 0.5f : 0.45f), 0.18f)
            };
            switch (t.perfil)
            {
                case PerfilTime.Ofensivo: m.ofensividade += 0.1f; m.disciplina -= 0.05f; break;
                case PerfilTime.Defensivo: m.ofensividade -= 0.08f; m.disciplina += 0.1f; break;
                case PerfilTime.Posse: m.espiritoEquipe += 0.08f; m.compostura += 0.05f; break;
                case PerfilTime.Contra: m.ofensividade += 0.04f; m.criatividade += 0.05f; break;
                case PerfilTime.Fisico: m.agressividade += 0.1f; break;
                case PerfilTime.Tecnico: m.criatividade += 0.1f; break;
                case PerfilTime.Velocista: m.ofensividade += 0.06f; m.disciplina -= 0.03f; break;
            }
            m.ofensividade = C(m.ofensividade); m.disciplina = C(m.disciplina); m.espiritoEquipe = C(m.espiritoEquipe);
            m.compostura = C(m.compostura); m.criatividade = C(m.criatividade); m.agressividade = C(m.agressividade);
            return m;
        }
    }
}
