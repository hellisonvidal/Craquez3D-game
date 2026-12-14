using System;
using System.Linq;
using Craquez;
using Xunit;

namespace Craquez.Tests
{
    public class CompetitionTests
    {
        [Fact]
        public void Campeonato_TodosEnfrentamTodosUmaVez()
        {
            var c = Competition.Criar(TipoCompeticao.Campeonato, 5, 8, 1);
            Assert.Equal(7, c.rodadas.Count);
            var pares = c.rodadas.SelectMany(r => r).Select(j => Math.Min(j.casa, j.fora) * 100 + Math.Max(j.casa, j.fora)).ToList();
            Assert.Equal(28, pares.Distinct().Count());
            foreach (var r in c.rodadas) Assert.Equal(4, r.Count);
        }

        [Fact]
        public void Campeonato_ChegaAoFimComCampeao()
        {
            var c = Competition.Criar(TipoCompeticao.Campeonato, 3, 8, 2);
            var rng = new Random(9);
            while (!c.Terminou)
            {
                c.RegistrarUsuario(1, 0, rng);
                c.FinalizarRodada(rng);
            }
            Assert.NotEqual(0, c.Campeao);
            Assert.All(c.Tabela(), l => Assert.Equal(7, l.jogos));
        }

        [Fact]
        public void Copa_TemCampeaoUnico()
        {
            var c = Competition.Criar(TipoCompeticao.Copa, 4, 16, 3);
            var rng = new Random(5);
            int guarda = 0;
            while (!c.Terminou && guarda++ < 20)
            {
                if (c.JogoDoUsuario() != null) c.RegistrarUsuario(2, 2, rng);
                c.FinalizarRodada(rng);
            }
            Assert.True(c.Terminou);
            Assert.NotEqual(0, c.Campeao);
            Assert.Equal(4, c.rodadas.Count);
        }

        [Fact]
        public void SalvarECarregar_MantemEstado()
        {
            var c = Competition.Criar(TipoCompeticao.Campeonato, 7, 6, 4);
            var rng = new Random(1);
            c.RegistrarUsuario(3, 1, rng);
            c.FinalizarRodada(rng);
            var d = Competition.Carregar(c.Serializar());
            Assert.Equal(c.Serializar(), d.Serializar());
            Assert.Equal(c.rodadaAtual, d.rodadaAtual);
        }

        [Fact]
        public void Carregar_TextoInvalidoRetornaNull()
        {
            Assert.Null(Competition.Carregar("lixo"));
            Assert.Null(Competition.Carregar(""));
        }
    }
}

namespace Craquez.Tests
{
    public class CondicaoTests
    {
        static ResultadoJogador R(string n, int am = 0, bool exp = false, float les = 0f, float st = 0.6f)
        { return new ResultadoJogador { nome = n, amarelos = am, expulso = exp, lesao = les, staminaFinal = st }; }

        [Fact]
        public void TresAmarelos_Suspendem_EDepoisVoltam()
        {
            var c = new SquadCondition();
            c.AposJogo(new[] { R("A", 1) }); c.AposJogo(new[] { R("A", 1) });
            Assert.True(c.Disponivel("A"));
            c.AposJogo(new[] { R("A", 1) });
            Assert.False(c.Disponivel("A"));
            c.AposJogo(new[] { R("B") });
            Assert.True(c.Disponivel("A"));
        }

        [Fact]
        public void Lesao_TiraDoJogoEJogaCansaco()
        {
            var c = new SquadCondition();
            c.AposJogo(new[] { R("A", les: 0.8f, st: 0.2f) });
            Assert.False(c.Disponivel("A"));
            Assert.True(c.StaminaInicial("A") < 1f);
        }

        [Fact]
        public void Expulsao_Suspende()
        {
            var c = new SquadCondition();
            c.AposJogo(new[] { R("A", exp: true) });
            Assert.False(c.Disponivel("A"));
        }

        [Fact]
        public void Serializacao_MantemEstado()
        {
            var c = new SquadCondition();
            c.AposJogo(new[] { R("Ana Souza", 2, les: 0.7f) });
            var d = SquadCondition.Carregar(c.Serializar());
            Assert.Equal(c.Serializar(), d.Serializar());
            var comp = Competition.Criar(TipoCompeticao.Campeonato, 1, 6, 1);
            comp.condicao = c;
            Assert.Equal(c.Serializar(), Competition.Carregar(comp.Serializar()).condicao.Serializar());
        }
    }
}
