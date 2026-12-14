using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Craquez
{
    public enum TipoCompeticao { Campeonato, Copa }

    public class JogoCompeticao
    {
        public int casa, fora;            // ids de clube
        public int golsCasa, golsFora;
        public int penCasa, penFora;      // só na Copa, quando empata
        public bool jogado;

        public int Vencedor
        {
            get
            {
                if (!jogado) return 0;
                if (golsCasa != golsFora) return golsCasa > golsFora ? casa : fora;
                if (penCasa != penFora) return penCasa > penFora ? casa : fora;
                return 0;
            }
        }
    }

    public class LinhaTabela
    {
        public int clube, jogos, vitorias, empates, derrotas, golsPro, golsContra;
        public int Pontos { get { return vitorias * 3 + empates; } }
        public int Saldo { get { return golsPro - golsContra; } }
    }

    /// <summary>
    /// Campeonato (pontos corridos, turno único) ou Copa (mata-mata). Puro, sem Unity:
    /// guarda os confrontos, simula as partidas entre times da IA e serializa para texto (para salvar).
    /// </summary>
    public class Competition
    {
        public TipoCompeticao tipo;
        public int usuario;
        public int semente;
        public List<int> clubes = new List<int>();
        public List<List<JogoCompeticao>> rodadas = new List<List<JogoCompeticao>>();
        public int rodadaAtual;
        public SquadCondition condicao = new SquadCondition();

        // ---------------------------------------------------------------- criação

        /// <summary>Sorteia <paramref name="n"/> clubes (com o do usuário) e monta o calendário.</summary>
        public static Competition Criar(TipoCompeticao tipo, int usuario, int n, int semente)
        {
            var rng = new Random(semente);
            var ids = new List<int>();
            for (int i = 1; i <= TeamCatalog.Quantidade; i++) if (i != usuario) ids.Add(i);
            for (int i = ids.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); var t = ids[i]; ids[i] = ids[j]; ids[j] = t; }
            n = Math.Max(2, Math.Min(n, TeamCatalog.Quantidade));
            if (tipo == TipoCompeticao.Copa) { int p = 2; while (p * 2 <= n) p *= 2; n = p; }
            var c = new Competition { tipo = tipo, usuario = usuario, semente = semente };
            c.clubes.Add(usuario);
            for (int i = 0; c.clubes.Count < n; i++) c.clubes.Add(ids[i]);
            if (tipo == TipoCompeticao.Campeonato) c.MontarPontosCorridos(); else c.MontarCopa(rng);
            return c;
        }

        void MontarPontosCorridos()
        {
            // método do círculo
            var l = new List<int>(clubes);
            if (l.Count % 2 == 1) l.Add(0); // folga
            int n = l.Count;
            for (int r = 0; r < n - 1; r++)
            {
                var rod = new List<JogoCompeticao>();
                for (int i = 0; i < n / 2; i++)
                {
                    int a = l[i], b = l[n - 1 - i];
                    if (a == 0 || b == 0) continue;
                    if ((r + i) % 2 == 1) { int t = a; a = b; b = t; }
                    rod.Add(new JogoCompeticao { casa = a, fora = b });
                }
                rodadas.Add(rod);
                var ultimo = l[n - 1]; l.RemoveAt(n - 1); l.Insert(1, ultimo);
            }
        }

        void MontarCopa(Random rng)
        {
            var l = new List<int>(clubes);
            for (int i = l.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); var t = l[i]; l[i] = l[j]; l[j] = t; }
            var rod = new List<JogoCompeticao>();
            for (int i = 0; i < l.Count; i += 2) rod.Add(new JogoCompeticao { casa = l[i], fora = l[i + 1] });
            rodadas.Add(rod);
        }

        // ---------------------------------------------------------------- consulta

        public bool Terminou
        {
            get
            {
                if (tipo == TipoCompeticao.Campeonato) return rodadaAtual >= rodadas.Count;
                var u = rodadas.Count > 0 ? rodadas[rodadas.Count - 1] : null;
                return u != null && u.Count == 1 && u[0].jogado;
            }
        }

        public int Campeao
        {
            get
            {
                if (!Terminou) return 0;
                if (tipo == TipoCompeticao.Copa) return rodadas[rodadas.Count - 1][0].Vencedor;
                return Tabela()[0].clube;
            }
        }

        /// <summary>Jogo do usuário na rodada atual (null se já jogou ou foi eliminado).</summary>
        public JogoCompeticao JogoDoUsuario()
        {
            if (rodadaAtual >= rodadas.Count) return null;
            foreach (var j in rodadas[rodadaAtual]) if ((j.casa == usuario || j.fora == usuario) && !j.jogado) return j;
            return null;
        }

        public bool UsuarioEliminado
        {
            get
            {
                if (tipo != TipoCompeticao.Copa) return false;
                for (int r = 0; r < rodadas.Count; r++)
                    foreach (var j in rodadas[r])
                        if (j.jogado && (j.casa == usuario || j.fora == usuario) && j.Vencedor != usuario) return true;
                return false;
            }
        }

        public string NomeRodada()
        {
            if (tipo == TipoCompeticao.Campeonato) return "Rodada " + (Math.Min(rodadaAtual, rodadas.Count - 1) + 1) + "/" + rodadas.Count;
            int jogos = rodadaAtual < rodadas.Count ? rodadas[rodadaAtual].Count : 1;
            switch (jogos) { case 1: return "Final"; case 2: return "Semifinal"; case 4: return "Quartas de final"; case 8: return "Oitavas de final"; default: return "Fase de " + (jogos * 2); }
        }

        public List<LinhaTabela> Tabela()
        {
            var d = new Dictionary<int, LinhaTabela>();
            foreach (var c in clubes) d[c] = new LinhaTabela { clube = c };
            foreach (var rod in rodadas)
                foreach (var j in rod)
                {
                    if (!j.jogado) continue;
                    var a = d[j.casa]; var b = d[j.fora];
                    a.jogos++; b.jogos++;
                    a.golsPro += j.golsCasa; a.golsContra += j.golsFora;
                    b.golsPro += j.golsFora; b.golsContra += j.golsCasa;
                    if (j.golsCasa > j.golsFora) { a.vitorias++; b.derrotas++; }
                    else if (j.golsCasa < j.golsFora) { b.vitorias++; a.derrotas++; }
                    else { a.empates++; b.empates++; }
                }
            var l = new List<LinhaTabela>(d.Values);
            l.Sort((x, y) =>
            {
                int c = y.Pontos.CompareTo(x.Pontos); if (c != 0) return c;
                c = y.vitorias.CompareTo(x.vitorias); if (c != 0) return c;
                c = y.Saldo.CompareTo(x.Saldo); if (c != 0) return c;
                c = y.golsPro.CompareTo(x.golsPro); if (c != 0) return c;
                return x.clube.CompareTo(y.clube);
            });
            return l;
        }

        // ---------------------------------------------------------------- resultado e simulação

        /// <summary>Registra o placar do jogo do usuário. Na Copa, empate vai para os pênaltis (simulados).</summary>
        public void RegistrarUsuario(int golsUsuario, int golsAdversario, Random rng, int penUsuario = -1, int penAdversario = -1)
        {
            var j = JogoDoUsuario();
            if (j == null) return;
            bool casa = j.casa == usuario;
            j.golsCasa = casa ? golsUsuario : golsAdversario;
            j.golsFora = casa ? golsAdversario : golsUsuario;
            if (penUsuario >= 0 && penAdversario >= 0 && penUsuario != penAdversario)
            {
                j.penCasa = casa ? penUsuario : penAdversario;
                j.penFora = casa ? penAdversario : penUsuario;
            }
            Fechar(j, rng);
        }

        void Fechar(JogoCompeticao j, Random rng)
        {
            j.jogado = true;
            if (tipo == TipoCompeticao.Copa && j.golsCasa == j.golsFora && j.penCasa == j.penFora)
            {
                do { j.penCasa = 3 + rng.Next(3); j.penFora = 3 + rng.Next(3); } while (j.penCasa == j.penFora);
            }
        }

        /// <summary>Gols esperados de A contra B conforme a força dos elencos.</summary>
        public static double GolsEsperados(float forcaA, float forcaB)
        {
            double d = forcaA - forcaB;
            return Math.Max(0.35, 1.3 + d * 2.2);
        }

        static int Poisson(double lambda, Random rng)
        {
            double L = Math.Exp(-lambda), p = 1; int k = 0;
            do { k++; p *= rng.NextDouble(); } while (p > L);
            return k - 1;
        }

        public static void Simular(JogoCompeticao j, Random rng, out int golsCasa, out int golsFora)
        {
            float fa = TeamCatalog.Obter(j.casa).forca, fb = TeamCatalog.Obter(j.fora).forca;
            golsCasa = Poisson(GolsEsperados(fa + 0.02f, fb), rng);
            golsFora = Poisson(GolsEsperados(fb, fa + 0.02f), rng);
        }

        /// <summary>Simula o que resta da rodada atual (jogos sem o usuário) e avança. Na Copa, monta a próxima fase.</summary>
        public void FinalizarRodada(Random rng)
        {
            if (rodadaAtual >= rodadas.Count) return;
            foreach (var j in rodadas[rodadaAtual])
            {
                if (j.jogado) continue;
                if (j.casa == usuario || j.fora == usuario) continue; // o usuário precisa jogar
                int a, b; Simular(j, rng, out a, out b);
                j.golsCasa = a; j.golsFora = b;
                Fechar(j, rng);
            }
            foreach (var j in rodadas[rodadaAtual]) if (!j.jogado) return; // ainda falta o jogo do usuário

            if (tipo == TipoCompeticao.Copa)
            {
                var atual = rodadas[rodadaAtual];
                if (atual.Count > 1)
                {
                    var prox = new List<JogoCompeticao>();
                    for (int i = 0; i < atual.Count; i += 2)
                        prox.Add(new JogoCompeticao { casa = atual[i].Vencedor, fora = atual[i + 1].Vencedor });
                    rodadas.Add(prox);
                }
            }
            rodadaAtual++;
            // copa: usuário eliminado simula o restante
            if (tipo == TipoCompeticao.Copa && UsuarioEliminado) while (!Terminou) FinalizarRodada(rng);
        }

        // ---------------------------------------------------------------- salvar / carregar

        public string Serializar()
        {
            var ci = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append("CQ1;").Append((int)tipo).Append(';').Append(usuario).Append(';').Append(semente).Append(';').Append(rodadaAtual).Append('\n');
            sb.Append(string.Join(",", clubes.ConvertAll(x => x.ToString(ci)).ToArray())).Append('\n');
            foreach (var rod in rodadas)
            {
                var itens = new List<string>();
                foreach (var j in rod)
                    itens.Add(string.Join(",", new[] { j.casa, j.fora, j.golsCasa, j.golsFora, j.penCasa, j.penFora, j.jogado ? 1 : 0 }.ToStr()));
                sb.Append(string.Join("|", itens.ToArray())).Append('\n');
            }
            sb.Append("K;").Append(condicao.Serializar()).Append('\n');
            return sb.ToString();
        }

        public static Competition Carregar(string texto)
        {
            if (string.IsNullOrEmpty(texto)) return null;
            try
            {
                var linhas = texto.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                var h = linhas[0].Split(';');
                if (h[0] != "CQ1") return null;
                var c = new Competition { tipo = (TipoCompeticao)int.Parse(h[1]), usuario = int.Parse(h[2]), semente = int.Parse(h[3]), rodadaAtual = int.Parse(h[4]) };
                foreach (var s in linhas[1].Split(',')) c.clubes.Add(int.Parse(s));
                for (int i = 2; i < linhas.Length; i++)
                {
                    if (linhas[i].StartsWith("K;")) { c.condicao = SquadCondition.Carregar(linhas[i].Substring(2)); continue; }
                    var rod = new List<JogoCompeticao>();
                    foreach (var it in linhas[i].Split('|'))
                    {
                        var p = it.Split(',');
                        rod.Add(new JogoCompeticao { casa = int.Parse(p[0]), fora = int.Parse(p[1]), golsCasa = int.Parse(p[2]), golsFora = int.Parse(p[3]), penCasa = int.Parse(p[4]), penFora = int.Parse(p[5]), jogado = p[6] == "1" });
                    }
                    c.rodadas.Add(rod);
                }
                return c;
            }
            catch (Exception) { return null; }
        }
    }

    static class ExtCompeticao
    {
        public static string[] ToStr(this int[] v)
        {
            var r = new string[v.Length];
            for (int i = 0; i < v.Length; i++) r[i] = v[i].ToString(CultureInfo.InvariantCulture);
            return r;
        }
    }
}
