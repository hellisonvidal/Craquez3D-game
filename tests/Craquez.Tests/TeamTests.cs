using System.Collections.Generic;
using System.Linq;
using Craquez;
using Xunit;

public class TeamTests
{
    [Fact]
    public void CatalogoTem32TimesComIdsSequenciais()
    {
        Assert.Equal(32, TeamCatalog.Todos.Count);
        for (int i = 0; i < 32; i++) Assert.Equal(i + 1, TeamCatalog.Todos[i].id);
    }

    [Fact]
    public void NomesESiglasSaoUnicos()
    {
        Assert.Equal(32, TeamCatalog.Todos.Select(t => t.nome).Distinct().Count());
        Assert.Equal(32, TeamCatalog.Todos.Select(t => t.sigla).Distinct().Count());
        Assert.All(TeamCatalog.Todos, t => Assert.Equal(3, t.sigla.Length));
    }

    [Fact]
    public void FormacoesEEstilosValidos()
    {
        var validas = new[] { "4-4-2", "4-3-3", "4-2-3-1" };
        Assert.All(TeamCatalog.Todos, t =>
        {
            Assert.Contains(t.formacao, validas);
            Assert.InRange(t.estilo, 0, 4);
            Assert.InRange(t.forca, 0.5f, 0.85f);
            Assert.InRange(t.pressao, 0f, 1f);
        });
    }

    [Fact]
    public void UniformesDeCasaSaoTodosDiferentes()
    {
        var chaves = TeamCatalog.Todos.Select(t => t.casa.padrao + "|" + t.casa.principal.r + t.casa.principal.g + t.casa.principal.b + "|" + t.casa.secundaria.r + t.casa.secundaria.g).ToList();
        Assert.Equal(32, chaves.Distinct().Count());
    }

    [Fact]
    public void EscudosSaoTodosDiferentes()
    {
        var chaves = TeamCatalog.Todos.Select(t => t.escudo.forma + "|" + t.escudo.padrao + "|" + t.escudo.simbolo + "|" + t.escudo.fundo.r + t.escudo.fundo.g + t.escudo.fundo.b + t.escudo.fundo2.r + t.escudo.fundo2.g).ToList();
        Assert.Equal(32, chaves.Distinct().Count());
    }

    [Fact]
    public void ObterEhCiclarSeguros()
    {
        Assert.Equal(1, TeamCatalog.Obter(999).id);
        Assert.Equal(32, TeamCatalog.Ciclar(1, -1));
        Assert.Equal(1, TeamCatalog.Ciclar(32, 1));
        Assert.Equal(5, TeamCatalog.Ciclar(3, 2));
    }

    [Fact]
    public void ElencoEhDeterministicoECompleto()
    {
        var t = TeamCatalog.Obter(7);
        var a = SquadGenerator.Gerar(t); var b = SquadGenerator.Gerar(t);
        Assert.Equal(a.Select(p => p.nome), b.Select(p => p.nome));
        Assert.Equal(a.Select(p => p.atr.finalizacao), b.Select(p => p.atr.finalizacao));
        Assert.True(a.Count >= 18);
        Assert.Single(a.Where(p => p.posicao == Posicao.Goleiro));
        Assert.True(a.Count(p => p.posicao == Posicao.Zagueiro) >= 3);
        Assert.True(a.Count(p => p.posicao == Posicao.Atacante) >= 2);
    }

    [Fact]
    public void NumerosENomesSemRepeticaoNoElenco()
    {
        foreach (var t in TeamCatalog.Todos)
        {
            var e = SquadGenerator.Gerar(t);
            Assert.Equal(e.Count, e.Select(p => p.nome).Distinct().Count());
            Assert.Equal(e.Count, e.Select(p => p.numero).Distinct().Count());
        }
    }

    [Fact]
    public void AtributosSempreEmFaixaValida()
    {
        foreach (var t in TeamCatalog.Todos)
            foreach (var p in SquadGenerator.Gerar(t))
            {
                Assert.InRange(p.atr.Media, 0.2f, 0.98f);
                Assert.InRange(p.atr.velocidade, 0.2f, 0.98f);
                Assert.InRange(p.men.agressividade, 0.2f, 0.98f);
            }
    }

    [Fact]
    public void TimesFortesTemElencoMelhorQueFracos()
    {
        float Media(TeamData t) { return SquadGenerator.Gerar(t).Average(p => p.atr.Media); }
        Assert.True(Media(TeamCatalog.Obter(32)) > Media(TeamCatalog.Obter(18)) + 0.08f); // 0,80 vs 0,57
    }

    [Fact]
    public void ElencosSaoDiferentesEntreSi()
    {
        var assinaturas = TeamCatalog.Todos.Select(t =>
        {
            var e = SquadGenerator.Gerar(t);
            return System.Math.Round(e.Average(p => p.atr.finalizacao), 3) + "|" + System.Math.Round(e.Average(p => p.atr.desarme), 3) + "|" + System.Math.Round(e.Average(p => p.atr.velocidade), 3);
        }).ToList();
        Assert.Equal(32, assinaturas.Distinct().Count());
    }

    [Fact]
    public void PerfilDefineIdentidade()
    {
        // mesmo nível: ofensivo finaliza mais e desarma menos que defensivo
        var of = TeamCatalog.Todos.First(t => t.perfil == PerfilTime.Ofensivo);
        var de = TeamCatalog.Todos.First(t => t.perfil == PerfilTime.Defensivo);
        var a = new TeamData { id = 50, perfil = PerfilTime.Ofensivo, forca = 0.7f, regiaoNomes = "BR" };
        var b = new TeamData { id = 50, perfil = PerfilTime.Defensivo, forca = 0.7f, regiaoNomes = "BR" };
        var ea = SquadGenerator.Gerar(a); var eb = SquadGenerator.Gerar(b);
        Assert.True(ea.Average(p => p.atr.finalizacao) > eb.Average(p => p.atr.finalizacao));
        Assert.True(ea.Average(p => p.atr.desarme) < eb.Average(p => p.atr.desarme));
        Assert.NotNull(of); Assert.NotNull(de);
    }

    [Fact]
    public void CadaElencoTemCraques()
    {
        Assert.All(TeamCatalog.Todos, t => Assert.True(SquadGenerator.Gerar(t).Count(p => p.craque) >= 2));
    }

    [Fact]
    public void ConfrontoNuncaTemUniformesConfusos()
    {
        foreach (var m in TeamCatalog.Todos)
            foreach (var v in TeamCatalog.Todos)
            {
                if (m.id == v.id) continue;
                var k = KitChooser.Escolher(m, v);
                Assert.True(Rgb.Distancia(k.casa.principal, k.visitante.principal) >= 0.2f, m.nome + " x " + v.nome);
                Assert.True(Rgb.Distancia(k.goleiroCasa, k.casa.principal) > 0.15f);
                Assert.True(Rgb.Distancia(k.goleiroVisitante, k.visitante.principal) > 0.15f);
                Assert.True(Rgb.Distancia(k.goleiroCasa, k.goleiroVisitante) > 0.15f);
            }
    }

    [Fact]
    public void VisitanteUsaReservaSoQuandoConfunde()
    {
        var k = KitChooser.Escolher(TeamCatalog.Obter(1), TeamCatalog.Obter(7)); // azul x grená
        Assert.False(k.visitanteUsaReserva);
        var k2 = KitChooser.Escolher(TeamCatalog.Obter(3), TeamCatalog.Obter(15)); // vermelho x vermelho
        Assert.True(k2.visitanteUsaReserva);
    }

    [Fact]
    public void TodosOs32ClubesTemTresUniformesDistintos()
    {
        Assert.Equal(3, TeamData.TotalUniformes);
        foreach (var t in TeamCatalog.Todos)
        {
            var u0 = t.Uniforme(0);
            var u1 = t.Uniforme(1);
            var u2 = t.Uniforme(2);
            Assert.Equal(t.casa.principal, u0.principal);
            Assert.Equal(t.fora.principal, u1.principal);
            Assert.Equal(t.alternativo.principal, u2.principal);
            Assert.True(Rgb.Distancia(u0.principal, u1.principal) >= 0.30f, t.nome + " I vs II");
            Assert.True(Rgb.Distancia(u0.principal, u2.principal) >= 0.35f, t.nome + " I vs III");
            Assert.True(Rgb.Distancia(u1.principal, u2.principal) >= 0.35f, t.nome + " II vs III");
        }
    }

    [Fact]
    public void EscolhaExplicitaDeUniformesRespeitaIndicesESemConflitoNosGoleiros()
    {
        var m = TeamCatalog.Obter(1);
        var v = TeamCatalog.Obter(3);
        for (int im = 0; im < TeamData.TotalUniformes; im++)
            for (int iv = 0; iv < TeamData.TotalUniformes; iv++)
            {
                var k = KitChooser.Escolher(m, v, im, iv);
                Assert.Equal(im, k.indiceCasa);
                Assert.Equal(iv, k.indiceVisitante);
                Assert.Equal(m.Uniforme(im).principal, k.casa.principal);
                Assert.Equal(v.Uniforme(iv).principal, k.visitante.principal);
                Assert.True(Rgb.Distancia(k.goleiroCasa, k.casa.principal) > 0.15f);
                Assert.True(Rgb.Distancia(k.goleiroVisitante, k.visitante.principal) > 0.15f);
                Assert.True(Rgb.Distancia(k.goleiroCasa, k.goleiroVisitante) > 0.15f);
            }
    }
}
