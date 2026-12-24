using System.Collections.Generic;

namespace Craquez
{
    /// <summary>Catálogo com os 32 clubes do jogo (todos fictícios). Dados fixos e determinísticos.</summary>
    public static class TeamCatalog
    {
        public const int Quantidade = 32;
        static List<TeamData> cache;

        public static IList<TeamData> Todos
        {
            get { if (cache == null) cache = Construir(); return cache; }
        }

        /// <summary>Time por id (1..32); ids inválidos caem no primeiro.</summary>
        public static TeamData Obter(int id)
        {
            var l = Todos;
            return (id >= 1 && id <= l.Count) ? l[id - 1] : l[0];
        }

        /// <summary>Id seguinte/anterior com volta ao início (para listas de seleção).</summary>
        public static int Ciclar(int id, int delta)
        {
            int n = Todos.Count;
            return ((id - 1 + delta) % n + n) % n + 1;
        }

        static Rgb H(string h) { return Rgb.Hex(h); }

        static TeamData T(int id, string nome, string sigla, string cidade, string regiao, float forca, PerfilTime perfil, string form,
                          string cp, string cs, PadraoKit cpad, string cc, string cm,
                          string fp, string fs, PadraoKit fpad, string fc, string fm,
                          string ap, string asec, PadraoKit apad, string ac, string am,
                          FormaEscudo forma, PadraoEscudo pe, SimboloEscudo simb, string e1, string e2, string e3)
        {
            var t = new TeamData
            {
                id = id, nome = nome, sigla = sigla, cidade = cidade, regiaoNomes = regiao, forca = forca, perfil = perfil, formacao = form,
                casa = new KitDesign { principal = H(cp), secundaria = H(cs), detalhe = H(cs), calcao = H(cc), meiao = H(cm), padrao = cpad },
                fora = new KitDesign { principal = H(fp), secundaria = H(fs), detalhe = H(fs), calcao = H(fc), meiao = H(fm), padrao = fpad },
                alternativo = new KitDesign { principal = H(ap), secundaria = H(asec), detalhe = H(asec), calcao = H(ac), meiao = H(am), padrao = apad },
                escudo = new CrestDesign { forma = forma, padrao = pe, simbolo = simb, fundo = H(e1), fundo2 = H(e2), simboloCor = H(e3), borda = H(e3) },
                estrelas = forca >= 0.77f ? 5 : forca >= 0.72f ? 4 : forca >= 0.66f ? 3 : forca >= 0.6f ? 2 : 1
            };
            switch (perfil)
            {
                case PerfilTime.Ofensivo: t.estilo = 3; t.pressao = 0.70f; t.linhaDefensiva = 0.68f; t.largura = 0.72f; t.verticalidade = 0.70f; break;
                case PerfilTime.Defensivo: t.estilo = 4; t.pressao = 0.40f; t.linhaDefensiva = 0.35f; t.largura = 0.50f; t.verticalidade = 0.50f; break;
                case PerfilTime.Posse: t.estilo = 1; t.pressao = 0.62f; t.linhaDefensiva = 0.62f; t.largura = 0.60f; t.verticalidade = 0.40f; break;
                case PerfilTime.Contra: t.estilo = 2; t.pressao = 0.42f; t.linhaDefensiva = 0.38f; t.largura = 0.66f; t.verticalidade = 0.80f; break;
                case PerfilTime.Fisico: t.estilo = 3; t.pressao = 0.68f; t.linhaDefensiva = 0.55f; t.largura = 0.55f; t.verticalidade = 0.60f; break;
                case PerfilTime.Tecnico: t.estilo = 1; t.pressao = 0.55f; t.linhaDefensiva = 0.58f; t.largura = 0.62f; t.verticalidade = 0.45f; break;
                case PerfilTime.Velocista: t.estilo = 2; t.pressao = 0.50f; t.linhaDefensiva = 0.50f; t.largura = 0.78f; t.verticalidade = 0.75f; break;
                default: t.estilo = 0; t.pressao = 0.55f; t.linhaDefensiva = 0.50f; t.largura = 0.60f; t.verticalidade = 0.55f; break;
            }
            return t;
        }

        static List<TeamData> Construir()
        {
            const PadraoKit L = PadraoKit.Liso, V = PadraoKit.ListrasVerticais, Hz = PadraoKit.ListrasHorizontais,
                            M = PadraoKit.Metades, F = PadraoKit.Faixa, D = PadraoKit.FaixaDiagonal, Q = PadraoKit.Quadriculado;
            const FormaEscudo Cl = FormaEscudo.Classico, Re = FormaEscudo.Redondo, Hx = FormaEscudo.Hexagono, Lo = FormaEscudo.Losango, Br = FormaEscudo.Brasao;
            const PadraoEscudo pL = PadraoEscudo.Liso, pF = PadraoEscudo.Faixas, pM = PadraoEscudo.Metades, pD = PadraoEscudo.Diagonal, pC = PadraoEscudo.Cruzado;

            var l = new List<TeamData>
            {
                T(1, "Craquez FC", "CRQ", "Craquez", "BR", 0.70f, PerfilTime.Equilibrado, "4-4-2",
                    "1F4FD1", "F2F2F2", L, "0E2A6B", "1F4FD1",   "F2F2F2", "56A9DC", L, "F2F2F2", "F2F2F2",   "101828", "F5C400", D, "101828", "F5C400",
                    Cl, pF, SimboloEscudo.Estrela, "1F4FD1", "F2F2F2", "F5C400"),
                T(2, "Atlético Celeste", "ATC", "Celeste", "BR", 0.69f, PerfilTime.Tecnico, "4-3-3",
                    "5CB8E8", "FFFFFF", V, "FFFFFF", "5CB8E8",   "FFFFFF", "5CB8E8", L, "5CB8E8", "FFFFFF",   "0D1F3C", "F5C400", F, "0D1F3C", "0D1F3C",
                    Re, pM, SimboloEscudo.Sol, "5CB8E8", "FFFFFF", "0F3B66"),
                T(3, "Real Sertão", "RSE", "Juazeiro Velho", "BR", 0.66f, PerfilTime.Fisico, "4-4-2",
                    "C8202A", "F5C400", M, "F5C400", "C8202A",   "F5C400", "C8202A", L, "C8202A", "F5C400",   "141414", "F5C400", D, "141414", "141414",
                    Br, pC, SimboloEscudo.Coroa, "C8202A", "F5C400", "FFFFFF"),
                T(4, "Porto Dourado", "PDO", "Porto Dourado", "PT", 0.73f, PerfilTime.Posse, "4-3-3",
                    "F2C200", "0B2A5A", Hz, "0B2A5A", "F2C200",   "0B2A5A", "F2C200", L, "0B2A5A", "0B2A5A",   "F5F7FA", "0B2A5A", D, "F5F7FA", "0B2A5A",
                    Hx, pF, SimboloEscudo.Onda, "F2C200", "0B2A5A", "FFFFFF"),
                T(5, "União Tropical", "UTR", "Palmas do Sul", "BR", 0.64f, PerfilTime.Velocista, "4-3-3",
                    "0E8F3E", "FFFFFF", D, "FFFFFF", "0E8F3E",   "FFFFFF", "0E8F3E", D, "FFFFFF", "FFFFFF",   "F5C400", "0E8F3E", Hz, "0E8F3E", "F5C400",
                    Cl, pD, SimboloEscudo.Folha, "0E8F3E", "FFFFFF", "F5C400"),
                T(6, "Esporte Vulcão", "VUL", "Vila do Fogo", "BR", 0.68f, PerfilTime.Ofensivo, "4-2-3-1",
                    "F26B0F", "141414", V, "141414", "F26B0F",   "141414", "F26B0F", L, "141414", "141414",   "F2F4F7", "F26B0F", F, "F2F4F7", "F26B0F",
                    Lo, pM, SimboloEscudo.Chama, "F26B0F", "141414", "FFD23F"),
                T(7, "Leões da Serra", "LSE", "Serra Alta", "BR", 0.75f, PerfilTime.Equilibrado, "4-4-2",
                    "7A1230", "E3B94B", F, "E3B94B", "7A1230",   "E3B94B", "7A1230", L, "7A1230", "E3B94B",   "F5F5F0", "7A1230", V, "7A1230", "F5F5F0",
                    Br, pL, SimboloEscudo.Montanha, "7A1230", "E3B94B", "E3B94B"),
                T(8, "Estrela do Norte", "ENO", "Boa Vista do Norte", "BR", 0.62f, PerfilTime.Defensivo, "4-2-3-1",
                    "1A1A1A", "FFFFFF", V, "1A1A1A", "FFFFFF",   "FFFFFF", "1A1A1A", V, "FFFFFF", "1A1A1A",   "1D5FD6", "FFFFFF", F, "1D5FD6", "1D5FD6",
                    Re, pL, SimboloEscudo.Estrela, "1A1A1A", "FFFFFF", "FFFFFF"),
                T(9, "Pampa FC", "PAM", "Santa Pampa", "AR", 0.67f, PerfilTime.Fisico, "4-4-2",
                    "0A5C36", "C8202A", M, "0A5C36", "C8202A",   "F2F2F2", "0A5C36", F, "F2F2F2", "F2F2F2",   "C8202A", "0A5C36", L, "0A5C36", "C8202A",
                    Cl, pC, SimboloEscudo.Cruz, "0A5C36", "C8202A", "F2F2F2"),
                T(10, "Marujos do Cais", "MCA", "Cais Novo", "PT", 0.60f, PerfilTime.Defensivo, "4-4-2",
                    "FFFFFF", "111111", F, "111111", "FFFFFF",   "111111", "FFFFFF", L, "111111", "111111",   "0F8B9E", "FFFFFF", Hz, "0F8B9E", "FFFFFF",
                    Hx, pF, SimboloEscudo.Anel, "FFFFFF", "111111", "111111"),
                T(11, "Ferroviário Atlântico", "FAT", "Estação Atlântica", "BR", 0.63f, PerfilTime.Contra, "4-4-2",
                    "6A2C91", "FFFFFF", L, "FFFFFF", "6A2C91",   "FFFFFF", "6A2C91", Hz, "6A2C91", "FFFFFF",   "F5C400", "22162B", D, "22162B", "F5C400",
                    Lo, pD, SimboloEscudo.Raio, "6A2C91", "FFFFFF", "F5C400"),
                T(12, "Sol Nascente", "SNA", "Nascente", "BR", 0.65f, PerfilTime.Ofensivo, "4-3-3",
                    "FFD100", "D62828", V, "D62828", "FFD100",   "D62828", "FFD100", L, "D62828", "D62828",   "162038", "FFD100", F, "162038", "162038",
                    Re, pM, SimboloEscudo.Sol, "FFD100", "D62828", "FFFFFF"),
                T(13, "Tigres do Vale", "TVA", "Vale Verde", "BR", 0.71f, PerfilTime.Velocista, "4-3-3",
                    "F58220", "FFFFFF", Hz, "FFFFFF", "F58220",   "FFFFFF", "F58220", L, "F58220", "FFFFFF",   "181818", "F58220", V, "181818", "F58220",
                    Br, pF, SimboloEscudo.Raio, "F58220", "FFFFFF", "1A1A1A"),
                T(14, "Corsários FC", "COR", "Baía dos Corsários", "EN", 0.69f, PerfilTime.Contra, "4-2-3-1",
                    "151515", "D62828", Hz, "151515", "D62828",   "D62828", "151515", L, "151515", "D62828",   "F4F4F4", "D62828", D, "151515", "F4F4F4",
                    Cl, pF, SimboloEscudo.Cruz, "151515", "D62828", "FFFFFF"),
                T(15, "Inter Aurora", "IAU", "Aurora", "IT", 0.76f, PerfilTime.Posse, "4-3-3",
                    "D62828", "FFFFFF", V, "FFFFFF", "D62828",   "FFFFFF", "D62828", L, "FFFFFF", "FFFFFF",   "141E38", "F5C400", L, "141E38", "141E38",
                    Hx, pM, SimboloEscudo.Estrela, "D62828", "FFFFFF", "F5C400"),
                T(16, "Cerrado EC", "CER", "Cerrado", "BR", 0.58f, PerfilTime.Defensivo, "4-4-2",
                    "8DC63F", "1B3A8A", L, "1B3A8A", "8DC63F",   "1B3A8A", "8DC63F", F, "1B3A8A", "1B3A8A",   "F5F7F2", "1B3A8A", D, "F5F7F2", "8DC63F",
                    Re, pL, SimboloEscudo.Folha, "8DC63F", "1B3A8A", "FFFFFF"),
                T(17, "Dragões do Mar", "DMA", "Mar Vermelho", "ES", 0.78f, PerfilTime.Ofensivo, "4-3-3",
                    "1743B8", "E8B923", F, "1743B8", "E8B923",   "E8B923", "1743B8", D, "E8B923", "1743B8",   "B81D24", "E8B923", L, "B81D24", "B81D24",
                    Br, pC, SimboloEscudo.Chama, "1743B8", "E8B923", "FFFFFF"),
                T(18, "Alvorada SC", "ALV", "Alvorada", "BR", 0.57f, PerfilTime.Tecnico, "4-2-3-1",
                    "F28AB2", "FFFFFF", L, "FFFFFF", "F28AB2",   "FFFFFF", "F28AB2", Hz, "FFFFFF", "FFFFFF",   "4A153B", "F28AB2", D, "4A153B", "4A153B",
                    Lo, pL, SimboloEscudo.Lua, "F28AB2", "FFFFFF", "8A2A5C"),
                T(19, "Falcões Imperiais", "FIM", "Império", "DE", 0.74f, PerfilTime.Tecnico, "4-2-3-1",
                    "FFFFFF", "0B2A5A", L, "0B2A5A", "FFFFFF",   "0B2A5A", "FFFFFF", F, "0B2A5A", "0B2A5A",   "B51F29", "C9A227", V, "B51F29", "B51F29",
                    Cl, pM, SimboloEscudo.Coroa, "FFFFFF", "0B2A5A", "C9A227"),
                T(20, "Bravos do Sul", "BSU", "Campo Sul", "BR", 0.66f, PerfilTime.Fisico, "4-4-2",
                    "C8202A", "14407A", M, "14407A", "C8202A",   "14407A", "C8202A", L, "C8202A", "14407A",   "F4F6F9", "C8202A", F, "14407A", "F4F6F9",
                    Cl, pM, SimboloEscudo.Cruz, "C8202A", "14407A", "FFFFFF"),
                T(21, "Cometa FC", "COM", "Estrela Cadente", "BR", 0.61f, PerfilTime.Velocista, "4-3-3",
                    "7ED0F5", "FFE14D", D, "FFE14D", "7ED0F5",   "FFE14D", "7ED0F5", L, "7ED0F5", "FFE14D",   "171A3A", "FFE14D", D, "171A3A", "171A3A",
                    Re, pD, SimboloEscudo.Estrela, "7ED0F5", "FFE14D", "FFFFFF"),
                T(22, "Raízes EC", "RAI", "Raiz Funda", "BR", 0.59f, PerfilTime.Fisico, "4-4-2",
                    "6B3F1D", "F2E2B8", Hz, "F2E2B8", "6B3F1D",   "F2E2B8", "6B3F1D", L, "6B3F1D", "6B3F1D",   "1B9E4B", "F2E2B8", V, "1B9E4B", "1B9E4B",
                    Hx, pL, SimboloEscudo.Folha, "6B3F1D", "F2E2B8", "F2E2B8"),
                T(23, "Titãs Urbanos", "TUR", "Metrópole", "EN", 0.72f, PerfilTime.Fisico, "4-2-3-1",
                    "7D8590", "F58220", F, "2B2F36", "F58220",   "F58220", "2B2F36", L, "2B2F36", "F58220",   "14181F", "F58220", V, "14181F", "14181F",
                    Lo, pC, SimboloEscudo.Montanha, "7D8590", "2B2F36", "F58220"),
                T(24, "Pantanal AC", "PAN", "Pantanal", "BR", 0.64f, PerfilTime.Equilibrado, "4-4-2",
                    "0F8A4B", "F5D000", Q, "F5D000", "0F8A4B",   "F5D000", "0F8A4B", V, "0F8A4B", "F5D000",   "F4F8F5", "0F8A4B", D, "F4F8F5", "0F8A4B",
                    Br, pF, SimboloEscudo.Onda, "0F8A4B", "F5D000", "FFFFFF"),
                T(25, "Ondas Azuis", "OAZ", "Costa Azul", "ES", 0.70f, PerfilTime.Posse, "4-3-3",
                    "12B5C9", "FFFFFF", Hz, "FFFFFF", "12B5C9",   "FFFFFF", "12B5C9", L, "12B5C9", "FFFFFF",   "0A2239", "12B5C9", F, "0A2239", "0A2239",
                    Re, pF, SimboloEscudo.Onda, "12B5C9", "FFFFFF", "0B3D5C"),
                T(26, "Trovão Negro", "TNE", "Trovoada", "FR", 0.77f, PerfilTime.Ofensivo, "4-3-3",
                    "101010", "D4A017", D, "101010", "D4A017",   "D4A017", "101010", L, "101010", "101010",   "F3F4F6", "101010", F, "F3F4F6", "101010",
                    Hx, pD, SimboloEscudo.Raio, "101010", "D4A017", "D4A017"),
                T(27, "Vila Real", "VRE", "Vila Real", "PT", 0.62f, PerfilTime.Tecnico, "4-4-2",
                    "7B1E3A", "2B6CB0", M, "2B6CB0", "7B1E3A",   "FFFFFF", "7B1E3A", F, "FFFFFF", "7B1E3A",   "1E64C8", "FFFFFF", L, "1E64C8", "1E64C8",
                    Cl, pM, SimboloEscudo.Coroa, "7B1E3A", "2B6CB0", "FFFFFF"),
                T(28, "Brasa FC", "BRA", "Brasília Nova", "BR", 0.67f, PerfilTime.Contra, "4-2-3-1",
                    "E02B20", "111111", Hz, "111111", "E02B20",   "111111", "E02B20", L, "E02B20", "111111",   "FFD23F", "111111", D, "111111", "FFD23F",
                    Lo, pL, SimboloEscudo.Chama, "E02B20", "111111", "FFD23F"),
                T(29, "Aurora Boreal", "ABO", "Fiorde Branco", "EN", 0.60f, PerfilTime.Posse, "4-3-3",
                    "3CC7A5", "5B2A86", V, "5B2A86", "3CC7A5",   "5B2A86", "3CC7A5", D, "5B2A86", "5B2A86",   "F5F8FA", "5B2A86", F, "F5F8FA", "3CC7A5",
                    Re, pD, SimboloEscudo.Lua, "3CC7A5", "5B2A86", "FFFFFF"),
                T(30, "Cavaleiros do Oeste", "COE", "Fronteira Oeste", "ES", 0.74f, PerfilTime.Defensivo, "4-4-2",
                    "10285C", "C8202A", L, "10285C", "C8202A",   "C8202A", "10285C", F, "10285C", "10285C",   "F2F4F8", "10285C", M, "F2F4F8", "F2F4F8",
                    Br, pC, SimboloEscudo.Cruz, "10285C", "C8202A", "FFFFFF"),
                T(31, "Jaguares EC", "JAG", "Selva Alta", "BR", 0.69f, PerfilTime.Velocista, "4-3-3",
                    "F2C300", "151515", Q, "151515", "F2C300",   "151515", "F2C300", V, "151515", "151515",   "0E7C47", "F2C300", L, "0E7C47", "0E7C47",
                    Hx, pM, SimboloEscudo.Anel, "F2C300", "151515", "FFFFFF"),
                T(32, "Mistral United", "MIS", "Porto Mistral", "FR", 0.80f, PerfilTime.Equilibrado, "4-3-3",
                    "F4F7FA", "4AA3DF", F, "F4F7FA", "4AA3DF",   "1E5FA8", "F4F7FA", L, "1E5FA8", "1E5FA8",   "141926", "4AA3DF", D, "141926", "141926",
                    Cl, pF, SimboloEscudo.Bola, "F4F7FA", "4AA3DF", "1E5FA8"),
            };
            for (int i = 0; i < l.Count; i++) KitChooser.PreencherGoleiros(l[i]);
            return l;
        }
    }
}
