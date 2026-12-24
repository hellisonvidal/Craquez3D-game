using System.IO;
using System.IO.Compression;
using System.Linq;
using Craquez;
using Xunit;

namespace Craquez.Tests
{
    public class KitTests
    {
        static KitMask MascaraSintetica(int n)
        {
            var m = new KitMask { largura = n, altura = n, dados = new byte[n * n * 4] };
            for (int i = 0; i < n * n; i++)
            {
                m.dados[i * 4] = 128; m.dados[i * 4 + 1] = 200;
                m.dados[i * 4 + 2] = (i % 2 == 0) ? (byte)KitMask.Camisa : (byte)0;
                m.dados[i * 4 + 3] = 128;
            }
            return m;
        }

        [Fact]
        public void Pintar_SoMudaPixelsDaMascara()
        {
            var m = MascaraSintetica(8);
            var px = Enumerable.Repeat((byte)7, 8 * 8 * 4).ToArray();
            var kit = new KitDesign { principal = new Rgb(1, 0, 0), secundaria = new Rgb(1, 1, 1), detalhe = new Rgb(0, 0, 0), calcao = new Rgb(0, 0, 1), meiao = new Rgb(0, 0, 1), padrao = PadraoKit.Liso };
            KitPainter.Pintar(px, 8, 8, false, m, kit, null);
            Assert.True(px[0] > 100 && px[1] < 30);      // pixel de camisa ficou vermelho
            Assert.Equal(7, px[4]);                       // pixel fora da máscara intacto
        }

        [Fact]
        public void Escudos_DiferentesGeramImagensDiferentes()
        {
            var a = CrestPainter.Pintar(TeamCatalog.Obter(1).escudo, 64);
            var b = CrestPainter.Pintar(TeamCatalog.Obter(2).escudo, 64);
            Assert.Contains(a.pixels.Where((v, i) => i % 4 == 3), v => v > 0);
            Assert.False(a.pixels.SequenceEqual(b.pixels));
        }

        [Fact]
        public void TodosOs32EscudosGeramImagensValidas()
        {
            foreach (var club in TeamCatalog.Todos)
            {
                var img = CrestPainter.Pintar(club.escudo, 48);
                Assert.Equal(48 * 48 * 4, img.pixels.Length);
                Assert.Contains(img.pixels.Where((v, i) => i % 4 == 3), v => v == 255);
            }
        }

        [Fact]
        public void KitMask_LeGzip()
        {
            var bruto = new byte[8 + 16];
            System.BitConverter.GetBytes(2).CopyTo(bruto, 0);
            System.BitConverter.GetBytes(2).CopyTo(bruto, 4);
            var ms = new MemoryStream();
            using (var gz = new GZipStream(ms, CompressionMode.Compress, true)) gz.Write(bruto, 0, bruto.Length);
            var m = KitMask.LerGzip(ms.ToArray());
            Assert.Equal(2, m.largura);
            Assert.Equal(16, m.dados.Length);
        }
    }
}
