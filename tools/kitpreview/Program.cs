// Ferramenta de desenvolvimento: pinta os uniformes e escudos dos 32 clubes usando o mesmo código do jogo.
// Uso: dotnet run --project tools/kitpreview -- <mascara.bytes> <base.rgba> <largura> <pasta_saida>
//   base.rgba: textura do jogador (RGBA, linha 0 = topo). Saída: kit_NN.rgba e escudo_NN.rgba (para tools/kitpreview.py)
using System;
using System.IO;
using Craquez;

static class Program
{
    static void Main(string[] a)
    {
        var mask = KitMask.LerGzip(File.ReadAllBytes(a[0]));
        var baseTex = File.ReadAllBytes(a[1]);
        int w = int.Parse(a[2]);
        string saida = a[3];
        Directory.CreateDirectory(saida);
        foreach (var t in TeamCatalog.Todos)
        {
            var escudo = CrestPainter.Pintar(t.escudo, 128);
            File.WriteAllBytes(Path.Combine(saida, "escudo_" + t.id.ToString("00") + ".rgba"), escudo.pixels);
            foreach (var par in new[] { new { n = "casa", k = t.casa }, new { n = "fora", k = t.fora } })
            {
                var px = (byte[])baseTex.Clone();
                KitPainter.Pintar(px, w, w, false, mask, par.k, escudo);
                File.WriteAllBytes(Path.Combine(saida, "kit_" + t.id.ToString("00") + "_" + par.n + ".rgba"), px);
            }
        }
        Console.WriteLine("ok");
    }
}
