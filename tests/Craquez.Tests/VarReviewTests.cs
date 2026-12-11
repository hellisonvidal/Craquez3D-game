using System.Collections.Generic;
using Craquez;
using Xunit;

public class VarReviewTests
{
    static VarIncident F(float t, int time, float g, bool area = false, int id = 0)
    {
        return new VarIncident { tempo = t, timeInfrator = time, gravidade = g, naArea = area, id = id };
    }

    [Fact]
    public void FaltaDoTimeQueMarcouDentroDaJanelaAnulaGol()
    {
        var l = new List<VarIncident> { F(100f, 0, 0.6f) };
        Assert.Equal(0, VarReview.FaltaQueAnulaGol(l, 108f, 0));
    }

    [Fact]
    public void FaltaDoAdversarioNaoAnulaGol()
    {
        var l = new List<VarIncident> { F(100f, 1, 0.9f) };
        Assert.Equal(-1, VarReview.FaltaQueAnulaGol(l, 105f, 0));
    }

    [Fact]
    public void FaltaAntigaOuLeveNaoAnulaGol()
    {
        Assert.Equal(-1, VarReview.FaltaQueAnulaGol(new List<VarIncident> { F(100f, 0, 0.8f) }, 120f, 0));
        Assert.Equal(-1, VarReview.FaltaQueAnulaGol(new List<VarIncident> { F(100f, 0, 0.2f) }, 105f, 0));
    }

    [Fact]
    public void FaltaPosteriorAoGolNaoConta()
    {
        Assert.Equal(-1, VarReview.FaltaQueAnulaGol(new List<VarIncident> { F(110f, 0, 0.9f) }, 105f, 0));
    }

    [Fact]
    public void EscolheAFaltaMaisGrave()
    {
        var l = new List<VarIncident> { F(100f, 0, 0.5f), F(102f, 0, 0.8f) };
        Assert.Equal(1, VarReview.FaltaQueAnulaGol(l, 106f, 0));
    }

    [Fact]
    public void RevisaoPenaltiVermelhoOuNada()
    {
        Assert.Equal(VarDecisao.Penalti, VarReview.Revisar(F(0, 0, 0.6f, true)));
        Assert.Equal(VarDecisao.VermelhoDireto, VarReview.Revisar(F(0, 0, 0.95f, false)));
        Assert.Equal(VarDecisao.Nenhuma, VarReview.Revisar(F(0, 0, 0.7f, false)));
        Assert.Equal(VarDecisao.Nenhuma, VarReview.Revisar(F(0, 0, 0.3f, true)));
    }

    [Fact]
    public void PendenteSoDepoisDoAtraso()
    {
        var l = new List<VarIncident> { F(10f, 0, 0.7f, true) };
        Assert.Equal(-1, VarReview.ProximoPendente(l, 11f));
        Assert.Equal(0, VarReview.ProximoPendente(l, 13f));
    }

    [Fact]
    public void LimparRemoveIncidentesVelhos()
    {
        var l = new List<VarIncident> { F(0f, 0, 0.7f), F(50f, 0, 0.7f) };
        VarReview.Limpar(l, 60f);
        Assert.Single(l);
    }
}
