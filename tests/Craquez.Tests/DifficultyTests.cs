using Craquez;
using Xunit;

public class DifficultyTests
{
    [Fact]
    public void NiveisAntigosMantemHabilidade()
    {
        Assert.Equal(1.35f, DifficultyProfile.Habilidade(0, 5));
        Assert.Equal(1f, DifficultyProfile.Habilidade(1, 5));
        Assert.Equal(0.8f, DifficultyProfile.Habilidade(2, 5));
    }

    [Fact]
    public void LendarioEhMaisDificilQueLenda()
    {
        Assert.True(DifficultyProfile.Habilidade(3, 0) < DifficultyProfile.Habilidade(2, 0));
    }

    [Fact]
    public void AjustavelEhMonotonico()
    {
        float anterior = float.MaxValue;
        for (int a = 0; a <= 10; a++)
        {
            float h = DifficultyProfile.Habilidade(DifficultyProfile.Ajustavel, a);
            Assert.True(h < anterior);
            anterior = h;
        }
    }

    [Fact]
    public void ValoresForaDoIntervaloSaoLimitados()
    {
        Assert.Equal(DifficultyProfile.Habilidade(4, 10), DifficultyProfile.Habilidade(99, 99));
        Assert.Equal(DifficultyProfile.Habilidade(0, 0), DifficultyProfile.Habilidade(-5, 0));
    }

    [Fact]
    public void QualidadeEForcaFicamEmFaixaValida()
    {
        for (int n = 0; n <= 4; n++)
            for (int a = 0; a <= 10; a++)
            {
                float q = DifficultyProfile.QualidadeElenco(DifficultyProfile.Habilidade(n, a));
                Assert.InRange(q, 0.55f, 0.8f);
                Assert.InRange(DifficultyProfile.ForcaAdaptacao(n, a), 0f, 1f);
            }
    }

    [Fact]
    public void RotuloMostraAjuste()
    {
        Assert.Equal("Ajustável (7/10)", DifficultyProfile.Rotulo(4, 7));
        Assert.Equal("Lenda", DifficultyProfile.Rotulo(2, 7));
    }
}
