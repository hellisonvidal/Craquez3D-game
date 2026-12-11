using Craquez;
using Xunit;

public class PlayerSkillsTests
{
    static ContextoChute C(float d, float gk, Habilidade h) { return new ContextoChute { distanciaGol = d, goleiroAdiantado = gk, habilidades = h }; }

    [Fact]
    public void DerivacaoEhDeterministica()
    {
        var a = PlayerSkills.Derivar(0.8f, 0.7f, 0.6f, 0.8f, 0.7f, 0.5f, true, 42);
        var b = PlayerSkills.Derivar(0.8f, 0.7f, 0.6f, 0.8f, 0.7f, 0.5f, true, 42);
        Assert.Equal(a, b);
    }

    [Fact]
    public void JogadorFracoNaoTemHabilidades()
    {
        Assert.Equal(Habilidade.Nenhuma, PlayerSkills.Derivar(0.3f, 0.3f, 0.3f, 0.3f, 0.3f, 0.3f, true, 7));
    }

    [Fact]
    public void CraqueTemVariasHabilidades()
    {
        var h = PlayerSkills.Derivar(0.98f, 0.98f, 0.95f, 0.98f, 0.98f, 0.9f, true, 1);
        Assert.True(h.HasFlag(Habilidade.Trivela) && h.HasFlag(Habilidade.Driblador) && h.HasFlag(Habilidade.Bomba));
    }

    [Fact]
    public void DefensorNaoTemTrivelaNemChapeu()
    {
        var h = PlayerSkills.Derivar(0.98f, 0.5f, 0.9f, 0.98f, 0.98f, 0.9f, false, 3);
        Assert.False(h.HasFlag(Habilidade.Trivela));
        Assert.False(h.HasFlag(Habilidade.Chapeu));
    }

    [Fact]
    public void SemHabilidadeMantemEscolhaPadrao()
    {
        Assert.False(ShotChooser.Escolher(C(15f, 8f, Habilidade.Nenhuma), 0f).usar);
    }

    [Fact]
    public void ChapeuSoComGoleiroAdiantado()
    {
        Assert.True(ShotChooser.Escolher(C(15f, 8f, Habilidade.Chapeu), 0.1f).usar);
        Assert.False(ShotChooser.Escolher(C(15f, 1f, Habilidade.Chapeu), 0.1f).usar);
        Assert.Equal(2, ShotChooser.Escolher(C(15f, 8f, Habilidade.Chapeu), 0.1f).tipo);
    }

    [Fact]
    public void TrivelaAumentaEfeitoNaFaixaDeDistancia()
    {
        var e = ShotChooser.Escolher(C(18f, 0f, Habilidade.Trivela), 0.1f);
        Assert.Equal(EspecialChute.Trivela, e.especial);
        Assert.True(e.efeito > 1f);
        Assert.False(ShotChooser.Escolher(C(5f, 0f, Habilidade.Trivela), 0.1f).usar);
    }

    [Fact]
    public void BombaSoDeLonge()
    {
        var e = ShotChooser.Escolher(C(25f, 0f, Habilidade.Bomba), 0.1f);
        Assert.True(e.velocidade > 1f && e.erro > 1f);
        Assert.False(ShotChooser.Escolher(C(10f, 0f, Habilidade.Bomba), 0.1f).usar);
    }

    [Fact]
    public void FriezaReduzErroNoUmContraUm()
    {
        var e = ShotChooser.Escolher(C(8f, 0f, Habilidade.Frio1x1), 0.1f);
        Assert.True(e.erro < 1f);
        Assert.Equal(3, e.tipo);
    }

    [Fact]
    public void SorteioAltoNaoDisparaEspecial()
    {
        Assert.False(ShotChooser.Escolher(C(18f, 0f, Habilidade.Trivela), 0.99f).usar);
    }

    [Fact]
    public void RotuloListaHabilidades()
    {
        Assert.Equal("Trivela • Bomba", PlayerSkills.Rotulo(Habilidade.Trivela | Habilidade.Bomba));
        Assert.Equal("", PlayerSkills.Rotulo(Habilidade.Nenhuma));
    }
}
