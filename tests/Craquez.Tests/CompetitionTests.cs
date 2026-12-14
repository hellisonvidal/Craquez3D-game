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
