using System;
using System.IO;
using System.IO.Compression;

namespace Craquez
{
    /// <summary>Máscara de uniforme (gerada por tools/kit_mask.py): por pixel da textura, posição 3D, classe da peça e sombreado.</summary>
    public class KitMask
    {
        public const int Camisa = 1, Manga = 2, Calcao = 3, Meiao = 4, Gola = 5;
        public const byte BitFrente = 0x40;

        public int largura, altura;
        public byte[] dados;   // RGBA, linha 0 = topo da imagem

        public static KitMask LerGzip(byte[] arquivo)
        {
            using (var ms = new MemoryStream(arquivo))
            using (var gz = new GZipStream(ms, CompressionMode.Decompress))
            using (var saida = new MemoryStream())
            {
                gz.CopyTo(saida);
                return LerBruto(saida.ToArray());
            }
        }

        public static KitMask LerBruto(byte[] bruto)
        {
            var m = new KitMask { largura = BitConverter.ToInt32(bruto, 0), altura = BitConverter.ToInt32(bruto, 4) };
            m.dados = new byte[bruto.Length - 8];
            Buffer.BlockCopy(bruto, 8, m.dados, 0, m.dados.Length);
            return m;
        }
    }

    /// <summary>Imagem RGBA 8 bits (sem UnityEngine) usada para o escudo aplicado na camisa.</summary>
    public class ImagemRgba
    {
        public int largura, altura;
        public byte[] pixels;   // RGBA, linha 0 = topo
    }
}
