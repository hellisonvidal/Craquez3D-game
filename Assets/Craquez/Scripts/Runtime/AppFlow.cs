using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace Craquez
{
    /// <summary>
    /// Telas do jogo:
    /// Aviso (programado por IA) → Vídeo de abertura → "Toque na tela para iniciar" →
    /// [Atualização obrigatória, se houver versão nova] → Menu principal → Preparar treino / Configurações → Jogo / Pausa.
    /// Visual com a identidade do logo (azul-noite, azul elétrico, amarelo, vermelho), cartões grandes para toque,
    /// estádio ao vivo ao fundo (o clima escolhido aparece na hora) e navegação completa por controle e teclado.
    /// </summary>
    public class AppFlow : MonoBehaviour
    {
        public TrainingSession session;
        public MatchSession match;
        public AppUpdater updater;
        public VideoClip introClip;
        public CameraRig cameraRig;
        public Texture2D logo;

        enum Tela { Aviso, Video, ToqueIniciar, Atualizacao, Principal, Arena, Config, Pausa, Jogando, Partida, Competicao, Times }
        enum Tipo { Botao, Lista, Alternar, Volume, Info }

        /// <summary>Item navegável de uma tela.</summary>
        class Item
        {
            public string label, desc, section;
            public Tipo tipo;
            public Func<string> value;
            public Func<bool> on;
            public Action<int> change;
            public Action activate;
            public int column;
            public Rect rect; // preenchido no desenho (para toque)
        }

        Tela tela;
        Tela configBack;
        float telaTime;
        int sel;
        Ui ui;
        VideoPlayer vp;
        RenderTexture rt;
        bool videoStarted, videoDone;
        int climaSel; // 0..2 = clima, 3 = aleatório
        int arenaRow; // 0 = clima, 1 = papel, 2 = iniciar, 3 = voltar
        readonly List<Item> items = new List<Item>();
        bool usingPointer;
        bool inMatch;
        Competition comp;
        bool compJogando, compRegistrado;
        int compUsuarioTime;
        static readonly string[] Dificuldades = DifficultyProfile.Nomes;

        // altura (fração da tela) onde o texto aparece, logo abaixo do logo no último quadro do vídeo
        const float LogoTextY = 0.72f;

        static readonly string[] Climas = { "SOL", "CHUVA", "TEMPESTADE", "ALEATÓRIO" };
        static readonly string[] ClimaDesc =
        {
            "Céu limpo, gramado seco e rápido. Vento fraco.",
            "Gramado molhado, poças que freiam a bola, vento moderado.",
            "Chuva forte, raios, rajadas e muitas poças. Goleiro escorrega.",
            "Surpresa: o clima é sorteado ao entrar."
        };

        void Start()
        {
            ui = new Ui();
            GameSettings.Aplicar();
            climaSel = Selecao.Aleatorio ? 3 : (int)Selecao.Clima;
            session.OnPauseRequested += Pause;
            if (match != null)
            {
                match.OnPauseRequested += Pause;
                match.OnExitRequested += ExitMatch;
                match.OnRestartRequested += RestartMatch;
            }
            session.Preview();
            if (updater != null) updater.Check();
            Go(Tela.Aviso);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoteste") >= 0) StartCoroutine(AutoTeste());
        }

        /// <summary>
        /// Teste automático (build de diagnóstico): entra direto numa partida curta, acelera o tempo,
        /// conta os erros/exceções do log e fecha o jogo (código 0 = sem erros).
        /// </summary>
        IEnumerator AutoTeste()
        {
            int erros = 0;
            Application.logMessageReceived += (msg, stack, type) =>
            {
                if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
                {
                    erros++;
                    Console.WriteLine("[AUTOTESTE] ERRO: " + msg + " | " + (stack ?? "").Replace("\n", " | "));
                }
            };
            yield return new WaitForSecondsRealtime(2f);
            GameSettings.DuracaoTempo = 0;
            for (int rodada = 0; rodada < 2; rodada++)
            {
                climaSel = rodada == 0 ? 0 : 2;  // limpo e tempestade
                StartMatch();
                Console.WriteLine("[AUTOTESTE] partida " + (rodada + 1) + " iniciada");
                float inicio = Time.realtimeSinceStartup, fim = inicio + 150f;
                int foto = 0;
                while (Time.realtimeSinceStartup < fim)
                {
                    if (tela == Tela.Jogando && Time.timeScale > 0f && Time.timeScale < 4f) Time.timeScale = 4f;
                    // fotos da partida (artefato do workflow de diagnóstico): conferir texturas e uniformes
                    if (foto < 3 && Time.realtimeSinceStartup > inicio + 20f + foto * 40f)
                    {
                        string nome = "autoteste_" + (rodada + 1) + "_" + (++foto) + ".png";
                        // sem o módulo ScreenCapture no projeto: lê a tela no fim do quadro e grava o PNG
                        yield return new WaitForEndOfFrame();
                        var shot = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                        shot.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
                        shot.Apply();
                        System.IO.File.WriteAllBytes(nome, shot.EncodeToPNG());
                        Destroy(shot);
                        Console.WriteLine("[AUTOTESTE] foto " + nome);
                    }
                    yield return null;
                }
                Time.timeScale = 1f;
                Console.WriteLine("[AUTOTESTE] partida " + (rodada + 1) + " placar " + (match != null && match.Times != null ? match.Times[0].gols + "x" + match.Times[1].gols : "?") + " fase " + (match != null ? match.Phase.ToString() : "?"));
                ExitMatch();
                yield return new WaitForSecondsRealtime(1f);
            }
            Console.WriteLine("[AUTOTESTE] FIM erros=" + erros);
            Application.Quit(erros > 0 ? 1 : 0);
        }

        void OnDestroy()
        {
            if (session != null) session.OnPauseRequested -= Pause;
            if (match != null)
            {
                match.OnPauseRequested -= Pause;
                match.OnExitRequested -= ExitMatch;
                match.OnRestartRequested -= RestartMatch;
            }
            if (rt != null) rt.Release();
        }

        void Go(Tela t)
        {
            tela = t;
            telaTime = 0f;
            sel = 0;
            arenaRow = 0;
        }

        void Pause()
        {
            if (inMatch) match.SetPaused(true); else session.SetPaused(true);
            Go(Tela.Pausa);
        }

        void StartMatch()
        {
            Selecao.Aleatorio = climaSel == 3;
            if (climaSel < 3) Selecao.Clima = (Clima)climaSel;
            Clima c = Selecao.Resolver();
            try
            {
                session.SetPaused(false);
                match.modoCompeticao = false;
                match.Begin(c, GameSettings.TimeUsuario, GameSettings.DuracoesTempo[GameSettings.DuracaoTempo], GameSettings.Dificuldade, GameSettings.DificuldadeAjuste, GameSettings.ClubeUsuario, GameSettings.ClubeAdversario, GameSettings.UniformeMandante, GameSettings.UniformeVisitante);
                match.modoCompeticao = false;
                compJogando = false;
                inMatch = true;
                Go(Tela.Jogando);
            }
            catch (Exception e)
            {
                Debug.LogError("[Craquez 3D] Falha ao iniciar partida: " + e);
                if (match != null) match.Teardown();
                inMatch = false;
                compJogando = false;
                session.Preview();
                Go(Tela.Partida);
            }
        }

        // ------------------------------------------------------------ campeonato / copa

        void NovaCompeticao(TipoCompeticao tipo, int clubes)
        {
            comp = Competition.Criar(tipo, GameSettings.ClubeUsuario, clubes, Environment.TickCount & 0x7fffffff);
            GameSettings.CompeticaoSalva = comp.Serializar();
        }

        void JogarProximaDaCompeticao()
        {
            var j = comp != null ? comp.JogoDoUsuario() : null;
            if (j == null) return;
            bool casa = j.casa == comp.usuario;
            compUsuarioTime = casa ? 0 : 1;
            GameSettings.TimeUsuario = compUsuarioTime;
            Selecao.Aleatorio = climaSel == 3;
            if (climaSel < 3) Selecao.Clima = (Clima)climaSel;
            Clima c = Selecao.Resolver();
            try
            {
                session.SetPaused(false);
                match.modoCompeticao = true;
                match.condicaoUsuario = comp.condicao;
                match.Begin(c, compUsuarioTime, GameSettings.DuracoesTempo[GameSettings.DuracaoTempo], GameSettings.Dificuldade, GameSettings.DificuldadeAjuste, comp.usuario, casa ? j.fora : j.casa);
                match.modoCompeticao = true;
                compJogando = true;
                compRegistrado = false;
                inMatch = true;
                Go(Tela.Jogando);
            }
            catch (Exception e)
            {
                Debug.LogError("[Craquez 3D] Falha ao iniciar partida de competição: " + e);
                if (match != null) match.Teardown();
                inMatch = false;
                compJogando = false;
                session.Preview();
                Go(Tela.Competicao);
            }
        }

        /// <summary>No fim da partida de competição (e dos pênaltis, na Copa) grava o placar e simula o restante da rodada.</summary>
        void VerificarResultadoCompeticao()
        {
            if (!compJogando || compRegistrado || comp == null || match == null || !match.Active || match.Phase != MatchSession.Fase.Fim) return;
            var t = match.Times;
            int u = compUsuarioTime, a = 1 - u;
            bool empate = t[u].gols == t[a].gols;
            if (comp.tipo == TipoCompeticao.Copa && empate && !match.ShootoutFinished) return; // aguarda os pênaltis
            var rng = new System.Random();
            int pu = -1, pa = -1;
            if (empate && match.ShootoutFinished) { pu = t[u].penaltisConvertidos; pa = t[a].penaltisConvertidos; }
            var jogaram = new List<ResultadoJogador>();
            foreach (var mp in match.All)
                if (mp != null && mp.time == t[u] && !string.IsNullOrEmpty(mp.nome))
                    jogaram.Add(new ResultadoJogador { nome = mp.nome, staminaFinal = mp.stamina, amarelos = mp.expulso && mp.amarelos >= 2 ? 0 : mp.amarelos, expulso = mp.expulso, lesao = mp.lesao });
            comp.condicao.AposJogo(jogaram);
            comp.RegistrarUsuario(t[u].gols, t[a].gols, rng, pu, pa);
            comp.FinalizarRodada(rng);
            GameSettings.CompeticaoSalva = comp.Serializar();
            compRegistrado = true;
        }

        void ExitMatch()
        {
            if (match != null && match.Active) match.Teardown();
            inMatch = false;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            session.Preview();
            if (compJogando) { compJogando = false; Go(Tela.Competicao); return; }
            Go(Tela.Principal);
        }

        void RestartMatch()
        {
            if (compJogando) { ExitMatch(); return; }
            if (match != null && match.Active) match.Teardown();
            StartMatch();
        }

        // ------------------------------------------------------------ vídeo

        void StartVideo()
        {
            if (introClip == null) { videoDone = true; return; }
            rt = new RenderTexture(1280, 720, 0);
            vp = gameObject.AddComponent<VideoPlayer>();
            vp.playOnAwake = false;
            vp.clip = introClip;
            vp.isLooping = false;
            vp.renderMode = VideoRenderMode.RenderTexture;
            vp.targetTexture = rt;
            vp.audioOutputMode = VideoAudioOutputMode.Direct;
            vp.skipOnDrop = true;
            vp.loopPointReached += p => videoDone = true;
            vp.errorReceived += (p, msg) => { Debug.LogWarning("Vídeo de abertura: " + msg); videoDone = true; };
            vp.prepareCompleted += p => { p.Play(); videoStarted = true; };
            vp.Prepare();
        }

        // ------------------------------------------------------------ lógica

        void Update()
        {
            telaTime += Time.unscaledDeltaTime;
            VerificarResultadoCompeticao();

            if (updater != null && updater.UpdateRequired &&
                (tela == Tela.Principal || tela == Tela.Arena || tela == Tela.Config || tela == Tela.Partida || tela == Tela.Times))
                Go(Tela.Atualizacao);

            switch (tela)
            {
                case Tela.Aviso:
                    if (telaTime > 4.2f || (telaTime > 1.2f && InputBridge.AnyPressed)) { Go(Tela.Video); StartVideo(); }
                    break;
                case Tela.Video:
                    // toque durante o vídeo: pula direto para o quadro final (logo) em vez de parar no meio
                    if (!videoDone && vp != null && videoStarted && telaTime > 1.0f && InputBridge.AnyPressed && vp.frameCount > 2)
                    {
                        long last = (long)vp.frameCount - 2;
                        if (vp.frame < last) vp.frame = last;
                    }
                    if (videoDone || (!videoStarted && telaTime > 8f))
                    {
                        if (vp != null && vp.isPlaying) vp.Pause();
                        Go(Tela.ToqueIniciar);
                    }
                    break;
                case Tela.ToqueIniciar:
                    if (telaTime > 0.5f && InputBridge.AnyPressed)
                        Go(updater != null && updater.UpdateRequired ? Tela.Atualizacao : Tela.Principal);
                    break;
                case Tela.Atualizacao:
                    if (updater == null || (!updater.UpdateRequired && updater.State != AppUpdater.Estado.Verificando)) { Go(Tela.Principal); break; }
                    if (InputBridge.ConfirmPressed) updater.DownloadAndInstall();
                    break;
                case Tela.Jogando:
                    break;
                case Tela.Arena:
                    NavigateArena();
                    break;
                default:
                    NavigateList();
                    break;
            }
        }

        void NavigateList()
        {
            BuildItems();
            if (items.Count == 0) return;
            int dv = InputBridge.NavVertical();
            int dh = InputBridge.NavHorizontal();
            if (dv != 0 || dh != 0) usingPointer = false;
            if (dv != 0)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    sel = (sel + dv + items.Count) % items.Count;
                    if (items[sel].tipo != Tipo.Info) break;
                }
            }
            sel = Mathf.Clamp(sel, 0, items.Count - 1);
            var it = items[sel];
            if (dh != 0)
            {
                if (it.change != null) it.change(dh);
                else if ((tela == Tela.Partida || tela == Tela.Times) && it.tipo == Tipo.Botao)
                {
                    // alterna entre INICIAR AMISTOSO e VOLTAR
                    for (int i = 0; i < items.Count; i++)
                        if (i != sel && items[i].tipo == Tipo.Botao) { sel = i; break; }
                }
                else if (tela == Tela.Config || tela == Tela.Partida || tela == Tela.Times)
                {
                    // muda de coluna
                    int col = it.column + dh;
                    for (int i = 0; i < items.Count; i++)
                        if (items[i].column == col && items[i].tipo != Tipo.Info) { sel = i; break; }
                }
            }
            if (InputBridge.ConfirmPressed) Activate(it);
            else if (InputBridge.BackPressed) Back();
        }

        static void Activate(Item it)
        {
            if (it.activate != null) it.activate();
            else if (it.change != null) it.change(1);
        }

        void NavigateArena()
        {
            int dv = InputBridge.NavVertical();
            int dh = InputBridge.NavHorizontal();
            if (dv != 0 || dh != 0) usingPointer = false;
            if (dv != 0) arenaRow = Mathf.Clamp(arenaRow + dv, 0, 3);
            if (dh != 0)
            {
                if (arenaRow == 0) SetClima((climaSel + dh + 4) % 4);
                else if (arenaRow == 1) TogglePapel();
                else if (arenaRow >= 2) arenaRow = arenaRow == 2 ? 3 : 2;
            }
            if (InputBridge.ConfirmPressed)
            {
                if (arenaRow == 0 || arenaRow == 1) arenaRow++;
                else if (arenaRow == 2) StartTraining();
                else Go(Tela.Principal);
            }
            else if (InputBridge.BackPressed) Go(Tela.Principal);
        }

        void SetClima(int c)
        {
            climaSel = c;
            // o estádio ao fundo já mostra o clima escolhido
            if (c < 3 && session.weather != null && session.weather.Current != (Clima)c) session.weather.Apply((Clima)c);
        }

        static void TogglePapel()
        {
            GameSettings.Papel = GameSettings.Papel == PapelControle.Atacante ? PapelControle.Goleiro : PapelControle.Atacante;
        }

        void Back()
        {
            switch (tela)
            {
                case Tela.Arena: Go(Tela.Principal); break;
                case Tela.Times: Go(Tela.Principal); break;
                case Tela.Partida: Go(Tela.Times); break;
                case Tela.Competicao: Go(Tela.Principal); break;
                case Tela.Config: Go(configBack); break;
                case Tela.Pausa: Resume(); break;
            }
        }

        void Resume()
        {
            if (inMatch) match.SetPaused(false); else session.SetPaused(false);
            Go(Tela.Jogando);
        }

        void BuildItems()
        {
            items.Clear();
            switch (tela)
            {
                case Tela.Principal:
                    if (match != null)
                        items.Add(new Item { label = "AMISTOSO", desc = "11 contra 11: jogo completo com árbitro, regras, clima e IA tática • escolha seu time", activate = () => Go(Tela.Times) });
                    if (match != null)
                        items.Add(new Item { label = "CAMPEONATO / COPA", desc = "Tabela salva • 32 clubes • enfrente a temporada ou o mata-mata", activate = () => { comp = Competition.Carregar(GameSettings.CompeticaoSalva); Go(Tela.Competicao); } });
                    items.Add(new Item { label = "ARENA DE TREINO", desc = "Finalização contra o goleiro • escolha o clima e quem você controla", activate = () => Go(Tela.Arena) });
                    items.Add(new Item { label = "CONFIGURAÇÕES", desc = "Controles, câmera, gráficos, som e atualizações", activate = () => { configBack = Tela.Principal; Go(Tela.Config); } });
                    items.Add(new Item { label = "SAIR DO JOGO", desc = "Fechar o Craquez 3D", activate = Application.Quit });
                    break;

                case Tela.Competicao:
                    {
                        var jogo = comp != null && !comp.Terminou ? comp.JogoDoUsuario() : null;
                        if (jogo != null)
                        {
                            var adv = TeamCatalog.Obter(jogo.casa == comp.usuario ? jogo.fora : jogo.casa);
                            items.Add(new Item { label = "JOGAR PRÓXIMA PARTIDA", desc = comp.NomeRodada() + " • " + (jogo.casa == comp.usuario ? "em casa" : "fora") + " contra " + adv.nome, activate = JogarProximaDaCompeticao });
                        }
                        items.Add(new Item { label = "NOVO CAMPEONATO", desc = "8 clubes, pontos corridos, turno único", activate = () => NovaCompeticao(TipoCompeticao.Campeonato, 8) });
                        items.Add(new Item { label = "NOVA COPA", desc = "16 clubes, mata-mata (empate vai para os pênaltis)", activate = () => NovaCompeticao(TipoCompeticao.Copa, 16) });
                        items.Add(new Item { label = "VOLTAR", desc = "Seu clube: " + TeamCatalog.Obter(GameSettings.ClubeUsuario).nome + " (troque em Amistoso)", activate = () => Go(Tela.Principal) });
                    }
                    break;

                case Tela.Pausa when inMatch:
                    items.Add(new Item { label = "CONTINUAR", activate = Resume });
                    items.Add(new Item
                    {
                        label = "SUBSTITUIR ATLETA", tipo = Tipo.Botao,
                        value = () => match.UserSubLabel(),
                        activate = () => { if (match.PerformUserSubstitution()) Resume(); }
                    });
                    items.Add(new Item { label = "CÂMERA", tipo = Tipo.Lista, value = () => CameraRig.Nome(cameraRig.mode), change = d => match.CycleCameraFromMenu() });
                    items.Add(new Item { label = "MINI MAPA", tipo = Tipo.Lista, value = () => GameSettings.MiniMapa ? "Ligado" : "Desligado", change = d => GameSettings.MiniMapa = !GameSettings.MiniMapa });
                    items.Add(new Item { label = "NOMES DOS JOGADORES", tipo = Tipo.Lista, value = () => GameSettings.NomesJogadores ? "Ligados" : "Desligados", change = d => GameSettings.NomesJogadores = !GameSettings.NomesJogadores });
                    items.Add(new Item { label = "TIPO DE PASSE", tipo = Tipo.Lista, value = () => GameSettings.AssistenciaPasse == TipoAssistenciaPasse.Manual ? "Manual" : (GameSettings.AssistenciaPasse == TipoAssistenciaPasse.SemiAssistido ? "Semi-Assistido" : "Assistido"), change = d => GameSettings.AssistenciaPasse = (TipoAssistenciaPasse)(((int)GameSettings.AssistenciaPasse + d + 3) % 3) });
                    items.Add(new Item { label = "CONFIGURAÇÕES", activate = () => { configBack = Tela.Pausa; Go(Tela.Config); } });
                    items.Add(new Item { label = "SAIR PARA O MENU", activate = ExitMatch });
                    break;

                case Tela.Times:
                    items.Add(new Item
                    {
                        column = 0, label = "Clube", tipo = Tipo.Lista,
                        value = () => ResumoClubeLado(0),
                        change = d => CiclarClubeDoLado(0, d)
                    });
                    items.Add(new Item
                    {
                        column = 0, label = "Uniforme", tipo = Tipo.Lista,
                        value = () => TeamData.NomeUniforme(GameSettings.UniformeMandante),
                        change = d => DefinirUniformeDoLado(0, GameSettings.UniformeMandante + d)
                    });
                    items.Add(new Item
                    {
                        column = 0, label = "Controle", tipo = Tipo.Lista,
                        value = () => GameSettings.TimeUsuario == 0 ? "Você (Mandante)" : "CPU (IA)",
                        change = d => DefinirControlador(1 - GameSettings.TimeUsuario)
                    });
                    items.Add(new Item
                    {
                        column = 1, label = "Clube", tipo = Tipo.Lista,
                        value = () => ResumoClubeLado(1),
                        change = d => CiclarClubeDoLado(1, d)
                    });
                    items.Add(new Item
                    {
                        column = 1, label = "Uniforme", tipo = Tipo.Lista,
                        value = () => TeamData.NomeUniforme(GameSettings.UniformeVisitante),
                        change = d => DefinirUniformeDoLado(1, GameSettings.UniformeVisitante + d)
                    });
                    items.Add(new Item
                    {
                        column = 1, label = "Controle", tipo = Tipo.Lista,
                        value = () => GameSettings.TimeUsuario == 1 ? "Você (Visitante)" : "CPU (IA)",
                        change = d => DefinirControlador(1 - GameSettings.TimeUsuario)
                    });
                    items.Add(new Item { column = 0, label = "CONTINUAR", tipo = Tipo.Botao, activate = () => Go(Tela.Partida) });
                    items.Add(new Item { column = 1, label = "VOLTAR", tipo = Tipo.Botao, activate = () => Go(Tela.Principal) });
                    break;

                case Tela.Partida:
                    items.Add(new Item
                    {
                        section = "PARTIDA", label = "Clima", tipo = Tipo.Lista, value = () => Climas[climaSel],
                        change = d => SetClima((climaSel + d + 4) % 4)
                    });
                    items.Add(new Item
                    {
                        label = "Duração", tipo = Tipo.Lista, value = () => "2 x " + GameSettings.DuracoesTempo[GameSettings.DuracaoTempo] + " min",
                        change = d => GameSettings.DuracaoTempo = (GameSettings.DuracaoTempo + d + GameSettings.DuracoesTempo.Length) % GameSettings.DuracoesTempo.Length
                    });
                    items.Add(new Item { label = "Dificuldade", tipo = Tipo.Lista, value = () => DifficultyProfile.Rotulo(GameSettings.Dificuldade, GameSettings.DificuldadeAjuste), change = d => GameSettings.Dificuldade = (GameSettings.Dificuldade + d + Dificuldades.Length) % Dificuldades.Length });
                    items.Add(new Item { label = "Nível ajustável", tipo = Tipo.Lista, value = () => GameSettings.DificuldadeAjuste + " / " + DifficultyProfile.AjusteMax + (GameSettings.Dificuldade == DifficultyProfile.Ajustavel ? "" : "  (só no modo Ajustável)"), change = d => GameSettings.DificuldadeAjuste += d });
                    items.Add(new Item { label = "VAR", tipo = Tipo.Alternar, on = () => GameSettings.VarAtivo, change = d => GameSettings.VarAtivo = !GameSettings.VarAtivo });
                    items.Add(new Item { section = "TÁTICA", column = 1, label = "Formação", tipo = Tipo.Lista, value = () => GameSettings.FormacaoParaString(GameSettings.FormacaoUsuario), change = d => GameSettings.FormacaoUsuario = (Formacao)(((int)GameSettings.FormacaoUsuario + d + 7) % 7) });
                    items.Add(new Item { column = 1, label = "Estilo de Jogo", tipo = Tipo.Lista, value = () => GameSettings.EstiloUsuario.ToString(), change = d => GameSettings.EstiloUsuario = (EstiloJogo)(((int)GameSettings.EstiloUsuario + d + 5) % 5) });
                    items.Add(new Item { column = 1, label = "Pressão", tipo = Tipo.Lista, value = () => Mathf.RoundToInt(GameSettings.PressaoUsuario * 100f) + "%", change = d => GameSettings.PressaoUsuario = Mathf.Clamp01(Mathf.Round(GameSettings.PressaoUsuario * 10f) / 10f + d * 0.1f) });
                    items.Add(new Item { column = 1, label = "Linha Defensiva", tipo = Tipo.Lista, value = () => Mathf.RoundToInt(GameSettings.LinhaDefensivaUsuario * 100f) + "%", change = d => GameSettings.LinhaDefensivaUsuario = Mathf.Clamp01(Mathf.Round(GameSettings.LinhaDefensivaUsuario * 10f) / 10f + d * 0.1f) });
                    items.Add(new Item { column = 1, label = "Largura", tipo = Tipo.Lista, value = () => Mathf.RoundToInt(GameSettings.LarguraUsuario * 100f) + "%", change = d => GameSettings.LarguraUsuario = Mathf.Clamp01(Mathf.Round(GameSettings.LarguraUsuario * 10f) / 10f + d * 0.1f) });
                    items.Add(new Item { column = 1, label = "Verticalidade", tipo = Tipo.Lista, value = () => Mathf.RoundToInt(GameSettings.VerticalidadeUsuario * 100f) + "%", change = d => GameSettings.VerticalidadeUsuario = Mathf.Clamp01(Mathf.Round(GameSettings.VerticalidadeUsuario * 10f) / 10f + d * 0.1f) });
                    items.Add(new Item
                    {
                        section = "EXIBIÇÃO", column = 1, label = "Câmera", tipo = Tipo.Lista,
                        value = () => CameraRig.Nome(CameraRig.ModosPartida[Mathf.Clamp(GameSettings.CameraPartida, 0, CameraRig.ModosPartida.Length - 1)]),
                        change = d => GameSettings.CameraPartida = (Mathf.Clamp(GameSettings.CameraPartida, 0, CameraRig.ModosPartida.Length - 1) + d + CameraRig.ModosPartida.Length) % CameraRig.ModosPartida.Length
                    });
                    items.Add(new Item { column = 1, label = "Mini mapa", tipo = Tipo.Alternar, on = () => GameSettings.MiniMapa, change = d => GameSettings.MiniMapa = !GameSettings.MiniMapa });
                    items.Add(new Item { column = 1, label = "Nomes dos jogadores", tipo = Tipo.Alternar, on = () => GameSettings.NomesJogadores, change = d => GameSettings.NomesJogadores = !GameSettings.NomesJogadores });
                    items.Add(new Item { column = 0, label = "INICIAR AMISTOSO", tipo = Tipo.Botao, activate = StartMatch });
                    items.Add(new Item { column = 1, label = "VOLTAR", tipo = Tipo.Botao, activate = () => Go(Tela.Times) });
                    break;

                case Tela.Pausa:
                    items.Add(new Item { label = "CONTINUAR", activate = Resume });
                    items.Add(new Item { label = "CÂMERA", tipo = Tipo.Lista, value = () => CameraRig.Nome(cameraRig.mode), change = d => cameraRig.Cycle() });
                    items.Add(new Item { label = "CONFIGURAÇÕES", activate = () => { configBack = Tela.Pausa; Go(Tela.Config); } });
                    items.Add(new Item { label = "SAIR PARA O MENU", activate = () => { session.SetPaused(false); session.Preview(); Go(Tela.Principal); } });
                    items.Add(new Item { label = "SAIR DO JOGO", activate = Application.Quit });
                    break;

                case Tela.Config:
                    items.Add(new Item
                    {
                        section = "CONTROLES", label = "Layout (eFootball)", tipo = Tipo.Lista,
                        value = () => GameSettings.Layout == LayoutControle.ChuteNoCirculo ? "Alternativo (Chute ○/B)" : "Padrão (Chute □/X)",
                        change = d => GameSettings.Layout = GameSettings.Layout == LayoutControle.ChuteNoCirculo ? LayoutControle.ChuteNoQuadrado : LayoutControle.ChuteNoCirculo
                    });
                    items.Add(new Item { label = "Controle conectado", tipo = Tipo.Info, value = ControllerName });
                    if (!Platform.IsTv)
                    {
                        items.Add(new Item
                        {
                            section = "TOQUE", label = "Analógico", tipo = Tipo.Lista,
                            value = () => GameSettings.Joystick == ModoJoystick.Fixo ? "Fixo" : (GameSettings.Joystick == ModoJoystick.Ancorado ? "Ancorado" : "Flutuante"),
                            change = d => GameSettings.Joystick = (ModoJoystick)(((int)GameSettings.Joystick + d + 3) % 3)
                        });
                        items.Add(new Item
                        {
                            label = "Tamanho dos botões", tipo = Tipo.Lista,
                            value = () => GameSettings.TamanhoControles == 0 ? "Pequeno" : (GameSettings.TamanhoControles == 2 ? "Grande" : "Médio"),
                            change = d => GameSettings.TamanhoControles = (GameSettings.TamanhoControles + d + 3) % 3
                        });
                        items.Add(new Item { label = "Correr no analógico (borda)", tipo = Tipo.Alternar, on = () => GameSettings.CorrerNoAnalogico, change = d => GameSettings.CorrerNoAnalogico = !GameSettings.CorrerNoAnalogico });
                        items.Add(new Item
                        {
                            section = "JOGABILIDADE", label = "Assistência de Passe", tipo = Tipo.Lista,
                            value = () => GameSettings.AssistenciaPasse == TipoAssistenciaPasse.Manual ? "Manual" : (GameSettings.AssistenciaPasse == TipoAssistenciaPasse.SemiAssistido ? "Semi-Assistido" : "Assistido"),
                            change = d => GameSettings.AssistenciaPasse = (TipoAssistenciaPasse)(((int)GameSettings.AssistenciaPasse + d + 3) % 3)
                        });
                        items.Add(new Item
                        {
                            section = "TÁTICA", label = "Formação", tipo = Tipo.Lista,
                            value = () => GameSettings.FormacaoParaString(GameSettings.FormacaoUsuario),
                            change = d => GameSettings.FormacaoUsuario = (Formacao)(((int)GameSettings.FormacaoUsuario + d + 7) % 7)
                        });
                        items.Add(new Item
                        {
                            label = "Estilo de Jogo", tipo = Tipo.Lista,
                            value = () => GameSettings.EstiloUsuario.ToString(),
                            change = d => GameSettings.EstiloUsuario = (EstiloJogo)(((int)GameSettings.EstiloUsuario + d + 5) % 5)
                        });
                        items.Add(new Item
                        {
                            label = "Pressão", tipo = Tipo.Lista,
                            value = () => Mathf.RoundToInt(GameSettings.PressaoUsuario * 100f) + "%",
                            change = d => GameSettings.PressaoUsuario = Mathf.Clamp01(Mathf.Round(GameSettings.PressaoUsuario * 10f) / 10f + d * 0.1f)
                        });
                        items.Add(new Item
                        {
                            section = "TÁTICA (AJUSTE)", column = 1, label = "Linha Defensiva", tipo = Tipo.Lista,
                            value = () => Mathf.RoundToInt(GameSettings.LinhaDefensivaUsuario * 100f) + "%",
                            change = d => GameSettings.LinhaDefensivaUsuario = Mathf.Clamp01(Mathf.Round(GameSettings.LinhaDefensivaUsuario * 10f) / 10f + d * 0.1f)
                        });
                        items.Add(new Item
                        {
                            column = 1, label = "Largura", tipo = Tipo.Lista,
                            value = () => Mathf.RoundToInt(GameSettings.LarguraUsuario * 100f) + "%",
                            change = d => GameSettings.LarguraUsuario = Mathf.Clamp01(Mathf.Round(GameSettings.LarguraUsuario * 10f) / 10f + d * 0.1f)
                        });
                        items.Add(new Item
                        {
                            column = 1, label = "Verticalidade", tipo = Tipo.Lista,
                            value = () => Mathf.RoundToInt(GameSettings.VerticalidadeUsuario * 100f) + "%",
                            change = d => GameSettings.VerticalidadeUsuario = Mathf.Clamp01(Mathf.Round(GameSettings.VerticalidadeUsuario * 10f) / 10f + d * 0.1f)
                        });
                    }
                    items.Add(new Item
                    {
                        section = "CÂMERA", label = "Câmera padrão", tipo = Tipo.Lista,
                        value = () => CameraRig.Nome(CameraRig.ModosAtacante[Mathf.Clamp(GameSettings.CameraPadrao, 0, CameraRig.ModosAtacante.Length - 1)]),
                        change = d => GameSettings.CameraPadrao = (GameSettings.CameraPadrao + d + CameraRig.ModosAtacante.Length) % CameraRig.ModosAtacante.Length
                    });
                    items.Add(new Item
                    {
                        section = "GRÁFICOS E SOM", column = 1, label = "Qualidade gráfica", tipo = Tipo.Lista,
                        value = () => GameSettings.Qualidade == QualidadeGrafica.Baixa ? "Baixa" : (GameSettings.Qualidade == QualidadeGrafica.Media ? "Média" : "Alta"),
                        change = d => GameSettings.Qualidade = (QualidadeGrafica)(((int)GameSettings.Qualidade + d + 3) % 3)
                    });
                    items.Add(new Item
                    {
                        column = 1, label = "Volume", tipo = Tipo.Volume,
                        value = () => Mathf.RoundToInt(GameSettings.Volume * 100f) + "%",
                        change = d => GameSettings.Volume = Mathf.Clamp01(Mathf.Round(GameSettings.Volume * 10f) / 10f + d * 0.1f)
                    });
                    items.Add(new Item { column = 1, label = "Vibração", tipo = Tipo.Alternar, on = () => GameSettings.Vibracao, change = d => GameSettings.Vibracao = !GameSettings.Vibracao });
                    items.Add(new Item
                    {
                        section = "SISTEMA", column = 1, label = "Atualizações", tipo = Tipo.Botao, value = UpdateStatus,
                        activate = () => { if (updater == null) return; if (updater.UpdateRequired) Go(Tela.Atualizacao); else updater.Check(); }
                    });
                    items.Add(new Item { column = 1, label = "Versão instalada", tipo = Tipo.Info, value = () => "v" + Application.version });
                    items.Add(new Item { section = "AMISTOSO", column = 1, label = "Mini mapa", tipo = Tipo.Alternar, on = () => GameSettings.MiniMapa, change = d => GameSettings.MiniMapa = !GameSettings.MiniMapa });
                    items.Add(new Item { column = 1, label = "Nomes dos jogadores", tipo = Tipo.Alternar, on = () => GameSettings.NomesJogadores, change = d => GameSettings.NomesJogadores = !GameSettings.NomesJogadores });
                    items.Add(new Item { column = 0, label = "VOLTAR", tipo = Tipo.Botao, activate = () => Go(configBack) });
                    break;
            }
        }

        string UpdateStatus()
        {
            if (updater == null) return "-";
            switch (updater.State)
            {
                case AppUpdater.Estado.Verificando: return "Verificando...";
                case AppUpdater.Estado.EmDia: return "Em dia";
                case AppUpdater.Estado.Disponivel: return "Nova: v" + updater.LatestVersion;
                case AppUpdater.Estado.SemConexao: return "Sem conexão";
                case AppUpdater.Estado.Erro: return "Erro • tentar";
                case AppUpdater.Estado.Baixando: return "Baixando " + Mathf.RoundToInt(updater.Progress * 100f) + "%";
                default: return "Verificar";
            }
        }

        static string ControllerName()
        {
            switch (InputBridge.ControleConectado)
            {
                case TipoControle.PlayStation: return "PlayStation";
                case TipoControle.Xbox: return "Xbox";
                case TipoControle.Nintendo: return "Nintendo";
                case TipoControle.Generico: return "Genérico";
                default: return Platform.IsTv ? "Controle remoto" : "Nenhum";
            }
        }

        void StartTraining()
        {
            Selecao.Aleatorio = climaSel == 3;
            if (climaSel < 3) Selecao.Clima = (Clima)climaSel;
            Clima c = Selecao.Resolver();
            Go(Tela.Jogando);
            session.Begin(c, GameSettings.Papel);
        }

        // ------------------------------------------------------------ desenho

        float S { get { return ui.Scale; } }

        void OnGUI()
        {
            ui.Begin();
            GUI.depth = 0;
            if (Event.current.type == EventType.MouseDown || Event.current.type == EventType.TouchDown) usingPointer = true;
            float W = Screen.width, H = Screen.height;

            switch (tela)
            {
                case Tela.Aviso: DrawAviso(W, H); return;
                case Tela.Video:
                    UiKit.Fill(new Rect(0, 0, W, H), Color.black);
                    if (rt != null && videoStarted) GUI.DrawTexture(new Rect(0, 0, W, H), rt, ScaleMode.ScaleAndCrop);
                    return;
                case Tela.ToqueIniciar: DrawToque(W, H); return;
                case Tela.Atualizacao: DrawUpdate(W, H); return;
                case Tela.Jogando: return;
                case Tela.Principal: DrawPrincipal(W, H); break;
                case Tela.Arena: DrawArena(W, H); break;
                case Tela.Partida: DrawPartida(W, H); break;
                case Tela.Times: DrawTimes(W, H); break;
                case Tela.Competicao: DrawCompeticao(W, H); break;
                case Tela.Config: DrawConfig(W, H); break;
                case Tela.Pausa: DrawPausa(W, H); break;
            }
            DrawFooter(W, H);
        }

        // --- fundo comum: estádio ao vivo + degradê azul-noite à esquerda e embaixo
        void Backdrop(float W, float H, float leftWidth)
        {
            UiKit.Fill(new Rect(0, 0, W, H), UiKit.A(UiKit.Navy, 0.25f));
            UiKit.Fill(new Rect(0, 0, leftWidth * 0.55f, H), UiKit.A(UiKit.Navy, 0.82f));
            UiKit.Gradient(new Rect(leftWidth * 0.55f, 0, leftWidth * 0.75f, H), UiKit.A(UiKit.Navy, 0.82f), false);
            UiKit.Gradient(new Rect(0, H * 0.62f, W, H * 0.38f), UiKit.A(UiKit.Navy, 0.9f), true);
            // faixa diagonal nas cores do logo
            UiKit.Fill(new Rect(0, 0, W, 6 * S), UiKit.A(UiKit.Blue, 0.9f));
            UiKit.Fill(new Rect(0, 6 * S, W * 0.33f, 4 * S), UiKit.Yellow);
            UiKit.Fill(new Rect(W * 0.33f, 6 * S, W * 0.2f, 4 * S), UiKit.Red);
        }

        void DrawLogo(Rect r, float alpha)
        {
            if (logo != null)
            {
                Color o = GUI.color; GUI.color = new Color(1f, 1f, 1f, alpha);
                GUI.DrawTexture(r, logo, ScaleMode.ScaleToFit);
                GUI.color = o;
            }
            else UiKit.Text(r, "CRAQUEZ 3D", ui.Title, new Color(1f, 1f, 1f, alpha), 3 * S);
        }

        void DrawAviso(float W, float H)
        {
            UiKit.Fill(new Rect(0, 0, W, H), Color.black);
            float a = Mathf.Clamp01(telaTime / 0.6f) * Mathf.Clamp01((4.2f - telaTime) / 0.6f);
            float lw = Mathf.Min(560 * S, W * 0.5f);
            DrawLogo(new Rect((W - lw) * 0.5f, H * 0.18f, lw, lw * 0.53f), a);
            float y = H * 0.18f + lw * 0.53f + 40 * S;
            UiKit.Fill(new Rect(W * 0.5f - 60 * S, y, 120 * S, 3 * S), UiKit.A(UiKit.Yellow, a));
            var st = ui.BodyCenter;
            UiKit.Text(new Rect(W * 0.1f, y + 24 * S, W * 0.8f, 90 * S), "Este jogo foi totalmente programado por Inteligência Artificial.", st, new Color(1f, 1f, 1f, a), 0f);
        }

        void DrawToque(float W, float H)
        {
            UiKit.Fill(new Rect(0, 0, W, H), Color.black);
            if (rt != null && videoStarted) GUI.DrawTexture(new Rect(0, 0, W, H), rt, ScaleMode.ScaleAndCrop);
            else
            {
                UiKit.Fill(new Rect(0, 0, W, H), UiKit.Navy);
                float lw = Mathf.Min(760 * S, W * 0.6f);
                DrawLogo(new Rect((W - lw) * 0.5f, H * 0.16f, lw, lw * 0.53f), 1f);
            }
            // só texto (sem moldura), aparece depois que o vídeo termina no logo
            float fade = Mathf.Clamp01((telaTime - 0.15f) / 0.6f);
            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 3.2f);
            string txt = Platform.IsTv || InputBridge.ControleConectado != TipoControle.Nenhum || !Application.isMobilePlatform
                ? "PRESSIONE QUALQUER BOTÃO" : "TOQUE NA TELA PARA INICIAR";
            Rect tr = new Rect(0, H * LogoTextY, W, 70 * S);
            UiKit.Text(tr, txt, new GUIStyle(ui.Pill) { alignment = TextAnchor.MiddleCenter }, new Color(1f, 1f, 1f, fade * (0.55f + 0.45f * pulse)), 2 * S);
        }

        // --- menu principal: logo + cartões grandes
        void DrawPrincipal(float W, float H)
        {
            BuildItems();
            Backdrop(W, H, W * 0.62f);
            float lw = Mathf.Min(620 * S, W * 0.42f);
            float intro = UiKit.EaseOut(telaTime / 0.5f);
            DrawLogo(new Rect(70 * S, 40 * S - (1f - intro) * 30 * S, lw, lw * 0.53f), intro);

            float cw = Mathf.Min(700 * S, W * 0.5f);
            float gap = (items.Count > 4 ? 12 : 20) * S;
            float y0 = 40 * S + lw * 0.53f + 26 * S;
            float avail = H - 82 * S - y0;
            float maxCh = (items.Count > 4 ? 108 : 132) * S;
            float ch = items.Count > 0
                ? Mathf.Clamp((avail - Mathf.Max(0, items.Count - 1) * gap) / items.Count, 78 * S, maxCh)
                : maxCh;
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                float t = UiKit.EaseOut((telaTime - 0.1f - i * 0.08f) / 0.35f);
                Rect r = new Rect(70 * S - (1f - t) * 80 * S, y0 + i * (ch + gap), cw, ch);
                bool selected = i == sel && !usingPointer;
                DrawCard(r, it.label, it.desc, selected, i == 0 ? UiKit.Red : (it.activate == Application.Quit ? new Color(0.45f, 0.5f, 0.6f) : UiKit.Blue), t);
                if (ui.Hit(r)) { sel = i; Activate(it); }
            }
        }

        void DrawCompeticao(float W, float H)
        {
            BuildItems();
            Backdrop(W, H, W * 0.95f);
            float x0 = 70 * S;
            UiKit.Text(new Rect(x0, 30 * S, W, 80 * S), "CAMPEONATO / COPA", ui.Title, Color.white, 3 * S);
            string sub = comp == null ? "Nenhuma competição salva: comece uma nova"
                : (comp.Terminou ? "Fim! Campeão: " + TeamCatalog.Obter(comp.Campeao).nome : (comp.tipo == TipoCompeticao.Copa ? "Copa" : "Campeonato") + " • " + comp.NomeRodada());
            UiKit.Text(new Rect(x0, 100 * S, W, 40 * S), sub, ui.Body, UiKit.TextDim, 0f);

            float cw = Mathf.Min(560 * S, W * 0.38f), ch = 100 * S, gap = 12 * S;
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                Rect r = new Rect(x0, 160 * S + i * (ch + gap), cw, ch);
                DrawCard(r, it.label, it.desc, i == sel && !usingPointer, i == 0 && it.label.StartsWith("JOGAR") ? UiKit.Red : UiKit.Blue, 1f);
                if (ui.Hit(r)) { sel = i; Activate(it); }
            }

            if (comp == null) return;
            var fora = comp.condicao.Indisponiveis();
            if (fora.Count > 0)
                UiKit.Text(new Rect(x0, H - 80 * S, W - x0 * 2f, 40 * S), "Desfalques: " + string.Join(", ", fora.ToArray()), ui.Tiny, new Color(1f, 0.65f, 0.55f), 0f);
            Rect p = new Rect(x0 + cw + 40 * S, 160 * S, W - (x0 + cw + 40 * S) - 70 * S, H - 160 * S - 100 * S);
            UiKit.RoundRect(p, UiKit.A(UiKit.Navy, 0.88f), 20 * S);
            var left = new GUIStyle(ui.Body) { alignment = TextAnchor.MiddleLeft };
            var mid = new GUIStyle(ui.Body) { alignment = TextAnchor.MiddleCenter };
            if (comp.tipo == TipoCompeticao.Campeonato)
            {
                var tab = comp.Tabela();
                float rh = Mathf.Min(54 * S, (p.height - 70 * S) / (tab.Count + 1));
                string[] cab = { "P", "J", "V", "E", "D", "SG" };
                float colW = 70 * S, xr = p.xMax - 24 * S - cab.Length * colW;
                UiKit.Text(new Rect(p.x + 24 * S, p.y + 12 * S, 300 * S, rh), "CLASSIFICAÇÃO", ui.Tiny, UiKit.Cyan, 0f);
                for (int k = 0; k < cab.Length; k++) UiKit.Text(new Rect(xr + k * colW, p.y + 12 * S, colW, rh), cab[k], ui.Tiny, UiKit.Cyan, 0f);
                for (int i = 0; i < tab.Count; i++)
                {
                    var l = tab[i];
                    var t = TeamCatalog.Obter(l.clube);
                    Rect rr = new Rect(p.x + 12 * S, p.y + 12 * S + (i + 1) * rh, p.width - 24 * S, rh - 4 * S);
                    if (l.clube == comp.usuario) UiKit.RoundRect(rr, UiKit.A(UiKit.Blue, 0.55f), 10 * S);
                    GUI.DrawTexture(new Rect(rr.x + 40 * S, rr.y + 4 * S, rr.height - 8 * S, rr.height - 8 * S), KitFactory.Escudo(l.clube), ScaleMode.ScaleToFit, true);
                    UiKit.Text(new Rect(rr.x + 8 * S, rr.y, 40 * S, rr.height), (i + 1).ToString(), left, Color.white, 0f);
                    UiKit.Text(new Rect(rr.x + 40 * S + rr.height, rr.y, 400 * S, rr.height), t.nome, left, Color.white, 0f);
                    string[] v = { l.Pontos.ToString(), l.jogos.ToString(), l.vitorias.ToString(), l.empates.ToString(), l.derrotas.ToString(), l.Saldo.ToString() };
                    for (int k = 0; k < v.Length; k++) UiKit.Text(new Rect(xr + k * colW, rr.y, colW, rr.height), v[k], mid, k == 0 ? UiKit.Yellow : Color.white, 0f);
                }
            }
            else
            {
                int ri = Mathf.Min(comp.rodadaAtual, comp.rodadas.Count - 1);
                if (comp.Terminou) ri = comp.rodadas.Count - 1;
                var jogos = comp.rodadas[ri];
                float rh = Mathf.Min(58 * S, (p.height - 70 * S) / (jogos.Count + 1));
                UiKit.Text(new Rect(p.x + 24 * S, p.y + 12 * S, p.width, rh), comp.rodadas.Count > ri ? (comp.Terminou ? "FINAL" : comp.NomeRodada().ToUpper()) : "", ui.Tiny, UiKit.Cyan, 0f);
                for (int i = 0; i < jogos.Count; i++)
                {
                    var j = jogos[i];
                    Rect rr = new Rect(p.x + 12 * S, p.y + 12 * S + (i + 1) * rh, p.width - 24 * S, rh - 4 * S);
                    if (j.casa == comp.usuario || j.fora == comp.usuario) UiKit.RoundRect(rr, UiKit.A(UiKit.Blue, 0.55f), 10 * S);
                    string pl = j.jogado ? j.golsCasa + " x " + j.golsFora + (j.penCasa != j.penFora ? "  (" + j.penCasa + "-" + j.penFora + " pen)" : "") : "x";
                    float escSz = Mathf.Max(22 * S, rr.height - 8 * S);
                    float half = rr.width * 0.5f - 84 * S - escSz;
                    UiKit.Text(new Rect(rr.x + 10 * S, rr.y, half, rr.height), TeamCatalog.Obter(j.casa).nome, new GUIStyle(ui.Body) { alignment = TextAnchor.MiddleRight }, Color.white, 0f);
                    GUI.DrawTexture(new Rect(rr.center.x - 80 * S - escSz, rr.y + (rr.height - escSz) * 0.5f, escSz, escSz), KitFactory.Escudo(j.casa), ScaleMode.ScaleToFit, true);
                    UiKit.Text(new Rect(rr.center.x - 76 * S, rr.y, 152 * S, rr.height), pl, mid, UiKit.Yellow, 0f);
                    GUI.DrawTexture(new Rect(rr.center.x + 80 * S, rr.y + (rr.height - escSz) * 0.5f, escSz, escSz), KitFactory.Escudo(j.fora), ScaleMode.ScaleToFit, true);
                    UiKit.Text(new Rect(rr.center.x + 88 * S + escSz, rr.y, half, rr.height), TeamCatalog.Obter(j.fora).nome, left, Color.white, 0f);
                }
            }
        }

        void DrawCard(Rect r, string title, string desc, bool selected, Color accent, float alpha)
        {
            float rad = 20 * S;
            if (selected) { r.x += 10 * S; }
            UiKit.ShadowRect(r, 14 * S, 0.5f * alpha);
            Color fill = selected ? Color.Lerp(UiKit.NavyLight, accent, 0.55f) : UiKit.A(UiKit.NavyLight, 0.88f);
            UiKit.RoundRect(r, UiKit.A(fill, alpha), rad);
            UiKit.RoundRect(new Rect(r.x, r.y, 10 * S, r.height), UiKit.A(selected ? UiKit.Yellow : accent, alpha), 5 * S);
            if (selected) UiKit.RoundBorder(r, UiKit.A(UiKit.Yellow, alpha), rad, 3 * S);
            float px = r.x + 38 * S;
            float titleH = Mathf.Min(52 * S, r.height * 0.48f);
            float titleY = string.IsNullOrEmpty(desc) ? r.y + (r.height - titleH) * 0.5f : r.y + r.height * 0.08f;
            UiKit.Text(new Rect(px, titleY, r.width - 110 * S, titleH), title, ui.H1, new Color(1f, 1f, 1f, alpha), 2 * S);
            if (!string.IsNullOrEmpty(desc))
                UiKit.Text(new Rect(px, titleY + titleH, r.width - 110 * S, Mathf.Max(26 * S, r.yMax - (titleY + titleH) - 6 * S)), desc, ui.Small, UiKit.A(UiKit.TextDim, alpha), 0f);
            // seta
            UiKit.Text(new Rect(r.xMax - 70 * S, r.y, 50 * S, r.height), "›", new GUIStyle(ui.Title) { alignment = TextAnchor.MiddleCenter },
                       UiKit.A(selected ? UiKit.Yellow : Color.white, alpha * (selected ? 1f : 0.5f)), 0f);
        }

        // --- preparar treino: cartões de clima e de papel
        void DrawArena(float W, float H)
        {
            Backdrop(W, H, W * 0.75f);
            float x0 = 70 * S;
            float intro = UiKit.EaseOut(telaTime / 0.4f);
            UiKit.Text(new Rect(x0, 34 * S, W, 80 * S), "ARENA DE TREINO", ui.Title, new Color(1f, 1f, 1f, intro), 3 * S);
            UiKit.Text(new Rect(x0, 104 * S, W, 40 * S), "Finalização: você contra o goleiro. Sem placar, sem tempo.", ui.Body, UiKit.A(UiKit.TextDim, intro), 0f);

            // clima
            float y = 170 * S;
            SectionLabel(new Rect(x0, y, 600 * S, 40 * S), "CLIMA", arenaRow == 0 && !usingPointer);
            y += 50 * S;
            float avail = Mathf.Min(W - x0 * 2f, 1500 * S);
            float gap = 20 * S;
            float cw = (avail - gap * 3f) / 4f, ch = 210 * S;
            for (int i = 0; i < 4; i++)
            {
                Rect r = new Rect(x0 + i * (cw + gap), y, cw, ch);
                bool chosen = climaSel == i;
                bool focus = chosen && arenaRow == 0 && !usingPointer;
                DrawWeatherCard(r, i, chosen, focus);
                if (ui.Hit(r)) { SetClima(i); arenaRow = 0; }
            }

            // papel
            y += ch + 36 * S;
            SectionLabel(new Rect(x0, y, 600 * S, 40 * S), "VOCÊ CONTROLA", arenaRow == 1 && !usingPointer);
            y += 50 * S;
            float pw = (Mathf.Min(avail, 1100 * S) - gap) / 2f, ph = 130 * S;
            for (int i = 0; i < 2; i++)
            {
                var papel = (PapelControle)i;
                Rect r = new Rect(x0 + i * (pw + gap), y, pw, ph);
                bool chosen = GameSettings.Papel == papel;
                bool focus = chosen && arenaRow == 1 && !usingPointer;
                string t = i == 0 ? "ATACANTE" : "GOLEIRO";
                string d = i == 0 ? "Conduza, drible e finalize. O goleiro é controlado pela IA." : "Defenda os chutes da IA: mergulhe, salte e saia do gol.";
                DrawOption(r, t, d, chosen, focus, i == 0 ? UiKit.Red : UiKit.Green);
                if (ui.Hit(r)) { GameSettings.Papel = papel; arenaRow = 1; }
            }

            // ações
            y += ph + 40 * S;
            float bh = 100 * S, bw = 520 * S;
            Rect start = new Rect(x0, Mathf.Min(y, H - bh - 90 * S), bw, bh);
            bool fStart = arenaRow == 2 && !usingPointer;
            float glow = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f);
            UiKit.ShadowRect(start, 16 * S, 0.6f);
            UiKit.RoundRect(start, fStart ? Color.Lerp(UiKit.Red, new Color(1f, 0.35f, 0.2f), glow) : UiKit.Red, bh * 0.5f);
            if (fStart) UiKit.RoundBorder(start, UiKit.Yellow, bh * 0.5f, 4 * S);
            UiKit.Text(start, "INICIAR TREINO  ›", new GUIStyle(ui.H1) { alignment = TextAnchor.MiddleCenter }, Color.white, 2 * S);
            if (ui.Hit(start)) StartTraining();

            Rect back = new Rect(start.xMax + 24 * S, start.y + 10 * S, 260 * S, bh - 20 * S);
            bool fBack = arenaRow == 3 && !usingPointer;
            UiKit.RoundRect(back, UiKit.A(UiKit.NavyLight, 0.9f), back.height * 0.5f);
            UiKit.RoundBorder(back, fBack ? UiKit.Yellow : UiKit.A(Color.white, 0.35f), back.height * 0.5f, (fBack ? 4 : 2) * S);
            UiKit.Text(back, "VOLTAR", new GUIStyle(ui.H2) { alignment = TextAnchor.MiddleCenter }, Color.white, 0f);
            if (ui.Hit(back)) Go(Tela.Principal);
        }

        void SectionLabel(Rect r, string text, bool focus)
        {
            UiKit.Fill(new Rect(r.x, r.y + 8 * S, 6 * S, r.height - 16 * S), focus ? UiKit.Yellow : UiKit.Blue);
            UiKit.Text(new Rect(r.x + 18 * S, r.y, r.width, r.height), text, ui.H2, focus ? UiKit.Yellow : Color.white, 2 * S);
        }

        void DrawWeatherCard(Rect r, int i, bool chosen, bool focus)
        {
            Color top, bottom;
            switch (i)
            {
                case 0: top = new Color(1f, 0.72f, 0.2f); bottom = new Color(0.2f, 0.55f, 1f); break;
                case 1: top = new Color(0.45f, 0.55f, 0.7f); bottom = new Color(0.12f, 0.2f, 0.35f); break;
                case 2: top = new Color(0.35f, 0.25f, 0.6f); bottom = new Color(0.06f, 0.06f, 0.16f); break;
                default: top = UiKit.Red; bottom = UiKit.Blue; break;
            }
            float lift = chosen ? 8 * S : 0f;
            r.y -= lift;
            UiKit.ShadowRect(r, 12 * S, chosen ? 0.65f : 0.4f);
            UiKit.RoundRect(r, bottom, 18 * S);
            Color o = GUI.color; GUI.color = top;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, r.height * 0.75f), UiKit.GradV, ScaleMode.StretchToFill, true, 0f, top, Vector4.zero, new Vector4(18 * S, 18 * S, 0f, 0f));
            GUI.color = o;
            if (i == 3)
            {
                // listras com as cores do logo
                float sw = r.width / 3f;
                UiKit.Fill(new Rect(r.x + 18 * S, r.y + 20 * S, sw - 18 * S, 8 * S), UiKit.Yellow);
                UiKit.Fill(new Rect(r.x + sw, r.y + 20 * S, sw, 8 * S), UiKit.Red);
                UiKit.Fill(new Rect(r.x + sw * 2f, r.y + 20 * S, sw - 18 * S, 8 * S), UiKit.Blue);
            }
            DrawWeatherIcon(new Vector2(r.x + r.width * 0.5f, r.y + 62 * S), 34 * S, i);
            UiKit.RoundRect(new Rect(r.x, r.yMax - 98 * S, r.width, 98 * S), UiKit.A(UiKit.Navy, 0.7f), 18 * S);
            UiKit.Text(new Rect(r.x + 16 * S, r.yMax - 96 * S, r.width - 32 * S, 40 * S), Climas[i], new GUIStyle(ui.H2) { alignment = TextAnchor.MiddleCenter }, Color.white, 2 * S);
            UiKit.Text(new Rect(r.x + 12 * S, r.yMax - 58 * S, r.width - 24 * S, 54 * S), ClimaDesc[i], new GUIStyle(ui.Tiny) { alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Normal }, UiKit.TextDim, 0f);
            if (chosen) UiKit.RoundBorder(r, focus ? UiKit.Yellow : UiKit.A(Color.white, 0.85f), 18 * S, (focus ? 5 : 3) * S);
        }

        void DrawWeatherIcon(Vector2 c, float r, int i)
        {
            float t = Time.unscaledTime;
            switch (i)
            {
                case 0:
                    for (int k = 0; k < 8; k++)
                    {
                        float a = k * Mathf.PI / 4f + t * 0.5f;
                        Vector2 p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r * 1.25f;
                        UiKit.Disc(p, r * 0.16f, new Color(1f, 0.95f, 0.6f, 0.9f));
                    }
                    UiKit.Disc(c, r * 0.8f, new Color(1f, 0.9f, 0.35f));
                    break;
                case 1:
                case 2:
                    Cloud(c, r, i == 2 ? new Color(0.55f, 0.58f, 0.68f) : new Color(0.9f, 0.93f, 1f));
                    for (int k = 0; k < (i == 2 ? 6 : 4); k++)
                    {
                        float x = c.x - r + k * r * (i == 2 ? 0.4f : 0.6f);
                        float y = c.y + r * 0.6f + Mathf.Repeat(t * 60f * S + k * 17f, r * 0.9f);
                        UiKit.Fill(new Rect(x, y, 3 * S, r * 0.3f), new Color(0.7f, 0.85f, 1f, 0.85f));
                    }
                    if (i == 2 && Mathf.Repeat(t, 2.6f) < 0.12f)
                        UiKit.Fill(new Rect(c.x - r * 0.1f, c.y + r * 0.3f, r * 0.2f, r * 0.9f), new Color(1f, 1f, 0.7f, 0.95f));
                    break;
                default:
                    var st = new GUIStyle(ui.Title) { alignment = TextAnchor.MiddleCenter, fontSize = ui.R(70) };
                    UiKit.Text(new Rect(c.x - r * 2f, c.y - r * 1.4f, r * 4f, r * 2.8f), "?", st, Color.white, 3 * S);
                    break;
            }
        }

        static void Cloud(Vector2 c, float r, Color col)
        {
            UiKit.Disc(c + new Vector2(-r * 0.55f, r * 0.1f), r * 0.55f, col);
            UiKit.Disc(c + new Vector2(r * 0.1f, -r * 0.2f), r * 0.75f, col);
            UiKit.Disc(c + new Vector2(r * 0.7f, r * 0.15f), r * 0.5f, col);
            UiKit.RoundRect(new Rect(c.x - r * 1.1f, c.y + r * 0.05f, r * 2.3f, r * 0.6f), col, r * 0.3f);
        }

        void DrawOption(Rect r, string title, string desc, bool chosen, bool focus, Color accent)
        {
            float rad = 18 * S;
            UiKit.ShadowRect(r, 12 * S, 0.45f);
            UiKit.RoundRect(r, chosen ? Color.Lerp(UiKit.NavyLight, accent, 0.45f) : UiKit.A(UiKit.NavyLight, 0.85f), rad);
            // marcador de seleção
            Vector2 c = new Vector2(r.x + 44 * S, r.y + r.height * 0.5f);
            UiKit.RingAt(c, 18 * S, Color.white);
            if (chosen) UiKit.Disc(c, 10 * S, UiKit.Yellow);
            UiKit.Text(new Rect(r.x + 80 * S, r.y + 14 * S, r.width - 100 * S, 50 * S), title, ui.H1, Color.white, 2 * S);
            UiKit.Text(new Rect(r.x + 80 * S, r.y + 64 * S, r.width - 100 * S, 56 * S), desc, ui.Small, UiKit.TextDim, 0f);
            if (chosen) UiKit.RoundBorder(r, focus ? UiKit.Yellow : UiKit.A(Color.white, 0.8f), rad, (focus ? 5 : 3) * S);
        }

        /// <summary>
        /// Calcula a altura ideal das linhas em telas de duas colunas para que nenhuma coluna invada
        /// a barra de botões fixa (INICIAR / VOLTAR) ou o rodapé, em qualquer resolução.
        /// </summary>
        float FitTwoColumnRows(bool skipButtons, string skipLabel, float availH, float secH, float secGap, float rowGap, float minRowH, float maxRowH)
        {
            int[] rows = new int[2];
            int[] secs = new int[2];
            int[] extraGaps = new int[2];
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (skipButtons && it.tipo == Tipo.Botao) continue;
                if (skipLabel != null && it.label == skipLabel) continue;
                int c = Mathf.Clamp(it.column, 0, 1);
                if (!string.IsNullOrEmpty(it.section))
                {
                    if (rows[c] > 0 || secs[c] > 0) extraGaps[c]++;
                    secs[c]++;
                }
                rows[c]++;
            }
            float best = maxRowH;
            for (int c = 0; c < 2; c++)
            {
                if (rows[c] <= 0) continue;
                float overhead = secs[c] * secH + extraGaps[c] * secGap + Mathf.Max(0, rows[c] - 1) * rowGap;
                float fit = (availH - overhead) / rows[c];
                if (fit < best) best = fit;
            }
            return Mathf.Clamp(best, minRowH, maxRowH);
        }

        // ------------------------------------------------------------ helpers de mandante (0) e visitante (1)

        static int ClubeDoLado(int lado)
        {
            return GameSettings.TimeUsuario == lado ? GameSettings.ClubeUsuario : GameSettings.ClubeAdversario;
        }

        static int UniformeDoLado(int lado)
        {
            return lado == 0 ? GameSettings.UniformeMandante : GameSettings.UniformeVisitante;
        }

        static void DefinirUniformeDoLado(int lado, int indice)
        {
            int u = ((indice % TeamData.TotalUniformes) + TeamData.TotalUniformes) % TeamData.TotalUniformes;
            if (lado == 0) GameSettings.UniformeMandante = u;
            else GameSettings.UniformeVisitante = u;
        }

        static string ResumoClubeLado(int lado)
        {
            int id = ClubeDoLado(lado);
            if (id <= 0) return "Sorteado";
            var t = TeamCatalog.Obter(id);
            return t.nome + " (" + t.sigla + ")";
        }

        static void AjustarUniformeCpuSeConflitar(int ladoAlterado)
        {
            int homeId = ClubeDoLado(0), awayId = ClubeDoLado(1);
            if (homeId <= 0 || awayId <= 0) return;
            var home = TeamCatalog.Obter(homeId);
            var away = TeamCatalog.Obter(awayId);
            int uHome = GameSettings.UniformeMandante;
            int uAway = GameSettings.UniformeVisitante;
            if (!KitChooser.Confunde(home.Uniforme(uHome).principal, away.Uniforme(uAway).principal)) return;

            int cpuSide = 1 - GameSettings.TimeUsuario;
            if (cpuSide == 1)
                GameSettings.UniformeVisitante = KitChooser.MelhorIndiceSemConflito(away, home.Uniforme(uHome), uAway);
            else
                GameSettings.UniformeMandante = KitChooser.MelhorIndiceSemConflito(home, away.Uniforme(uAway), uHome);
        }

        static void DefinirClubeDoLado(int lado, int clubId)
        {
            bool userHere = GameSettings.TimeUsuario == lado;
            int outroClube = ClubeDoLado(1 - lado);
            if (userHere)
            {
                if (clubId <= 0) return;
                if (clubId == outroClube) GameSettings.ClubeAdversario = GameSettings.ClubeUsuario;
                GameSettings.ClubeUsuario = clubId;
            }
            else
            {
                if (clubId > 0 && clubId == outroClube)
                {
                    int ant = GameSettings.ClubeAdversario;
                    GameSettings.ClubeUsuario = ant > 0 ? ant : TeamCatalog.Ciclar(clubId, 1);
                }
                GameSettings.ClubeAdversario = Mathf.Clamp(clubId, 0, TeamCatalog.Quantidade);
            }
            AjustarUniformeCpuSeConflitar(lado);
        }

        static void CiclarClubeDoLado(int lado, int delta)
        {
            int passo = delta >= 0 ? 1 : -1;
            bool userHere = GameSettings.TimeUsuario == lado;
            int outroClube = ClubeDoLado(1 - lado);
            if (userHere)
            {
                int next = TeamCatalog.Ciclar(GameSettings.ClubeUsuario, passo);
                if (next == outroClube) next = TeamCatalog.Ciclar(next, passo);
                GameSettings.ClubeUsuario = next;
            }
            else
            {
                int mod = TeamCatalog.Quantidade + 1;
                int next = ((GameSettings.ClubeAdversario + passo) % mod + mod) % mod;
                if (next > 0 && next == outroClube) next = ((next + passo) % mod + mod) % mod;
                GameSettings.ClubeAdversario = next;
            }
            AjustarUniformeCpuSeConflitar(lado);
        }

        static void DefinirControlador(int ladoUsuario)
        {
            int alvo = Mathf.Clamp(ladoUsuario, 0, 1);
            if (GameSettings.TimeUsuario == alvo) return;
            int homeId = ClubeDoLado(0), awayId = ClubeDoLado(1);
            int targetClub = alvo == 0 ? homeId : awayId;
            int otherClub = alvo == 0 ? awayId : homeId;
            GameSettings.TimeUsuario = alvo;
            if (targetClub > 0)
            {
                GameSettings.ClubeUsuario = targetClub;
                GameSettings.ClubeAdversario = otherClub;
            }
        }

        static string NomePadraoKit(PadraoKit p)
        {
            switch (p)
            {
                case PadraoKit.ListrasVerticais: return "Listras";
                case PadraoKit.ListrasHorizontais: return "Aros";
                case PadraoKit.Metades: return "Metades";
                case PadraoKit.Faixa: return "Faixa";
                case PadraoKit.FaixaDiagonal: return "Diagonal";
                case PadraoKit.Quadriculado: return "Xadrez";
                default: return "Liso";
            }
        }

        // --- escolha das equipes: tela dividida ao meio (Mandante à esquerda | Visitante à direita) + 3 uniformes por equipe
        void DrawTimes(float W, float H)
        {
            BuildItems();
            float intro = UiKit.EaseOut(telaTime / 0.35f);

            // fundo simétrico com leve tingimento da cor do uniforme escolhido em cada metade da tela
            UiKit.Fill(new Rect(0, 0, W, H), UiKit.A(UiKit.Navy, 0.76f));
            int homeId = ClubeDoLado(0), awayId = ClubeDoLado(1);
            Color tintHome = homeId > 0
                ? TeamBridge.ToColor(TeamCatalog.Obter(homeId).Uniforme(GameSettings.UniformeMandante).principal)
                : UiKit.Blue;
            Color tintAway = awayId > 0
                ? TeamBridge.ToColor(TeamCatalog.Obter(awayId).Uniforme(GameSettings.UniformeVisitante).principal)
                : UiKit.Red;
            UiKit.Fill(new Rect(0, 0, W * 0.5f, H), UiKit.A(tintHome, 0.13f));
            UiKit.Fill(new Rect(W * 0.5f, 0, W * 0.5f, H), UiKit.A(tintAway, 0.13f));
            UiKit.Gradient(new Rect(0, H * 0.62f, W, H * 0.38f), UiKit.A(UiKit.Navy, 0.90f), true);
            UiKit.Fill(new Rect(0, 0, W, 6 * S), UiKit.A(UiKit.Blue, 0.9f));
            UiKit.Fill(new Rect(0, 6 * S, W * 0.33f, 4 * S), UiKit.Yellow);
            UiKit.Fill(new Rect(W * 0.33f, 6 * S, W * 0.2f, 4 * S), UiKit.Red);

            float padX = 34 * S;
            var titleMid = new GUIStyle(ui.Title) { alignment = TextAnchor.MiddleCenter, fontSize = ui.R(48) };
            UiKit.Text(new Rect(padX, 14 * S, W - padX * 2f, 50 * S), "AMISTOSO  •  ESCOLHA DAS EQUIPES", titleMid, new Color(1f, 1f, 1f, intro), 3 * S);
            UiKit.Text(new Rect(padX, 62 * S, W - padX * 2f, 26 * S), "Mandante à esquerda  •  Visitante à direita  •  3 uniformes disponíveis por equipe", ui.SmallCenter, UiKit.A(UiKit.TextDim, intro), 0f);

            // barra fixa no rodapé
            float bh = 72 * S;
            float by = H - 64 * S - 8 * S - bh;
            float panelY = 94 * S;
            float panelH = Mathf.Max(260 * S, by - 12 * S - panelY);
            float midX = W * 0.5f;
            float centerGap = 34 * S;
            float halfW = midX - padX - centerGap * 0.5f;

            Rect leftPanel = new Rect(padX, panelY, halfW, panelH);
            Rect rightPanel = new Rect(midX + centerGap * 0.5f, panelY, halfW, panelH);

            DrawTeamHalf(leftPanel, 0, 0);
            DrawTeamHalf(rightPanel, 1, 3);

            // divisor central exato no meio da tela + emblema VS
            UiKit.Fill(new Rect(midX - 1.5f * S, panelY + 8 * S, 3 * S, panelH - 16 * S), UiKit.A(Color.white, 0.22f));
            Vector2 vsC = new Vector2(midX, panelY + panelH * 0.34f);
            UiKit.Disc(vsC, 28 * S, UiKit.Navy);
            UiKit.RingAt(vsC, 28 * S, UiKit.Yellow);
            UiKit.Text(new Rect(vsC.x - 32 * S, vsC.y - 24 * S, 64 * S, 48 * S), "VS", new GUIStyle(ui.H2) { alignment = TextAnchor.MiddleCenter }, UiKit.Yellow, 2 * S);

            // botões fixos (VOLTAR à esquerda, CONTINUAR à direita ou simétricos no centro/rodapé)
            int startIdx = items.FindIndex(it => it.label == "CONTINUAR");
            int backIdx = items.FindIndex(it => it.label == "VOLTAR");
            float startW = Mathf.Min(500 * S, halfW * 0.78f);
            float backW = Mathf.Min(290 * S, halfW * 0.52f);

            if (startIdx >= 0)
            {
                bool focus = startIdx == sel && !usingPointer;
                Rect bStart = new Rect(padX, by, startW, bh);
                items[startIdx].rect = bStart;
                UiKit.ShadowRect(bStart, 14 * S, 0.5f);
                UiKit.RoundRect(bStart, UiKit.Red, bh * 0.5f);
                UiKit.RoundBorder(bStart, focus ? UiKit.Yellow : UiKit.A(Color.white, 0.4f), bh * 0.5f, (focus ? 4 : 2) * S);
                UiKit.Text(bStart, "CONTINUAR  ›", new GUIStyle(ui.H1) { alignment = TextAnchor.MiddleCenter }, Color.white, 2 * S);
                if (ui.Hit(bStart)) { sel = startIdx; Activate(items[startIdx]); }
            }
            if (backIdx >= 0)
            {
                bool focus = backIdx == sel && !usingPointer;
                Rect bBack = new Rect(padX + startW + 20 * S, by, backW, bh);
                items[backIdx].rect = bBack;
                UiKit.ShadowRect(bBack, 12 * S, 0.45f);
                UiKit.RoundRect(bBack, UiKit.A(UiKit.NavyLight, 0.95f), bh * 0.5f);
                UiKit.RoundBorder(bBack, focus ? UiKit.Yellow : UiKit.A(Color.white, 0.4f), bh * 0.5f, (focus ? 4 : 2) * S);
                UiKit.Text(bBack, "‹  VOLTAR", new GUIStyle(ui.H2) { alignment = TextAnchor.MiddleCenter }, Color.white, 2 * S);
                if (ui.Hit(bBack)) { sel = backIdx; Activate(items[backIdx]); }
            }

            // aviso informativo discreto se ambos os clubes estiverem definidos com uniformes de cores muito próximas
            if (homeId > 0 && awayId > 0)
            {
                var kH = TeamCatalog.Obter(homeId).Uniforme(GameSettings.UniformeMandante);
                var kA = TeamCatalog.Obter(awayId).Uniforme(GameSettings.UniformeVisitante);
                if (KitChooser.Confunde(kH.principal, kA.principal))
                {
                    float warnX = padX + startW + 20 * S + backW + 24 * S;
                    float warnW = W - padX - warnX;
                    if (warnW >= 240 * S)
                    {
                        Rect wr = new Rect(warnX, by + 10 * S, warnW, bh - 20 * S);
                        UiKit.RoundRect(wr, UiKit.A(UiKit.NavyLight, 0.92f), wr.height * 0.5f);
                        UiKit.RoundBorder(wr, UiKit.A(UiKit.Yellow, 0.75f), wr.height * 0.5f, 2 * S);
                        UiKit.Text(wr, "Cores parecidas entre os uniformes escolhidos", ui.SmallCenter, UiKit.Yellow, 0f);
                    }
                }
            }
        }

        /// <summary>Desenha metade da tela (0 = Mandante, 1 = Visitante) com vitrine do clube, seletores, 3 uniformes e grade de escudos.</summary>
        void DrawTeamHalf(Rect panel, int lado, int firstItemIdx)
        {
            bool isUser = GameSettings.TimeUsuario == lado;
            bool halfFocused = !usingPointer && sel >= firstItemIdx && sel < firstItemIdx + 3;
            int clubId = ClubeDoLado(lado);
            int unifIdx = UniformeDoLado(lado);
            Color accent = isUser ? UiKit.Cyan : UiKit.Yellow;

            UiKit.ShadowRect(panel, 16 * S, 0.45f);
            UiKit.RoundRect(panel, UiKit.A(UiKit.Navy, 0.86f), 20 * S);
            UiKit.RoundBorder(panel, halfFocused ? UiKit.A(accent, 0.75f) : UiKit.A(Color.white, 0.18f), 20 * S, (halfFocused ? 3 : 2) * S);

            float ix = panel.x + 18 * S;
            float iw = panel.width - 36 * S;
            float curY = panel.y + 12 * S;

            // 1) Cabeçalho da metade: MANDANTE / VISITANTE + botão rápido de controle
            float hdrH = Mathf.Clamp(panel.height * 0.048f, 30 * S, 40 * S);
            UiKit.Fill(new Rect(ix, curY + 6 * S, 6 * S, hdrH - 12 * S), accent);
            UiKit.Text(new Rect(ix + 16 * S, curY, iw * 0.55f, hdrH), lado == 0 ? "MANDANTE  (CASA)" : "VISITANTE  (FORA)", ui.H2, Color.white, 2 * S);

            float pillW = Mathf.Min(230 * S, iw * 0.44f);
            Rect ctlPill = new Rect(ix + iw - pillW, curY + 2 * S, pillW, hdrH - 4 * S);
            UiKit.RoundRect(ctlPill, isUser ? Color.Lerp(UiKit.NavyLight, UiKit.Blue, 0.65f) : UiKit.A(UiKit.NavyLight, 0.9f), ctlPill.height * 0.5f);
            UiKit.RoundBorder(ctlPill, isUser ? UiKit.Cyan : UiKit.A(Color.white, 0.3f), ctlPill.height * 0.5f, 2 * S);
            UiKit.Text(ctlPill, isUser ? "★ VOCÊ CONTROLA" : "CPU  •  ASSUMIR", new GUIStyle(ui.Tiny) { alignment = TextAnchor.MiddleCenter }, isUser ? Color.white : UiKit.TextDim, 0f);
            if (!isUser && ui.Hit(ctlPill)) DefinirControlador(lado);
            curY += hdrH + 8 * S;

            // 2) Vitrine do clube selecionado nesta metade (escudo HD grande + estrelas + cidade + perfil)
            float showH = Mathf.Clamp(panel.height * 0.145f, 88 * S, 122 * S);
            Rect showR = new Rect(ix, curY, iw, showH);
            UiKit.RoundRect(showR, UiKit.A(UiKit.NavyLight, 0.62f), 14 * S);
            float crestSz = Mathf.Clamp(showH - 16 * S, 68 * S, 106 * S);
            Rect crestR = new Rect(showR.x + 14 * S, showR.center.y - crestSz * 0.5f, crestSz, crestSz);
            float infoX = crestR.xMax + 16 * S;
            float infoW = Mathf.Max(100 * S, showR.xMax - infoX - 12 * S);
            if (clubId > 0)
            {
                var club = TeamCatalog.Obter(clubId);
                GUI.DrawTexture(crestR, KitFactory.Escudo(clubId), ScaleMode.ScaleToFit, true);
                UiKit.Text(new Rect(infoX, showR.y + 8 * S, infoW, 34 * S), club.nome + "  (" + club.sigla + ")", ui.H2, Color.white, 1.5f * S);
                string stars = new string('★', club.estrelas) + new string('☆', 5 - club.estrelas);
                UiKit.Text(new Rect(infoX, showR.y + 42 * S, infoW, 26 * S), stars + "   •   Formação " + club.formacao, ui.Small, UiKit.Yellow, 0f);
                UiKit.Text(new Rect(infoX, showR.y + 68 * S, infoW, 24 * S), club.cidade + "  •  Perfil " + club.perfil + "  •  Força " + Mathf.RoundToInt(club.forca * 100f), ui.Tiny, UiKit.TextDim, 0f);
            }
            else
            {
                UiKit.RoundRect(crestR, UiKit.A(UiKit.Navy, 0.9f), crestSz * 0.24f);
                UiKit.RoundBorder(crestR, UiKit.Yellow, crestSz * 0.24f, 2.5f * S);
                UiKit.Text(crestR, "?", new GUIStyle(ui.Title) { alignment = TextAnchor.MiddleCenter }, UiKit.Yellow, 0f);
                UiKit.Text(new Rect(infoX, showR.y + 14 * S, infoW, 34 * S), "CLUBE SORTEADO", ui.H2, Color.white, 1.5f * S);
                UiKit.Text(new Rect(infoX, showR.y + 48 * S, infoW, 26 * S), "Definido automaticamente ao iniciar a partida", ui.Small, UiKit.TextDim, 0f);
                UiKit.Text(new Rect(infoX, showR.y + 74 * S, infoW, 22 * S), "Escolha abaixo um clube fixo ou o uniforme preferido", ui.Tiny, UiKit.Cyan, 0f);
            }
            curY += showH + 8 * S;

            // 3) Três linhas navegáveis da metade: Clube, Uniforme e Controle
            float rowH = Mathf.Clamp(panel.height * 0.055f, 36 * S, 46 * S);
            float rowGap = 5 * S;
            for (int k = 0; k < 3; k++)
            {
                int idx = firstItemIdx + k;
                if (idx >= items.Count) break;
                var it = items[idx];
                Rect rr = new Rect(ix, curY, iw, rowH);
                it.rect = rr;
                DrawSettingRow(rr, it, idx == sel && !usingPointer);
                if (ui.Hit(rr)) { sel = idx; Activate(it); }
                curY += rowH + rowGap;
            }
            curY += 4 * S;

            // 4) Seleção visual dos 3 uniformes da equipe (I Titular, II Reserva, III Alternativo)
            float secH = 20 * S;
            UiKit.Text(new Rect(ix + 2 * S, curY, iw, secH), "UNIFORMES DA EQUIPE  (3 OPÇÕES)", ui.Tiny, UiKit.Cyan, 0f);
            curY += secH + 4 * S;

            float kitCardH = Mathf.Clamp(panel.height * 0.225f, 134 * S, 190 * S);
            float kitGap = 10 * S;
            float kitCardW = (iw - kitGap * 2f) / 3f;
            TeamData clubRef = clubId > 0 ? TeamCatalog.Obter(clubId) : null;
            for (int u = 0; u < TeamData.TotalUniformes; u++)
            {
                Rect kr = new Rect(ix + u * (kitCardW + kitGap), curY, kitCardW, kitCardH);
                bool chosen = unifIdx == u;
                bool focusKit = chosen && !usingPointer && sel == firstItemIdx + 1;
                DrawUniformCard(kr, clubRef, clubId, u, chosen, focusKit);
                if (ui.Hit(kr))
                {
                    sel = firstItemIdx + 1;
                    DefinirUniformeDoLado(lado, u);
                }
            }
            curY += kitCardH + 8 * S;

            // 5) Grade compacta dos 32 clubes dentro da própria metade para escolha direta por clique/toque
            float remH = panel.yMax - 12 * S - curY;
            if (remH >= 96 * S)
            {
                UiKit.Text(new Rect(ix + 2 * S, curY, iw * 0.65f, secH), "ESCOLHA RÁPIDA DO CLUBE", ui.Tiny, UiKit.Cyan, 0f);
                if (!isUser)
                {
                    float rndW = 148 * S;
                    Rect rndBtn = new Rect(ix + iw - rndW, curY - 2 * S, rndW, secH + 4 * S);
                    bool rndActive = clubId == 0;
                    UiKit.RoundRect(rndBtn, rndActive ? Color.Lerp(UiKit.NavyLight, UiKit.Blue, 0.55f) : UiKit.A(UiKit.NavyLight, 0.9f), rndBtn.height * 0.5f);
                    UiKit.RoundBorder(rndBtn, rndActive ? UiKit.Yellow : UiKit.A(Color.white, 0.28f), rndBtn.height * 0.5f, 1.5f * S);
                    UiKit.Text(rndBtn, "? SORTEADO", new GUIStyle(ui.Tiny) { alignment = TextAnchor.MiddleCenter }, rndActive ? UiKit.Yellow : UiKit.TextDim, 0f);
                    if (ui.Hit(rndBtn)) { sel = firstItemIdx; DefinirClubeDoLado(lado, 0); }
                }
                curY += secH + 5 * S;
                DrawHalfClubGrid(new Rect(ix, curY, iw, Mathf.Max(70 * S, panel.yMax - 10 * S - curY)), lado, firstItemIdx);
            }
        }

        /// <summary>Cartão visual de um uniforme (camisa com padrão, gola, mangas, escudo no peito, calção e meiões).</summary>
        void DrawUniformCard(Rect r, TeamData club, int clubId, int unifIdx, bool chosen, bool focus)
        {
            Color bg = chosen ? Color.Lerp(UiKit.NavyLight, UiKit.Blue, 0.34f) : UiKit.A(UiKit.NavyLight, 0.72f);
            UiKit.ShadowRect(r, 8 * S, chosen ? 0.45f : 0.25f);
            UiKit.RoundRect(r, bg, 14 * S);
            if (chosen)
                UiKit.RoundBorder(r, focus ? UiKit.Yellow : UiKit.Cyan, 14 * S, (focus ? 3.5f : 2.5f) * S);
            else
                UiKit.RoundBorder(r, UiKit.A(Color.white, 0.14f), 14 * S, 1.5f * S);

            var midTiny = new GUIStyle(ui.Tiny) { alignment = TextAnchor.MiddleCenter };
            string titulo = TeamData.NomeUniforme(unifIdx).ToUpper();
            UiKit.Text(new Rect(r.x + 4 * S, r.y + 4 * S, r.width - 8 * S, 20 * S), titulo, midTiny, chosen ? UiKit.Yellow : Color.white, 0f);

            Rect art = new Rect(r.x + 8 * S, r.y + 26 * S, r.width - 16 * S, Mathf.Max(60 * S, r.height - 48 * S));
            if (club != null)
            {
                KitDesign kit = club.Uniforme(unifIdx);
                DrawKitSilhouette(art, kit, clubId);
                UiKit.Text(new Rect(r.x + 4 * S, r.yMax - 22 * S, r.width - 8 * S, 18 * S), NomePadraoKit(kit.padrao), midTiny, chosen ? UiKit.Cyan : UiKit.TextDim, 0f);
            }
            else
            {
                KitDesign neutro = new KitDesign
                {
                    principal = new Rgb(0.18f + unifIdx * 0.12f, 0.24f + unifIdx * 0.08f, 0.36f + unifIdx * 0.10f),
                    secundaria = new Rgb(0.85f, 0.88f, 0.94f),
                    detalhe = new Rgb(0.95f, 0.80f, 0.18f),
                    calcao = new Rgb(0.12f, 0.16f, 0.26f),
                    meiao = new Rgb(0.22f, 0.28f, 0.42f),
                    padrao = unifIdx == 1 ? PadraoKit.Faixa : (unifIdx == 2 ? PadraoKit.FaixaDiagonal : PadraoKit.Liso)
                };
                DrawKitSilhouette(art, neutro, 0);
                UiKit.Text(new Rect(r.x + 4 * S, r.yMax - 22 * S, r.width - 8 * S, 18 * S), "Automático", midTiny, UiKit.TextDim, 0f);
            }
        }

        /// <summary>Ilustração 2D procedural do conjunto completo (camisa + padrão + gola + escudo + calção + meiões).</summary>
        void DrawKitSilhouette(Rect area, KitDesign kit, int clubId)
        {
            Color cPrin = TeamBridge.ToColor(kit.principal);
            Color cSec = TeamBridge.ToColor(kit.secundaria);
            Color cDet = TeamBridge.ToColor(kit.detalhe);
            Color cCal = TeamBridge.ToColor(kit.calcao);
            Color cMei = TeamBridge.ToColor(kit.meiao);
            Color outline = new Color(1f, 1f, 1f, 0.26f);

            float h = area.height;
            float torsoH = h * 0.50f;
            float torsoW = Mathf.Min(area.width * 0.44f, torsoH * 0.86f);
            float sleeveW = torsoW * 0.30f;
            float sleeveH = torsoH * 0.44f;
            float cx = area.center.x;
            float topY = area.y + h * 0.04f;

            Rect torso = new Rect(cx - torsoW * 0.5f, topY, torsoW, torsoH);
            Rect slL = new Rect(torso.x - sleeveW + 2 * S, topY + 2 * S, sleeveW, sleeveH);
            Rect slR = new Rect(torso.xMax - 2 * S, topY + 2 * S, sleeveW, sleeveH);

            // mangas + punhos
            UiKit.RoundRect(slL, cPrin, 5 * S);
            UiKit.RoundRect(slR, cPrin, 5 * S);
            UiKit.Fill(new Rect(slL.x, slL.yMax - 4 * S, slL.width, 4 * S), cDet);
            UiKit.Fill(new Rect(slR.x, slR.yMax - 4 * S, slR.width, 4 * S), cDet);

            // corpo da camisa + padrão
            UiKit.RoundRect(torso, cPrin, 5 * S);
            switch (kit.padrao)
            {
                case PadraoKit.ListrasVerticais:
                    {
                        float sw = torso.width / 5f;
                        UiKit.Fill(new Rect(torso.x + sw, torso.y + 2 * S, sw, torso.height - 4 * S), cSec);
                        UiKit.Fill(new Rect(torso.x + sw * 3f, torso.y + 2 * S, sw, torso.height - 4 * S), cSec);
                        break;
                    }
                case PadraoKit.ListrasHorizontais:
                    {
                        float sh = torso.height / 5f;
                        UiKit.Fill(new Rect(torso.x + 2 * S, torso.y + sh, torso.width - 4 * S, sh), cSec);
                        UiKit.Fill(new Rect(torso.x + 2 * S, torso.y + sh * 3f, torso.width - 4 * S, sh), cSec);
                        break;
                    }
                case PadraoKit.Metades:
                    UiKit.Fill(new Rect(torso.center.x, torso.y + 2 * S, torso.width * 0.5f - 2 * S, torso.height - 4 * S), cSec);
                    break;
                case PadraoKit.Faixa:
                    UiKit.Fill(new Rect(torso.x + 2 * S, torso.y + torso.height * 0.34f, torso.width - 4 * S, torso.height * 0.24f), cSec);
                    break;
                case PadraoKit.FaixaDiagonal:
                    {
                        const int steps = 8;
                        float segW = torso.width * 0.26f;
                        float segH = (torso.height - 6 * S) / steps + 1.5f * S;
                        for (int s = 0; s < steps; s++)
                        {
                            float t = s / (float)(steps - 1);
                            float sx = Mathf.Lerp(torso.x + 3 * S, torso.xMax - segW - 3 * S, t);
                            float sy = torso.y + 3 * S + s * ((torso.height - 6 * S) / steps);
                            UiKit.Fill(new Rect(sx, sy, segW, segH), cSec);
                        }
                        break;
                    }
                case PadraoKit.Quadriculado:
                    {
                        float cw = (torso.width - 4 * S) / 4f;
                        float ch = (torso.height - 4 * S) / 4f;
                        for (int ry = 0; ry < 4; ry++)
                            for (int rx = 0; rx < 4; rx++)
                                if (((rx + ry) & 1) == 1)
                                    UiKit.Fill(new Rect(torso.x + 2 * S + rx * cw, torso.y + 2 * S + ry * ch, cw, ch), cSec);
                        break;
                    }
            }
            UiKit.RoundBorder(torso, outline, 5 * S, 1.5f * S);

            // gola
            float colW = torsoW * 0.38f, colH = Mathf.Max(5 * S, torsoH * 0.12f);
            UiKit.RoundRect(new Rect(cx - colW * 0.5f, topY - 1 * S, colW, colH), cDet, colH * 0.5f);
            UiKit.RoundRect(new Rect(cx - colW * 0.30f, topY, colW * 0.60f, colH * 0.62f), UiKit.Navy, colH * 0.3f);

            // mini escudo no lado esquerdo do peito (direita de quem vê)
            float badgeSz = Mathf.Clamp(torsoW * 0.27f, 10 * S, 20 * S);
            Rect br = new Rect(cx + torsoW * 0.08f, topY + torsoH * 0.18f, badgeSz, badgeSz);
            if (clubId > 0)
                GUI.DrawTexture(br, KitFactory.Escudo(clubId), ScaleMode.ScaleToFit, true);

            // calção (duas pernas)
            float shortsY = torso.yMax + 3 * S;
            float shortsH = h * 0.22f;
            float legW = torsoW * 0.44f;
            Rect legL = new Rect(cx - legW - 1.5f * S, shortsY, legW, shortsH);
            Rect legR = new Rect(cx + 1.5f * S, shortsY, legW, shortsH);
            UiKit.RoundRect(legL, cCal, 3 * S);
            UiKit.RoundRect(legR, cCal, 3 * S);
            UiKit.Fill(new Rect(legL.x, shortsY, torsoW * 0.92f, shortsH * 0.42f), cCal);
            if (Rgb.Distancia(kit.calcao, kit.secundaria) > 0.15f)
            {
                UiKit.Fill(new Rect(legL.x, legL.y + 2 * S, 2.5f * S, legL.height - 4 * S), cSec);
                UiKit.Fill(new Rect(legR.xMax - 2.5f * S, legR.y + 2 * S, 2.5f * S, legR.height - 4 * S), cSec);
            }
            UiKit.RoundBorder(new Rect(legL.x, shortsY, legR.xMax - legL.x, shortsH), outline, 3 * S, 1.2f * S);

            // meiões
            float socksY = shortsY + shortsH + 3 * S;
            float socksH = Mathf.Max(8 * S, area.yMax - socksY - 2 * S);
            float sockW = legW * 0.56f;
            Rect skL = new Rect(legL.center.x - sockW * 0.5f, socksY, sockW, socksH);
            Rect skR = new Rect(legR.center.x - sockW * 0.5f, socksY, sockW, socksH);
            UiKit.RoundRect(skL, cMei, 2.5f * S);
            UiKit.RoundRect(skR, cMei, 2.5f * S);
            if (Rgb.Distancia(kit.meiao, kit.secundaria) > 0.15f)
            {
                UiKit.Fill(new Rect(skL.x, skL.y + 2 * S, skL.width, 3 * S), cSec);
                UiKit.Fill(new Rect(skR.x, skR.y + 2 * S, skR.width, 3 * S), cSec);
            }
            UiKit.RoundBorder(skL, outline, 2.5f * S, 1f * S);
            UiKit.RoundBorder(skR, outline, 2.5f * S, 1f * S);
        }

        /// <summary>Grade 8x4 dos 32 clubes dentro de uma metade da tela para selecionar o clube daquele lado.</summary>
        void DrawHalfClubGrid(Rect area, int lado, int clubItemIdx)
        {
            const int cols = 8, rows = 4;
            float gap = 5 * S;
            float cellW = (area.width - gap * (cols - 1)) / cols;
            float cellH = (area.height - gap * (rows - 1)) / rows;
            int myClub = ClubeDoLado(lado);
            int otherClub = ClubeDoLado(1 - lado);
            bool isUserSide = GameSettings.TimeUsuario == lado;
            Color myAccent = isUserSide ? UiKit.Cyan : UiKit.Yellow;
            var midTiny = new GUIStyle(ui.Tiny) { alignment = TextAnchor.MiddleCenter, fontSize = ui.R(15) };

            var clubs = TeamCatalog.Todos;
            for (int i = 0; i < clubs.Count && i < cols * rows; i++)
            {
                var club = clubs[i];
                int col = i % cols, row = i / cols;
                Rect cell = new Rect(area.x + col * (cellW + gap), area.y + row * (cellH + gap), cellW, cellH);
                bool selectedHere = myClub == club.id;
                bool selectedOther = otherClub == club.id;

                Color bg = selectedHere
                    ? Color.Lerp(UiKit.NavyLight, isUserSide ? UiKit.Blue : UiKit.Red, 0.58f)
                    : UiKit.A(UiKit.NavyLight, selectedOther ? 0.35f : 0.76f);
                UiKit.RoundRect(cell, bg, 8 * S);
                if (selectedHere)
                    UiKit.RoundBorder(cell, myAccent, 8 * S, 2.5f * S);
                else if (selectedOther)
                    UiKit.RoundBorder(cell, UiKit.A(Color.white, 0.25f), 8 * S, 1.5f * S);

                bool showSigla = cellH >= 42 * S;
                float escSz = showSigla ? Mathf.Min(cellW - 8 * S, cellH - 18 * S) : Mathf.Min(cellW - 6 * S, cellH - 6 * S);
                escSz = Mathf.Max(16 * S, escSz);
                float ey = showSigla ? cell.y + 3 * S : cell.center.y - escSz * 0.5f;
                GUI.DrawTexture(new Rect(cell.center.x - escSz * 0.5f, ey, escSz, escSz), KitFactory.Escudo(club.id), ScaleMode.ScaleToFit, true);
                if (showSigla)
                    UiKit.Text(new Rect(cell.x, cell.yMax - 16 * S, cell.width, 15 * S), club.sigla, midTiny, selectedHere ? myAccent : (selectedOther ? UiKit.TextDim : Color.white), 0f);

                if (ui.Hit(cell))
                {
                    sel = clubItemIdx;
                    DefinirClubeDoLado(lado, club.id);
                }
            }
        }

        // --- preparar partida: opções em duas colunas + barra fixa de botões embaixo (nunca oculta o INICIAR)
        void DrawPartida(float W, float H)
        {
            BuildItems();
            Backdrop(W, H, W * 0.75f);
            float x0 = 70 * S;
            float intro = UiKit.EaseOut(telaTime / 0.4f);
            UiKit.Text(new Rect(x0, 26 * S, W - x0 * 2f, 72 * S), "AMISTOSO  •  CONFIGURAÇÕES DA PARTIDA", ui.Title, new Color(1f, 1f, 1f, intro), 3 * S);

            int homeId = ClubeDoLado(0);
            int awayId = ClubeDoLado(1);
            string homeName = homeId == 0 ? "Sorteado" : TeamCatalog.Obter(homeId).nome + " (Unif. " + (GameSettings.UniformeMandante + 1) + ")";
            string awayName = awayId == 0 ? "Sorteado" : TeamCatalog.Obter(awayId).nome + " (Unif. " + (GameSettings.UniformeVisitante + 1) + ")";
            float hx = x0;
            float subY = 90 * S, badgeSz = 36 * S;
            if (homeId > 0)
            {
                GUI.DrawTexture(new Rect(hx, subY, badgeSz, badgeSz), KitFactory.Escudo(homeId), ScaleMode.ScaleToFit, true);
                hx += badgeSz + 10 * S;
            }
            if (awayId > 0)
            {
                GUI.DrawTexture(new Rect(hx, subY, badgeSz, badgeSz), KitFactory.Escudo(awayId), ScaleMode.ScaleToFit, true);
                hx += badgeSz + 12 * S;
            }
            UiKit.Text(new Rect(hx, 92 * S, W - hx - x0, 34 * S), homeName + "  x  " + awayName + "  •  ajuste a partida e as equipes", ui.Body, UiKit.A(UiKit.TextDim, intro), 0f);

            // barra fixa no rodapé (sempre visível acima das dicas do footer)
            float bh = 82 * S;
            float by = H - 70 * S - 12 * S - bh;
            float startY = 138 * S;
            float availH = Mathf.Max(200 * S, by - 14 * S - startY);

            float colGap = 40 * S;
            float colW = Mathf.Min((W - x0 * 2f - colGap) / 2f, 820 * S);
            float secH = 28 * S, secGap = 10 * S, rowGap = 8 * S;
            float rowH = FitTwoColumnRows(true, null, availH, secH, secGap, rowGap, 40 * S, 68 * S);
            float[] y = { startY, startY };
            int startIdx = -1, backIdx = -1;
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (it.tipo == Tipo.Botao)
                {
                    if (it.label == "INICIAR AMISTOSO") startIdx = i; else backIdx = i;
                    continue;
                }
                int c = Mathf.Clamp(it.column, 0, 1);
                float cx = x0 + c * (colW + colGap);
                if (!string.IsNullOrEmpty(it.section))
                {
                    if (y[c] > startY + 2 * S) y[c] += secGap;
                    UiKit.Text(new Rect(cx + 4 * S, y[c], colW, secH), it.section, ui.Tiny, UiKit.Cyan, 0f);
                    y[c] += secH;
                }
                Rect r = new Rect(cx, y[c], colW, rowH);
                it.rect = r;
                DrawSettingRow(r, it, i == sel && !usingPointer);
                if (ui.Hit(r)) { sel = i; Activate(it); }
                y[c] += rowH + rowGap;
            }

            // barra de botões fixa: INICIAR AMISTOSO (grande) + VOLTAR
            float startW = Mathf.Min(560 * S, (W - x0 * 2f) * 0.58f);
            float backW = Mathf.Min(300 * S, (W - x0 * 2f) * 0.32f);
            for (int k = 0; k < 2; k++)
            {
                int idx = k == 0 ? startIdx : backIdx;
                if (idx < 0) continue;
                bool start = k == 0;
                bool focus = idx == sel && !usingPointer;
                float bw = start ? startW : backW;
                Rect b = new Rect(start ? x0 : x0 + startW + 24 * S, by, bw, bh);
                items[idx].rect = b;
                UiKit.ShadowRect(b, 14 * S, 0.5f);
                UiKit.RoundRect(b, start ? UiKit.Red : UiKit.A(UiKit.NavyLight, 0.95f), bh * 0.5f);
                UiKit.RoundBorder(b, focus ? UiKit.Yellow : UiKit.A(Color.white, 0.4f), bh * 0.5f, (focus ? 4 : 2) * S);
                UiKit.Text(b, start ? "INICIAR AMISTOSO  ›" : "‹  VOLTAR", new GUIStyle(start ? ui.H1 : ui.H2) { alignment = TextAnchor.MiddleCenter }, Color.white, 2 * S);
                if (ui.Hit(b)) { sel = idx; Activate(items[idx]); }
            }
        }

        // --- configurações em duas colunas com seções (sempre ajustadas acima do VOLTAR)
        void DrawConfig(float W, float H)
        {
            BuildItems();
            Backdrop(W, H, W);
            UiKit.Fill(new Rect(0, 0, W, H), UiKit.A(UiKit.Navy, 0.45f));
            float x0 = 70 * S;
            UiKit.Text(new Rect(x0, 24 * S, W - x0 * 2f, 72 * S), "CONFIGURAÇÕES", ui.Title, Color.white, 3 * S);

            float bh = 70 * S;
            float by = H - 70 * S - 12 * S - bh;
            float startY = 106 * S;
            float availH = Mathf.Max(200 * S, by - 12 * S - startY);

            float colGap = 40 * S;
            float colW = Mathf.Min((W - x0 * 2f - colGap) / 2f, 820 * S);
            float secH = 26 * S, secGap = 8 * S, rowGap = 6 * S;
            float rowH = FitTwoColumnRows(false, "VOLTAR", availH, secH, secGap, rowGap, 38 * S, 72 * S);
            float[] y = { startY, startY };
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (it.label == "VOLTAR") continue;
                int c = Mathf.Clamp(it.column, 0, 1);
                float cx = x0 + c * (colW + colGap);
                if (!string.IsNullOrEmpty(it.section))
                {
                    if (y[c] > startY + 2 * S) y[c] += secGap;
                    UiKit.Text(new Rect(cx + 4 * S, y[c], colW, secH), it.section, ui.Tiny, UiKit.Cyan, 0f);
                    y[c] += secH;
                }
                Rect r = new Rect(cx, y[c], colW, rowH);
                it.rect = r;
                DrawSettingRow(r, it, i == sel && !usingPointer);
                if (it.tipo != Tipo.Info && ui.Hit(r)) { sel = i; Activate(it); }
                y[c] += rowH + rowGap;
            }

            // voltar + legenda dos botões fixos acima do rodapé
            int bi = items.FindIndex(it => it.label == "VOLTAR");
            Rect back = new Rect(x0, by, 300 * S, bh);
            if (bi >= 0) items[bi].rect = back;
            bool fb = bi == sel && !usingPointer;
            UiKit.RoundRect(back, fb ? UiKit.Red : UiKit.A(UiKit.NavyLight, 0.95f), back.height * 0.5f);
            UiKit.RoundBorder(back, fb ? UiKit.Yellow : UiKit.A(Color.white, 0.4f), back.height * 0.5f, (fb ? 4 : 2) * S);
            UiKit.Text(back, "‹  VOLTAR", new GUIStyle(ui.H2) { alignment = TextAnchor.MiddleCenter }, Color.white, 0f);
            if (bi >= 0 && ui.Hit(back)) { sel = bi; Activate(items[bi]); }

            string legend = "Passe " + InputBridge.Glyph("passe") + "   Profundidade " + InputBridge.Glyph("profundidade") + "   Cruzamento/Carrinho " + InputBridge.Glyph("cruzamento") +
                            "   Chute " + InputBridge.Glyph("chute") + "   Cercar " + InputBridge.Glyph("cercar") + "   Trocar " + InputBridge.Glyph("trocar") +
                            "   Correr " + InputBridge.Glyph("correr");
            UiKit.Text(new Rect(back.xMax + 30 * S, back.y, W - back.xMax - 100 * S, back.height), legend, ui.Small, UiKit.TextDim, 0f);
        }

        void DrawSettingRow(Rect r, Item it, bool focus)
        {
            float rad = Mathf.Min(16 * S, r.height * 0.28f);
            UiKit.RoundRect(r, focus ? Color.Lerp(UiKit.NavyLight, UiKit.Blue, 0.45f) : UiKit.A(UiKit.NavyLight, it.tipo == Tipo.Info ? 0.55f : 0.9f), rad);
            if (focus) UiKit.RoundBorder(r, UiKit.Yellow, rad, 3 * S);
            UiKit.Text(new Rect(r.x + 24 * S, r.y, r.width * 0.46f, r.height), it.label, ui.H2, it.tipo == Tipo.Info ? UiKit.TextDim : Color.white, 0f);

            float padY = Mathf.Clamp(r.height * 0.14f, 5 * S, 12 * S);
            float vw = r.width * 0.50f, vh = Mathf.Max(28 * S, r.height - padY * 2f);
            Rect v = new Rect(r.xMax - vw - 14 * S, r.y + (r.height - vh) * 0.5f, vw, vh);
            switch (it.tipo)
            {
                case Tipo.Lista:
                    {
                        UiKit.RoundRect(v, UiKit.A(UiKit.Navy, 0.8f), vh * 0.5f);
                        UiKit.Text(new Rect(v.x + 6 * S, v.y, 34 * S, v.height), "‹", new GUIStyle(ui.H1) { alignment = TextAnchor.MiddleCenter }, UiKit.Yellow, 0f);
                        UiKit.Text(new Rect(v.xMax - 40 * S, v.y, 34 * S, v.height), "›", new GUIStyle(ui.H1) { alignment = TextAnchor.MiddleCenter }, UiKit.Yellow, 0f);
                        int rowClubId = it.label == "Clube" ? ClubeDoLado(it.column) : 0;
                        if (rowClubId > 0)
                        {
                            float bSz = Mathf.Max(18 * S, v.height - 8 * S);
                            GUI.DrawTexture(new Rect(v.x + 38 * S, v.y + (v.height - bSz) * 0.5f, bSz, bSz), KitFactory.Escudo(rowClubId), ScaleMode.ScaleToFit, true);
                            UiKit.Text(new Rect(v.x + 42 * S + bSz, v.y, v.width - 82 * S - bSz, v.height), it.value(), ui.Pill, Color.white, 0f);
                        }
                        else
                        {
                            UiKit.Text(new Rect(v.x + 38 * S, v.y, v.width - 76 * S, v.height), it.value(), ui.Pill, Color.white, 0f);
                        }
                        if (it.change != null && ui.Hit(new Rect(v.x, r.y, 48 * S, r.height)))
                        {
                            int idx = items.IndexOf(it);
                            if (idx >= 0) sel = idx;
                            it.change(-1);
                        }
                        break;
                    }
                case Tipo.Volume:
                    {
                        float vol = GameSettings.Volume;
                        float barH = Mathf.Min(14 * S, vh * 0.36f);
                        Rect bar = new Rect(v.x + 10 * S, v.center.y - barH * 0.5f, v.width - 116 * S, barH);
                        UiKit.RoundRect(bar, UiKit.A(UiKit.Navy, 0.9f), barH * 0.5f);
                        UiKit.RoundRect(new Rect(bar.x, bar.y, Mathf.Max(barH, bar.width * vol), bar.height), UiKit.Cyan, barH * 0.5f);
                        UiKit.Disc(new Vector2(bar.x + bar.width * vol, bar.center.y), Mathf.Min(14 * S, vh * 0.42f), Color.white);
                        UiKit.Text(new Rect(bar.xMax + 10 * S, v.y, 96 * S, v.height), it.value(), ui.Pill, Color.white, 0f);
                        // toque na barra ajusta direto
                        Event e = Event.current;
                        Rect hit = new Rect(bar.x - 10 * S, v.y, bar.width + 20 * S, v.height);
                        if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && hit.Contains(e.mousePosition))
                        {
                            GameSettings.Volume = Mathf.Clamp01((e.mousePosition.x - bar.x) / bar.width);
                            e.Use();
                        }
                        break;
                    }
                case Tipo.Alternar:
                    {
                        bool on = it.on();
                        float swH = Mathf.Min(40 * S, vh);
                        float swW = swH * 2.45f;
                        Rect sw = new Rect(v.xMax - swW - 6 * S, v.center.y - swH * 0.5f, swW, swH);
                        UiKit.RoundRect(sw, on ? UiKit.Green : UiKit.A(Color.white, 0.25f), swH * 0.5f);
                        UiKit.Disc(new Vector2(on ? sw.xMax - swH * 0.5f : sw.x + swH * 0.5f, sw.center.y), swH * 0.41f, Color.white);
                        UiKit.Text(new Rect(v.x, v.y, v.width - swW - 22 * S, v.height), on ? "Ligada" : "Desligada", new GUIStyle(ui.Body) { alignment = TextAnchor.MiddleRight }, Color.white, 0f);
                        break;
                    }
                case Tipo.Botao:
                    if (it.value != null)
                    {
                        UiKit.RoundRect(v, UiKit.A(UiKit.Blue, 0.85f), vh * 0.5f);
                        UiKit.Text(v, it.value(), ui.Pill, Color.white, 0f);
                    }
                    break;
                case Tipo.Info:
                    UiKit.Text(new Rect(v.x, v.y, v.width - 10 * S, v.height), it.value(), new GUIStyle(ui.H2) { alignment = TextAnchor.MiddleRight }, Color.white, 0f);
                    break;
            }
        }

        // --- pausa: painel central
        void DrawPausa(float W, float H)
        {
            BuildItems();
            UiKit.Fill(new Rect(0, 0, W, H), UiKit.A(UiKit.Navy, 0.72f));
            float pw = Mathf.Min(720 * S, W * 0.6f);
            float gap = (items.Count > 6 ? 11 : 16) * S;
            float maxPh = H - 104 * S;
            float bh = items.Count > 0
                ? Mathf.Clamp((maxPh - 160 * S) / items.Count - gap, 54 * S, 90 * S)
                : 90 * S;
            float ph = 148 * S + items.Count * (bh + gap) + 16 * S;
            float intro = UiKit.EaseOut(telaTime / 0.25f);
            float py = Mathf.Max(20 * S, (H - 70 * S - ph) * 0.5f) + (1f - intro) * 40 * S;
            Rect p = new Rect((W - pw) * 0.5f, py, pw, ph);
            UiKit.ShadowRect(p, 30 * S, 0.7f);
            UiKit.RoundRect(p, UiKit.A(UiKit.Navy, 0.96f), 28 * S);
            UiKit.RoundBorder(p, UiKit.A(UiKit.Blue, 0.8f), 28 * S, 2 * S);
            UiKit.Fill(new Rect(p.x + 40 * S, p.y + 112 * S, 100 * S, 4 * S), UiKit.Yellow);
            UiKit.Text(new Rect(p.x + 40 * S, p.y + 26 * S, pw, 80 * S), "PAUSA", ui.Title, Color.white, 3 * S);
            string info = inMatch && match.Times != null
                ? match.Times[0].sigla + " " + match.Times[0].gols + " x " + match.Times[1].gols + " " + match.Times[1].sigla + "  •  " + match.ClockLabel
                : Arena.Nome(session.weather.Current) + "  •  " + (session.Role == PapelControle.Goleiro ? "Goleiro" : "Atacante");
            UiKit.Text(new Rect(p.x, p.y + 40 * S, pw - 40 * S, 60 * S), info, new GUIStyle(ui.Body) { alignment = TextAnchor.MiddleRight }, UiKit.TextDim, 0f);

            float y = p.y + 138 * S;
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                Rect r = new Rect(p.x + 40 * S, y, pw - 80 * S, bh);
                bool focus = i == sel && !usingPointer;
                UiKit.RoundRect(r, focus ? Color.Lerp(UiKit.NavyLight, i == 0 ? UiKit.Red : UiKit.Blue, 0.7f) : UiKit.A(UiKit.NavyLight, 0.95f), 18 * S);
                if (focus) UiKit.RoundBorder(r, UiKit.Yellow, 18 * S, 3 * S);
                UiKit.Text(new Rect(r.x + 30 * S, r.y, r.width, r.height), it.label, ui.H2, Color.white, 0f);
                if (it.value != null)
                    UiKit.Text(new Rect(r.x, r.y, r.width - 30 * S, r.height), "‹  " + it.value() + "  ›", new GUIStyle(ui.Body) { alignment = TextAnchor.MiddleRight }, UiKit.Yellow, 0f);
                if (ui.Hit(r)) { sel = i; Activate(it); }
                y += bh + gap;
            }
        }

        // --- rodapé: dicas de botões + versão
        void DrawFooter(float W, float H)
        {
            float h = 56 * S;
            string hint;
            if (Platform.IsTv || InputBridge.ControleConectado != TipoControle.Nenhum || !Application.isMobilePlatform)
                hint = InputBridge.Glyph("confirmar") + " Selecionar     " + InputBridge.Glyph("voltar") + " Voltar     ‹ › Alterar";
            else hint = "Toque para escolher";
            UiKit.Text(new Rect(70 * S, H - h - 14 * S, W * 0.6f, h), hint, ui.Small, UiKit.A(Color.white, 0.75f), 0f);
            string right = (Platform.TvBuild ? "TV  •  v" : "v") + Application.version;
            var ctl = InputBridge.ControleConectado;
            if (ctl != TipoControle.Nenhum) right = "Controle " + ControllerName() + " conectado     " + right;
            UiKit.Text(new Rect(W * 0.4f, H - h - 14 * S, W * 0.6f - 50 * S, h), right, new GUIStyle(ui.Small) { alignment = TextAnchor.MiddleRight }, UiKit.A(Color.white, 0.6f), 0f);
        }

        void DrawUpdate(float W, float H)
        {
            UiKit.Fill(new Rect(0, 0, W, H), UiKit.Navy);
            float lw = Mathf.Min(420 * S, W * 0.3f);
            DrawLogo(new Rect((W - lw) * 0.5f, 30 * S, lw, lw * 0.53f), 1f);
            float y = 40 * S + lw * 0.53f;
            UiKit.Text(new Rect(0, y, W, 70 * S), "ATUALIZAÇÃO DISPONÍVEL", new GUIStyle(ui.Title) { alignment = TextAnchor.MiddleCenter, fontSize = ui.R(52) }, Color.white, 3 * S);
            string info = "Nova versão v" + updater.LatestVersion + "  (instalada: v" + updater.CurrentVersion + "). Atualize para continuar jogando.";
            UiKit.Text(new Rect(W * 0.1f, y + 76 * S, W * 0.8f, 50 * S), info, ui.BodyCenter, UiKit.TextDim, 0f);
            if (!string.IsNullOrEmpty(updater.ReleaseNotes))
            {
                Rect notes = new Rect(W * 0.2f, y + 140 * S, W * 0.6f, H * 0.2f);
                UiKit.RoundRect(notes, UiKit.A(UiKit.NavyLight, 0.9f), 18 * S);
                UiKit.Text(new Rect(notes.x + 24 * S, notes.y + 16 * S, notes.width - 48 * S, notes.height - 32 * S), updater.ReleaseNotes,
                           new GUIStyle(ui.Small) { alignment = TextAnchor.UpperLeft }, Color.white, 0f);
            }

            float bw = 640 * S, bh = 110 * S;
            Rect b = new Rect((W - bw) * 0.5f, H * 0.68f, bw, bh);
            if (updater.State == AppUpdater.Estado.Baixando)
            {
                UiKit.RoundRect(b, UiKit.A(Color.black, 0.5f), bh * 0.5f);
                UiKit.RoundRect(new Rect(b.x, b.y, Mathf.Max(bh, b.width * updater.Progress), b.height), UiKit.Blue, bh * 0.5f);
                UiKit.Text(b, "BAIXANDO " + Mathf.RoundToInt(updater.Progress * 100f) + "%", new GUIStyle(ui.H1) { alignment = TextAnchor.MiddleCenter }, Color.white, 2 * S);
            }
            else
            {
                string label = updater.State == AppUpdater.Estado.Instalando ? "INSTALANDO..." : "ATUALIZAR AGORA";
                UiKit.ShadowRect(b, 16 * S, 0.6f);
                UiKit.RoundRect(b, UiKit.Red, bh * 0.5f);
                UiKit.RoundBorder(b, UiKit.Yellow, bh * 0.5f, 4 * S);
                UiKit.Text(b, label, new GUIStyle(ui.H1) { alignment = TextAnchor.MiddleCenter }, Color.white, 2 * S);
                if (ui.Hit(b)) updater.DownloadAndInstall();
            }
            if (!string.IsNullOrEmpty(updater.ErrorMessage))
                UiKit.Text(new Rect(W * 0.1f, b.yMax + 20 * S, W * 0.8f, 60 * S), updater.ErrorMessage, ui.BodyCenter, new Color(1f, 0.6f, 0.55f), 0f);
            UiKit.Text(new Rect(0, H - 70 * S, W, 50 * S), "O Android mostrará a confirmação de instalação do sistema — confirme para concluir.", ui.SmallCenter, UiKit.TextDim, 0f);
        }
    }
}
