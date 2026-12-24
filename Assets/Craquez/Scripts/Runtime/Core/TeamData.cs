using System;

namespace Craquez
{
    /// <summary>Cor RGB 0..1 (sem UnityEngine, para poder ser testada fora da Unity).</summary>
    [Serializable]
    public struct Rgb
    {
        public float r, g, b;
        public Rgb(float r, float g, float b) { this.r = r; this.g = g; this.b = b; }

        public static Rgb Hex(string hex)
        {
            if (hex.StartsWith("#")) hex = hex.Substring(1);
            int v = Convert.ToInt32(hex, 16);
            return new Rgb(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f);
        }

        public float Luminancia { get { return 0.2126f * r + 0.7152f * g + 0.0722f * b; } }

        public static float Distancia(Rgb a, Rgb b)
        {
            float dr = a.r - b.r, dg = a.g - b.g, db = a.b - b.b;
            return (float)Math.Sqrt(dr * dr + dg * dg + db * db);
        }

        public static Rgb Lerp(Rgb a, Rgb b, float t) { return new Rgb(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t); }
    }

    public enum PadraoKit { Liso, ListrasVerticais, ListrasHorizontais, Metades, Faixa, FaixaDiagonal, Quadriculado }
    public enum FormaEscudo { Classico, Redondo, Hexagono, Losango, Brasao }
    public enum SimboloEscudo { Estrela, Sol, Raio, Onda, Coroa, Chama, Montanha, Lua, Cruz, Anel, Folha, Bola }
    public enum PadraoEscudo { Liso, Faixas, Metades, Diagonal, Cruzado }
    public enum PerfilTime { Equilibrado, Ofensivo, Defensivo, Posse, Contra, Fisico, Tecnico, Velocista }

    [Serializable]
    public struct KitDesign
    {
        public Rgb principal, secundaria, detalhe;  // camisa base, listras/faixas, gola e punhos
        public Rgb calcao, meiao;
        public PadraoKit padrao;
    }

    [Serializable]
    public struct CrestDesign
    {
        public FormaEscudo forma;
        public PadraoEscudo padrao;
        public SimboloEscudo simbolo;
        public Rgb fundo, fundo2, simboloCor, borda;
    }

    /// <summary>Identidade completa de um clube: nome, cores, uniformes, escudo, nível e estilo de jogo.</summary>
    [Serializable]
    public class TeamData
    {
        public int id;               // 1..N (0 = indefinido)
        public string nome, sigla, cidade;
        public string regiaoNomes;   // banco de nomes dos jogadores (BR, ES, EN, FR, DE, IT, PT, AR)
        public float forca;          // 0..1 (nível geral do elenco)
        public PerfilTime perfil;
        public string formacao;      // "4-4-2", "4-3-3" ou "4-2-3-1"
        public int estilo;           // valor de EstiloJogo (0 Balanceado .. 4 Defensivo)
        public float pressao, linhaDefensiva, largura, verticalidade;
        public KitDesign casa, fora, alternativo;
        public Rgb goleiroCasa, goleiroFora;
        public CrestDesign escudo;
        public int estrelas;         // 1..5 para a tela de seleção

        public const int TotalUniformes = 3;

        public float Media { get { return forca; } }

        /// <summary>Retorna um dos 3 uniformes do clube: 0 = titular (casa), 1 = reserva (fora), 2 = alternativo (terceiro).</summary>
        public KitDesign Uniforme(int indice)
        {
            switch (indice)
            {
                case 1: return fora;
                case 2: return alternativo;
                default: return casa;
            }
        }

        public static string NomeUniforme(int indice)
        {
            switch (indice)
            {
                case 1: return "II • Reserva";
                case 2: return "III • Alternativo";
                default: return "I • Titular";
            }
        }

        public static string RotuloCurtoUniforme(int indice)
        {
            switch (indice)
            {
                case 1: return "UNIFORME II";
                case 2: return "UNIFORME III";
                default: return "UNIFORME I";
            }
        }
    }
}
