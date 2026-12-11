using Craquez;
using Xunit;

public class AdaptiveAITests
{
    [Fact]
    public void SemAmostrasNaoAjustaNada()
    {
        var ai = new AdaptiveAI();
        var t = ai.Sugerir(1f);
        Assert.Equal(0f, t.pressao);
        Assert.Equal(0f, t.linhaDefensiva);
        Assert.Equal(0f, t.largura);
    }

    [Fact]
    public void ForcaZeroDesativaAdaptacao()
    {
        var ai = new AdaptiveAI();
        for (int i = 0; i < 20; i++) ai.RegistrarPasse(35f);
        var t = ai.Sugerir(0f);
        Assert.Equal(0f, t.linhaDefensiva);
    }

    [Fact]
    public void MuitaBolaLongaRecuaALinhaDefensiva()
    {
        var ai = new AdaptiveAI();
        for (int i = 0; i < 20; i++) ai.RegistrarPasse(35f);
        Assert.True(ai.Sugerir(1f).linhaDefensiva < 0f);
    }

    [Fact]
    public void PosseComPassesCurtosAumentaPressao()
    {
        var ai = new AdaptiveAI();
        for (int i = 0; i < 20; i++) ai.RegistrarPasse(8f);
        for (int i = 0; i < 100; i++) ai.RegistrarPosse(true, 1f, 5f, 34f);
        Assert.True(ai.Sugerir(1f).pressao > 0f);
    }

    [Fact]
    public void JogoPelasPontasAlargaOTime()
    {
        var ai = new AdaptiveAI();
        for (int i = 0; i < 60; i++) ai.RegistrarPosse(true, 1f, 30f, 34f);
        Assert.True(ai.Sugerir(1f).largura > 0f);
    }

    [Fact]
    public void JogoPeloMeioCompactaOTime()
    {
        var ai = new AdaptiveAI();
        for (int i = 0; i < 60; i++) ai.RegistrarPosse(true, 1f, 2f, 34f);
        Assert.True(ai.Sugerir(1f).largura < 0f);
    }

    [Fact]
    public void AjustesSempreLimitados()
    {
        var ai = new AdaptiveAI();
        for (int i = 0; i < 500; i++) { ai.RegistrarPasse(60f); ai.RegistrarFinalizacao(30f); ai.RegistrarPosse(true, 1f, 33f, 34f); }
        var t = ai.Sugerir(1f);
        Assert.InRange(t.pressao, -AdaptiveAI.MaxAjuste, AdaptiveAI.MaxAjuste);
        Assert.InRange(t.linhaDefensiva, -AdaptiveAI.MaxAjuste, AdaptiveAI.MaxAjuste);
        Assert.InRange(t.largura, -AdaptiveAI.MaxAjuste, AdaptiveAI.MaxAjuste);
    }

    [Fact]
    public void ReiniciarLimpaEstatisticas()
    {
        var ai = new AdaptiveAI();
        ai.RegistrarPasse(30f); ai.RegistrarFinalizacao(30f); ai.RegistrarPosse(true, 5f, 30f, 34f);
        ai.Reiniciar();
        Assert.Equal(0, ai.AmostrasPasses);
        Assert.Equal(0f, ai.tempoPosseTotal);
    }
}
