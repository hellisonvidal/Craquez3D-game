using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Craquez
{
    /// <summary>Layouts de botões do controle conforme eFootball (PlayStation / Xbox / Switch / genérico).</summary>
    public enum LayoutControle
    {
        /// <summary>Padrão eFootball: Chute no □ (X), Passe Alto/Cruzamento e Carrinho no ○ (B), Passe no ✕ (A), Profundidade no △ (Y).</summary>
        ChuteNoQuadrado = 0,
        /// <summary>Alternativo: Chute no ○ (B), Passe Alto/Cruzamento e Carrinho no □ (X), Passe no ✕ (A), Profundidade no △ (Y).</summary>
        ChuteNoCirculo = 1
    }

    public enum QualidadeGrafica { Baixa = 0, Media = 1, Alta = 2 }

    public enum PapelControle { Atacante = 0, Goleiro = 1 }

    /// <summary>Analógico de toque: flutuante (nasce onde o dedo encosta), fixo (sempre no mesmo canto) ou ancorado (nasce onde o dedo encosta e não sai do lugar).</summary>
    public enum ModoJoystick { Flutuante = 0, Fixo = 1, Ancorado = 2 }

    public enum TipoAssistenciaPasse { Manual = 0, SemiAssistido = 1, Assistido = 2 }

    /// <summary>Formações táticas disponíveis.</summary>
    public enum Formacao { _442 = 0, _433 = 1, _4231 = 2, _352 = 3, _532 = 4, _451 = 5, _343 = 6 }

    /// <summary>Estilo de jogo do time.</summary>
    public enum EstiloJogo { Balanceado = 0, Posse = 1, ContraAtaque = 2, PressaoAlta = 3, Defensivo = 4 }

    /// <summary>Configurações do jogador, salvas no aparelho (PlayerPrefs).</summary>
    public static class GameSettings
    {
        const string KLayout = "craquez.layout.efootball", KCam = "craquez.camera", KQual = "craquez.qualidade",
                     KVol = "craquez.volume", KPapel = "craquez.papel", KVib = "craquez.vibracao", KInv = "craquez.inverterX",
                     KMapa = "craquez.minimapa", KNomes = "craquez.nomes", KTempo = "craquez.tempo", KDif = "craquez.dificuldade", KDifAjuste = "craquez.dificuldade.ajuste", KVar = "craquez.var", KClube = "craquez.clube", KAdversario = "craquez.adversario",
                     KCamPartida = "craquez.cameraPartida.v19", KTime = "craquez.timeUsuario",
                     KUnifMandante = "craquez.uniformeMandante", KUnifVisitante = "craquez.uniformeVisitante",
                     KJoy = "craquez.joystick", KTam = "craquez.tamanhoControles", KCorrerAnalog = "craquez.correrAnalogico",
                     KPasseAssist = "craquez.passeAssist",
                     KFormacao = "craquez.formacao", KEstilo = "craquez.estilo",
                     KPressao = "craquez.pressao", KLinhaDef = "craquez.linhaDef", KLargura = "craquez.largura", KVertical = "craquez.vertical";

        public static ModoJoystick Joystick
        {
            get { return (ModoJoystick)Mathf.Clamp(PlayerPrefs.GetInt(KJoy, 0), 0, 2); }
            set { PlayerPrefs.SetInt(KJoy, (int)value); PlayerPrefs.Save(); }
        }

        /// <summary>Tamanho dos controles de toque: 0 = pequeno, 1 = médio, 2 = grande.</summary>
        public static int TamanhoControles
        {
            get { return Mathf.Clamp(PlayerPrefs.GetInt(KTam, 1), 0, 2); }
            set { PlayerPrefs.SetInt(KTam, Mathf.Clamp(value, 0, 2)); PlayerPrefs.Save(); }
        }
        public static float EscalaControles { get { return TamanhoControles == 0 ? 0.85f : (TamanhoControles == 2 ? 1.17f : 1f); } }

        /// <summary>Arrastar o analógico até a borda externa também corre (sprint).</summary>
        public static bool CorrerNoAnalogico
        {
            get { return PlayerPrefs.GetInt(KCorrerAnalog, 1) == 1; }
            set { PlayerPrefs.SetInt(KCorrerAnalog, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>Partida: duração de cada tempo (minutos reais).</summary>
        public static readonly int[] DuracoesTempo = { 2, 3, 5, 8, 12 };

        public static bool MiniMapa
        {
            get { return PlayerPrefs.GetInt(KMapa, 1) == 1; }
            set { PlayerPrefs.SetInt(KMapa, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        public static bool NomesJogadores
        {
            get { return PlayerPrefs.GetInt(KNomes, 1) == 1; }
            set { PlayerPrefs.SetInt(KNomes, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>Índice em <see cref="DuracoesTempo"/>.</summary>
        public static int DuracaoTempo
        {
            get { return Mathf.Clamp(PlayerPrefs.GetInt(KTempo, 1), 0, DuracoesTempo.Length - 1); }
            set { PlayerPrefs.SetInt(KTempo, Mathf.Clamp(value, 0, DuracoesTempo.Length - 1)); PlayerPrefs.Save(); }
        }

        /// <summary>0 = Amador, 1 = Profissional, 2 = Lenda, 3 = Lendário, 4 = Ajustável (IA adversária).</summary>
        public static int Dificuldade
        {
            get { return DifficultyProfile.ClampNivel(PlayerPrefs.GetInt(KDif, 1)); }
            set { PlayerPrefs.SetInt(KDif, DifficultyProfile.ClampNivel(value)); PlayerPrefs.Save(); }
        }

        /// <summary>VAR ligado (revisa gols com falta não vista, pênaltis e vermelhos diretos).</summary>
        public static bool VarAtivo
        {
            get { return PlayerPrefs.GetInt(KVar, 1) == 1; }
            set { PlayerPrefs.SetInt(KVar, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>Nível 0..10 usado quando a dificuldade é "Ajustável".</summary>
        public static int DificuldadeAjuste
        {
            get { return DifficultyProfile.ClampAjuste(PlayerPrefs.GetInt(KDifAjuste, DifficultyProfile.AjustePadrao)); }
            set { PlayerPrefs.SetInt(KDifAjuste, DifficultyProfile.ClampAjuste(value)); PlayerPrefs.Save(); }
        }

        /// <summary>Índice em CameraRig.ModosPartida.</summary>
        public static int CameraPartida
        {
            get { return PlayerPrefs.GetInt(KCamPartida, 0); }
            set { PlayerPrefs.SetInt(KCamPartida, value); PlayerPrefs.Save(); }
        }

        /// <summary>Mando de campo do usuário: 0 = joga em casa (mandante), 1 = joga fora (visitante).</summary>
        public static int TimeUsuario
        {
            get { return Mathf.Clamp(PlayerPrefs.GetInt(KTime, 0), 0, 1); }
            set { PlayerPrefs.SetInt(KTime, Mathf.Clamp(value, 0, 1)); PlayerPrefs.Save(); }
        }

        /// <summary>Clube do usuário (1..32, ver <see cref="TeamCatalog"/>).</summary>
        public static int ClubeUsuario
        {
            get { return Mathf.Clamp(PlayerPrefs.GetInt(KClube, 1), 1, TeamCatalog.Quantidade); }
            set { PlayerPrefs.SetInt(KClube, Mathf.Clamp(value, 1, TeamCatalog.Quantidade)); PlayerPrefs.Save(); }
        }

        /// <summary>Clube adversário (1..32); 0 = sorteado a cada partida.</summary>
        public static int ClubeAdversario
        {
            get { return Mathf.Clamp(PlayerPrefs.GetInt(KAdversario, 0), 0, TeamCatalog.Quantidade); }
            set { PlayerPrefs.SetInt(KAdversario, Mathf.Clamp(value, 0, TeamCatalog.Quantidade)); PlayerPrefs.Save(); }
        }

        /// <summary>Uniforme do time mandante: 0 = I (Titular), 1 = II (Reserva), 2 = III (Alternativo).</summary>
        public static int UniformeMandante
        {
            get { return Mathf.Clamp(PlayerPrefs.GetInt(KUnifMandante, 0), 0, TeamData.TotalUniformes - 1); }
            set { PlayerPrefs.SetInt(KUnifMandante, Mathf.Clamp(value, 0, TeamData.TotalUniformes - 1)); PlayerPrefs.Save(); }
        }

        /// <summary>Uniforme do time visitante: 0 = I (Titular), 1 = II (Reserva), 2 = III (Alternativo).</summary>
        public static int UniformeVisitante
        {
            get { return Mathf.Clamp(PlayerPrefs.GetInt(KUnifVisitante, 1), 0, TeamData.TotalUniformes - 1); }
            set { PlayerPrefs.SetInt(KUnifVisitante, Mathf.Clamp(value, 0, TeamData.TotalUniformes - 1)); PlayerPrefs.Save(); }
        }

        /// <summary>Campeonato/Copa em andamento (texto de <see cref="Competition.Serializar"/>); vazio = nenhum.</summary>
        public static string CompeticaoSalva
        {
            get { return PlayerPrefs.GetString("craquez.competicao", ""); }
            set { PlayerPrefs.SetString("craquez.competicao", value ?? ""); PlayerPrefs.Save(); }
        }

        /// <summary>0 = Manual, 1 = Semi-Assistido, 2 = Assistido.</summary>
        public static TipoAssistenciaPasse AssistenciaPasse
        {
            get { return (TipoAssistenciaPasse)Mathf.Clamp(PlayerPrefs.GetInt(KPasseAssist, 1), 0, 2); }
            set { PlayerPrefs.SetInt(KPasseAssist, (int)value); PlayerPrefs.Save(); }
        }

        /// <summary>Formação do time do usuário (padrão 4-4-2).</summary>
        public static Formacao FormacaoUsuario
        {
            get { return (Formacao)Mathf.Clamp(PlayerPrefs.GetInt(KFormacao, 0), 0, 6); }
            set { PlayerPrefs.SetInt(KFormacao, (int)value); PlayerPrefs.Save(); }
        }

        /// <summary>Converte Formacao enum para string legível (ex.: _352 -> "3-5-2").</summary>
        public static string FormacaoParaString(Formacao f)
        {
            switch (f)
            {
                case Formacao._442: return "4-4-2";
                case Formacao._433: return "4-3-3";
                case Formacao._4231: return "4-2-3-1";
                case Formacao._352: return "3-5-2";
                case Formacao._532: return "5-3-2";
                case Formacao._451: return "4-5-1";
                case Formacao._343: return "3-4-3";
                default: return "4-4-2";
            }
        }

        /// <summary>Estilo de jogo do time do usuário (padrão Balanceado).</summary>
        public static EstiloJogo EstiloUsuario
        {
            get { return (EstiloJogo)Mathf.Clamp(PlayerPrefs.GetInt(KEstilo, 0), 0, 4); }
            set { PlayerPrefs.SetInt(KEstilo, (int)value); PlayerPrefs.Save(); }
        }

        /// <summary>Pressão do time (0..1).</summary>
        public static float PressaoUsuario
        {
            get { return Mathf.Clamp01(PlayerPrefs.GetFloat(KPressao, 0.6f)); }
            set { PlayerPrefs.SetFloat(KPressao, Mathf.Clamp01(value)); PlayerPrefs.Save(); }
        }

        /// <summary>Linha defensiva (0..1).</summary>
        public static float LinhaDefensivaUsuario
        {
            get { return Mathf.Clamp01(PlayerPrefs.GetFloat(KLinhaDef, 0.55f)); }
            set { PlayerPrefs.SetFloat(KLinhaDef, Mathf.Clamp01(value)); PlayerPrefs.Save(); }
        }

        /// <summary>Largura do time (0..1).</summary>
        public static float LarguraUsuario
        {
            get { return Mathf.Clamp01(PlayerPrefs.GetFloat(KLargura, 0.85f)); }
            set { PlayerPrefs.SetFloat(KLargura, Mathf.Clamp01(value)); PlayerPrefs.Save(); }
        }

        /// <summary>Verticalidade do time (0..1).</summary>
        public static float VerticalidadeUsuario
        {
            get { return Mathf.Clamp01(PlayerPrefs.GetFloat(KVertical, 0.55f)); }
            set { PlayerPrefs.SetFloat(KVertical, Mathf.Clamp01(value)); PlayerPrefs.Save(); }
        }

        public static LayoutControle Layout
        {
            get { return (LayoutControle)PlayerPrefs.GetInt(KLayout, 0); }
            set { PlayerPrefs.SetInt(KLayout, (int)value); PlayerPrefs.Save(); }
        }

        /// <summary>Câmera padrão ao entrar na arena (0 = atrás do atacante rumo ao gol).</summary>
        public static int CameraPadrao
        {
            get { return PlayerPrefs.GetInt(KCam, 0); }
            set { PlayerPrefs.SetInt(KCam, value); PlayerPrefs.Save(); }
        }

        public static QualidadeGrafica Qualidade
        {
            get { return (QualidadeGrafica)PlayerPrefs.GetInt(KQual, Application.isMobilePlatform ? 1 : 2); }
            set { PlayerPrefs.SetInt(KQual, (int)value); PlayerPrefs.Save(); Aplicar(); }
        }

        public static float Volume
        {
            get { return PlayerPrefs.GetFloat(KVol, 1f); }
            set { PlayerPrefs.SetFloat(KVol, Mathf.Clamp01(value)); PlayerPrefs.Save(); AudioListener.volume = Mathf.Clamp01(value); }
        }

        public static PapelControle Papel
        {
            get { return (PapelControle)PlayerPrefs.GetInt(KPapel, 0); }
            set { PlayerPrefs.SetInt(KPapel, (int)value); PlayerPrefs.Save(); }
        }

        public static bool Vibracao
        {
            get { return PlayerPrefs.GetInt(KVib, 1) == 1; }
            set { PlayerPrefs.SetInt(KVib, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        static int baseW, baseH;

        /// <summary>Aplica qualidade gráfica, mapa de sombras e volume (chamado na inicialização e ao mudar).</summary>
        public static void Aplicar()
        {
            AudioListener.volume = Volume;
            var q = Qualidade;
            Application.targetFrameRate = q == QualidadeGrafica.Baixa ? 30 : 60;
            // qualidade baixa: texturas na metade da resolução (menos memória e banda nos celulares fracos)
            QualitySettings.globalTextureMipmapLimit = q == QualidadeGrafica.Baixa ? 1 : 0;
            QualitySettings.anisotropicFiltering = q == QualidadeGrafica.Baixa ? AnisotropicFiltering.Enable : AnisotropicFiltering.ForceEnable;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null)
            {
                urp.msaaSampleCount = q == QualidadeGrafica.Baixa ? 1 : (q == QualidadeGrafica.Media ? 2 : 4);
                urp.shadowDistance = q == QualidadeGrafica.Baixa ? 72f : (q == QualidadeGrafica.Media ? 106f : 138f);
                urp.shadowCascadeCount = q == QualidadeGrafica.Baixa ? 1 : (q == QualidadeGrafica.Media ? 2 : 4);
                urp.cascade2Split = 0.24f;
                urp.cascade4Split = new Vector3(0.065f, 0.19f, 0.45f);
                urp.shadowDepthBias = 0.80f;
                urp.shadowNormalBias = 0.75f;
            }
            if (Platform.IsTv)
            {
                // TV (Google TV / Android TV 4K): mantém a tela na resolução nativa (menus e placar nítidos em 4K)
                // e desenha o 3D em 720p/1080p/1440p pelo renderScale do URP (leve para o processador da TV)
                int h = Screen.height > 0 ? Screen.height : 1080;
                if (urp != null) urp.renderScale = Mathf.Clamp((float)Platform.TvMaxRenderHeight(q) / h, 0.35f, 1f);
            }
            else if (Application.isMobilePlatform)
            {
                if (baseW == 0) { baseW = Screen.width; baseH = Screen.height; }
                float s = q == QualidadeGrafica.Baixa ? 0.7f : (q == QualidadeGrafica.Media ? 0.85f : 1f);
                if (urp != null) urp.renderScale = 1f;
                Screen.SetResolution(Mathf.RoundToInt(baseW * s), Mathf.RoundToInt(baseH * s), true);
            }
            if (RenderSettings.sun != null)
            {
                RenderSettings.sun.shadows = q == QualidadeGrafica.Baixa ? LightShadows.Hard : LightShadows.Soft;
                RenderSettings.sun.shadowBias = 0.022f;
                RenderSettings.sun.shadowNormalBias = 0.35f;
                RenderSettings.sun.shadowNearPlane = 0.15f;
            }
            if (WeatherSystem.Instance != null)
                WeatherSystem.Instance.RefreshShadowMaps();
            if (InstancedGrassField.Instance != null)
                InstancedGrassField.Instance.InvalidateGrid();
        }

        /// <summary>Multiplicador da densidade de chuva/partículas.</summary>
        public static float Particulas
        {
            get { var q = Qualidade; return q == QualidadeGrafica.Baixa ? 0.45f : (q == QualidadeGrafica.Media ? 0.75f : 1f); }
        }

        public static void Vibrar()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Vibracao) return;
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var h = new AndroidJavaClass("com.craquez.updater.Haptics"))
                    h.CallStatic("vibrate", activity, 35L);
            }
            catch (System.Exception) { }
#endif
        }
    }
}
