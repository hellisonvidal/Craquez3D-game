using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Craquez
{
    /// <summary>
    /// Partida 11 x 11: monta os dois times (22 jogadores alternando os dois rostos, uniformes por time),
    /// os goleiros e a equipe de arbitragem; arbitra a posse de bola; aplica as regras (saída, lateral,
    /// escanteio, tiro de meta, falta, pênalti, impedimento, cartões, vantagem, contusão); controla o tempo,
    /// o intervalo (troca de lado) e o fim de jogo; e liga o jogador humano ao atleta da vez.
    /// Táticas em MatchSession.Tactics.cs e HUD em MatchSession.Hud.cs.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public partial class MatchSession : MonoBehaviour
    {
        // ------------------------------------------------------------ referências (bootstrap)
        public BallPhysics ball;
        public CameraRig cameraRig;
        public WeatherSystem weather;
        public TouchControls touch;
        public Camera mainCamera;
        public GameObject playerPrefab, playerPrefabB, keeperPrefab, keeperPrefabA, refereePrefab, refereePrefabB;
        public Texture2D kitA_Casa, kitB_Casa, kitB_GoleiroCasa, kitA_Visitante, kitB_Visitante, kitA_GoleiroVisitante, kitA_Arbitro, kitB_Arbitro;
        public Material propMaterial;
        /// <summary>Objetos do treino que somem durante a partida.</summary>
        public List<GameObject> trainingObjects = new List<GameObject>();

        public event Action OnPauseRequested;
        /// <summary>Partida de Campeonato/Copa: o fim de jogo só oferece CONTINUAR.</summary>
        public bool modoCompeticao;
        /// <summary>Estado do elenco do usuário na competição (definir antes de Begin).</summary>
        public SquadCondition condicaoUsuario;
        public event Action OnExitRequested;
        public event Action OnRestartRequested;

        public enum Fase { Inativo, BolaParada, Jogo, Comemoracao, Parado, Intervalo, DisputaPenaltis, Fim }
        public enum TipoReinicio { Saida, Lateral, TiroDeMeta, Escanteio, Falta, Penalti, BolaAoChao }
        public enum EtapaReinicio { BuscandoBola, PegandoBola, LevandoBola, ColocandoBola, Pronto }

        public class Reinicio
        {
            public TipoReinicio tipo;
            public EtapaReinicio etapa;
            public TimeInfo time;
            public Vector3 spot;
            public Vector3 aim;
            public Vector3 loosePos;
            public MatchPlayer taker;
            public float start;
            public float stageStart;
            public bool ballGrabbed;
            public bool takerArrived;
            public bool executing;
            public float executeAt;
            public bool waitingHuman;
            public bool indirect;
        }

        public bool Active { get; private set; }
        public Fase Phase { get; private set; }
        public Reinicio Restart { get; private set; }
        public TimeInfo[] Times { get; private set; }
        public TimeInfo UserTeam { get { return Times != null ? Times[userTeam] : null; } }
        public MatchPlayer Human { get; private set; }
        public MatchPlayer Owner { get; private set; }
        public MatchPlayer KeeperHolding { get; private set; }
        public TimeInfo LastPossession { get; private set; }
        public MatchPlayer LastToucher { get; private set; }
        public MatchPlayer Scorer { get; private set; }
        public Vector3 CelebrationSpot { get; private set; }
        public Vector3 BallPos { get { return ball != null ? ball.transform.position : Vector3.zero; } }
        public Vector3 BallVel { get { return ball != null ? ball.Velocity : Vector3.zero; } }
        public int Half { get; private set; }
        public float HalfSeconds { get; private set; }
        public float Clock { get; private set; }
        public int MatchMinute { get { return Mathf.Min(45, Mathf.FloorToInt(Clock / Mathf.Max(1f, HalfSeconds) * 45f)) + (Half == 2 ? 45 : 0); } }
        public int AddedMinutes { get { return Mathf.Clamp(Mathf.CeilToInt(addedSeconds / Mathf.Max(1f, HalfSeconds) * 45f), 0, 9); } }
        public bool ShootoutFinished { get { return shootoutFinished; } }
        public string PenHistoryA { get { return penHistoryA; } }
        public string PenHistoryB { get { return penHistoryB; } }

        public string ClockLabel
        {
            get
            {
                if (Phase == Fase.DisputaPenaltis) return "PÊN";
                if (Clock <= HalfSeconds) return MatchMinute.ToString("00") + "'";
                int baseMin = Half == 1 ? 45 : 90;
                int extra = Mathf.Max(1, Mathf.FloorToInt((Clock - HalfSeconds) / Mathf.Max(1f, HalfSeconds) * 45f) + 1);
                return baseMin + "+" + extra + "'";
            }
        }

        readonly List<MatchPlayer> all = new List<MatchPlayer>();
        readonly List<GameObject> spawned = new List<GameObject>();
        readonly List<RefereeAgent> referees = new List<RefereeAgent>();
        readonly Dictionary<PlayerController, MatchPlayer> byPc = new Dictionary<PlayerController, MatchPlayer>();
        public IList<MatchPlayer> All { get { return all; } }
        public RefereeAgent MainReferee { get; private set; }
        public IList<RefereeAgent> Referees { get { return referees; } }

        int userTeam;
        readonly List<VarIncident> varIncidents = new List<VarIncident>();
        readonly Dictionary<int, MatchPlayer[]> varPlayers = new Dictionary<int, MatchPlayer[]>(); // id -> {infrator, vítima}
        readonly Dictionary<int, Vector3> varSpots = new Dictionary<int, Vector3>();
        int varNextId;
        readonly AdaptiveAI adaptive = new AdaptiveAI();
        float adaptiveStrength, adaptiveNext;
        float[] adaptiveBase; // pressao, linhaDefensiva, largura originais da IA
        Transform savedRigPlayer, savedRigKeeper;
        int kickoffTeamFirstHalf;
        float phaseTime;
        float seenKick = -10f;
        bool keeperWasHolding;
        MatchPlayer keeperReleaser;
        float lastSwitch;
        bool prevLow, prevChip, prevShoot, prevFinesse, prevKnock, prevSlide;
        // comandos apertados um pouco antes de a bola chegar (passe ou finalização de primeira) continuam valendo
        float bufLow = -9f, bufChip = -9f, bufShoot = -9f, bufFinesse = -9f;
        enum ModoPasseHumano { Rasteiro = 0, Profundidade = 1, ProfundidadeAlta = 2, AltoCruzamento = 3 }
        bool passCharging;
        float passChargeStart;
        ModoPasseHumano chargingPassMode;
        float PassCharge01 { get { return passCharging ? Mathf.Clamp01((Time.time - passChargeStart) / 0.52f) : 0f; } }
        float humanTackleCooldown;
        const float InputBuffer = 0.36f;
        float resumeAt = -1f;
        Action afterPause;
        readonly HashSet<MatchPlayer> offsideCandidates = new HashSet<MatchPlayer>();
        TimeInfo offsideTeam;
        float offsideStamp;
        bool restartKickExempt;
        public static MatchSession Instance { get; private set; }

        readonly Dictionary<MatchPlayer, float> controlCooldown = new Dictionary<MatchPlayer, float>();
        readonly Dictionary<MatchPlayer, Vector3> prevVel = new Dictionary<MatchPlayer, Vector3>();
        float headerCooldown;
        Ui ui;

        // Regras oficiais IFAB (acréscimos, vantagem real, dois toques, tiro livre indireto, recuo, bola ao chão, substituições e disputa de pênaltis)
        float addedSeconds;
        bool addedAnnounced;
        float advUntil = -1f;
        TimeInfo advTeam;
        Vector3 advSpot;
        MatchPlayer advOffender, advPendingYellow;
        MatchPlayer restartNoSecondTouchPlayer;
        bool indirectNeedsSecondTouch;
        TimeInfo indirectKickerTeam;
        TimeInfo deliberateFootPassTeam;
        float refHitCooldown;
        int subStoppageId, lastTeamSubStoppageA = -1, lastTeamSubStoppageB = -1;
        bool shootoutFinished, shootoutShotActive, shootoutWaitingHuman;
        int penTurn, penKicksA, penKicksB;
        string penHistoryA = "", penHistoryB = "";
        float penStepTimer;
        MatchPlayer penKicker;
        TimeInfo penAttackingTeam;
        float throwInGraceUntil;

        // ============================================================ montagem

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            ui = new Ui();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Começa uma partida. userTeamIndex: 0 = mandante, 1 = visitante.</summary>
        public void Begin(Clima clima, int userTeamIndex, int halfMinutes, int dificuldade, int dificuldadeAjuste = DifficultyProfile.AjustePadrao, int clubeUsuarioId = 0, int clubeAdversarioId = 0, int uniformeMandante = -1, int uniformeVisitante = -1)
        {
            if (Active) Teardown();
            savedRigPlayer = cameraRig.player;
            savedRigKeeper = cameraRig.keeper;
            Active = true;
            userTeam = userTeamIndex;
            seenKick = ball.LastKickTime;
            kickoffTeleport = true;
            keeperWasHolding = false;
            HalfSeconds = halfMinutes * 60f;
            Half = 1;
            Clock = 0f;
            addedSeconds = 0f;
            addedAnnounced = false;
            advUntil = -1f; advTeam = null; advOffender = null; advPendingYellow = null;
            restartNoSecondTouchPlayer = null;
            indirectNeedsSecondTouch = false; indirectKickerTeam = null;
            deliberateFootPassTeam = null;
            refHitCooldown = 0f;
            throwInGraceUntil = -1f;
            subStoppageId = 0; lastTeamSubStoppageA = -1; lastTeamSubStoppageB = -1;
            shootoutFinished = false; shootoutShotActive = false; shootoutWaitingHuman = false;
            penHistoryA = ""; penHistoryB = ""; penTurn = 0; penKicksA = 0; penKicksB = 0;
            weather.Apply(clima);
            foreach (var go in trainingObjects) if (go != null) go.SetActive(false);

            float aiSkill = DifficultyProfile.Habilidade(dificuldade, dificuldadeAjuste);
            adaptive.Reiniciar();
            ClearVar();
            adaptiveStrength = DifficultyProfile.ForcaAdaptacao(dificuldade, dificuldadeAjuste);
            adaptiveNext = 45f; adaptiveBase = null;
            var rng = new System.Random(Random.Range(0, int.MaxValue));

            // Aplicar configurações táticas do usuário
            string userFormacao = GameSettings.FormacaoParaString(GameSettings.FormacaoUsuario);
            float userPressao = GameSettings.PressaoUsuario;
            float userLinhaDef = GameSettings.LinhaDefensivaUsuario;
            float userLargura = GameSettings.LarguraUsuario;
            float userVertical = GameSettings.VerticalidadeUsuario;

            // Aplicar estilo de jogo
            switch (GameSettings.EstiloUsuario)
            {
                case EstiloJogo.Posse:
                    userPressao = Mathf.Min(userPressao + 0.1f, 0.9f);
                    userLargura = Mathf.Max(userLargura - 0.1f, 0.5f);
                    userVertical = Mathf.Min(userVertical + 0.1f, 0.9f);
                    break;
                case EstiloJogo.ContraAtaque:
                    userPressao = Mathf.Max(userPressao - 0.15f, 0.2f);
                    userLinhaDef = Mathf.Max(userLinhaDef - 0.1f, 0.2f);
                    userVertical = Mathf.Max(userVertical - 0.1f, 0.3f);
                    break;
                case EstiloJogo.PressaoAlta:
                    userPressao = Mathf.Min(userPressao + 0.2f, 0.95f);
                    userLinhaDef = Mathf.Min(userLinhaDef + 0.15f, 0.8f);
                    userVertical = Mathf.Min(userVertical + 0.15f, 0.9f);
                    break;
                case EstiloJogo.Defensivo:
                    userPressao = Mathf.Max(userPressao - 0.1f, 0.2f);
                    userLinhaDef = Mathf.Max(userLinhaDef - 0.15f, 0.2f);
                    userLargura = Mathf.Max(userLargura - 0.1f, 0.5f);
                    break;
            }

            // clubes da partida (catálogo de 32 times): o usuário escolhe o seu; o adversário é fixo ou sorteado
            var clubUser = TeamCatalog.Obter(clubeUsuarioId > 0 ? clubeUsuarioId : GameSettings.ClubeUsuario);
            int advId = clubeAdversarioId > 0 ? clubeAdversarioId : GameSettings.ClubeAdversario;
            bool advSorteado = advId <= 0 || advId == clubUser.id;
            if (advSorteado)
            {
                do { advId = Random.Range(1, TeamCatalog.Quantidade + 1); } while (advId == clubUser.id);
            }
            var clubOpp = TeamCatalog.Obter(advId);
            var clubHome = userTeam == 0 ? clubUser : clubOpp;
            var clubAway = userTeam == 0 ? clubOpp : clubUser;

            int uCasa = uniformeMandante;
            int uVis = uniformeVisitante;
            if (advSorteado)
            {
                if (userTeam == 0 && uCasa >= 0 && uVis >= 0 && KitChooser.Confunde(clubHome.Uniforme(uCasa).principal, clubAway.Uniforme(uVis).principal))
                    uVis = KitChooser.MelhorIndiceSemConflito(clubAway, clubHome.Uniforme(uCasa), uVis);
                else if (userTeam == 1 && uCasa >= 0 && uVis >= 0 && KitChooser.Confunde(clubAway.Uniforme(uVis).principal, clubHome.Uniforme(uCasa).principal))
                    uCasa = KitChooser.MelhorIndiceSemConflito(clubHome, clubAway.Uniforme(uVis), uCasa);
            }

            var confronto = KitChooser.Escolher(clubHome, clubAway, uCasa, uVis);
            Times = new[]
            {
                new TimeInfo
                {
                    nome = clubHome.nome, sigla = clubHome.sigla, cor = TeamBridge.ToColor(confronto.casa.principal), corSecundaria = TeamBridge.ToColor(confronto.casa.secundaria),
                    club = clubHome,
                    indice = 0, attackDir = 1f, formacao = userTeam == 0 ? userFormacao : clubHome.formacao,
                    pressao = userTeam == 0 ? userPressao : clubHome.pressao,
                    linhaDefensiva = userTeam == 0 ? userLinhaDef : clubHome.linhaDefensiva,
                    largura = userTeam == 0 ? userLargura : clubHome.largura,
                    verticalidade = userTeam == 0 ? userVertical : clubHome.verticalidade,
                    kitA = kitA_Casa, kitB = kitB_Casa, kitGoleiro = kitB_GoleiroCasa, goleiroModeloA = false,
                    kitDesenho = confronto.casa, corGoleiroKit = confronto.goleiroCasa, kitChave = "u" + confronto.indiceCasa
                },
                new TimeInfo
                {
                    nome = clubAway.nome, sigla = clubAway.sigla, cor = TeamBridge.ToColor(confronto.visitante.principal), corSecundaria = TeamBridge.ToColor(confronto.visitante.secundaria),
                    club = clubAway,
                    indice = 1, attackDir = -1f, formacao = userTeam == 1 ? userFormacao : clubAway.formacao,
                    pressao = userTeam == 1 ? userPressao : clubAway.pressao,
                    linhaDefensiva = userTeam == 1 ? userLinhaDef : clubAway.linhaDefensiva,
                    largura = userTeam == 1 ? userLargura : clubAway.largura,
                    verticalidade = userTeam == 1 ? userVertical : clubAway.verticalidade,
                    kitA = kitA_Visitante, kitB = kitB_Visitante, kitGoleiro = kitA_GoleiroVisitante, goleiroModeloA = false,
                    kitDesenho = confronto.visitante, corGoleiroKit = confronto.goleiroVisitante, kitChave = "u" + confronto.indiceVisitante
                }
            };
            for (int i = 0; i < 2; i++)
            {
                Times[i].humano = i == userTeam;
                Times[i].elenco = SquadGenerator.Gerar(Times[i].club);
                Times[i].condicao = Times[i].humano && modoCompeticao ? condicaoUsuario : null;
                Times[i].habilidade = i == userTeam ? 1f : aiSkill;
                SpawnTeam(Times[i], rng, i == userTeam ? 0.68f : DifficultyProfile.QualidadeElenco(aiSkill));
            }
            foreach (var mp in all)
                if (mp.time != null && mp.time.condicao != null) mp.stamina = mp.time.condicao.StaminaInicial(mp.nome);
            SpawnReferees();

            cameraRig.matchMode = true;
            cameraRig.goalkeeperRole = false;
            cameraRig.mode = CameraRig.ModosPartida[Mathf.Clamp(GameSettings.CameraPartida, 0, CameraRig.ModosPartida.Length - 1)];
            if (touch != null)
            {
                touch.enabled = true;
                touch.goalkeeperMode = false;
                touch.matchMode = true;
                touch.matchHasBall = () => Human != null && TouchAttackingContext();
            }
            if (ProceduralAudio.Instance != null) ProceduralAudio.Instance.SetCrowd(0.55f);

            kickoffTeamFirstHalf = Random.value < 0.5f ? 0 : 1;
            SetHuman(ClosestTo(Times[userTeam], Vector3.zero, true));
            StartKickoff(Times[kickoffTeamFirstHalf]);
            cameraRig.Snap();
            Show("CLIMA: " + Arena.Nome(clima).ToUpper() + "  •  " + Times[0].sigla + " x " + Times[1].sigla, Color.white, 2.6f);
        }

        /// <summary>Camisa do clube: parte sempre da textura da casa (pele/rosto) e repinta com o uniforme do confronto.</summary>
        Texture2D TexturaJogador(TimeInfo t, int visual)
        {
            var baseTex = PlayerLook.Textura(false, 0, visual, kitA_Casa);
            return KitFactory.Uniforme(baseTex, t.kitChave + "_" + t.indice, t.kitDesenho, t.club.id, false);
        }

        void SpawnTeam(TimeInfo t, System.Random rng, float nivel)
        {
            var slots = Formacoes.Get(t.formacao);
            var nums = Formacoes.Numeros(t.formacao);
            var used = new HashSet<string>();
            // cada rosto tem 4 combinações de pele/cabelo; embaralhadas para o elenco ficar variado
            var visA = Shuffled(rng); var visB = Shuffled(rng);
            int ia = 0, ib = 0;

            // goleiro
            var gkPrefab = t.goleiroModeloA ? keeperPrefabA : keeperPrefab;
            if (gkPrefab == null) gkPrefab = keeperPrefab;
            var gkGo = Instantiate(gkPrefab, t.OwnGoal + t.Forward * 1.2f, Quaternion.LookRotation(t.Forward));
            spawned.Add(gkGo);
            float ajusteNivel = t.humano ? 0f : (nivel - 0.68f) * 0.6f; // dificuldade só mexe no elenco da IA
            var gkData = PegarDoElenco(t, Posicao.Goleiro);
            var gkAtr = gkData != null ? TeamBridge.ToAtributos(gkData.atr, ajusteNivel) : GeradorJogador.Atributos(Funcao.Zagueiro, rng, nivel);
            if (rostosGoleiroPartida == null || rostosGoleiroPartida.Count == 0)
                rostosGoleiroPartida = PlayerLook.Embaralhar("Goleiro", rng, true); // lista única: os dois goleiros nunca repetem o mesmo rosto
            var gkLook = PlayerLook.Sortear(Funcao.Goleiro, !t.goleiroModeloA, 0, gkAtr, rng);
            if (rostosGoleiroPartida.Count > 0) PlayerLook.UsarRosto(gkLook, rostosGoleiroPartida[rostoGkIdx++ % rostosGoleiroPartida.Count], "Goleiro");
            // uniforme antes do penteado: senão o cabelo 3D (black power, coque, faixa) recebe a textura do uniforme
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            ApplyKit(gkGo, KitMaterial(gkPrefab, KitFactory.Uniforme(kitB_GoleiroCasa, "g" + t.corGoleiroKit.r.ToString("0.00", ci) + t.corGoleiroKit.g.ToString("0.00", ci) + t.corGoleiroKit.b.ToString("0.00", ci), KitPainter.DesenhoGoleiro(t.corGoleiroKit), t.club.id, true)));
            PlayerLook.Aplicar(gkGo, gkLook, t.goleiroModeloA ? 1.87f : 1.90f, !t.goleiroModeloA, propMaterial, hairMats);
            gkLook.rosto = FaceShapes.Aplicar(gkGo, rng);
            var gk = gkGo.GetComponent<GoalkeeperAI>();
            gk.ball = ball;
            gk.side = -t.attackDir;
            gk.sweepRange = 14f;
            gk.cameraTransform = mainCamera.transform;
            gk.userTeamKeeper = t.humano;
            TimeInfo tt = t;
            gk.opponentDistance = p => KeeperOpponentDistance(tt, p);
            gk.distributionTarget = () => KeeperTarget(tt);
            gk.OnSave += caught => OnKeeperSave(tt, caught);
            var gkInfo = gkGo.AddComponent<MatchPlayer>();
            gkInfo.gk = gk;
            gkInfo.time = t;
            gkInfo.numero = 1;
            gkInfo.nome = gkData != null ? gkData.nome : NomesBR.Gerar(rng, used);
            if (gkData != null) used.Add(gkInfo.nome);
            gkInfo.funcao = Funcao.Goleiro;
            gkInfo.atr = gkAtr;
            gkInfo.aparencia = gkLook;
            gkInfo.men = gkData != null ? TeamBridge.ToMentalidade(gkData.men) : GeradorJogador.Mentalidade(Funcao.Zagueiro, rng);
            gkInfo.modeloB = !t.goleiroModeloA;
            gkGo.name = t.sigla + " 1 " + gkInfo.nome;
            t.goleiro = gk;
            t.goleiroInfo = gkInfo;
            all.Add(gkInfo);

            for (int i = 0; i < slots.Length; i++)
            {
                // todos com o corpo do jogador e o mesmo uniforme; cada um com pele, cabelo, barba, rosto, altura e peso próprios
                const bool b = false;
                var prefab = b && playerPrefabB != null ? playerPrefabB : playerPrefab;
                Vector3 pos = t.ToWorld(Mathf.Min(slots[i].x * 0.9f, -0.04f), slots[i].z);
                var go = Instantiate(prefab, pos, Quaternion.LookRotation(t.Forward));
                spawned.Add(go);
                // aparência própria: pele/cabelo, altura, porte, peso e penteado
                var pd = PegarDoElenco(t, (Posicao)(int)slots[i].funcao);
                var atr = pd != null ? TeamBridge.ToAtributos(pd.atr, ajusteNivel) : GeradorJogador.Atributos(slots[i].funcao, rng, nivel);
                // rosto (foto) próprio, sem repetir na partida; o tom de pele do corpo acompanha o rosto
                if (rostosPartida == null || rostosPartida.Count == 0) rostosPartida = PlayerLook.Embaralhar("Jogador", rng, false);
                PlayerLook.Rosto rosto = rostosPartida.Count > 0 ? rostosPartida[rostoIdx++ % rostosPartida.Count] : null;
                int visual = rosto != null ? rosto.visual : (b ? visB[ib++ % PlayerLook.Visuais] : visA[ia++ % PlayerLook.Visuais]);
                var look = PlayerLook.Sortear(slots[i].funcao, b, visual, atr, rng);
                PlayerLook.UsarRosto(look, rosto, "Jogador");
                PlayerLook.AjustarAtributos(atr, look);
                ApplyKit(go, KitMaterial(prefab, TexturaJogador(t, visual)));
                PlayerLook.Aplicar(go, look, b ? 1.80f : 1.78f, b, propMaterial, hairMats);
                look.rosto = FaceShapes.Aplicar(go, rng);

                var pc = go.GetComponent<PlayerController>();
                pc.ball = ball;
                pc.cameraTransform = mainCamera.transform;
                pc.attackDir = t.attackDir;
                pc.matchControls = true;
                pc.aiControlled = true;
                pc.InputEnabled = false;
                pc.ballAuthority = false;
                var mp = go.AddComponent<MatchPlayer>();
                mp.pc = pc;
                mp.time = t;
                mp.slot = slots[i];
                mp.funcao = slots[i].funcao;
                mp.numero = i < nums.Length ? nums[i] : (i + 2);
                mp.nome = pd != null ? pd.nome : NomesBR.Gerar(rng, used);
                mp.atr = atr;
                mp.aparencia = look;
                mp.men = pd != null ? TeamBridge.ToMentalidade(pd.men) : GeradorJogador.Mentalidade(mp.funcao, rng);
                mp.modeloB = b;
                mp.ApplyPhysical();
                go.name = t.sigla + " " + mp.numero + " " + mp.nome;
                pc.OnBodyContact += (other, comp, n, closing) => OnBodyContact(mp, other, comp, n, closing);
                pc.OnSlideBall += p => OnSlideBall(mp);
                pc.canShoot = () => CanHumanShoot(mp);
                t.jogadores.Add(mp);
                all.Add(mp);
                byPc[pc] = mp;
                prevVel[mp] = Vector3.zero;
            }

            // Banco de reservas (Regra 3 IFAB: 7 suplentes de linha, camisas 12 a 18, prontos para até 5 substituições)
            Funcao[] funcoesReserva = { Funcao.Zagueiro, Funcao.Lateral, Funcao.Volante, Funcao.Meia, Funcao.MeiaAberto, Funcao.Ponta, Funcao.Atacante };
            for (int rIdx = 0; rIdx < funcoesReserva.Length; rIdx++)
            {
                var rf = funcoesReserva[rIdx];
                var rd = PegarDoElenco(t, (Posicao)(int)rf);
                var rAtr = rd != null ? TeamBridge.ToAtributos(rd.atr, ajusteNivel) : GeradorJogador.Atributos(rf, rng, nivel);
                if (rostosPartida == null || rostosPartida.Count == 0) rostosPartida = PlayerLook.Embaralhar("Jogador", rng, false);
                PlayerLook.Rosto rRosto = rostosPartida.Count > 0 ? rostosPartida[rostoIdx++ % rostosPartida.Count] : null;
                int rVis = rRosto != null ? rRosto.visual : visA[ia++ % PlayerLook.Visuais];
                var rLook = PlayerLook.Sortear(rf, false, rVis, rAtr, rng);
                PlayerLook.UsarRosto(rLook, rRosto, "Jogador");
                PlayerLook.AjustarAtributos(rAtr, rLook);
                t.reservas.Add(new ReservaInfo
                {
                    numero = 12 + rIdx,
                    nome = rd != null ? rd.nome : NomesBR.Gerar(rng, used),
                    funcao = rf,
                    atr = rAtr,
                    men = rd != null ? TeamBridge.ToMentalidade(rd.men) : GeradorJogador.Mentalidade(rf, rng),
                    aparencia = rLook,
                    visual = rVis
                });
            }
        }

        /// <summary>Próximo jogador ainda não escalado do elenco do clube para a posição (ou o mais próximo disponível).</summary>
        static PlayerData PegarDoElenco(TimeInfo t, Posicao pos)
        {
            if (t.elenco == null || t.elenco.Count == 0) return null;
            if (t.elencoUsado == null) t.elencoUsado = new HashSet<PlayerData>();

            // Primeira passagem: tenta achar jogador disponível na posição exata
            PlayerData melhor = null;
            foreach (var p in t.elenco)
            {
                if (t.elencoUsado.Contains(p)) continue;
                if (t.condicao != null && !t.condicao.Disponivel(p.nome)) continue; // lesionado ou suspenso
                if (p.posicao == pos) { melhor = p; break; }
            }

            // Segunda passagem: se não achou na posição exata, aceita qualquer fora-de-campo disponível (exceto goleiro)
            if (melhor == null && pos != Posicao.Goleiro)
            {
                foreach (var p in t.elenco)
                {
                    if (t.elencoUsado.Contains(p)) continue;
                    if (t.condicao != null && !t.condicao.Disponivel(p.nome)) continue;
                    if (p.posicao != Posicao.Goleiro) { melhor = p; break; }
                }
            }

            // Fallback de segurança: se TODOS estão indisponíveis (ex.: elenco todo suspenso/lesionado),
            // ignora a verificação de condição e pega o primeiro não-usado da posição (ou qualquer um).
            if (melhor == null)
            {
                foreach (var p in t.elenco)
                {
                    if (t.elencoUsado.Contains(p)) continue;
                    if (p.posicao == pos) { melhor = p; break; }
                }
                if (melhor == null && pos != Posicao.Goleiro)
                {
                    foreach (var p in t.elenco)
                    {
                        if (t.elencoUsado.Contains(p)) continue;
                        if (p.posicao != Posicao.Goleiro) { melhor = p; break; }
                    }
                }
                if (melhor == null && t.elenco.Count > 0)
                {
                    melhor = t.elenco[0]; // último recurso: pega o primeiro do elenco
                }
            }

            if (melhor != null) t.elencoUsado.Add(melhor);
            return melhor;
        }

        void SpawnReferees()
        {
            var main = refereePrefab != null ? refereePrefab : refereePrefabB;
            if (main == null) return;
            Material ma = KitMaterial(refereePrefab, kitA_Arbitro);
            Material mb = KitMaterial(main, kitB_Arbitro);
            var go = Instantiate(main, new Vector3(-6f, 0f, -12f), Quaternion.LookRotation(Vector3.forward));
            ApplyKit(go, mb);
            RefereeLook(go, false);
            spawned.Add(go);
            MainReferee = go.GetComponent<RefereeAgent>();
            if (MainReferee == null) MainReferee = go.AddComponent<RefereeAgent>();
            MainReferee.Setup(this, RefereeAgent.Papel.Principal, 0f, propMaterial);
            referees.Add(MainReferee);
            // assistentes em lados opostos: um na lateral de baixo cuidando da metade +X, outro na de cima cuidando da -X
            for (int i = 0; i < 2; i++)
            {
                var prefab = refereePrefab != null ? refereePrefab : main;
                float half = i == 0 ? 1f : -1f;
                var ago = Instantiate(prefab, new Vector3(half * 20f, 0f, -half * (Arena.HalfWidth + 1.4f)), Quaternion.identity);
                ApplyKit(ago, prefab == refereePrefab ? ma : mb);
                RefereeLook(ago, false);
                spawned.Add(ago);
                var ar = ago.GetComponent<RefereeAgent>();
                if (ar == null) ar = ago.AddComponent<RefereeAgent>();
                ar.Setup(this, RefereeAgent.Papel.Assistente, half, propMaterial);
                referees.Add(ar);
            }
        }

        void RefereeLook(GameObject go, bool modelB)
        {
            var rng = new System.Random(Random.Range(0, int.MaxValue));
            var atr = GeradorJogador.Atributos(Funcao.Meia, rng, 0.6f);
            var look = PlayerLook.Sortear(Funcao.Meia, modelB, 0, atr, rng);
            var rr = PlayerLook.Embaralhar("Jogador", rng, true);           // o uniforme da arbitragem só existe com pele clara
            if (rr.Count > 0) PlayerLook.UsarRosto(look, rr[0], "Jogador");
            if (look.penteado == Penteado.BlackPower || look.penteado == Penteado.Moicano) look.penteado = Penteado.Curto;
            if (look.porte == Porte.Pesado) look.porte = Porte.Normal;
            PlayerLook.Aplicar(go, look, 1.80f, modelB, propMaterial, hairMats);
        }

        readonly Dictionary<string, Material> kitCache = new Dictionary<string, Material>();
        readonly Dictionary<Color, Material> hairMats = new Dictionary<Color, Material>();
        List<PlayerLook.Rosto> rostosPartida, rostosGoleiroPartida;
        int rostoIdx, rostoGkIdx;

        static int[] Shuffled(System.Random rng)
        {
            var a = new int[PlayerLook.Visuais];
            for (int i = 0; i < a.Length; i++) a[i] = i;
            for (int i = a.Length - 1; i > 0; i--) { int j = rng.Next(i + 1); int x = a[i]; a[i] = a[j]; a[j] = x; }
            return a;
        }

        Material KitMaterial(GameObject prefab, Texture2D tex)
        {
            if (prefab == null) return null;
            Renderer r = null;
            foreach (var x in prefab.GetComponentsInChildren<Renderer>(true)) if (PlayerLook.EhCorpo(x)) { r = x; break; }
            if (r == null || r.sharedMaterial == null) return null;
            string key = r.sharedMaterial.name + "/" + (tex != null ? tex.name : "orig");
            Material m;
            if (kitCache.TryGetValue(key, out m)) return m;
            m = new Material(r.sharedMaterial);
            if (tex != null && m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            kitCache[key] = m;
            if (weather != null) weather.RegisterCharacterMaterial(m);
            return m;
        }

        static void ApplyKit(GameObject go, Material m)
        {
            if (m == null) return;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer) continue;
                if (!PlayerLook.EhCorpo(r)) continue; // cabeça (foto) e cabelo 3D têm material próprio
                var arr = r.sharedMaterials;
                for (int i = 0; i < arr.Length; i++) arr[i] = m;
                r.sharedMaterials = arr;
            }
        }

        /// <summary>Encerra a partida e devolve o estádio ao treino.</summary>
        public void Teardown()
        {
            KitFactory.Limpar();
            if (Times != null)
            {
                foreach (var t in Times)
                    if (t != null && t.goleiro != null) t.goleiro.humanControlled = false;
            }
            if (ball != null && ball.IsHeld) ball.Release();
            if (cameraRig != null)
            {
                cameraRig.povHead = null;
                cameraRig.matchMode = false;
                cameraRig.goalkeeperRole = false;
                cameraRig.attackDir = 1f;
                cameraRig.player = savedRigPlayer;
                cameraRig.keeper = savedRigKeeper;
            }
            foreach (var go in spawned) if (go != null) Destroy(go);
            spawned.Clear();
            all.Clear();
            byPc.Clear();
            referees.Clear();
            prevVel.Clear();
            controlCooldown.Clear();
            offsideCandidates.Clear();
            foreach (var m in kitCache.Values) { if (weather != null) weather.UnregisterCharacterMaterial(m); Destroy(m); }
            kitCache.Clear();
            FaceShapes.Limpar();
            foreach (var m in hairMats.Values) Destroy(m);
            hairMats.Clear();
            rostosPartida = null; rostoIdx = 0;
            rostosGoleiroPartida = null; rostoGkIdx = 0;
            if (ParticleEffectsManager.Instance != null) ParticleEffectsManager.Instance.ClearAllEffects();
            // texturas de pele/cabelo (Resources/Visuais) e materiais da partida liberados da memória
            Resources.UnloadUnusedAssets();
            Times = null;
            Owner = null; Human = null; KeeperHolding = null; LastToucher = null; Scorer = null; Restart = null;
            penKicker = null; penAttackingTeam = null;
            Active = false;
            Phase = Fase.Inativo;
            foreach (var go in trainingObjects) if (go != null) go.SetActive(true);
            if (touch != null) { touch.matchMode = false; touch.goalkeeperMode = false; touch.matchHasBall = null; }
            if (ProceduralAudio.Instance != null) ProceduralAudio.Instance.SetCrowd(0f);
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }

        public void SetPaused(bool paused)
        {
            Time.timeScale = paused ? 0f : 1f;
            AudioListener.pause = paused;
            if (touch != null) touch.enabled = !paused && Active;
            if (!paused && Human != null && Human.pc != null) Human.pc.BlockInput(0.35f);
        }

        // ============================================================ controle humano

        public void EnsureHumanControl(MatchPlayer p)
        {
            if (p != null && !p.IsKeeper && p.time == UserTeam && (Human != p || p.pc.aiControlled || !p.pc.InputEnabled))
                SetHuman(p, false);
        }

        void SetHuman(MatchPlayer p, bool blockButtons = false)
        {
            if (p == null || p.pc == null || (p == Human && !p.pc.aiControlled && p.pc.InputEnabled)) return;
            if (Human != null && Human != p && Human.pc != null)
            {
                Human.pc.jockeyMode = false;
                Human.pc.InputEnabled = false;
                Human.pc.aiControlled = true;
            }
            passCharging = false;
            Human = p;
            p.pc.aiControlled = false;
            p.pc.InputEnabled = true;
            p.pc.jockeyMode = false;
            p.pc.aiMoveWorld = Vector3.zero;
            if (blockButtons) p.pc.BlockInput(0.15f);
            lastSwitch = Time.time;
            cameraRig.player = p.transform;
            cameraRig.attackDir = p.time.attackDir;
            cameraRig.povHead = p.pc.Sockets != null ? p.pc.Sockets.Head : null;
            cameraRig.keeper = OpponentOf(p.time).goleiro != null ? OpponentOf(p.time).goleiro.transform : null;
        }

        /// <summary>Devolve temporariamente a caminhada do cobrador à IA até ele chegar junto à bola parada.</summary>
        void FocusTakerWalkingToBall(MatchPlayer taker)
        {
            if (taker == null || taker.pc == null) return;
            if (Human != null && Human.pc != null)
            {
                Human.pc.jockeyMode = false;
                Human.pc.InputEnabled = false;
                Human.pc.aiControlled = true;
            }
            passCharging = false;
            Human = taker;
            taker.pc.aiControlled = true;
            taker.pc.InputEnabled = false;
            taker.pc.jockeyMode = false;
            cameraRig.player = taker.transform;
            cameraRig.attackDir = taker.time.attackDir;
            cameraRig.povHead = taker.pc.Sockets != null ? taker.pc.Sockets.Head : null;
            cameraRig.keeper = OpponentOf(taker.time).goleiro != null ? OpponentOf(taker.time).goleiro.transform : null;
        }

        /// <summary>
        /// Verdadeiro quando o jogador humano está atacando com a bola (posse ativa, goleiro do próprio time segurando,
        /// bola adiantada na condução/arrancada ou passe do próprio time chegando a ele).
        /// </summary>
        /// <summary>
        /// Layout dos botões de toque: com a bola (ou bola parada a favor do time do jogador) = ataque;
        /// sem a bola (ou bola parada a favor do adversário) = defesa.
        /// </summary>
        public bool TouchAttackingContext()
        {
            if (Human == null) return false;
            // bola parada (lateral, escanteio, tiro de meta, falta, pênalti, saída): ninguém é "dono" da bola,
            // então a posse é de quem vai cobrar
            if (Phase == Fase.BolaParada || Phase == Fase.DisputaPenaltis)
            {
                if (Restart != null && Restart.time != null) return Restart.time == Human.time;
                return false;
            }
            return HumanAttackingContext();
        }

        public bool HumanAttackingContext()
        {
            if (UserTeam != null && KeeperHolding != null && KeeperHolding.time == UserTeam) return true;
            if (Human == null || Human.pc == null) return false;
            if (Owner != null) return Owner.time == Human.time;
            if (KeeperHolding != null) return false;
            if (LastPossession != Human.time) return false;
            if (Human.pc.HasPossession || Time.time - Human.pc.LastTouchTime < 1.35f) return true;
            if (Time.time < Human.expectingPassUntil) return true;
            return Flat(BallPos - Human.Pos).magnitude < 3.6f;
        }

        bool CanHumanShoot(MatchPlayer p)
        {
            if (!Active || p != Human) return true;
            if (Phase == Fase.DisputaPenaltis)
                return shootoutWaitingHuman && penKicker == p;
            if (Phase == Fase.BolaParada)
                return Restart != null && Restart.taker == p && Restart.waitingHuman &&
                       (Restart.tipo == TipoReinicio.Falta || Restart.tipo == TipoReinicio.Penalti);
            if (Phase != Fase.Jogo) return false;
            if (Owner == p) return true;
            Vector3 cp = p.pc.ControlPoint;
            Vector3 b = BallPos;
            float maxReach = LastPossession == p.time ? 2.2f : 1.6f;
            return Owner == null && KeeperHolding == null && Flat(b - cp).magnitude < maxReach && b.y < 2.35f;
        }

        Vector3 StickWorldDirection(Vector3 fallbackDir)
        {
            Vector2 mv = InputBridge.Move;
            if (mv.sqrMagnitude > 0.04f && mainCamera != null)
            {
                Vector3 f = Flat(mainCamera.transform.forward).normalized, r = Flat(mainCamera.transform.right).normalized;
                Vector3 d = f * mv.y + r * mv.x;
                if (d.sqrMagnitude > 1e-4f) return d.normalized;
            }
            return fallbackDir.sqrMagnitude > 1e-4f ? Flat(fallbackDir).normalized : Vector3.right;
        }

        void HandleUserKeeperDistribution(GoalkeeperAI gk, bool passDown, bool thruDown, bool crossDown, bool shootDown, bool isGoalKick = false)
        {
            Vector3 aim = StickWorldDirection(UserTeam.Forward);
            if (Vector3.Dot(aim, UserTeam.Forward) < -0.25f)
                aim = Vector3.Lerp(aim, UserTeam.Forward, 0.7f).normalized;
            gk.userAimDir = aim;

            if (!passDown && !thruDown && !crossDown && !shootDown) return;

            // Regra 16 IFAB: Tiro de Meta DEVE ser cobrado com os pés (chutão), não com as mãos
            if (isGoalKick)
            {
                // Apenas chute longo permitido (○/□ ou □)
                if (!crossDown && !shootDown) return;
                MatchPlayer gkBest = null; float gkBestSc = -99f;
                foreach (var m in UserTeam.jogadores)
                {
                    if (!m.Disponivel) continue;
                    Vector3 to = Flat(m.Pos - gk.transform.position);
                    float d = to.magnitude;
                    if (d < 8f || d > 68f) continue; // mínimo mais longo para tiro de meta
                    float align = Vector3.Dot(to / d, aim);
                    if (align < 0.15f) continue;
                    float sc = align * 2.2f + d * 0.02f - Pressure(m) * 0.6f;
                    if (sc > gkBestSc) { gkBestSc = sc; gkBest = m; }
                }
                Vector3 gkTarget = gkBest != null
                    ? gkBest.Pos + Flat(gkBest.Vel) * 1.1f
                    : gk.transform.position + aim * 42f;
                gkTarget.x = Mathf.Clamp(gkTarget.x, -Arena.HalfLength + 2f, Arena.HalfLength - 2f);
                gkTarget.z = Mathf.Clamp(gkTarget.z, -Arena.HalfWidth + 2f, Arena.HalfWidth - 2f);
                if (gk.RequestUserDistribution(gkTarget, true) && gkBest != null)
                {
                    NotifyPass(UserTeam.goleiroInfo, gkBest, gkTarget);
                    SetHuman(gkBest, false);
                }
                return;
            }

            // Reposição normal com as mãos (bola nas mãos durante o jogo)
            bool longKick = crossDown || shootDown;
            MatchPlayer best = null; float bestSc = -99f;
            foreach (var m in UserTeam.jogadores)
            {
                if (!m.Disponivel) continue;
                Vector3 to = Flat(m.Pos - gk.transform.position);
                float d = to.magnitude;
                if (d < 5f || d > (longKick ? 68f : 34f)) continue;
                if (!longKick && d > 28f) continue;
                float align = Vector3.Dot(to / d, aim);
                if (align < 0.15f) continue;
                float sc = align * 2.2f + (longKick ? d * 0.02f : -d * 0.03f) - Pressure(m) * 0.6f;
                if (sc > bestSc) { bestSc = sc; best = m; }
            }
            Vector3 target = best != null
                ? best.Pos + Flat(best.Vel) * (longKick ? 1.1f : 0.45f) + (thruDown ? UserTeam.Forward * 3.5f : Vector3.zero)
                : gk.transform.position + aim * (longKick ? 42f : 18f);
            target.x = Mathf.Clamp(target.x, -Arena.HalfLength + 2f, Arena.HalfLength - 2f);
            target.z = Mathf.Clamp(target.z, -Arena.HalfWidth + 2f, Arena.HalfWidth - 2f);
            if (gk.RequestUserDistribution(target, longKick) && best != null)
            {
                NotifyPass(UserTeam.goleiroInfo, best, target);
                SetHuman(best, false);
            }
        }

        void UpdateHumanInput()
        {
            bool low = InputBridge.Pass;
            bool chip = InputBridge.ThroughBall;
            bool lofted = InputBridge.LoftedPass;
            bool shoot = InputBridge.Shoot;
            bool slide = InputBridge.SlideTackle;
            bool knock = InputBridge.KnockOn;

            bool lowDown = low && !prevLow;
            bool chipDown = chip && !prevChip;
            bool loftedDown = lofted && !prevFinesse;
            bool shootDown = shoot && !prevShoot;
            bool slideDown = slide && !prevSlide;
            bool knockDown = knock && !prevKnock;

            prevLow = low; prevChip = chip; prevFinesse = lofted; prevShoot = shoot; prevSlide = slide; prevKnock = knock;

            if (UserTeam != null && UserTeam.goleiro != null)
                UserTeam.goleiro.externalRushRequest = false;

            if (Human == null || Human.pc == null || Time.timeScale == 0f) { passCharging = false; return; }
            if (Human.expulso && Phase != Fase.DisputaPenaltis) { SetHuman(ClosestTo(Human.time, BallPos, true), false); return; }
            humanTackleCooldown -= Time.deltaTime;

            if (Phase == Fase.DisputaPenaltis)
            {
                passCharging = false;
                Human.pc.jockeyMode = false;
                return;
            }
            if (Phase == Fase.BolaParada)
            {
                passCharging = false;
                Human.pc.jockeyMode = false;
                EnforceHumanSetPieceRules();
                if (Restart != null && Restart.tipo == TipoReinicio.TiroDeMeta && Restart.time == UserTeam && UserTeam.goleiro != null)
                {
                    // Regra 16 IFAB: tiro de meta só pode ser cobrado com os pés
                    HandleUserKeeperDistribution(UserTeam.goleiro, lowDown, chipDown, loftedDown, shootDown, true);
                    return;
                }
                if (Restart != null && Restart.time == UserTeam && Restart.etapa != EtapaReinicio.Pronto &&
                    (lowDown || chipDown || loftedDown || shootDown))
                {
                    FastForwardRestartRetrieval(Restart);
                    return;
                }
                if (Restart != null && Restart.waitingHuman && Restart.taker == Human)
                {
                    bool setPieceAnyKick = (Restart.tipo == TipoReinicio.Lateral || Restart.tipo == TipoReinicio.Escanteio)
                        && (lowDown || chipDown || loftedDown || shootDown);
                    if (setPieceAnyKick || lowDown || chipDown || loftedDown)
                    {
                        ModoPasseHumano pm = (loftedDown || shootDown) ? ModoPasseHumano.AltoCruzamento : (chipDown ? ModoPasseHumano.Profundidade : ModoPasseHumano.Rasteiro);
                        ExecuteRestartHuman(pm);
                    }
                    else if (Human.pc.Busy && (Restart.tipo == TipoReinicio.Falta || Restart.tipo == TipoReinicio.Penalti)) { /* chute em andamento */ }
                }
                return;
            }
            if (Phase != Fase.Jogo) { passCharging = false; Human.pc.jockeyMode = false; return; }

            // Goleiro do time do usuário com a bola nas mãos: usuário escolhe para onde repor (✕/△ = curto/mão, ○/□ = chutão)
            if (KeeperHolding != null && KeeperHolding.time == UserTeam && UserTeam.goleiro != null)
            {
                passCharging = false;
                Human.pc.jockeyMode = false;
                // Reposição normal com as mãos (bola nas mãos durante o jogo) - não é tiro de meta
                HandleUserKeeperDistribution(UserTeam.goleiro, lowDown, chipDown, loftedDown, shootDown, false);
                return;
            }

            if (lowDown) bufLow = Time.time;
            if (chipDown) bufChip = Time.time;
            if (loftedDown) bufFinesse = Time.time;
            if (shootDown) bufShoot = Time.time;

            bool attacking = HumanAttackingContext();
            if (attacking)
            {
                Human.pc.jockeyMode = false;

                // Carregamento de força nos passes eFootball (segurar ✕, △ ou ○ dosa alcance/força; soltar executa)
                if (!passCharging && !Human.pc.Charging && !Human.pc.Busy)
                {
                    if (lowDown)
                    {
                        passCharging = true; passChargeStart = Time.time; chargingPassMode = ModoPasseHumano.Rasteiro;
                    }
                    else if (chipDown)
                    {
                        passCharging = true; passChargeStart = Time.time;
                        chargingPassMode = InputBridge.LoftedThroughBall ? ModoPasseHumano.ProfundidadeAlta : ModoPasseHumano.Profundidade;
                    }
                    else if (loftedDown)
                    {
                        passCharging = true; passChargeStart = Time.time; chargingPassMode = ModoPasseHumano.AltoCruzamento;
                    }
                }

                if (passCharging)
                {
                    if (chargingPassMode == ModoPasseHumano.Profundidade && InputBridge.LoftedThroughBall)
                        chargingPassMode = ModoPasseHumano.ProfundidadeAlta;
                    bool stillHeld = chargingPassMode == ModoPasseHumano.Rasteiro ? low :
                                     (chargingPassMode == ModoPasseHumano.AltoCruzamento ? lofted : chip);
                    float charged = PassCharge01;
                    // Soltou o botão (ou atingiu carga máxima com a posse): executa o passe!
                    if (!stillHeld || charged >= 0.99f)
                    {
                        if (Owner == Human && !Human.pc.Busy)
                        {
                            float pwr = Mathf.Max(0.18f, charged);
                            passCharging = false;
                            bufLow = bufChip = bufFinesse = -9f;
                            HumanExecutePass(chargingPassMode, pwr);
                            return;
                        }
                        if (!stillHeld)
                        {
                            // Ainda sem a bola no pé: mantém no buffer para toque de primeira assim que dominar!
                            passCharging = false;
                        }
                    }
                    return;
                }

                // Passe de primeira (apertado um instante antes de a bola chegar ao pé)
                bool wantLow = Time.time - bufLow < InputBuffer;
                bool wantChip = Time.time - bufChip < InputBuffer;
                bool wantLoft = Time.time - bufFinesse < InputBuffer;
                if (Owner == Human && (wantLow || wantChip || wantLoft))
                {
                    if (Human.pc.Busy) return;
                    ModoPasseHumano mode = ModoPasseHumano.Rasteiro;
                    float latest = bufLow;
                    if (wantChip && bufChip >= latest)
                    {
                        latest = bufChip;
                        mode = InputBridge.LoftedThroughBall ? ModoPasseHumano.ProfundidadeAlta : ModoPasseHumano.Profundidade;
                    }
                    if (wantLoft && bufFinesse >= latest)
                        mode = ModoPasseHumano.AltoCruzamento;
                    bufLow = bufChip = bufFinesse = -9f;
                    HumanExecutePass(mode, 0.42f);
                    return;
                }

                // Finalização de primeira (□, R1+□ colocado ou L1+□ cavadinha)
                bool wantShoot = Time.time - bufShoot < InputBuffer;
                if (wantShoot && !Human.pc.Charging && !Human.pc.Busy && CanHumanShoot(Human))
                {
                    bufShoot = -9f;
                    TipoChute st = InputBridge.KnockOn ? TipoChute.Cavadinha : (InputBridge.Skill ? TipoChute.Colocado : TipoChute.Forte);
                    float zAim = HumanQuickShotZ();
                    if (Human.pc.AIShoot(st, st == TipoChute.Colocado ? 0.62f : 0.68f, zAim))
                        NotifyShot(Human);
                }
                return;
            }

            // ============================================================ DEFESA ESTILO EFOOTBALL (SEM A BOLA)
            passCharging = false;

            // △ segurado na defesa: Saída do Goleiro (GK Rush eFootball)
            if (UserTeam != null && UserTeam.goleiro != null && InputBridge.KeeperRush)
                UserTeam.goleiro.externalRushRequest = true;

            // L1 / LB: Trocar Cursor (Trocar Jogador)
            if (knockDown) { SwitchToBest(true); return; }

            // L2 / LT (ou R1): Cercar (Match-up — postura baixa acompanhando cortes e fechando linhas de passe)
            bool holdingMatchUp = InputBridge.MatchUp;
            Human.pc.jockeyMode = holdingMatchUp;
            if (holdingMatchUp && humanTackleCooldown <= 0f && Owner != null && Owner.time != Human.time &&
                Vector3.Distance(Human.Pos, BallPos) < 1.38f)
            {
                TryTackle(Human, false);
                humanTackleCooldown = 0.55f;
            }

            // ✕ / A segurado: Pressão (aproxima automaticamente do portador quando o analógico está solto e dá o bote no alcance!)
            if (InputBridge.Pressure && !Human.pc.Busy)
            {
                Vector3 targetBall = Owner != null && Owner.time != Human.time ? Owner.pc.ControlPoint : BallPos;
                Vector3 toB = Flat(targetBall - Human.Pos);
                float dB = toB.magnitude;
                if (InputBridge.Move.sqrMagnitude < 0.12f && dB > 0.65f && dB < 18f)
                {
                    // Condução assistida de pressão estilo eFootball quando o usuário segura ✕ sem empurrar o analógico para outro lado
                    InputBridge.VirtualMove = Vector2.zero;
                    Vector3 dirN = toB / dB;
                    Human.transform.rotation = Quaternion.RotateTowards(Human.transform.rotation, Quaternion.LookRotation(dirN), 480f * Time.deltaTime);
                    // Aproximação controlada sem teleporte
                    Vector3 step = Human.Pos + dirN * (Human.pc.jogSpeed * Human.pc.speedScale * 0.88f * Time.deltaTime);
                    step.y = 0f;
                    Human.transform.position = step;
                }
                if (humanTackleCooldown <= 0f && dB < 1.55f && (Owner == null || Owner.time != Human.time))
                {
                    TryTackle(Human, false);
                    humanTackleCooldown = 0.48f;
                }
            }

            // □ / X: Bote em pé / Jogo de corpo (Standing Tackle / Shoulder Charge)
            // Em defesa: pode dar bote se NÃO estiver em contexto de ataque (não tem posse, bola não está vindo pro pé)
            bool inAttackContext = HumanAttackingContext();
            if (shootDown && humanTackleCooldown <= 0f && !inAttackContext)
            {
                if ((Owner != null && Owner.time != Human.time && Vector3.Distance(Human.Pos, Owner.Pos) < 2.8f) ||
                    (Owner == null && Vector3.Distance(Human.Pos, BallPos) < 2.2f))
                {
                    TryTackle(Human, false);
                    humanTackleCooldown = 0.45f;
                }
            }
            // ○ / B: Carrinho (Sliding Tackle)
            // Em defesa: carrinho se não estiver em contexto de ataque E bola ao alcance (5.4m)
            else if (slideDown && !inAttackContext)
            {
                if (Vector3.Distance(Human.Pos, BallPos) < 5.4f)
                    TryTackle(Human, true);
            }
        }

        /// <summary>Impede que o jogador controlado pelo usuário invada o círculo central na saída de bola ou a distância regulamentar nas bolas paradas.</summary>
        void EnforceHumanSetPieceRules()
        {
            var r = Restart;
            var h = Human;
            if (r == null || h == null || h.pc == null || r.taker == h) return;
            Vector3 p = h.Pos;
            bool changed = false;
            if (r.tipo == TipoReinicio.Saida)
            {
                // Regra 8 IFAB: metade própria e fora do círculo central (9,15 m) até a bola entrar em jogo
                if (h.time.Fwd(p) > -0.6f) { p.x = -0.6f * h.time.attackDir; changed = true; }
                Vector3 flatP = new Vector3(p.x, 0f, p.z);
                if (flatP.magnitude < 9.35f)
                {
                    Vector3 outDir = flatP.sqrMagnitude > 0.04f ? flatP.normalized : -h.time.Forward;
                    if (h.time.Fwd(outDir) > -0.08f) outDir = new Vector3(-0.25f * h.time.attackDir, 0f, Mathf.Sign(p.z == 0f ? 1f : p.z)).normalized;
                    flatP = outDir * 9.35f;
                    p.x = flatP.x; p.z = flatP.z;
                    changed = true;
                }
            }
            else if (r.time != h.time)
            {
                Vector3 spot = Flat(r.spot);
                float minDist = r.tipo == TipoReinicio.Lateral ? 2.2f : (r.tipo == TipoReinicio.BolaAoChao ? 4.15f : 9.15f);
                if (r.tipo == TipoReinicio.TiroDeMeta)
                {
                    if (Mathf.Abs(p.x - r.time.OwnGoal.x) < 17.6f && Mathf.Abs(p.z) < 20.8f)
                    {
                        p.x = (Arena.HalfLength - 17.6f) * Mathf.Sign(r.time.OwnGoal.x);
                        changed = true;
                    }
                }
                else
                {
                    Vector3 diff = Flat(p) - spot;
                    if (diff.magnitude < minDist)
                    {
                        Vector3 away = diff.sqrMagnitude > 0.02f ? diff.normalized : -h.time.Forward;
                        Vector3 fixedP = spot + away * minDist;
                        p.x = Mathf.Clamp(fixedP.x, -Arena.HalfLength + 0.5f, Arena.HalfLength - 0.5f);
                        p.z = Mathf.Clamp(fixedP.z, -Arena.HalfWidth + 0.5f, Arena.HalfWidth - 0.5f);
                        changed = true;
                    }
                }
            }
            if (changed)
            {
                p.y = 0f;
                h.transform.position = p;
            }
        }

        float HumanQuickShotZ()
        {
            Vector2 mv = InputBridge.Move;
            if (mv.sqrMagnitude > 0.06f && mainCamera != null)
            {
                Vector3 f = Flat(mainCamera.transform.forward).normalized, r = Flat(mainCamera.transform.right).normalized;
                Vector3 aimW = f * mv.y + r * mv.x;
                return Mathf.Clamp(aimW.z * 1.35f, -1f, 1f) * (Arena.GoalHalfWidth - 0.45f);
            }
            float gkz = OpponentKeeperZ(Human.time);
            return (gkz >= 0f ? -1f : 1f) * (Arena.GoalHalfWidth - 0.85f);
        }

        void HumanExecutePass(ModoPasseHumano mode, float power01)
        {
            var h = Human;
            if (h == null || h.pc == null) return;
            bool stickMoved = InputBridge.Move.sqrMagnitude > 0.06f;
            Vector3 dir = StickWorldDirection(h.transform.forward);
            bool isThrough = mode == ModoPasseHumano.Profundidade || mode == ModoPasseHumano.ProfundidadeAlta;
            bool isLofted = mode == ModoPasseHumano.ProfundidadeAlta || mode == ModoPasseHumano.AltoCruzamento;

            // Detecta cruzamento na ala ofensiva (○ perto da área/linha de fundo -> cruza na medida para os atacantes na área!)
            bool inCrossZone = mode == ModoPasseHumano.AltoCruzamento &&
                               h.time.Fwd(h.Pos) > 14f &&
                               (Mathf.Abs(h.Pos.z) > 10.5f || h.time.Fwd(h.Pos) > 33f);

            if (inCrossZone)
            {
                Vector3 goal = h.time.TargetGoal;
                MatchPlayer targetStriker = null; float bestHead = -99f;
                foreach (var m in h.time.jogadores)
                {
                    if (m == h || !m.Disponivel) continue;
                    float fwdM = h.time.Fwd(m.Pos);
                    if (fwdM < 18f || Mathf.Abs(m.Pos.z) > 18f) continue;
                    // Força baixa = 1º pau; média = centro da área; alta = 2º pau
                    float idealZ = Mathf.Lerp(Mathf.Sign(h.Pos.z) * 5.5f, -Mathf.Sign(h.Pos.z) * 6.5f, power01);
                    float sc = fwdM * 0.06f - Mathf.Abs(m.Pos.z - idealZ) * 0.14f + m.atr.cabeceio * 0.8f;
                    if (sc > bestHead) { bestHead = sc; targetStriker = m; }
                }
                Vector3 boxSpot = targetStriker != null
                    ? targetStriker.Pos + Flat(targetStriker.Vel) * 0.75f + h.time.Forward * 1.8f
                    : new Vector3(goal.x - h.time.attackDir * Mathf.Lerp(9.5f, 12.5f, power01), 0f, Mathf.Lerp(Mathf.Sign(h.Pos.z) * 4f, -Mathf.Sign(h.Pos.z) * 5f, power01));
                boxSpot.x = Mathf.Clamp(boxSpot.x, -Arena.HalfLength + 2.5f, Arena.HalfLength - 2.5f);
                boxSpot.z = Mathf.Clamp(boxSpot.z, -16f, 16f);
                float crossErr = (1f - h.atr.passe) * 0.34f + Pressure(h) * 0.16f;
                if (h.pc.Pass(boxSpot, true, crossErr, power01, true))
                    NotifyPass(h, targetStriker, boxSpot);
                return;
            }

            float minDist = 2.4f;
            float maxDist = isLofted ? 64f : (isThrough ? 48f : 44f);
            float preferredDist = Mathf.Lerp(isLofted ? 16f : 9f, isLofted ? 46f : 30f, power01);
            float offsideX = OffsideLine(h.time);
            // Cone assistido inteligente estilo eFootball: se o analógico está solto, considera companheiros em arco amplo à frente
            float minCos = stickMoved ? (isThrough ? 0.18f : 0.22f) : -0.15f;

            MatchPlayer best = null; float bestScore = -99f;
            foreach (var m in h.time.jogadores)
            {
                if (m == h || !m.Disponivel) continue;
                Vector3 to = Flat(m.Pos - h.Pos);
                float d = to.magnitude;
                if (d < minDist || d > maxDist) continue;
                float cos = Vector3.Dot(to / d, dir);
                if (cos < minCos) continue;

                float distFit = 1f - Mathf.Clamp01(Mathf.Abs(d - preferredDist) / 26f);
                float open = Mathf.Clamp01((NearestOpponentDistance(h.time, m.Pos) - 1.4f) / 6.5f);
                float laneRisk = LaneRisk(h.time, Flat(h.Pos), Flat(m.Pos), isLofted);
                float score = cos * (stickMoved ? 2.65f : 1.55f) + distFit * 0.95f + open * 0.42f - laneRisk * 0.55f;
                if (isThrough)
                {
                    // Favorece companheiro infiltrando em velocidade sem estar impedido
                    float fwdVel = Vector3.Dot(Flat(m.Vel), h.time.Forward);
                    score += Mathf.Max(0f, fwdVel) * 0.14f + (h.time.Fwd(m.Pos) > h.time.Fwd(h.Pos) ? 0.42f : 0f);
                    if (h.time.Fwd(m.Pos) > offsideX + 0.3f && h.time.Fwd(m.Pos) > 0f) score -= 1.5f;
                }
                if (score > bestScore) { bestScore = score; best = m; }
            }

            // Fallback assistido: se não achou no cone estreito, busca o companheiro mais próximo e livre na direção geral
            if (best == null)
            {
                float bestFb = -99f;
                foreach (var m in h.time.jogadores)
                {
                    if (m == h || !m.Disponivel) continue;
                    Vector3 to = Flat(m.Pos - h.Pos);
                    float d = to.magnitude;
                    if (d < 2.2f || d > 38f) continue;
                    float cos = Vector3.Dot(to / d, dir);
                    if (cos < -0.25f) continue;
                    float sc = cos * 1.8f - d / 32f + Mathf.Clamp01((NearestOpponentDistance(h.time, m.Pos) - 1.5f) / 6f) * 0.4f;
                    if (sc > bestFb) { bestFb = sc; best = m; }
                }
            }

            Vector3 target;
            if (best != null)
            {
                float d = Vector3.Distance(h.Pos, best.Pos);
                if (isThrough)
                {
                    // Passe em profundidade: coloca a bola no espaço aberto à frente da corrida do companheiro
                    float spaceLead = Mathf.Lerp(3.8f, 8.8f, power01);
                    Vector3 runDir = Flat(best.Vel).magnitude > 1.8f
                        ? Vector3.Lerp(h.time.Forward, Flat(best.Vel).normalized, 0.55f).normalized
                        : h.time.Forward;
                    target = best.Pos + Flat(best.Vel) * Mathf.Clamp(d / 18f, 0.30f, 1.15f) + runDir * spaceLead;
                    // Evita lançar nas mãos do goleiro adversário se estiver muito perto da linha de fundo
                    var oppGk = OpponentOf(h.time).goleiro;
                    if (oppGk != null && Vector3.Distance(target, oppGk.transform.position) < 6.5f)
                        target = Vector3.Lerp(best.Pos, target, 0.48f);
                    best.runTarget = target;
                    best.runUntil = Time.time + 2.5f;
                }
                else
                {
                    float lead = isLofted ? Mathf.Clamp(d / 19f, 0.35f, 1.30f) : Mathf.Clamp(d / 19f, 0.12f, 0.80f);
                    target = best.Pos + Flat(best.Vel) * lead;
                }
            }
            else
            {
                target = h.Pos + dir * Mathf.Lerp(isLofted ? 20f : 11f, isLofted ? 42f : 24f, power01);
            }

            target.x = Mathf.Clamp(target.x, -Arena.HalfLength + 1.2f, Arena.HalfLength - 1.2f);
            target.z = Mathf.Clamp(target.z, -Arena.HalfWidth + 1.2f, Arena.HalfWidth - 1.2f);
            float err = (1f - h.atr.passe) * 0.32f + Pressure(h) * 0.16f;
            if (h.pc.Pass(target, isLofted, err, power01, false))
                NotifyPass(h, best, target);
        }

        /// <summary>Próximo companheiro que receberá o controle ao apertar Trocar (leva em conta a bola prevista e o analógico).</summary>
        public MatchPlayer NextSwitchCandidate(bool useStickDirection)
        {
            var team = UserTeam;
            if (team == null) return null;
            MatchPlayer best = null; float bt = float.MaxValue;
            Vector3 b = PredictBall(0.32f);
            Vector3 stickDir = Vector3.zero;
            if (useStickDirection && Human != null && mainCamera != null)
            {
                Vector2 mv = InputBridge.Move;
                if (mv.sqrMagnitude > 0.2f)
                {
                    Vector3 f = Flat(mainCamera.transform.forward).normalized, r = Flat(mainCamera.transform.right).normalized;
                    stickDir = (f * mv.y + r * mv.x).normalized;
                }
            }
            foreach (var m in team.jogadores)
            {
                if (!m.Disponivel || m == Human) continue;
                float spd = m.pc != null ? Mathf.Max(5f, m.pc.sprintSpeed * m.pc.speedScale) : 8f;
                float t = Vector3.Distance(m.Pos, b) / spd;
                // favorece defensor posicionado entre a bola e o próprio gol
                if (team.Fwd(m.Pos) < team.Fwd(b) + 1.5f) t -= 0.18f;
                if (stickDir.sqrMagnitude > 0.1f && Human != null)
                {
                    Vector3 fromH = Flat(m.Pos - Human.Pos);
                    if (fromH.sqrMagnitude > 1f)
                    {
                        float align = Vector3.Dot(fromH.normalized, stickDir);
                        if (align > 0.45f) t -= align * 0.85f;
                    }
                }
                else if (useStickDirection && Human != null && Vector3.Dot(Flat(m.Pos - Human.Pos), Flat(b - Human.Pos)) < 0f)
                {
                    t += 0.5f;
                }
                if (t < bt) { bt = t; best = m; }
            }
            return best;
        }

        void SwitchToBest(bool manual)
        {
            var best = NextSwitchCandidate(manual);
            if (best != null) SetHuman(best, false);
        }

        void UpdateAutoSwitch()
        {
            if (UserTeam == null) return;
            if (Human == null || Human.expulso) { SetHuman(ClosestTo(UserTeam, BallPos, true), false); return; }
            // CRÍTICO: qualquer jogador de linha do time do usuário com a posse recebe o controle imediatamente (nunca vira bot!)
            if (Owner != null && Owner.time == UserTeam && !Owner.IsKeeper && (Owner != Human || Owner.pc.aiControlled || !Owner.pc.InputEnabled))
            {
                SetHuman(Owner, false);
                return;
            }
            // Se um passe do próprio time está a caminho de um companheiro livre, aproxima/troca caso o receptor já esteja dominando
            if (LastPassFrom != null && LastPassFrom.time == UserTeam && LastPassTo != null && LastPassTo.Disponivel && LastPassTo != Human && !LastPassTo.IsKeeper)
            {
                if (Vector3.Distance(LastPassTo.Pos, BallPos) < 2.8f)
                {
                    SetHuman(LastPassTo, false);
                    return;
                }
            }
            if (Time.time - lastSwitch < 1.15f || HumanAttackingContext()) return;
            if (Human.pc != null && (Human.pc.Busy || Human.pc.Charging)) return;
            Vector3 pb = PredictBall(0.3f);
            float th = Vector3.Distance(Human.Pos, pb);
            var near = ClosestTo(UserTeam, pb, true);
            if (near != null && near != Human)
            {
                float tn = Vector3.Distance(near.Pos, pb);
                if (th > tn * 1.7f + 5.0f) SetHuman(near, false);
            }
        }

        // ============================================================ ciclo

        void Update()
        {
            if (!Active) return;
            if (Time.timeScale == 0f) return;
            float dt = Time.deltaTime;
            phaseTime += dt;

            if (InputBridge.MenuPressed && Phase != Fase.Fim) { if (OnPauseRequested != null) OnPauseRequested(); return; }
            if (InputBridge.CameraPressed && Phase != Fase.DisputaPenaltis) CycleCamera();

            // câmera: em lateral / escanteio / tiro de meta / falta afasta e levanta para enquadrar a cobrança inteira
            if (cameraRig != null)
            {
                bool sp = Phase == Fase.BolaParada && Restart != null &&
                          (Restart.tipo == TipoReinicio.Lateral || Restart.tipo == TipoReinicio.Escanteio ||
                           Restart.tipo == TipoReinicio.TiroDeMeta || Restart.tipo == TipoReinicio.Falta);
                cameraRig.setPieceActive = sp;
                if (sp)
                {
                    cameraRig.setPieceFocus = Restart.spot;
                    cameraRig.setPieceStrength = Restart.tipo == TipoReinicio.Lateral ? 1f :
                                                 (Restart.tipo == TipoReinicio.Falta ? 0.55f : 0.8f);
                }
            }

            BallWatchdog(dt);

            // CRÍTICO: Atualiza a troca automática ANTES do Tick da IA para que nenhum companheiro recém-acionado execute passe de bot!
            if (Phase == Fase.Jogo) UpdateAutoSwitch();
            UpdateHumanInput();

            if (Phase != Fase.DisputaPenaltis)
            {
                UpdateTacticalCaches(dt);
                foreach (var m in all) m.Tick(this, dt);
                foreach (var r in referees) if (r != null) r.Tick(dt);
            }

            UpdateSlips(dt);

            switch (Phase)
            {
                case Fase.Jogo:
                    Clock += dt;
                    TrackPossessionTime(dt);
                    UpdateIFABRules(dt);
                    UpdateAdaptiveAI(dt);
                    if (Phase == Fase.Jogo) CheckBallOut();
                    if (Phase == Fase.Jogo) CheckClock();
                    break;
                case Fase.BolaParada:
                    Clock += dt * 0.35f;
                    UpdateRestart();
                    break;
                case Fase.Comemoracao:
                    if (phaseTime > 5.5f) { cameraRig.mode = savedCam; StartKickoff(concededTeam); }
                    break;
                case Fase.Parado:
                    if (resumeAt > 0f && Time.time >= resumeAt) { resumeAt = -1f; var a = afterPause; afterPause = null; if (a != null) a(); }
                    break;
                case Fase.Intervalo:
                    if (phaseTime > 4.5f || (phaseTime > 1.5f && InputBridge.ConfirmPressed)) StartSecondHalf();
                    break;
                case Fase.DisputaPenaltis:
                    UpdatePenaltyShootout(dt);
                    break;
            }
        }

        float orphanedHoldTimer;

        /// <summary>Garante que a bola nunca desapareça da partida (recupera estados presos em Hold, fora do complexo ou coordenadas inválidas).</summary>
        void BallWatchdog(float dt)
        {
            if (ball == null) return;
            Vector3 bp = ball.transform.position;
            bool badPos = float.IsNaN(bp.x) || float.IsNaN(bp.y) || float.IsNaN(bp.z) ||
                          float.IsInfinity(bp.x) || float.IsInfinity(bp.y) || float.IsInfinity(bp.z) ||
                          bp.y < -0.5f || bp.y > 52f ||
                          Mathf.Abs(bp.x) > Arena.FenceX + 3f || Mathf.Abs(bp.z) > Arena.FenceZ + 3f;
            if (badPos)
            {
                Vector3 safe = (Phase == Fase.BolaParada && Restart != null)
                    ? Restart.spot
                    : new Vector3(Mathf.Clamp(float.IsNaN(bp.x) ? 0f : bp.x, -Arena.HalfLength + 2f, Arena.HalfLength - 2f),
                                  Arena.BallRadius,
                                  Mathf.Clamp(float.IsNaN(bp.z) ? 0f : bp.z, -Arena.HalfWidth + 2f, Arena.HalfWidth - 2f));
                ball.PlaceAt(safe);
                orphanedHoldTimer = 0f;
                return;
            }

            if (ball.IsHeld)
            {
                bool validLateralHold = Phase == Fase.BolaParada && Restart != null && Restart.tipo == TipoReinicio.Lateral;
                bool validKeeperHold = Times != null &&
                                       ((Times[0].goleiro != null && Times[0].goleiro.HoldingBall) ||
                                        (Times[1].goleiro != null && Times[1].goleiro.HoldingBall));
                if (!validLateralHold && !validKeeperHold)
                {
                    orphanedHoldTimer += dt;
                    if (orphanedHoldTimer > 0.25f)
                    {
                        ball.Release();
                        ball.PlaceAt(new Vector3(Mathf.Clamp(bp.x, -Arena.HalfLength + 1f, Arena.HalfLength - 1f), Arena.BallRadius, Mathf.Clamp(bp.z, -Arena.HalfWidth + 1f, Arena.HalfWidth - 1f)));
                        orphanedHoldTimer = 0f;
                    }
                }
                else orphanedHoldTimer = 0f;
            }
            else orphanedHoldTimer = 0f;
        }

        void FixedUpdate()
        {
            if (!Active || ball == null) return;
            DetectKicksAndKeeper();
            if (Phase == Fase.Jogo) ArbitratePossession();
            UpdateAuthorities();
        }

        void CycleCamera()
        {
            cameraRig.Cycle();
            int i = Array.IndexOf(CameraRig.ModosPartida, cameraRig.mode);
            if (i >= 0) GameSettings.CameraPartida = i;
        }

        public void CycleCameraFromMenu() { CycleCamera(); }

        // ============================================================ posse de bola

        void DetectKicksAndKeeper()
        {
            // chute/passe: a bola sai do pé de quem tinha a posse
            if (ball.LastKickTime > seenKick + 1e-4f)
            {
                seenKick = ball.LastKickTime;
                if (Phase == Fase.DisputaPenaltis)
                {
                    if (shootoutWaitingHuman && penKicker != null)
                    {
                        shootoutWaitingHuman = false;
                        shootoutShotActive = true;
                        penStepTimer = 0f;
                    }
                    return;
                }
                MatchPlayer kicker = Owner;
                if (kicker == null) kicker = NearestToBall(1.6f, null);
                bool fromRestart = Phase == Fase.BolaParada && Restart != null && (Restart.executing || Restart.waitingHuman || Restart.tipo == TipoReinicio.TiroDeMeta);
                if (fromRestart && Restart.taker != null) kicker = Restart.taker;
                if (kicker != null)
                {
                    // Se outro atleta tocou na bola, zera a restrição de dois toques e valida o 2º toque do tiro livre indireto
                    if (restartNoSecondTouchPlayer != null && restartNoSecondTouchPlayer != kicker)
                        restartNoSecondTouchPlayer = null;
                    if (indirectNeedsSecondTouch && LastToucher != kicker)
                        indirectNeedsSecondTouch = false;

                    LastToucher = kicker;
                    LastPossession = kicker.time;

                    // Regra 12 (Recuo deliberado com o pé): impede o próprio goleiro de pegar com as mãos
                    if (!kicker.IsKeeper && kicker.time != null)
                    {
                        bool passTowardOwnHalf = kicker.time.Fwd(BallVel) < -1.5f || LastPassFrom == kicker;
                        deliberateFootPassTeam = passTowardOwnHalf ? kicker.time : null;
                        if (kicker.time.goleiro != null) kicker.time.goleiro.forbidHands = passTowardOwnHalf;
                        var opp = OpponentOf(kicker.time);
                        if (opp != null && opp.goleiro != null) opp.goleiro.forbidHands = false;
                    }

                    if (fromRestart && Restart != null)
                    {
                        // Regra 8/13/14/15/16/17: o cobrador não pode tocar uma 2ª vez antes de outro jogador (exceto Bola ao Chão)
                        restartNoSecondTouchPlayer = Restart.tipo != TipoReinicio.BolaAoChao ? kicker : null;
                        if (Restart.indirect)
                        {
                            indirectNeedsSecondTouch = true;
                            indirectKickerTeam = kicker.time;
                        }
                        else
                        {
                            indirectNeedsSecondTouch = false;
                            indirectKickerTeam = null;
                        }
                    }

                    SnapshotOffside(kicker);
                    CountShot(kicker);
                    // Ao sair um passe comandado pelo usuário, transfere imediatamente o cursor para o receptor (estilo eFootball)
                    if (kicker.time == UserTeam && LastPassFrom == kicker && LastPassTo != null && LastPassTo.time == UserTeam && !LastPassTo.IsKeeper)
                        SetHuman(LastPassTo, false);
                }
                Owner = null;
                if (fromRestart) ResumePlay();
            }
            // goleiro: segurou / soltou a bola
            MatchPlayer holder = null;
            if (ball.IsHeld && Times != null)
                foreach (var t in Times)
                    if (t.goleiro != null && t.goleiro.HoldingBall) holder = t.goleiroInfo;
            if (holder != null)
            {
                if (KeeperHolding != holder)
                {
                    restartNoSecondTouchPlayer = null;
                    indirectNeedsSecondTouch = false;
                    // Regra 12 IFAB: se o goleiro segurou recuo deliberado com o pé do próprio companheiro, é tiro livre indireto
                    if (Phase == Fase.Jogo && deliberateFootPassTeam == holder.time)
                    {
                        deliberateFootPassTeam = null;
                        ball.Release();
                        KeeperHolding = null;
                        Whistle(1);
                        Show("RECUO AO GOLEIRO  •  TIRO LIVRE INDIRETO", UiKit.Yellow, 2.2f);
                        AddStoppageTime(0.4f);
                        Vector3 fkSpot = ClampIndirectInBox(holder.Pos, holder.time);
                        StartRestart(TipoReinicio.Falta, OpponentOf(holder.time), fkSpot, true, 1.5f);
                        return;
                    }
                    KeeperHolding = holder;
                    LastToucher = holder;
                    LastPossession = holder.time;
                    Owner = null;
                    ClearOffside();
                }
                keeperWasHolding = true;
                keeperReleaser = holder;
            }
            else if (keeperWasHolding)
            {
                keeperWasHolding = false;
                KeeperHolding = null;
                if (keeperReleaser != null)
                {
                    LastToucher = keeperReleaser;
                    LastPossession = keeperReleaser.time;
                    deliberateFootPassTeam = null;
                    if (Phase == Fase.Jogo) SnapshotOffside(keeperReleaser);
                }
            }
        }

        void ArbitratePossession()
        {
            if (ball.IsHeld) { Owner = null; return; }
            Vector3 b = BallPos;
            if (Owner != null)
            {
                Vector3 cp = Owner.pc.ControlPoint;
                bool keep = Owner.Disponivel && !Owner.pc.Sliding && Flat(b - cp).magnitude < 1.95f && b.y < 1.25f;
                if (!keep) { Owner = null; }
                else return;
            }
            if (Time.time - ball.LastKickTime < 0.14f) return;

            // quem alcança a bola (pé ou peito); disputa quando os dois times chegam juntos
            MatchPlayer best = null, rival = null;
            float bestD = 99f, rivalD = 99f;
            float maxY = 1.45f;
            if (b.y > maxY) { CheckHeaders(b); return; }
            Vector3 bv = BallVel;
            foreach (var m in all)
            {
                if (m.pc == null || !m.Disponivel || m.pc.Sliding) continue;
                if (m == restartNoSecondTouchPlayer && Time.time - ball.LastKickTime < 0.55f) continue;
                float cd;
                if (controlCooldown.TryGetValue(m, out cd) && Time.time < cd) continue;
                Vector3 cp = m.pc.ControlPoint;
                float d = Flat(b - cp).magnitude;
                float reach = 0.76f + Mathf.Min(0.32f, m.pc.Velocity.magnitude * 0.03f);
                if (d > reach && Flat(b - m.Pos).magnitude > 0.88f) continue;
                if (best == null || d < bestD)
                {
                    if (best != null && best.time != m.time) { rival = best; rivalD = bestD; }
                    best = m; bestD = d;
                }
                else if (best.time != m.time && d < rivalD) { rival = m; rivalD = d; }
            }
            if (best == null) return;
            if (rival != null && rivalD - bestD < 0.35f)
            {
                // dividida: força, equilíbrio e técnica (com sorte)
                float sb = best.atr.forca * 0.4f + best.atr.equilibrio * 0.25f + best.atr.drible * 0.25f + Random.value * 0.45f;
                float sr = rival.atr.forca * 0.4f + rival.atr.equilibrio * 0.25f + rival.atr.drible * 0.25f + Random.value * 0.45f;
                if (sr > sb) { var tmp = best; best = rival; rival = tmp; }
                if (rival.pc != null && Random.value < 0.35f) rival.pc.Stagger(Flat(rival.Pos - best.Pos).normalized * 1.6f, false);
            }
            // Domínio limpo: apenas bombas à queima-roupa (> 20 m/s) podem espirrar da canela; passes normais são amortecidos pelo PlayerController!
            float rel = Flat(bv - best.Vel).magnitude;
            float wet = weather != null && weather.P != null ? weather.P.wetness : 0f;
            bool friendlyPass = LastPassFrom != null && LastPassFrom.time == best.time;
            float miss = friendlyPass ? 0f : (Mathf.Clamp01((rel - 20f) / 16f) * (1.0f - best.atr.drible * 0.7f) + wet * 0.02f);
            if (Random.value < miss)
            {
                Vector3 dv = Quaternion.Euler(0f, Random.Range(-55f, 55f), 0f) * Flat(bv).normalized * Mathf.Clamp(rel * 0.28f, 1.8f, 5.5f);
                ball.Deflect(dv + Vector3.up * Random.Range(0.15f, 0.75f), Vector3.zero);
                controlCooldown[best] = Time.time + 0.38f;
                if (restartNoSecondTouchPlayer != best) restartNoSecondTouchPlayer = null;
                indirectNeedsSecondTouch = false;
                if (deliberateFootPassTeam != null && best.time != deliberateFootPassTeam) ClearBackPassRestriction();
                LastToucher = best;
                if (offsideTeam != null && best.time != offsideTeam) ClearOffside();
                return;
            }
            // Amortecimento de bola aérea no peito/coxa suave sem conflitar com o domínio orientado do PlayerController
            if (b.y > 0.68f)
            {
                Vector3 vCushion = best.Vel * 0.82f + Flat(bv - best.Vel) * 0.14f + Vector3.down * 1.4f;
                ball.Deflect(vCushion, Vector3.Cross(Vector3.up, vCushion) / Arena.BallRadius * 0.5f);
                if (!best.pc.Busy) best.pc.Play("Dominio", 0.06f);
            }
            GainPossession(best);
        }

        void GainPossession(MatchPlayer p)
        {
            if (restartNoSecondTouchPlayer == p)
            {
                restartNoSecondTouchPlayer = null;
                indirectNeedsSecondTouch = false;
                Whistle(1);
                Show("DOIS TOQUES  •  TIRO LIVRE INDIRETO", UiKit.Yellow, 2.0f);
                AddStoppageTime(0.35f);
                Vector3 fkSpot = InPenaltyArea(p.Pos, p.time) ? ClampIndirectInBox(p.Pos, p.time) : Flat(p.Pos);
                StartRestart(TipoReinicio.Falta, OpponentOf(p.time), fkSpot, true, 1.3f);
                return;
            }
            restartNoSecondTouchPlayer = null;
            indirectNeedsSecondTouch = false;
            if (deliberateFootPassTeam != null && p.time != deliberateFootPassTeam) ClearBackPassRestriction();

            bool newTeam = LastPossession != p.time;
            if (offsideCandidates.Contains(p) && offsideTeam == p.time && Time.time - offsideStamp < 7f)
            {
                CallOffside(p);
                return;
            }
            ClearOffside();
            Owner = p;
            LastToucher = p;
            LastPossession = p.time;
            p.expectingPassUntil = 0f;
            // CRÍTICO: Transfere o controle humano IMEDIATAMENTE no mesmo FixedUpdate ao ganhar a posse!
            // Impede que o próximo Update trate p como IA por 1 quadro e dispare passe automático de bot!
            if (p.time == UserTeam && !p.IsKeeper)
                SetHuman(p, false);
            if (newTeam && LastPassFrom != null && LastPassFrom.time != p.time) { LastPassFrom.passesErrados++; LastPassFrom = null; LastPassTo = null; }
            else if (LastPassFrom != null && LastPassFrom.time == p.time && LastPassFrom != p) { LastPassFrom.passesCertos++; LastPassFrom = null; LastPassTo = null; }
        }

        void CheckHeaders(Vector3 b)
        {
            // só cabeceia com a bola realmente alta e ao alcance (evita pulos sem bola por perto)
            if (Time.time < headerCooldown || b.y > 2.7f || b.y < 1.2f) return;
            MatchPlayer best = null; float bs = -9f;
            foreach (var m in all)
            {
                if (m.pc == null || !m.Disponivel) continue;
                float d = Flat(b - m.Pos).magnitude;
                if (d > 0.8f) continue;
                float jumpReach = 1.85f * m.transform.localScale.y + 0.45f * m.atr.cabeceio;
                if (b.y > jumpReach + 0.3f) continue;
                float s = m.atr.cabeceio * 0.6f + m.atr.forca * 0.3f + Random.value * 0.4f - d;
                if (s > bs) { bs = s; best = m; }
            }
            if (best == null) return;
            headerCooldown = Time.time + 0.5f;
            if (restartNoSecondTouchPlayer == best)
            {
                restartNoSecondTouchPlayer = null;
                indirectNeedsSecondTouch = false;
                Whistle(1);
                Show("DOIS TOQUES  •  TIRO LIVRE INDIRETO", UiKit.Yellow, 2.0f);
                AddStoppageTime(0.35f);
                Vector3 fkSpot = InPenaltyArea(best.Pos, best.time) ? ClampIndirectInBox(best.Pos, best.time) : Flat(best.Pos);
                StartRestart(TipoReinicio.Falta, OpponentOf(best.time), fkSpot, true, 1.3f);
                return;
            }
            restartNoSecondTouchPlayer = null;
            indirectNeedsSecondTouch = false;
            ClearBackPassRestriction();
            if (offsideCandidates.Contains(best) && offsideTeam == best.time && Time.time - offsideStamp < 7f) { CallOffside(best); return; }
            ClearOffside();

            // Se o jogador é do time do usuário, NUNCA cabeceia para longe sozinho como bot!
            // Passa o cursor para ele: se o usuário apertou Chute ou Passe, cabeceia na direção pedida; caso contrário, amortece no peito p/ dominar!
            if (best.time == UserTeam && !best.IsKeeper)
            {
                SetHuman(best, false);
                bool userWantsShot = InputBridge.Shoot || (Time.time - bufShoot < InputBuffer);
                bool userWantsPass = passCharging || InputBridge.Pass || InputBridge.ThroughBall || InputBridge.LoftedPass ||
                                     (Time.time - bufLow < InputBuffer) || (Time.time - bufChip < InputBuffer) || (Time.time - bufFinesse < InputBuffer);
                passCharging = false;
                bufLow = bufChip = bufFinesse = bufShoot = -9f;
                if (userWantsShot || userWantsPass)
                {
                    HumanHeader(best, b, userWantsShot);
                }
                else
                {
                    // Domínio aéreo amortecido para os pés do jogador controlado
                    Vector3 dropDir = StickWorldDirection(best.transform.forward);
                    Vector3 vDrop = best.Vel * 0.65f + dropDir * 1.4f + Vector3.down * 2.2f;
                    best.pc.Play("Dominio", 0.06f);
                    ball.Deflect(vDrop, Vector3.Cross(Vector3.up, dropDir) * 8f);
                    Owner = best;
                    LastToucher = best;
                    LastPossession = best.time;
                }
                return;
            }
            Header(best, b);
        }

        void HumanHeader(MatchPlayer m, Vector3 b, bool shootAtGoal)
        {
            TimeInfo t = m.time;
            Vector3 target;
            float speed;
            if (shootAtGoal)
            {
                Vector3 goal = t.TargetGoal;
                float zAim = HumanQuickShotZ();
                target = new Vector3(goal.x, Random.Range(0.35f, 1.55f), zAim);
                speed = Mathf.Lerp(12.5f, 18.5f, m.atr.cabeceio);
                t.chutes++;
            }
            else
            {
                Vector3 dir = StickWorldDirection(t.Forward);
                var mate = BestInCone(m, dir, 28f);
                target = mate != null ? mate.Pos + Flat(mate.Vel) * 0.5f : Flat(b) + dir * 14f;
                speed = 12.5f;
                if (mate != null) NotifyPass(m, mate, target);
            }
            Vector3 d = target - b;
            float err = (1f - m.atr.cabeceio) * 7f;
            Vector3 hDir = Quaternion.Euler(Random.Range(-err, err) * 0.4f, Random.Range(-err, err), 0f) * d.normalized;
            if (!shootAtGoal) hDir.y = Mathf.Max(hDir.y, 0.25f);
            m.pc.Play("Cabeceio", 0.06f);
            ball.Kick(hDir.normalized * speed, Vector3.zero);
            if (ProceduralAudio.Instance != null) ProceduralAudio.Instance.Kick(b, 0.45f);
            LastToucher = m;
        }

        void Header(MatchPlayer m, Vector3 b)
        {
            Vector3 target;
            float speed;
            TimeInfo t = m.time;
            Vector3 goal = t.TargetGoal;
            float dGoal = Vector3.Distance(Flat(b), goal);
            if (dGoal < 15f && Mathf.Abs(b.z) < 14f)
            {
                // cabeceio para o gol, de cima para baixo
                float z = (Random.value < 0.5f ? -1f : 1f) * Random.Range(0.6f, Arena.GoalHalfWidth - 0.4f);
                target = new Vector3(goal.x, Random.Range(0.3f, 1.6f), z);
                speed = Mathf.Lerp(11f, 17f, m.atr.cabeceio);
                t.chutes++;
            }
            else if (t.Fwd(b) < -25f)
            {
                // afastando de cabeça
                target = Flat(b) + t.Forward * 22f + new Vector3(0f, 0f, Mathf.Sign(b.z == 0f ? 1f : b.z) * 8f);
                speed = 15f;
            }
            else
            {
                var mate = ClosestTo(t, Flat(b) + t.Forward * 10f, false, m);
                target = mate != null ? mate.Pos : Flat(b) + t.Forward * 12f;
                speed = 11f;
            }
            Vector3 d = target - b;
            float err = (1f - m.atr.cabeceio) * 10f;
            Vector3 dir = Quaternion.Euler(Random.Range(-err, err) * 0.5f, Random.Range(-err, err), 0f) * d.normalized;
            if (dGoal >= 15f) dir.y = Mathf.Max(dir.y, 0.35f);
            m.pc.Play("Cabeceio", 0.06f);
            ball.Kick(dir.normalized * speed, Vector3.zero);
            if (ProceduralAudio.Instance != null) ProceduralAudio.Instance.Kick(b, 0.4f);
            LastToucher = m;
        }

        /// <summary>Só o dono da bola, o cobrador ou quem está batendo de primeira em bola solta pode mexer nela.</summary>
        void UpdateAuthorities()
        {
            foreach (var m in all)
            {
                if (m.pc == null) continue;
                bool auth;
                if (Phase == Fase.DisputaPenaltis) auth = m == penKicker && (shootoutShotActive || (shootoutWaitingHuman && m.pc.Busy));
                // na bola parada o cobrador só mexe na bola quando o chute/passe já começou (a bola não "gruda" no pé antes)
                else if (Phase == Fase.BolaParada) auth = Restart != null && Restart.taker == m && (Restart.executing || (Restart.waitingHuman && m.pc.Busy));
                else if (Phase == Fase.Jogo) auth = m == Owner || (Owner == null && KeeperHolding == null && m.pc.Busy && !m.pc.Incapacitated && !m.pc.Sliding);
                else auth = false;
                m.pc.ballAuthority = auth;
                m.pc.deadBallKick = Phase == Fase.BolaParada || Phase == Fase.DisputaPenaltis;
            }
        }

        void TrackPossessionTime(float dt)
        {
            if (LastPossession != null) LastPossession.tempoPosse += dt;
        }

        MatchPlayer LastPassFrom, LastPassTo;

        public void NotifyPass(MatchPlayer from, MatchPlayer to, Vector3 target)
        {
            LastPassFrom = from;
            LastPassTo = to;
            if (from != null && from.time != null && from.time.humano) adaptive.RegistrarPasse(Vector3.Distance(Flat(from.Pos), Flat(target)));
            if (to != null)
            {
                to.expectingPassUntil = Time.time + 2.6f;
                to.expectingPassAt = target;
            }
        }

        /// <summary>A IA avisa que vai finalizar (a contagem acontece quando a bola sai do pé).</summary>
        public void NotifyShot(MatchPlayer from) { }

        /// <summary>Conta como finalização todo chute forte rumo ao gol atacado.</summary>
        void CountShot(MatchPlayer kicker)
        {
            Vector3 v = BallVel;
            Vector3 toGoal = Flat(kicker.time.TargetGoal - BallPos);
            float d = toGoal.magnitude;
            if (d > 38f || v.magnitude < 11f) return;
            if (Vector3.Dot(Flat(v).normalized, toGoal / d) < 0.82f) return;
            kicker.time.chutes++;
            if (kicker.time.humano) adaptive.RegistrarFinalizacao(d);
            shotBy = kicker;
            shotAt = Time.time;
        }

        MatchPlayer shotBy;
        float shotAt;

        void OnKeeperSave(TimeInfo keeperTeam, bool caught)
        {
            if (!Active) return;
            restartNoSecondTouchPlayer = null;
            indirectNeedsSecondTouch = false;
            ClearBackPassRestriction();
            var gkInfo = keeperTeam.goleiroInfo;
            LastToucher = gkInfo;
            if (Phase == Fase.DisputaPenaltis)
            {
                Show(caught ? "DEFENDEU!" : "ESPALMOU!", new Color(0.6f, 0.9f, 1f), 1.5f);
                if (ProceduralAudio.Instance != null) ProceduralAudio.Instance.CrowdReaction(0.85f);
                return;
            }
            if (shotBy != null && shotBy.time != keeperTeam && Time.time - shotAt < 4f)
            {
                shotBy.time.chutesNoGol++;
                shotBy = null;
                Show(caught ? "DEFESAÇA!" : "ESPALMOU!", new Color(0.6f, 0.9f, 1f), 1.4f);
                if (ProceduralAudio.Instance != null) ProceduralAudio.Instance.CrowdReaction(0.6f);
            }
            // Pela Regra 11, rebote/espalmada do goleiro NÃO habilita atacante que já estava impedido no chute; só o encaixe zera
            if (caught) ClearOffside();
        }

        // ============================================================ impedimento

        void SnapshotOffside(MatchPlayer kicker)
        {
            offsideCandidates.Clear();
            offsideTeam = null;
            if (restartKickExempt) { restartKickExempt = false; return; } // lateral, escanteio e tiro de meta não têm impedimento
            var t = kicker.time;
            float line = OffsideLineStrict(t);
            float ballF = t.Fwd(BallPos);
            foreach (var m in t.jogadores)
            {
                if (m == kicker || !m.Disponivel) continue;
                float f = t.Fwd(m.Pos);
                if (f > 0.3f && f > line + 0.25f && f > ballF + 0.1f) offsideCandidates.Add(m);
            }
            if (offsideCandidates.Count > 0) { offsideTeam = t; offsideStamp = Time.time; }
        }

        void ClearOffside() { offsideCandidates.Clear(); offsideTeam = null; }

        void CallOffside(MatchPlayer p)
        {
            ClearOffside();
            p.time.impedimentos++;
            AddStoppageTime(0.35f);
            // o assistente da metade onde aconteceu levanta a bandeira
            RefereeAgent ar = null;
            foreach (var r in referees) if (r != null && r.papel == RefereeAgent.Papel.Assistente && Mathf.Sign(r.half) == Mathf.Sign(p.Pos.x)) ar = r;
            if (ar != null) ar.RaiseFlag(2f);
            if (MainReferee != null) MainReferee.Whistle(1);
            Show("IMPEDIMENTO  •  " + p.Rotulo, UiKit.Yellow, 2f);
            StartRestart(TipoReinicio.Falta, OpponentOf(p.time), Flat(p.Pos), true, 1.2f);
        }

        // ============================================================ bola fora, gol e tempo

        void CheckBallOut()
        {
            if (ball.IsHeld) return;
            Vector3 b = BallPos;
            float R = Arena.BallRadius;
            if (Mathf.Abs(b.x) > Arena.HalfLength + R)
            {
                float s = Mathf.Sign(b.x);
                bool between = Mathf.Abs(b.z) < Arena.GoalHalfWidth - R * 0.5f && b.y < Arena.GoalHeight - R * 0.3f;
                TimeInfo attacking = Times[0].attackDir == s ? Times[0] : Times[1];
                TimeInfo defending = OpponentOf(attacking);
                if (between)
                {
                    // Regra 13 IFAB: tiro livre indireto que entra direto no gol sem 2º toque não vale gol
                    if (indirectNeedsSecondTouch)
                    {
                        indirectNeedsSecondTouch = false;
                        Whistle(1);
                        if (indirectKickerTeam == attacking)
                        {
                            Show("TIRO LIVRE INDIRETO (sem 2º toque)  •  TIRO DE META", UiKit.Yellow, 2.2f);
                            StartRestart(TipoReinicio.TiroDeMeta, defending, defending.OwnGoal + defending.Forward * 5.5f, false, 1.4f);
                        }
                        else
                        {
                            attacking.escanteios++;
                            Vector3 corner = new Vector3(s * (Arena.HalfLength - 0.4f), 0f, Mathf.Sign(b.z == 0f ? 1f : b.z) * (Arena.HalfWidth - 0.4f));
                            Show("TIRO LIVRE INDIRETO  •  ESCANTEIO", UiKit.Yellow, 2.2f);
                            StartRestart(TipoReinicio.Escanteio, attacking, corner, false, 1.6f);
                        }
                        return;
                    }
                    Goal(attacking);
                    return;
                }
                indirectNeedsSecondTouch = false;
                if (LastToucher != null && LastToucher.time == defending)
                {
                    attacking.escanteios++;
                    Vector3 corner = new Vector3(s * (Arena.HalfLength - 0.4f), 0f, Mathf.Sign(b.z == 0f ? 1f : b.z) * (Arena.HalfWidth - 0.4f));
                    Whistle(1);
                    Show("ESCANTEIO", Color.white, 1.4f);
                    StartRestart(TipoReinicio.Escanteio, attacking, corner, false, 1.6f);
                }
                else
                {
                    Whistle(1);
                    Show("TIRO DE META", Color.white, 1.4f);
                    StartRestart(TipoReinicio.TiroDeMeta, defending, defending.OwnGoal + defending.Forward * 5.5f, false, 1.2f);
                }
                return;
            }
            if (Mathf.Abs(b.z) > Arena.HalfWidth + R)
            {
                if (Time.time < throwInGraceUntil && ball != null && b.z * ball.Velocity.z < 0f) return;
                indirectNeedsSecondTouch = false;
                TimeInfo to = LastToucher != null ? OpponentOf(LastToucher.time) : Times[0];
                Vector3 spot = new Vector3(Mathf.Clamp(b.x, -Arena.HalfLength + 1f, Arena.HalfLength - 1f), 0f, Mathf.Sign(b.z) * (Arena.HalfWidth + 0.2f));
                foreach (var r in referees)
                    if (r != null && r.papel == RefereeAgent.Papel.Assistente && Mathf.Sign(r.SideZ) == Mathf.Sign(b.z)) r.RaiseFlag(1.2f);
                Show("LATERAL", Color.white, 1.2f);
                StartRestart(TipoReinicio.Lateral, to, spot, false, 1.4f);
            }
        }

        bool scorerOwnGoal;
        TimeInfo concededTeam;
        CameraRig.Modo savedCam;

        void Goal(TimeInfo scoringTeam)
        {
            if (TryVarDisallowGoal(scoringTeam)) return;
            advUntil = -1f;
            FlushPendingAdvantageCard(false);
            restartNoSecondTouchPlayer = null;
            indirectNeedsSecondTouch = false;
            ClearBackPassRestriction();
            AddStoppageTime(1.0f);
            scoringTeam.gols++;
            concededTeam = OpponentOf(scoringTeam);
            Scorer = LastToucher;
            scorerOwnGoal = Scorer != null && Scorer.time != scoringTeam;
            if (Scorer != null && !scorerOwnGoal) Scorer.gols++;
            if (shotBy != null && shotBy.time == scoringTeam) { scoringTeam.chutesNoGol++; shotBy = null; }
            Phase = Fase.Comemoracao;
            phaseTime = 0f;
            Owner = null;
            ClearOffside();
            Whistle(1);
            if (ProceduralAudio.Instance != null) ProceduralAudio.Instance.CrowdReaction(1f);
            if (ParticleEffectsManager.Instance != null && ball != null) ParticleEffectsManager.Instance.PlayGoalCelebration(ball.transform.position);
            GameSettings.Vibrar();
            string who = Scorer != null ? (scorerOwnGoal ? Scorer.Rotulo + " (contra)" : Scorer.Rotulo) : scoringTeam.sigla;
            Show("GOOOL!  " + who, scoringTeam.cor, 4.5f);
            if (Scorer != null && !scorerOwnGoal && Scorer.pc != null)
            {
                float zs = Mathf.Sign(Scorer.Pos.z == 0f ? 1f : Scorer.Pos.z);
                CelebrationSpot = new Vector3(scoringTeam.attackDir * (Arena.HalfLength - 4f), 0f, zs * (Arena.HalfWidth - 5f));
                StartCoroutine(CelebrationDance(Scorer));
                savedCam = cameraRig.mode;
                cameraRig.player = Scorer.transform;
                cameraRig.mode = CameraRig.Modo.Comemoracao;
            }
            else
            {
                savedCam = cameraRig.mode;
                CelebrationSpot = Flat(BallPos);
            }
            if (concededTeam.goleiro != null) concededTeam.goleiro.PlayGesture("GK_Frustracao");
        }

        System.Collections.IEnumerator CelebrationDance(MatchPlayer p)
        {
            // corre para a torcida e depois comemora (dança ou "sim" com o punho)
            yield return new WaitForSeconds(1.7f);
            if (p == null || p.pc == null || Phase != Fase.Comemoracao) yield break;
            p.celebrating = true;
            p.pc.Play(p.men.criatividade > 0.5f ? "Comemorar" : "ComemorarSim", 0.3f);
            yield return new WaitForSeconds(2.6f);
            if (p != null) p.celebrating = false;
            if (p != null && p.pc != null && Phase == Fase.Comemoracao) p.pc.Play("Locomocao", 0.4f);
        }

        void CheckClock()
        {
            if (Clock < HalfSeconds) return;
            if (!addedAnnounced)
            {
                addedAnnounced = true;
                int mins = Mathf.Clamp(Mathf.Max(1, AddedMinutes), 1, 7);
                addedSeconds = mins * (HalfSeconds / 45f);
                Show("+" + mins + " MIN DE ACRÉSCIMO", UiKit.Yellow, 2.2f);
            }
            if (Clock < HalfSeconds + addedSeconds) return;
            // Regra 7: não encerra com bola em trajetória de chute a gol ou ataque agudo na grande área
            bool shotFlying = Time.time - shotAt < 2.2f && BallVel.magnitude > 6f;
            if ((shotFlying || (Owner != null && Owner.time.Fwd(Owner.Pos) > 34f)) && Clock < HalfSeconds + addedSeconds + 5.5f) return;
            FlushPendingAdvantageCard(false);
            if (Half == 1)
            {
                Phase = Fase.Intervalo;
                phaseTime = 0f;
                Whistle(2);
                Show("INTERVALO  •  " + Times[0].sigla + " " + Times[0].gols + " x " + Times[1].gols + " " + Times[1].sigla, Color.white, 4f);
            }
            else
            {
                Phase = Fase.Fim;
                phaseTime = 0f;
                Whistle(3);
                if (ProceduralAudio.Instance != null) ProceduralAudio.Instance.CrowdReaction(0.8f);
                Show("FIM DE JOGO", Color.white, 3f);
                foreach (var m in all) if (m.pc != null) { m.pc.aiMoveWorld = Vector3.zero; m.pc.InputEnabled = false; m.pc.aiControlled = true; }
            }
        }

        void StartSecondHalf()
        {
            kickoffTeleport = true;
            Half = 2;
            Clock = 0f;
            addedSeconds = 0f;
            addedAnnounced = false;
            // troca de lado
            foreach (var t in Times)
            {
                t.attackDir = -t.attackDir;
                foreach (var m in t.jogadores) if (m.pc != null) m.pc.attackDir = t.attackDir;
                if (t.goleiro != null) t.goleiro.side = -t.attackDir;
            }
            // Regra 3 IFAB: substituições no intervalo não gastam uma das 3 janelas de substituição
            foreach (var t in Times)
            {
                if (!t.humano) TryAISubstitutions(t, true);
            }
            if (Human != null) cameraRig.attackDir = Human.time.attackDir;
            Show("2º TEMPO", Color.white, 1.8f);
            StartKickoff(Times[1 - kickoffTeamFirstHalf]);
        }

        // ============================================================ reinícios

        void StartKickoff(TimeInfo team)
        {
            Scorer = null;
            StartRestart(TipoReinicio.Saida, team, Vector3.zero, false, 2.2f);
            foreach (var t in Times)
            {
                if (t.goleiro != null) t.goleiro.ResetTo(t.OwnGoal + t.Forward * 1.2f);
                // Regra 8 IFAB: reposiciona todos os jogadores no próprio campo e fora do círculo central (9,15 m) na saída de bola!
                foreach (var m in t.jogadores)
                {
                    if (m.pc == null || !m.Disponivel) continue;
                    Vector3 p = RestartSpot(m);
                    bool isTaker = Restart != null && m == Restart.taker;
                    bool illegalKickoffPos = !isTaker && (t.Fwd(m.Pos) > -0.5f || Flat(m.Pos).magnitude < 9.3f);
                    if ((kickoffTeleport || isTaker || illegalKickoffPos || Vector3.Distance(m.Pos, p) > 16f) && Phase == Fase.BolaParada)
                        m.pc.Teleport(p, isTaker ? p - t.Forward : BallPos);
                }
            }
            if (Restart != null && Restart.taker != null)
            {
                Restart.takerArrived = true;
                PinKickoffTaker(Restart, Restart.taker);
            }
            kickoffTeleport = false;
            cameraRig.player = Human != null ? Human.transform : null;
        }
        bool kickoffTeleport = true;

        Vector3 ClampLooseBallOutPos(Vector3 raw)
        {
            Vector3 p = raw;
            // Mantém fora da estrutura metálica das traves/redes para o cobrador alcançar sem obstáculo
            if (Mathf.Abs(p.z) < Arena.GoalHalfWidth + 0.65f && Mathf.Abs(p.x) > Arena.HalfLength - 0.15f)
            {
                p.z = (Mathf.Abs(p.z) > 0.1f ? Mathf.Sign(p.z) : 1f) * (Arena.GoalHalfWidth + 1.15f);
            }
            p.x = Mathf.Clamp(p.x, -Arena.FenceX + 1.15f, Arena.FenceX - 1.15f);
            p.z = Mathf.Clamp(p.z, -Arena.FenceZ + 1.15f, Arena.FenceZ - 1.15f);
            p.y = Arena.BallRadius;
            return p;
        }

        void HoldCarryBallInHands(MatchPlayer tk, bool highOverhead)
        {
            if (tk == null || tk.pc == null || ball == null) return;
            var s = tk.pc.Sockets;
            if (s != null && s.Hand_L != null && s.Hand_R != null)
            {
                Vector3 midHands = (s.LeftPalmCenter + s.RightPalmCenter) * 0.5f + tk.transform.forward * (highOverhead ? 0.04f : 0.10f);
                Vector3 localOff = tk.transform.InverseTransformPoint(midHands);
                ball.Hold(tk.transform, localOff);
            }
            else
            {
                ball.Hold(tk.transform, highOverhead ? new Vector3(0f, 1.86f, 0.22f) : new Vector3(0f, 1.02f, 0.30f));
            }
        }

        const float LateralBehindLine = 0.85f;
        const float CornerRunUpDist = 3.4f;

        void PinLateralTakerBehindLine(Reinicio r, MatchPlayer tk, bool allowAim)
        {
            if (r == null || tk == null || tk.pc == null) return;
            Vector3 stand = TakerStand(r);
            float sideZ = Mathf.Sign(r.spot.z == 0f ? 1f : r.spot.z);
            Vector3 inward = new Vector3(0f, 0f, -sideZ);

            // Impede que o PlayerController ande para dentro do campo ao inclinar o analógico para mirar o lateral
            tk.pc.InputEnabled = false;
            tk.pc.aiControlled = true;
            tk.pc.aiMoveWorld = Vector3.zero;
            tk.pc.aiSprint = false;
            tk.pc.jockeyMode = false;

            Vector3 fixedStand = stand;
            fixedStand.x = Mathf.Clamp(stand.x, -Arena.HalfLength + 1f, Arena.HalfLength - 1f);
            fixedStand.z = sideZ * (Arena.HalfWidth + LateralBehindLine);
            fixedStand.y = 0f;
            tk.transform.position = fixedStand;

            if (allowAim)
            {
                Vector3 faceDir = (tk == Human && tk.time.humano && InputBridge.Move.sqrMagnitude > 0.06f)
                    ? StickWorldDirection(inward)
                    : inward;
                if (Vector3.Dot(faceDir, inward) < 0.15f) faceDir = Vector3.Lerp(faceDir, inward, 0.7f).normalized;
                if (faceDir.sqrMagnitude > 0.004f)
                    tk.transform.rotation = Quaternion.RotateTowards(tk.transform.rotation, Quaternion.LookRotation(faceDir), 360f * Time.deltaTime);
            }
        }

        /// <summary>Saída de bola: cobrador imóvel em posição fixa junto à bola (só gira levemente o corpo para mirar o passe, sem sair do lugar).</summary>
        void PinKickoffTaker(Reinicio r, MatchPlayer tk)
        {
            if (r == null || tk == null || tk.pc == null) return;
            Vector3 stand = TakerStand(r);
            tk.pc.InputEnabled = false;
            tk.pc.aiControlled = true;
            tk.pc.aiMoveWorld = Vector3.zero;
            tk.pc.aiSprint = false;
            tk.pc.jockeyMode = false;
            if (Flat(tk.Pos - stand).magnitude > 0.04f)
            {
                stand.y = 0f;
                tk.transform.position = stand;
            }
            Vector3 baseBack = -r.time.Forward;
            Vector3 faceDir = baseBack;
            if (tk == Human && tk.time.humano && InputBridge.Move.sqrMagnitude > 0.08f)
            {
                Vector3 stickDir = KickoffStickDirection(r.time);
                faceDir = Vector3.RotateTowards(baseBack, stickDir, 40f * Mathf.Deg2Rad, 1f).normalized;
            }
            if (faceDir.sqrMagnitude > 0.004f)
                tk.transform.rotation = Quaternion.RotateTowards(tk.transform.rotation, Quaternion.LookRotation(faceDir), 360f * Time.deltaTime);
        }

        Vector3 KickoffStickDirection(TimeInfo team)
        {
            Vector3 baseBack = -team.Forward;
            if (InputBridge.Move.sqrMagnitude <= 0.06f) return baseBack;
            Vector3 raw = StickWorldDirection(baseBack);
            // Todos os companheiros estão no próprio campo: se o analógico foi inclinado para o campo adversário, projeta para trás mantendo o lado Z escolhido
            float fwdComp = Vector3.Dot(raw, team.Forward);
            if (fwdComp > -0.22f)
            {
                Vector3 lat = raw - team.Forward * fwdComp;
                raw = (-team.Forward * 0.78f + lat).normalized;
            }
            return raw.sqrMagnitude > 1e-4f ? raw.normalized : baseBack;
        }

        void PinCornerTakerAtRunUp(Reinicio r, MatchPlayer tk)
        {
            if (r == null || tk == null || tk.pc == null) return;
            // Mantém o cobrador na marca de corrida (distância de embalo) encarando a bola até o comando da cobrança
            tk.pc.InputEnabled = false;
            tk.pc.aiControlled = true;
            tk.pc.aiMoveWorld = Vector3.zero;
            tk.pc.aiSprint = false;
            tk.pc.jockeyMode = false;

            Vector3 faceBall = Flat(r.spot - tk.Pos);
            if (faceBall.sqrMagnitude > 0.004f)
                tk.transform.rotation = Quaternion.RotateTowards(tk.transform.rotation, Quaternion.LookRotation(faceBall.normalized), 360f * Time.deltaTime);
        }

        void FastForwardRestartRetrieval(Reinicio r)
        {
            if (r == null || r.etapa == EtapaReinicio.Pronto) return;
            r.etapa = EtapaReinicio.Pronto;
            r.stageStart = Time.time;
            r.takerArrived = true;
            r.executeAt = Mathf.Min(r.executeAt, Time.time + 0.15f);
            var tk = r.taker;
            Vector3 stand = TakerStand(r);
            if (r.tipo == TipoReinicio.Lateral)
            {
                if (tk != null && tk.pc != null)
                {
                    float sideZ = Mathf.Sign(r.spot.z == 0f ? 1f : r.spot.z);
                    Vector3 inward = new Vector3(0f, 0f, -sideZ);
                    tk.pc.Teleport(stand, stand + inward * 8f);
                    if (tk.time.humano && UserTeam == r.time) FocusTakerWalkingToBall(tk);
                    PinLateralTakerBehindLine(r, tk, false);
                    HoldLateralBallInHands(tk);
                }
            }
            else if (r.tipo == TipoReinicio.Escanteio)
            {
                if (ball != null)
                {
                    if (ball.IsHeld) ball.Release();
                    ball.PlaceAt(r.spot);
                }
                if (tk != null && tk.pc != null)
                {
                    tk.pc.Teleport(stand, r.spot);
                    if (tk.time.humano && UserTeam == r.time) FocusTakerWalkingToBall(tk);
                    PinCornerTakerAtRunUp(r, tk);
                }
            }
            else
            {
                if (ball != null)
                {
                    if (ball.IsHeld) ball.Release();
                    ball.PlaceAt(r.spot);
                }
                if (tk != null && tk.pc != null) tk.pc.Teleport(stand, r.aim);
                if (tk != null && tk.time.humano && UserTeam == r.time) SetHuman(tk);
            }
        }

        /// <summary>Prepara uma bola parada: em lateral, escanteio e tiro de meta, o cobrador vai atrás da bola que saiu, pega-a e a leva para cobrar.</summary>
        void StartRestart(TipoReinicio tipo, TimeInfo team, Vector3 spot, bool indirect, float minWait)
        {
            Vector3 rawBallBefore = ball != null ? ball.transform.position : spot;
            Vector3 rawVelBefore = (ball != null && !ball.IsHeld) ? ball.Velocity : Vector3.zero;
            if (ball != null && ball.IsHeld) ball.Release();
            advUntil = -1f;
            FlushPendingAdvantageCard(true);
            ClearVar();
            restartNoSecondTouchPlayer = null;
            indirectNeedsSecondTouch = false;
            ClearBackPassRestriction();
            subStoppageId++;

            Phase = Fase.BolaParada;
            phaseTime = 0f;
            Owner = null;
            ClearOffside();
            spot.y = Arena.BallRadius;
            if (tipo != TipoReinicio.Lateral)
            {
                spot.x = Mathf.Clamp(spot.x, -Arena.HalfLength + 0.4f, Arena.HalfLength - 0.4f);
                spot.z = Mathf.Clamp(spot.z, -Arena.HalfWidth + 0.4f, Arena.HalfWidth - 0.4f);
            }
            bool retrieveBall = !kickoffTeleport && (tipo == TipoReinicio.Lateral || tipo == TipoReinicio.Escanteio);
            Vector3 looseSpot = ClampLooseBallOutPos(rawBallBefore);

            Restart = new Reinicio
            {
                tipo = tipo,
                etapa = retrieveBall ? EtapaReinicio.BuscandoBola : EtapaReinicio.Pronto,
                time = team,
                spot = spot,
                loosePos = looseSpot,
                start = Time.time,
                stageStart = Time.time,
                indirect = indirect,
                executeAt = Time.time + minWait
            };
            restartKickExempt = tipo == TipoReinicio.Lateral || tipo == TipoReinicio.Escanteio || tipo == TipoReinicio.TiroDeMeta;

            // Substituição tática/física da IA em bola parada no 2º tempo (respeitando limite de 5 trocas e 3 janelas)
            if (Half == 2 && MatchMinute >= 58 && tipo != TipoReinicio.Penalti && tipo != TipoReinicio.Saida && Times != null)
            {
                foreach (var t in Times)
                    if (!t.humano) TryAISubstitutions(t, false);
            }

            if (tipo == TipoReinicio.TiroDeMeta && team.goleiro != null)
            {
                Vector3 gp = team.OwnGoal + team.Forward * 5.5f;
                Restart.spot = new Vector3(gp.x, Arena.BallRadius, gp.z);
                Restart.taker = team.goleiroInfo;
                Restart.aim = gp + team.Forward * 30f;
                Restart.etapa = EtapaReinicio.Pronto;
                if (ball != null) ball.PlaceAt(Restart.spot);

                // Regra 16 IFAB: retira imediatamente qualquer adversário que tenha ficado dentro da grande área após a finalização
                float goalX = team.OwnGoal.x;
                float safeX = (Arena.HalfLength - 19.5f) * Mathf.Sign(goalX);
                foreach (var m in all)
                {
                    if (m == null || m.pc == null || !m.Disponivel || m.time == team) continue;
                    if (Mathf.Abs(m.Pos.x - goalX) < 17.5f && Mathf.Abs(m.Pos.z) < 21.0f)
                    {
                        Vector3 outPos = new Vector3(safeX, 0f, Mathf.Clamp(m.Pos.z, -20f, 20f));
                        m.pc.Teleport(outPos, Restart.spot);
                    }
                }

                team.goleiro.TakeGoalKick(gp, false);
                return;
            }

            if (retrieveBall && ball != null)
            {
                // Mantém a bola desacelerando suavemente onde saiu para o cobrador ir buscá-la e pegá-la com as mãos!
                if (Vector3.Distance(rawBallBefore, looseSpot) > 0.55f || rawVelBefore.magnitude > 4.2f)
                {
                    ball.PlaceAt(looseSpot);
                    ball.Deflect(new Vector3(rawVelBefore.x, 0f, rawVelBefore.z) * 0.22f, Vector3.zero);
                }
            }
            else if (ball != null)
            {
                float sideZ = Mathf.Sign(spot.z == 0f ? 1f : spot.z);
                ball.PlaceAt(tipo == TipoReinicio.Lateral ? new Vector3(spot.x, Arena.BallRadius, sideZ * (Arena.HalfWidth + LateralBehindLine)) : spot);
            }

            // cobrador
            MatchPlayer taker;
            if (tipo == TipoReinicio.Penalti)
                taker = BestBy(team, m => m.atr.finalizacao * 0.7f + m.men.compostura * 0.3f);
            else if (tipo == TipoReinicio.Falta && !indirect && ShotQuality(spot, team) > 0.09f)
                taker = BestBy(team, m => m.atr.finalizacao * 0.62f + m.atr.passe * 0.2f + m.men.compostura * 0.18f - Vector3.Distance(m.Pos, spot) * 0.008f);
            else if (tipo == TipoReinicio.Escanteio)
                taker = BestBy(team, m => m.atr.passe + (m.funcao == Funcao.Meia || m.funcao == Funcao.MeiaAberto || m.funcao == Funcao.Ponta ? 0.2f : 0f) - Vector3.Distance(m.Pos, spot) * 0.005f);
            else if (tipo == TipoReinicio.Saida)
                taker = BestBy(team, m => (m.funcao == Funcao.Atacante ? 1f : 0f) + m.atr.passe * 0.2f);
            else if (tipo == TipoReinicio.Lateral)
                taker = BestBy(team, m => (m.funcao == Funcao.Lateral ? 0.55f : 0f) - Vector3.Distance(m.Pos, spot) * 0.025f);
            else taker = ClosestTo(team, spot, true);

            Restart.taker = taker;
            Vector3 goal = team.TargetGoal;
            Restart.aim = tipo == TipoReinicio.Saida ? spot - team.Forward * 10f
                        : (tipo == TipoReinicio.Lateral ? spot + new Vector3(0f, 0f, -Mathf.Sign(spot.z == 0f ? 1f : spot.z) * 10f)
                        : (tipo == TipoReinicio.Escanteio ? goal - team.Forward * 9.5f
                        : (tipo == TipoReinicio.BolaAoChao ? spot + team.Forward * 12f : goal)));
            if (tipo == TipoReinicio.Penalti)
            {
                var opp = OpponentOf(team);
                if (opp.goleiro != null) opp.goleiro.ResetTo(opp.OwnGoal + opp.Forward * 0.2f);
            }
            else if (tipo == TipoReinicio.Escanteio || (tipo == TipoReinicio.Falta && ShotQuality(spot, team) > 0.04f))
            {
                var opp = OpponentOf(team);
                if (opp.goleiro != null) opp.goleiro.PlayGesture("GK_Orientar");
            }
            if (taker != null && taker.pc != null)
            {
                Vector3 firstTarget = retrieveBall ? looseSpot : TakerStand(Restart);
                float distToTarget = Flat(taker.Pos - firstTarget).magnitude;
                // Se o especialista estava muito longe do lance, aproxima-o a ~6,5–8,5 m para a corrida de busca da bola ser fluida e rápida
                float maxInitialDist = retrieveBall ? 9.5f : 14f;
                float snapDist = retrieveBall ? 6.2f : 8.5f;
                if (!kickoffTeleport && tipo != TipoReinicio.Saida && distToTarget > maxInitialDist)
                {
                    Vector3 dirFrom = Flat(taker.Pos - firstTarget);
                    if (dirFrom.sqrMagnitude < 0.04f) dirFrom = -team.Forward;
                    Vector3 walkFrom = Flat(firstTarget) + dirFrom.normalized * snapDist;
                    walkFrom.x = Mathf.Clamp(walkFrom.x, -Arena.HalfLength + 1f, Arena.HalfLength - 1f);
                    walkFrom.z = Mathf.Clamp(walkFrom.z, -Arena.HalfWidth + 0.5f, Arena.HalfWidth - 0.5f);
                    taker.pc.Teleport(walkFrom, firstTarget);
                    distToTarget = Flat(taker.Pos - firstTarget).magnitude;
                }
                if (retrieveBall)
                {
                    Restart.takerArrived = false;
                    FocusTakerWalkingToBall(taker);
                }
                else if (taker.time.humano && UserTeam == team)
                {
                    if (distToTarget <= 0.72f)
                    {
                        Restart.takerArrived = true;
                        if (tipo == TipoReinicio.Lateral || tipo == TipoReinicio.Escanteio || tipo == TipoReinicio.Saida) FocusTakerWalkingToBall(taker);
                        else SetHuman(taker);
                    }
                    else
                    {
                        Restart.takerArrived = false;
                        FocusTakerWalkingToBall(taker);
                    }
                }
            }
        }

        void HoldLateralBallInHands(MatchPlayer tk)
        {
            HoldCarryBallInHands(tk, true);
        }

        CameraRig.Modo savedThrowInCam = CameraRig.Modo.Estadio;

        void UpdateRestart()
        {
            var r = Restart;
            if (r == null) { ResumePlay(); return; }

            // Lateral: NÃO troca mais para a câmera "Lateral Próxima" (ela mira o centro do campo e escondia a cobrança).
            // A câmera escolhida pelo jogador é mantida e o CameraRig recua/sobe sozinho em bola parada (setPieceActive).
            if (r.tipo == TipoReinicio.Lateral && r.etapa == EtapaReinicio.Pronto)
            {
            }
            else if (r.tipo != TipoReinicio.Lateral && savedThrowInCam != CameraRig.Modo.Estadio)
            {
                // Restore previous camera mode after throw-in
                if (cameraRig != null)
                {
                    cameraRig.mode = savedThrowInCam;
                    savedThrowInCam = CameraRig.Modo.Estadio;
                    cameraRig.Snap();
                }
            }

            // Tiro de meta: bola no gramado da pequena área, adversários obrigatoriamente fora da grande área até o chute do goleiro (Regra 16 IFAB)
            if (r.tipo == TipoReinicio.TiroDeMeta)
            {
                var gk = r.time != null ? r.time.goleiro : null;
                if (gk != null && gk.GoalKickReady && r.etapa != EtapaReinicio.Pronto)
                {
                    r.etapa = EtapaReinicio.Pronto;
                    if (cameraRig != null && Human != null) cameraRig.player = Human.transform;
                }
                if (r.time != null)
                {
                    float goalX = r.time.OwnGoal.x;
                    float minOutX = (Arena.HalfLength - 17.6f) * Mathf.Sign(goalX);
                    foreach (var m in all)
                    {
                        if (m == null || m.pc == null || !m.Disponivel || m.time == r.time) continue;
                        Vector3 pos = m.Pos;
                        if (Mathf.Abs(pos.x - goalX) < 17.5f && Mathf.Abs(pos.z) < 20.8f)
                        {
                            pos.x = minOutX;
                            pos.y = 0f;
                            m.transform.position = pos;
                            m.pc.aiMoveWorld = Vector3.zero;
                        }
                    }
                }
                if (Time.time - r.start > 14.5f) ResumePlay();
                return;
            }

            var tk = r.taker;
            if (tk == null || tk.pc == null || !tk.Disponivel)
            {
                r.taker = ClosestTo(r.time, r.spot, true);
                return;
            }
            if (r.executing)
            {
                if (r.tipo == TipoReinicio.Lateral)
                {
                    // Mantém o cobrador travado atrás da linha lateral durante todo o arremesso!
                    PinLateralTakerBehindLine(r, tk, false);
                    if (ball.IsHeld) HoldLateralBallInHands(tk);
                }
                else
                {
                    if (r.tipo == TipoReinicio.Saida)
                    {
                        tk.pc.InputEnabled = false;
                        tk.pc.aiControlled = true;
                        tk.pc.aiMoveWorld = Vector3.zero;
                        tk.pc.aiSprint = false;
                    }
                    // Bola parada no chão: permanece 100% imóvel na marca até o quadro exato do chute (jamais rola para trás antes do contato!)
                    if (ball != null && !ball.IsHeld && ball.LastKickTime <= seenKick + 1e-4f)
                    {
                        if (Flat(ball.transform.position - r.spot).sqrMagnitude > 0.0004f || ball.Velocity.sqrMagnitude > 0.01f)
                            ball.PlaceAt(r.spot);
                    }
                }
                if (Time.time - r.start > 15f) ResumePlay(); // segurança
                return;
            }

            // ============================================================ Transição de busca, coleta e posicionamento da bola (Lateral e Escanteio)
            if (r.etapa != EtapaReinicio.Pronto)
            {
                // Mantém o cobrador guiado pela IA durante a busca/transporte da bola até chegar na posição de cobrança
                if (Human == tk && !tk.pc.aiControlled)
                {
                    tk.pc.InputEnabled = false;
                    tk.pc.aiControlled = true;
                }
                if (Time.time - r.start > 7.2f)
                {
                    FastForwardRestartRetrieval(r);
                    return;
                }

                float stageElapsed = Time.time - r.stageStart;
                if (r.etapa == EtapaReinicio.BuscandoBola)
                {
                    if (ball != null && !ball.IsHeld)
                        r.loosePos = ClampLooseBallOutPos(ball.transform.position);
                    float dLoose = Flat(tk.Pos - r.loosePos).magnitude;

                    // Suaviza o movimento de aproximação da bola
                    if (dLoose > 0.68f)
                    {
                        Vector3 toBall = Flat(r.loosePos - tk.Pos);
                        float speed = Mathf.Lerp(2f, 5f, Mathf.Clamp01(dLoose / 15f));
                        tk.pc.aiMoveWorld = toBall.normalized * speed;
                        tk.pc.aiSprint = dLoose > 5f;
                    }
                    else
                    {
                        tk.pc.aiMoveWorld = Vector3.zero;
                        tk.pc.aiSprint = false;
                        Vector3 lookB = Flat(r.loosePos - tk.Pos);
                        if (lookB.sqrMagnitude > 0.004f) tk.transform.rotation = Quaternion.RotateTowards(tk.transform.rotation, Quaternion.LookRotation(lookB), 360f * Time.deltaTime);
                        r.etapa = EtapaReinicio.PegandoBola;
                        r.stageStart = Time.time;
                        r.ballGrabbed = false;
                        tk.pc.Play("PegarBola", 0.08f);
                    }
                    return;
                }
                if (r.etapa == EtapaReinicio.PegandoBola)
                {
                    tk.pc.aiMoveWorld = Vector3.zero;
                    tk.pc.aiSprint = false;
                    if (!r.ballGrabbed && stageElapsed >= 0.24f)
                    {
                        r.ballGrabbed = true;
                        HoldCarryBallInHands(tk, false);
                    }
                    if (stageElapsed >= 0.54f)
                    {
                        if (ball != null && !ball.IsHeld) HoldCarryBallInHands(tk, false);
                        r.etapa = EtapaReinicio.LevandoBola;
                        r.stageStart = Time.time;
                        tk.pc.Play("Locomocao", 0.12f);
                    }
                    return;
                }
                if (r.etapa == EtapaReinicio.LevandoBola)
                {
                    HoldCarryBallInHands(tk, false);
                    Vector3 carryTarget = r.tipo == TipoReinicio.Escanteio
                        ? Flat(r.spot) - Flat(r.aim - r.spot).normalized * 0.42f
                        : TakerStand(r);
                    float dCarry = Flat(tk.Pos - carryTarget).magnitude;
                    float arriveTol = r.tipo == TipoReinicio.Lateral ? 0.24f : 0.60f;
                    bool behindTouchline = r.tipo != TipoReinicio.Lateral || Mathf.Abs(tk.Pos.z) >= Arena.HalfWidth + LateralBehindLine - 0.18f;

                    // No lateral, caminha até estar realmente atrás da linha lateral antes de ficar pronto
                    if (dCarry > arriveTol || !behindTouchline)
                    {
                        Vector3 toTarget = Flat(carryTarget - tk.Pos);
                        float speed = Mathf.Lerp(1.8f, 4.2f, Mathf.Clamp01(dCarry / 8f));
                        tk.pc.aiMoveWorld = toTarget.sqrMagnitude > 1e-4f ? toTarget.normalized * speed : Vector3.zero;
                        tk.pc.aiSprint = dCarry > 4f;
                    }
                    else
                    {
                        tk.pc.aiMoveWorld = Vector3.zero;
                        tk.pc.aiSprint = false;
                        if (r.tipo == TipoReinicio.Lateral)
                        {
                            Vector3 standLat = TakerStand(r);
                            float sideZ = Mathf.Sign(r.spot.z == 0f ? 1f : r.spot.z);
                            Vector3 inward = new Vector3(0f, 0f, -sideZ);
                            tk.pc.Teleport(standLat, standLat + inward * 8f);
                            if (tk.time.humano && UserTeam == r.time) FocusTakerWalkingToBall(tk);
                            PinLateralTakerBehindLine(r, tk, false);
                            HoldLateralBallInHands(tk);
                            r.etapa = EtapaReinicio.Pronto;
                            r.stageStart = Time.time;
                            r.takerArrived = true;
                            r.executeAt = Mathf.Max(r.executeAt, Time.time + 0.35f);
                        }
                        else
                        {
                            // Escanteio: abaixa e deposita a bola com as mãos no quarto de círculo!
                            Vector3 faceSpot = Flat(r.spot - tk.Pos);
                            if (faceSpot.sqrMagnitude > 0.004f) tk.transform.rotation = Quaternion.RotateTowards(tk.transform.rotation, Quaternion.LookRotation(faceSpot), 360f * Time.deltaTime);
                            r.etapa = EtapaReinicio.ColocandoBola;
                            r.stageStart = Time.time;
                            tk.pc.Play("ColocarBola", 0.08f);
                        }
                    }
                    return;
                }
                if (r.etapa == EtapaReinicio.ColocandoBola)
                {
                    tk.pc.aiMoveWorld = Vector3.zero;
                    tk.pc.aiSprint = false;
                    if (stageElapsed >= 0.24f && ball != null && ball.IsHeld)
                    {
                        ball.Release();
                        ball.PlaceAt(r.spot);
                    }
                    if (stageElapsed >= 0.52f)
                    {
                        if (ball != null)
                        {
                            if (ball.IsHeld) ball.Release();
                            ball.PlaceAt(r.spot);
                        }
                        r.etapa = EtapaReinicio.Pronto;
                        r.stageStart = Time.time;
                        r.takerArrived = false; // recua o passo curto até TakerStand(r) para tomar distância do cruzamento
                        r.executeAt = Mathf.Max(r.executeAt, Time.time + 0.45f);
                        tk.pc.Play("Locomocao", 0.12f);
                    }
                    return;
                }
            }

            Vector3 stand = TakerStand(r);
            // saída de bola: o cobrador já começa parado ao lado da bola, sem caminhar até ela
            if (r.tipo == TipoReinicio.Saida && !r.takerArrived && Flat(tk.Pos - stand).magnitude > 0.05f)
                tk.pc.Teleport(stand, r.spot);
            float d = Flat(tk.Pos - stand).magnitude;
            if (!r.takerArrived)
            {
                float arriveDist = r.tipo == TipoReinicio.Lateral ? 0.28f : (r.tipo == TipoReinicio.Escanteio ? 0.35f : 0.72f);
                if (d <= arriveDist)
                {
                    r.takerArrived = true;
                    tk.pc.aiMoveWorld = Vector3.zero;
                    tk.pc.aiSprint = false;
                    if (r.tipo == TipoReinicio.Lateral)
                    {
                        float sideZ = Mathf.Sign(r.spot.z == 0f ? 1f : r.spot.z);
                        Vector3 inward = new Vector3(0f, 0f, -sideZ);
                        tk.pc.Teleport(stand, stand + inward * 8f);
                        if (tk.time.humano && UserTeam == r.time) FocusTakerWalkingToBall(tk);
                        PinLateralTakerBehindLine(r, tk, false);
                        HoldLateralBallInHands(tk);
                    }
                    else if (r.tipo == TipoReinicio.Escanteio)
                    {
                        if (tk.time.humano && UserTeam == r.time) FocusTakerWalkingToBall(tk);
                        PinCornerTakerAtRunUp(r, tk);
                    }
                    else if (r.tipo == TipoReinicio.Saida)
                    {
                        if (tk.time.humano && UserTeam == r.time) FocusTakerWalkingToBall(tk);
                        PinKickoffTaker(r, tk);
                    }
                    else if (tk.time.humano && UserTeam == r.time) SetHuman(tk);
                }
                else if (Time.time - r.start > 10.5f)
                {
                    tk.pc.Teleport(stand, r.tipo == TipoReinicio.Escanteio ? r.spot : r.aim);
                    r.takerArrived = true;
                    if (r.tipo == TipoReinicio.Lateral)
                    {
                        if (tk.time.humano && UserTeam == r.time) FocusTakerWalkingToBall(tk);
                        PinLateralTakerBehindLine(r, tk, false);
                        HoldLateralBallInHands(tk);
                    }
                    else if (r.tipo == TipoReinicio.Escanteio)
                    {
                        if (tk.time.humano && UserTeam == r.time) FocusTakerWalkingToBall(tk);
                        PinCornerTakerAtRunUp(r, tk);
                    }
                    else if (r.tipo == TipoReinicio.Saida)
                    {
                        if (tk.time.humano && UserTeam == r.time) FocusTakerWalkingToBall(tk);
                        PinKickoffTaker(r, tk);
                    }
                    else if (tk.time.humano && UserTeam == r.time) SetHuman(tk);
                }
                else
                {
                    if (r.tipo == TipoReinicio.Escanteio)
                    {
                        // Garante que o cobrador recue até a marca de distância (CornerRunUpDist) antes de liberar a cobrança
                        tk.pc.InputEnabled = false;
                        tk.pc.aiControlled = true;
                        Vector3 toStand = Flat(stand - tk.Pos);
                        tk.pc.aiMoveWorld = toStand.sqrMagnitude > 1e-4f ? toStand.normalized * Mathf.Lerp(1.8f, 3.6f, Mathf.Clamp01(d / 3.5f)) : Vector3.zero;
                        tk.pc.aiSprint = false;
                    }
                    if (r.tipo == TipoReinicio.Lateral && d < 1.1f) HoldLateralBallInHands(tk);
                    return;
                }
            }

            // No lateral, o cobrador fica com os dois pés atrás da linha lateral segurando a bola e mirando para dentro
            if (r.tipo == TipoReinicio.Lateral)
            {
                PinLateralTakerBehindLine(r, tk, true);
                HoldLateralBallInHands(tk);
            }
            else if (r.tipo == TipoReinicio.Escanteio)
            {
                PinCornerTakerAtRunUp(r, tk);
            }
            else if (r.tipo == TipoReinicio.Saida)
            {
                PinKickoffTaker(r, tk);
            }

            if (r.tipo != TipoReinicio.Lateral && r.tipo != TipoReinicio.TiroDeMeta && ball != null && !ball.IsHeld)
            {
                if (Flat(ball.transform.position - r.spot).sqrMagnitude > 0.0004f || ball.Velocity.sqrMagnitude > 0.01f)
                    ball.PlaceAt(r.spot);
            }

            bool ready = Time.time >= r.executeAt;
            // espera o time se posicionar (na saída de bola exige 100% fora do círculo central!)
            if (ready && Time.time - r.start < 5.0f && !TeamsSettled()) ready = false;
            if (!ready) return;

            bool humanTaker = tk.time.humano && UserTeam == r.time;
            if (humanTaker)
            {
                if (r.tipo == TipoReinicio.Lateral)
                {
                    if (Human != tk) FocusTakerWalkingToBall(tk);
                    PinLateralTakerBehindLine(r, tk, true);
                }
                else if (r.tipo == TipoReinicio.Escanteio)
                {
                    if (Human != tk) FocusTakerWalkingToBall(tk);
                    PinCornerTakerAtRunUp(r, tk);
                }
                else if (r.tipo == TipoReinicio.Saida)
                {
                    if (Human != tk) FocusTakerWalkingToBall(tk);
                    PinKickoffTaker(r, tk);
                }
                else if (Human != tk || tk.pc.aiControlled) SetHuman(tk, false);
                if (!r.waitingHuman)
                {
                    r.waitingHuman = true;
                    if (r.tipo == TipoReinicio.Falta || r.tipo == TipoReinicio.Penalti || r.tipo == TipoReinicio.Saida || r.tipo == TipoReinicio.BolaAoChao)
                        Whistle(1);
                }
                // Nunca executa bola parada automaticamente como bot no time do usuário: aguarda sempre o comando do jogador!
                return;
            }
            ExecuteRestartAI(r);
        }

        bool TeamsSettled()
        {
            var r = Restart;
            int far = 0;
            foreach (var m in all)
            {
                if (m.pc == null || !m.Disponivel) continue;
                // Regra 8 IFAB: na saída de bola, NENHUM adversário (nem outro companheiro além do cobrador) pode estar dentro do círculo central (9,15 m) ou no campo adversário!
                if (r != null && r.tipo == TipoReinicio.Saida && m != r.taker)
                {
                    if (m.time.Fwd(m.Pos) > -0.4f || Flat(m.Pos).magnitude < 9.15f) return false;
                }
                if (Flat(m.Pos - RestartSpot(m)).magnitude > 4f) far++;
            }
            return far <= 2;
        }

        Vector3 TakerStand(Reinicio r)
        {
            Vector3 aimDir = Flat(r.aim - r.spot);
            if (aimDir.sqrMagnitude < 0.01f) aimDir = r.time.Forward;
            aimDir.Normalize();
            if (r.tipo == TipoReinicio.Lateral)
            {
                float sideZ = Mathf.Sign(r.spot.z == 0f ? 1f : r.spot.z);
                return new Vector3(Mathf.Clamp(r.spot.x, -Arena.HalfLength + 1f, Arena.HalfLength - 1f), 0f, sideZ * (Arena.HalfWidth + LateralBehindLine));
            }
            if (r.tipo == TipoReinicio.Escanteio)
            {
                Vector3 runUp = Flat(r.spot) - aimDir * CornerRunUpDist;
                runUp.x = Mathf.Clamp(runUp.x, -(Arena.FenceX - 1.5f), Arena.FenceX - 1.5f);
                runUp.z = Mathf.Clamp(runUp.z, -(Arena.FenceZ - 1.5f), Arena.FenceZ - 1.5f);
                return runUp;
            }
            if (r.tipo == TipoReinicio.Saida)
            {
                // Posição exata de batida com o pé direito: 0,44 m atrás da bola (em relação ao passe recuado) e pé de apoio à esquerda
                Vector3 kickDir = -r.time.Forward;
                Vector3 kickRight = Vector3.Cross(Vector3.up, kickDir);
                return Flat(r.spot) - kickDir * 0.44f - kickRight * 0.11f;
            }
            return Flat(r.spot) - aimDir * (r.tipo == TipoReinicio.Penalti ? 1.6f : 0.75f);
        }

        void ExecuteRestartAI(Reinicio r)
        {
            var tk = r.taker;
            r.executing = true;
            r.waitingHuman = false;
            tk.pc.ballAuthority = true;
            Vector3 goal = r.time.TargetGoal;
            switch (r.tipo)
            {
                case TipoReinicio.Penalti:
                    {
                        Whistle(1);
                        float z = (Random.value < 0.5f ? -1f : 1f) * Random.Range(1.2f, Arena.GoalHalfWidth - 0.5f);
                        if (!tk.pc.AIShoot(Random.value < 0.6f ? TipoChute.Colocado : TipoChute.Forte, Random.Range(0.6f, 0.85f), z)) r.executing = false;
                        else NotifyShot(tk);
                        break;
                    }
                case TipoReinicio.Lateral:
                    StartCoroutine(ThrowIn(r, false));
                    break;
                case TipoReinicio.Escanteio:
                    {
                        // Regra 17 IFAB: adversários a 9,15 m até a bola estar em jogo
                        StartCoroutine(CornerKickWithSpacing(r, tk, goal));
                        break;
                    }
                case TipoReinicio.Falta:
                    {
                        if (!r.indirect && ShotQuality(r.spot, r.time) > 0.12f && Random.value < 0.55f + tk.men.criatividade * 0.3f)
                        {
                            Whistle(1);
                            float z = (Random.value < 0.5f ? -1f : 1f) * (Arena.GoalHalfWidth - 0.7f);
                            if (!tk.pc.AIShoot(TipoChute.Colocado, 0.75f, z)) r.executing = false;
                            else NotifyShot(tk);
                        }
                        else RestartPass(r, tk);
                        break;
                    }
                default:
                    RestartPass(r, tk);
                    break;
            }
        }

        /// <summary>Corrida de aproximação do cobrador de escanteio saindo da marca de distância até o ponto de batida na bola.</summary>
        System.Collections.IEnumerator CornerRunUpToBall(Reinicio r, MatchPlayer tk)
        {
            if (r == null || tk == null || tk.pc == null) yield break;
            Vector3 spot = Flat(r.spot);
            Vector3 approachDir = Flat(r.aim - r.spot);
            if (approachDir.sqrMagnitude < 0.01f) approachDir = r.time.Forward;
            approachDir.Normalize();
            Vector3 strikePoint = spot - approachDir * 0.62f;

            tk.pc.InputEnabled = false;
            tk.pc.aiControlled = true;
            tk.pc.jockeyMode = false;

            float runStart = Time.time;
            while (Active && Restart == r && tk != null && tk.pc != null && Time.time - runStart < 1.8f)
            {
                if (ball != null && !ball.IsHeld) ball.PlaceAt(r.spot);
                Vector3 toStrike = Flat(strikePoint - tk.Pos);
                float distBall = Flat(spot - tk.Pos).magnitude;
                if (distBall <= 0.85f || toStrike.magnitude <= 0.24f) break;
                Vector3 dir = toStrike.sqrMagnitude > 1e-4f ? toStrike.normalized : approachDir;
                tk.pc.aiMoveWorld = dir;
                tk.pc.aiSprint = distBall > 1.45f;
                yield return null;
            }

            if (tk != null && tk.pc != null)
            {
                tk.pc.aiMoveWorld = Vector3.zero;
                tk.pc.aiSprint = false;
                Vector3 faceBall = Flat(spot - tk.Pos);
                if (faceBall.sqrMagnitude > 0.004f)
                    tk.transform.rotation = Quaternion.LookRotation(faceBall.normalized);
            }
            if (ball != null && !ball.IsHeld) ball.PlaceAt(r.spot);
        }

        System.Collections.IEnumerator CornerKickWithSpacing(Reinicio r, MatchPlayer tk, Vector3 goal)
        {
            yield return StartCoroutine(EnforceRestartSpacing(r, 9.15f, false));
            if (!Active || Restart != r) yield break;

            yield return StartCoroutine(CornerRunUpToBall(r, tk));
            if (!Active || Restart != r || tk == null || tk.pc == null) yield break;

            Vector3 box = goal - r.time.Forward * Random.Range(6f, 12f) + new Vector3(0f, 0f, Random.Range(-6f, 6f));
            var target = ClosestTo(r.time, box, false, tk);
            Vector3 tp = target != null ? Vector3.Lerp(box, target.Pos, 0.5f) : box;
            if (!tk.pc.Pass(tp, true, (1f - tk.atr.passe) * 0.6f, 0.6f, true)) r.executing = false;
            else NotifyPass(tk, target, tp);
        }

        void ExecuteKickoffPass(Reinicio r, MatchPlayer tk, bool humanControl, ModoPasseHumano passMode)
        {
            Vector3 spot = Flat(r.spot);
            Vector3 aimDir = humanControl ? KickoffStickDirection(r.time) : -r.time.Forward;
            bool lofted = humanControl && (passMode == ModoPasseHumano.AltoCruzamento || passMode == ModoPasseHumano.ProfundidadeAlta);

            MatchPlayer mate = null;
            float bestScore = -99f;
            foreach (var m in r.time.jogadores)
            {
                if (m == tk || !m.Disponivel) continue;
                Vector3 to = Flat(m.Pos) - spot;
                float d = to.magnitude;
                if (d < 3.5f || d > (lofted ? 36f : 26f)) continue;
                float align = Vector3.Dot(to / d, aimDir);
                if (align < 0.05f) continue;
                float idealDist = lofted ? 18f : 11f;
                float distScore = 1f - Mathf.Clamp01(Mathf.Abs(d - idealDist) / 18f);
                float score = align * 2.2f + distScore * 1.1f;
                if (score > bestScore) { bestScore = score; mate = m; }
            }
            if (mate == null)
                mate = ClosestTo(r.time, spot - r.time.Forward * 10.5f, false, tk);

            Vector3 target = mate != null ? Flat(mate.Pos) : spot - r.time.Forward * 10.5f;
            tk.pc.deadBallKick = true;
            if (!tk.pc.Pass(target, lofted, (1f - tk.atr.passe) * 0.22f, 0.50f, false))
            {
                r.executing = false;
                return;
            }
            NotifyPass(tk, mate, target);
        }

        void RestartPass(Reinicio r, MatchPlayer tk)
        {
            if (r.tipo == TipoReinicio.Saida)
            {
                Whistle(1);
                ExecuteKickoffPass(r, tk, false, ModoPasseHumano.Rasteiro);
                return;
            }
            MatchPlayer mate; Vector3 target; bool lofted; float u;
            BestPass(tk, 0f, out mate, out target, out lofted, out u);
            if (mate == null) target = Flat(r.spot) + r.time.Forward * 15f;
            tk.pc.deadBallKick = true;
            if (!tk.pc.Pass(target, lofted, (1f - tk.atr.passe) * 0.35f)) { r.executing = false; return; }
            NotifyPass(tk, mate, target);
        }

        void ExecuteRestartHuman(ModoPasseHumano passMode)
        {
            var r = Restart;
            if (r == null || r.taker == null) return;
            r.executing = true;
            r.waitingHuman = false;
            r.taker.pc.ballAuthority = true;
            r.taker.pc.deadBallKick = true;
            if (r.tipo == TipoReinicio.Lateral)
            {
                bool longThrow = passMode == ModoPasseHumano.AltoCruzamento || passMode == ModoPasseHumano.ProfundidadeAlta;
                StartCoroutine(ThrowIn(r, longThrow));
                return;
            }
            if (r.tipo == TipoReinicio.Escanteio)
            {
                StartCoroutine(CornerKickHuman(r, passMode));
                return;
            }
            if (r.tipo == TipoReinicio.Saida)
            {
                ExecuteKickoffPass(r, r.taker, true, passMode);
                return;
            }
            HumanExecutePass(passMode, 0.52f);
            if (!r.taker.pc.PassPending) r.executing = false;
        }

        System.Collections.IEnumerator CornerKickHuman(Reinicio r, ModoPasseHumano passMode)
        {
            Vector2 savedMove = InputBridge.Move;
            yield return StartCoroutine(EnforceRestartSpacing(r, 9.15f, false));
            if (!Active || Restart != r || r.taker == null || r.taker.pc == null) yield break;

            yield return StartCoroutine(CornerRunUpToBall(r, r.taker));
            if (!Active || Restart != r || r.taker == null || r.taker.pc == null) yield break;

            if (passMode == ModoPasseHumano.AltoCruzamento)
            {
                Vector3 goal = r.time.TargetGoal;
                Vector3 box = goal - r.time.Forward * Random.Range(7.5f, 11.5f) + new Vector3(0f, 0f, savedMove.x * 5.5f);
                var target = ClosestTo(r.time, box, false, r.taker);
                Vector3 tp = target != null ? Vector3.Lerp(box, target.Pos + Flat(target.Vel) * 0.5f, 0.55f) : box;
                if (r.taker.pc.Pass(tp, true, (1f - r.taker.atr.passe) * 0.35f, 0.62f, true))
                    NotifyPass(r.taker, target, tp);
            }
            else
            {
                HumanExecutePass(passMode, 0.52f);
            }
            if (!r.taker.pc.PassPending) r.executing = false;
            else if (r.taker.time.humano && UserTeam == r.time) SetHuman(r.taker, false);
        }

        /// <summary>Regra 15 IFAB: Arremesso lateral com as DUAS MÃOS por trás e sobre a cabeça, de trás da linha lateral, direcionado ao companheiro de equipe!</summary>
        System.Collections.IEnumerator ThrowIn(Reinicio r, bool longThrow)
        {
            var tk = r.taker;
            if (tk == null || tk.pc == null) { ResumePlay(); yield break; }

            PinLateralTakerBehindLine(r, tk, false);
            HoldLateralBallInHands(tk);

            // Regra 15 IFAB: adversários a pelo menos 2 m do ponto do lateral até a bola entrar em jogo
            yield return StartCoroutine(EnforceRestartSpacing(r, 2.0f, false));
            if (!Active || Restart != r || tk == null || tk.pc == null)
            {
                if (ball != null && ball.IsHeld) ball.Release();
                yield break;
            }

            PinLateralTakerBehindLine(r, tk, false);
            Vector3 inward = new Vector3(0f, 0f, -Mathf.Sign(r.spot.z == 0f ? 1f : r.spot.z));
            MatchPlayer mate = null;
            Vector3 target;

            if (tk == Human && tk.time.humano)
            {
                Vector2 mv = InputBridge.Move;
                Vector3 dir = mv.sqrMagnitude > 0.04f ? StickWorldDirection(inward) : (inward * 0.85f + tk.time.Forward * 0.52f).normalized;
                if (Vector3.Dot(dir, inward) < 0.12f) dir = (dir + inward * 0.85f).normalized;
                float maxRange = longThrow ? 28f : 22f;
                mate = BestThrowInTarget(tk, dir, maxRange, longThrow);
            }
            else
            {
                mate = BestThrowInTarget(tk, (inward * 0.78f + tk.time.Forward * 0.62f).normalized, 25f, false);
            }

            if (mate == null)
                mate = ClosestTo(tk.time, r.spot + inward * 8f + tk.time.Forward * 4f, true, tk);

            target = mate != null
                ? mate.Pos + Flat(mate.Vel) * 0.45f
                : r.spot + inward * (longThrow ? 16f : 10f) + tk.time.Forward * 4f;
            target.x = Mathf.Clamp(target.x, -Arena.HalfLength + 1.5f, Arena.HalfLength - 1.5f);
            target.z = Mathf.Clamp(target.z, -Arena.HalfWidth + 1.5f, Arena.HalfWidth - 1.5f);

            // Vira o lateral exatamente na direção do companheiro que vai receber com as mãos!
            Vector3 throwDirFlat = Flat(target - tk.Pos);
            if (throwDirFlat.sqrMagnitude > 0.05f)
                tk.transform.rotation = Quaternion.LookRotation(throwDirFlat.normalized);

            HoldLateralBallInHands(tk);
            tk.pc.Play("Lateral", 0.08f);

            // Acompanha as mãos sobre a cabeça até o quadro exato de soltura (f=16 de 32 @ 1.08x ≈ 0.46 s)
            float releaseDelay = 0.46f;
            float elapsed = 0f;
            while (elapsed < releaseDelay)
            {
                if (!Active || Restart != r || tk == null || tk.pc == null)
                {
                    if (ball != null && ball.IsHeld) ball.Release();
                    yield break;
                }
                PinLateralTakerBehindLine(r, tk, false);
                HoldLateralBallInHands(tk);
                elapsed += Time.deltaTime;
                yield return null;
            }

            if (!Active || Restart != r)
            {
                if (ball != null && ball.IsHeld) ball.Release();
                yield break;
            }

            PinLateralTakerBehindLine(r, tk, false);

            // Atualiza posição final do companheiro no instante de soltar das mãos para máxima precisão
            if (mate != null && mate.Disponivel)
            {
                target = mate.Pos + Flat(mate.Vel) * 0.42f;
                target.x = Mathf.Clamp(target.x, -Arena.HalfLength + 1.5f, Arena.HalfLength - 1.5f);
                target.z = Mathf.Clamp(target.z, -Arena.HalfWidth + 1.5f, Arena.HalfWidth - 1.5f);
            }

            Vector3 from = BallPos;
            if (from.y < 1.55f) from = tk.Pos + Vector3.up * 1.88f + tk.transform.forward * 0.35f;
            ball.PlaceAt(from);

            // Trajetória parabólica exata saindo da altura das mãos (y ≈ 1,88 m) até o peito/pés do companheiro (y ≈ 0,55 m)
            Vector3 d = Flat(target - from);
            float D = Mathf.Clamp(d.magnitude, 3.5f, 26f);
            Vector3 dirN = d.sqrMagnitude > 1e-4f ? d.normalized : inward;
            float T = Mathf.Clamp(D / (longThrow ? 15.5f : 13.5f), 0.42f, 1.45f);
            float g = -Physics.gravity.y;
            float targetY = D < 11f ? 0.55f : 0.35f; // arremesso curto chega macio p/ dominar; longo pinga à frente
            // Compensa ~6% do arrasto aerodinâmico para cair certinho no companheiro!
            float vHoriz = (D / T) * 1.06f;
            float vVert = (targetY - from.y + 0.5f * g * T * T) / T;
            Vector3 v = dirN * vHoriz + Vector3.up * vVert;
            Vector3 backspin = Vector3.Cross(dirN, Vector3.up) * 8f; // leve rotação p/ trás das duas mãos

            if (mate != null)
            {
                NotifyPass(tk, mate, target);
                mate.expectingPassUntil = Time.time + T + 0.8f;
                mate.expectingPassAt = target;
            }
            // Permite a bola lançada de trás da linha lateral entrar em campo sem acusar nova saída imediatamente
            throwInGraceUntil = Time.time + 0.55f;
            ball.Kick(v, backspin);
            if (tk.time.humano && UserTeam == r.time)
            {
                if (mate != null && mate.Disponivel) SetHuman(mate, false);
                else SetHuman(tk, false);
            }
            if (AudioManager.Instance != null) AudioManager.Instance.PlayIFXSelect();
        }

        MatchPlayer BestThrowInTarget(MatchPlayer tk, Vector3 preferDir, float maxDist, bool preferLong)
        {
            MatchPlayer best = null;
            float bestSc = -99f;
            Vector3 inward = new Vector3(0f, 0f, -Mathf.Sign(tk.Pos.z == 0f ? 1f : tk.Pos.z));
            foreach (var m in tk.time.jogadores)
            {
                if (m == tk || !m.Disponivel) continue;
                Vector3 to = Flat(m.Pos - tk.Pos);
                float d = to.magnitude;
                if (d < 3.0f || d > maxDist) continue;
                Vector3 toN = to / d;
                if (Vector3.Dot(toN, inward) < -0.05f) continue; // precisa estar dentro de campo
                float align = Vector3.Dot(toN, preferDir);
                float open = Mathf.Clamp01((NearestOpponentDistance(tk.time, m.Pos) - 1.2f) / 6f);
                float distScore = preferLong ? (d / maxDist) * 0.5f : (1f - d / maxDist) * 0.65f;
                float sc = align * 2.1f + open * 0.85f + distScore;
                if (sc > bestSc) { bestSc = sc; best = m; }
            }
            return best;
        }

        /// <summary>
        /// Força o espaçamento regulamentar nos reinícios (Regra 13/14/15/16 IFAB).
        /// Para lateral: 2 m. Para tiro de meta/escanteio/falta: fora da área/9,15 m.
        /// </summary>
        System.Collections.IEnumerator EnforceRestartSpacing(Reinicio r, float minDist, bool isPenaltyArea)
        {
            float waitStart = Time.time;
            float maxWait = isPenaltyArea ? 6f : 4f; // mais tempo para organizar a barreira/área
            TimeInfo opposing = OpponentOf(r.time);
            while (Time.time - waitStart < maxWait)
            {
                bool allClear = true;
                foreach (var m in opposing.jogadores)
                {
                    if (!m.Disponivel || m.pc == null) continue;
                    float d = Vector3.Distance(m.Pos, r.spot);
                    if (isPenaltyArea)
                    {
                        // Para tiro de meta: adversários devem estar FORA da grande área
                        if (InPenaltyArea(m.Pos, r.time)) { allClear = false; break; }
                    }
                    else
                    {
                        // Para lateral/falta/escanteio: distância mínima
                        if (d < minDist) { allClear = false; break; }
                    }
                }
                if (allClear) break;
                // Move adversários para fora da zona se estiverem muito perto (simula o árbitro pedindo para recuar)
                foreach (var m in opposing.jogadores)
                {
                    if (!m.Disponivel || m.pc == null) continue;
                    Vector3 toSpot = m.Pos - r.spot; toSpot.y = 0f;
                    float d = toSpot.magnitude;
                    float targetD = isPenaltyArea ? 16.6f : minDist;
                    if (d < targetD && m.pc.aiControlled)
                    {
                        Vector3 push = toSpot.normalized * (targetD - d + 0.5f);
                        m.pc.aiMoveWorld = push.normalized * 1.5f;
                    }
                }
                yield return null;
            }
            // Pequena pausa para o árbitro autorizar
            yield return new WaitForSeconds(0.3f);
        }

        void ResumePlay()
        {
            if (ball != null && ball.IsHeld)
            {
                bool keeperHolds = Times != null &&
                                   ((Times[0].goleiro != null && Times[0].goleiro.HoldingBall) ||
                                    (Times[1].goleiro != null && Times[1].goleiro.HoldingBall));
                if (!keeperHolds) ball.Release();
            }
            Phase = Fase.Jogo;
            phaseTime = 0f;
            Restart = null;
            foreach (var m in all)
                if (m != null && m.pc != null) m.pc.deadBallKick = false;
            if (Human != null && Human.time == UserTeam && !Human.IsKeeper && Human.pc != null && (Human.pc.aiControlled || !Human.pc.InputEnabled))
                SetHuman(Human, false);

            // Restore camera mode after throw-in
            if (savedThrowInCam != CameraRig.Modo.Estadio && cameraRig != null)
            {
                cameraRig.mode = savedThrowInCam;
                savedThrowInCam = CameraRig.Modo.Estadio;
                cameraRig.Snap();
            }
        }

        // ============================================================ faltas, cartões e contusões

        void OnBodyContact(MatchPlayer self, PlayerController otherPc, Component other, Vector3 n, float closing)
        {
            if (!Active || Phase != Fase.Jogo || self.pc == null) return;
            MatchPlayer o = null;
            if (otherPc != null) byPc.TryGetValue(otherPc, out o);
            if (o == null) return;
            if (o.time == self.time) return; // companheiros só se afastam

            float share = o.pc.bodyMass / (self.pc.bodyMass + o.pc.bodyMass);
            float impact = closing * share * 2f;
            float balance = 2.2f + self.atr.equilibrio * 2.4f + self.atr.forca * 1.2f;
            var ws = weather != null ? weather.P : null;
            if (ws != null) balance *= Mathf.Lerp(1f, 0.82f, ws.wetness); // gramado molhado: mais quedas

            // carrinho que pega o jogador antes da bola
            bool slideFoul = o.pc.Sliding && !o.pc.SlideTouchedBall && Time.time - o.pc.SlideStartTime < 0.9f;
            // empurrão por trás com força
            Vector3 myFwd = Flat(self.transform.forward).normalized;
            bool fromBehind = Vector3.Dot(myFwd, n) > 0.45f;
            Vector3 oVel = Flat(o.Vel);
            bool aggressor = Vector3.Dot(oVel, -n) > Vector3.Dot(Flat(self.Vel), n) + 0.5f;

            bool fell = false;
            if (slideFoul || impact > balance * 1.55f)
            {
                bool injured = (slideFoul && Random.value < 0.18f + o.men.agressividade * 0.15f) || (impact > balance * 2.3f && Random.value < 0.25f);
                float lie = injured ? Random.Range(4f, 6.5f) : Random.Range(0.9f, 1.8f);
                self.pc.Fall(n * Mathf.Clamp(impact * 0.6f, 1.5f, 4.5f), lie, injured);
                fell = true;
                if (injured) Injure(self);
            }
            else if (impact > balance) self.pc.Stagger(n * impact * 0.5f, false);

            if (Owner == self && (fell || impact > balance)) Owner = null;

            bool foul = slideFoul || (fell && aggressor && (fromBehind || o.men.agressividade > 0.7f) && Random.value < 0.75f) ||
                        (impact > balance && aggressor && fromBehind && Random.value < 0.4f);
            if (foul)
            {
                float severity = slideFoul ? 0.45f + Flat(o.Vel).magnitude * 0.04f + (fromBehind ? 0.25f : 0f) : 0.25f + impact * 0.05f + (fromBehind ? 0.15f : 0f);
                severity += o.men.agressividade * 0.15f + Random.Range(-0.1f, 0.1f);
                Foul(o, self, Flat(self.Pos), severity);
            }
        }

        void OnSlideBall(MatchPlayer slider)
        {
            LastToucher = slider;
            slider.desarmes++;
            if (Owner != null && Owner.time != slider.time) Owner = null;
        }

        /// <summary>Bote em pé ou carrinho.</summary>
        public void TryTackle(MatchPlayer t, bool slide)
        {
            if (t.pc == null || t.pc.Busy) return;
            Vector3 b = BallPos;
            if (slide)
            {
                Vector3 aim = b + Flat(BallVel) * 0.25f - t.Pos;
                t.pc.StartSlide(Flat(aim));
                return;
            }
            var victim = Owner;
            Vector3 toBall = Flat(b - t.Pos);
            t.pc.Lunge(toBall);
            if (victim == null || victim.time == t.time) return;
            float d = Flat(b - t.pc.ControlPoint).magnitude;
            if (d > 1.5f) return;
            Vector3 vf = Flat(victim.transform.forward).normalized;
            bool facingAway = Vector3.Dot(vf, Flat(t.Pos - victim.Pos).normalized) < -0.3f;
            float p = 0.32f + 0.55f * (t.atr.desarme - victim.atr.drible * 0.7f) + (facingAway ? 0.12f : 0f) - d * 0.12f;
            if (victim.pc != null && victim.pc.Busy) p += 0.15f;
            p = Mathf.Clamp(p, 0.08f, 0.85f);
            if (Random.value < p)
            {
                // desarme limpo: a bola sobra para o lado de quem roubou
                Vector3 v = (toBall.normalized * -0.6f + Flat(t.transform.right) * Random.Range(-0.7f, 0.7f)).normalized * Random.Range(2.5f, 4.5f);
                ball.Deflect(v + Vector3.up * 0.3f, Vector3.zero);
                Owner = null;
                LastToucher = t;
                t.desarmes++;
                if (victim.pc != null && Random.value < 0.4f) victim.pc.Stagger(Flat(victim.Pos - t.Pos).normalized * 1.5f, false);
                return;
            }
            // errou o bote: pode derrubar (falta) ou ficar para trás
            float foulChance = 0.18f + t.men.agressividade * 0.32f + (facingAway ? 0.15f : 0f);
            if (Flat(victim.Pos - t.Pos).magnitude < 1.25f && Random.value < foulChance)
            {
                victim.pc.Fall(Flat(victim.Pos - t.Pos).normalized * 2.2f, Random.Range(0.9f, 1.6f), Random.value < 0.06f);
                if (Owner == victim) Owner = null;
                Foul(t, victim, Flat(victim.Pos), 0.3f + t.men.agressividade * 0.3f + (facingAway ? 0.2f : 0f) + Random.Range(-0.1f, 0.1f));
            }
            else t.pc.Stagger(Flat(t.transform.forward) * 0.8f, false);
        }

        void Foul(MatchPlayer offender, MatchPlayer victim, Vector3 at, float severity)
        {
            if (Phase != Fase.Jogo) return;
            // o árbitro precisa ver
            float seen = 1f;
            if (MainReferee != null)
            {
                float d = Vector3.Distance(MainReferee.transform.position, at);
                seen = Mathf.Clamp01(0.99f - Mathf.Max(0f, d - 22f) * 0.012f);
                foreach (var r in referees)
                    if (r != null && r.papel == RefereeAgent.Papel.Assistente && Vector3.Distance(r.transform.position, at) < 18f) seen = Mathf.Max(seen, 0.92f);
            }
            if (Random.value > seen)
            {
                RecordVarIncident(offender, victim, at, severity);
                if (victim.pc != null && victim.pc.aiControlled && Random.value < 0.6f) victim.pc.Play("Reclamar", 0.2f);
                return;
            }
            offender.time.faltas++;
            var defending = offender.time; // o infrator defende o próprio gol
            bool inBox = InPenaltyArea(at, defending);
            bool dogso = IsDOGSO(offender, victim, at);

            // Regra 12 IFAB: dupla punição na área (DOGSO disputando a bola vira Amarelo + Pênalti; fora da área é Vermelho direto)
            bool straightRed = severity > 0.92f || (dogso && !inBox) || (dogso && inBox && !offender.pc.Sliding && severity > 0.72f);
            bool yellow = !straightRed && (severity > 0.58f || (dogso && inBox));

            // Regra 12 IFAB: Vantagem real (janela de ~3s; se perder a posse logo em seguida, volta a falta; amarelo fica pendente para a parada)
            bool advantage = !inBox && !straightRed && Owner != null && Owner.time == victim.time && Owner != victim && victim.time.Fwd(Owner.Pos) > -15f;
            if (advantage)
            {
                advUntil = Time.time + 3.0f;
                advTeam = victim.time;
                advSpot = at;
                advOffender = offender;
                if (yellow) advPendingYellow = offender;
                Show("VANTAGEM", UiKit.Green, 1.4f);
                if (MainReferee != null) MainReferee.SignalAdvantage();
                return;
            }

            advUntil = -1f;
            FlushPendingAdvantageCard(true);
            Whistle(1);
            AddStoppageTime(straightRed || inBox ? 0.75f : (yellow ? 0.5f : 0.3f));

            if (straightRed) GiveCard(offender, true);
            else if (yellow) GiveCard(offender, false);

            if (inBox)
            {
                Show("PÊNALTI!", UiKit.Red, 2.2f);
                if (ProceduralAudio.Instance != null) ProceduralAudio.Instance.CrowdReaction(0.8f);
                Vector3 spot = defending.OwnGoal + defending.Forward * 11f;
                StartRestart(TipoReinicio.Penalti, victim.time, spot, false, 2.5f);
            }
            else
            {
                if (!straightRed && !yellow) Show("FALTA  •  " + offender.Rotulo, Color.white, 1.5f);
                PendingInjuryRestart(victim, TipoReinicio.Falta, at);
            }
        }

        void GiveCard(MatchPlayer p, bool red)
        {
            if (!red) { p.amarelos++; if (p.amarelos >= 2) red = true; p.time.amarelos++; }
            if (MainReferee != null) MainReferee.ShowCard(red);
            if (red)
            {
                p.time.vermelhos++;
                Show("CARTÃO VERMELHO  •  " + p.Rotulo, UiKit.Red, 2.6f);
                SendOff(p);
            }
            else Show("CARTÃO AMARELO  •  " + p.Rotulo, UiKit.Yellow, 2.2f);
        }

        void SendOff(MatchPlayer p)
        {
            p.expulso = true;
            if (Owner == p) Owner = null;
            if (p == Human) SetHuman(ClosestTo(p.time, BallPos, true));
            p.time.jogadores.Remove(p);
            StartCoroutine(WalkOff(p));
        }

        System.Collections.IEnumerator WalkOff(MatchPlayer p)
        {
            Vector3 exit = new Vector3(0f, 0f, -Arena.HalfWidth - 6f);
            float t0 = Time.time;
            while (p != null && p.pc != null && Time.time - t0 < 12f)
            {
                p.pc.aiControlled = true;
                p.pc.InputEnabled = false;
                Vector3 d = Flat(exit - p.Pos);
                p.pc.aiMoveWorld = d.magnitude > 1f ? d.normalized * 0.45f : Vector3.zero;
                p.pc.aiSprint = false;
                yield return null;
            }
            if (p != null) p.gameObject.SetActive(false);
        }

        void Injure(MatchPlayer p)
        {
            p.lesao = Mathf.Clamp01(p.lesao + Random.Range(0.25f, 0.5f));
            Show("CONTUSÃO  •  " + p.Rotulo, new Color(1f, 0.55f, 0.5f), 2.4f);
        }

        /// <summary>Se alguém ficou caído contundido, para o jogo para o atendimento antes de reiniciar (e substitui em lesão séria).</summary>
        void PendingInjuryRestart(MatchPlayer victim, TipoReinicio tipo, Vector3 at)
        {
            var team = victim.time;
            if (victim.lesao > 0f && victim.pc != null && victim.pc.Fallen)
            {
                AddStoppageTime(1.2f);
                Phase = Fase.Parado;
                phaseTime = 0f;
                Show("ATENDIMENTO MÉDICO  •  " + victim.Rotulo, new Color(1f, 0.6f, 0.55f), 3f);
                resumeAt = Time.time + 4.2f;
                afterPause = () =>
                {
                    if (victim != null && !victim.expulso && victim.lesao > 0.35f && team.PodeSubstituir(false))
                        SubstituteForPlayer(team, victim, false);
                    StartRestart(tipo, team, at, false, 1.2f);
                };
                return;
            }
            StartRestart(tipo, team, at, false, 1.3f);
        }

        // ============================================================ escorregões na chuva

        void UpdateSlips(float dt)
        {
            if (Phase != Fase.Jogo || weather == null || weather.P == null || weather.P.wetness < 0.4f) return;
            float wet = weather.P.wetness;
            foreach (var m in all)
            {
                if (m.pc == null || !m.Disponivel || m.pc.Sliding) continue;
                Vector3 v = Flat(m.pc.Velocity);
                Vector3 pv;
                prevVel.TryGetValue(m, out pv);
                prevVel[m] = v;
                float sp = v.magnitude;
                if (sp < 6.2f || pv.sqrMagnitude < 25f) continue;
                float turn = Vector3.Angle(pv, v) / Mathf.Max(dt, 1e-3f); // graus por segundo
                if (turn < 160f) continue;
                float chance = (turn - 160f) / 600f * wet * (1.15f - m.atr.equilibrio) * dt * 6f;
                if (Random.value < chance)
                {
                    m.pc.Fall(v.normalized * 1.5f, Random.Range(0.8f, 1.3f), false);
                    if (Owner == m) Owner = null;
                    if (m == Human || Vector3.Distance(m.Pos, BallPos) < 15f) Show("ESCORREGOU!  " + m.Rotulo, UiKit.Cyan, 1.1f);
                    if (PuddleField.Instance != null) PuddleField.Instance.FootStep(m.Pos, 1f);
                }
            }
        }

        // ============================================================ utilidades

        public TimeInfo OpponentOf(TimeInfo t) { return Times[0] == t ? Times[1] : Times[0]; }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        void Whistle(int n)
        {
            if (MainReferee != null) MainReferee.Whistle(n);
            else if (ProceduralAudio.Instance != null) ProceduralAudio.Instance.Whistle(n);
        }

        public bool InPenaltyArea(Vector3 p, TimeInfo defending)
        {
            float fromLine = Arena.HalfLength - Mathf.Abs(p.x);
            bool rightEnd = Mathf.Sign(p.x) == Mathf.Sign(defending.OwnGoal.x);
            return rightEnd && fromLine < 16.5f && Mathf.Abs(p.z) < 20.16f;
        }

        public MatchPlayer ClosestTo(TimeInfo t, Vector3 p, bool includeHuman, MatchPlayer except = null)
        {
            MatchPlayer best = null; float bd = float.MaxValue;
            foreach (var m in t.jogadores)
            {
                if (m == except || !m.Disponivel || m.pc == null) continue;
                if (!includeHuman && m == Human && m.time.humano) continue;
                float d = Flat(m.Pos - p).sqrMagnitude;
                if (d < bd) { bd = d; best = m; }
            }
            return best;
        }

        MatchPlayer BestBy(TimeInfo t, Func<MatchPlayer, float> score)
        {
            MatchPlayer best = null; float bs = float.MinValue;
            foreach (var m in t.jogadores)
            {
                if (!m.Disponivel || m.pc == null) continue;
                float s = score(m);
                if (s > bs) { bs = s; best = m; }
            }
            return best;
        }

        MatchPlayer BestInCone(MatchPlayer from, Vector3 dir, float maxDist)
        {
            MatchPlayer best = null; float bs = -9f;
            foreach (var m in from.time.jogadores)
            {
                if (m == from || !m.Disponivel) continue;
                Vector3 to = Flat(m.Pos - from.Pos);
                float d = to.magnitude;
                if (d < 2f || d > maxDist) continue;
                float s = Vector3.Dot(to / d, dir) * 2f - d / maxDist;
                if (s > bs) { bs = s; best = m; }
            }
            return best;
        }

        MatchPlayer NearestToBall(float maxDist, TimeInfo team)
        {
            MatchPlayer best = null; float bd = maxDist;
            Vector3 b = BallPos;
            foreach (var m in all)
            {
                if (m.pc == null || (team != null && m.time != team)) continue;
                float d = Flat(m.pc.ControlPoint - b).magnitude;
                if (d < bd) { bd = d; best = m; }
            }
            return best;
        }

        float KeeperOpponentDistance(TimeInfo keeperTeam, Vector3 p)
        {
            if (Owner != null && Owner.time == keeperTeam) return 0f; // não toma a bola do próprio zagueiro
            if (Phase != Fase.Jogo) return 0f;
            float bd = 99f;
            foreach (var m in OpponentOf(keeperTeam).jogadores)
            {
                if (!m.Disponivel) continue;
                float d = Flat(m.Pos - p).magnitude;
                if (d < bd) bd = d;
            }
            return bd;
        }

        Vector3? KeeperTarget(TimeInfo t)
        {
            MatchPlayer best = null; float bs = -9f;
            var keeper = t.goleiroInfo;
            foreach (var m in t.jogadores)
            {
                if (!m.Disponivel) continue;
                float d = Vector3.Distance(m.Pos, keeper.Pos);
                if (d < 8f || d > 55f) continue;
                float open = NearestOpponentDistance(t, m.Pos);
                float s = Mathf.Clamp01((open - 2f) / 8f) + (m.funcao == Funcao.Lateral || m.funcao == Funcao.Volante ? 0.15f : 0f) - d / 120f + Random.value * 0.2f;
                if (s > bs) { bs = s; best = m; }
            }
            if (best == null) return null;
            return best.Pos + Flat(best.Vel) * 0.8f;
        }

        public float NearestOpponentDistance(TimeInfo t, Vector3 p)
        {
            float bd = 99f;
            var opp = OpponentOf(t);
            foreach (var m in opp.jogadores)
            {
                if (!m.Disponivel) continue;
                float d = Flat(m.Pos - p).magnitude;
                if (d < bd) bd = d;
            }
            return bd;
        }

        // ============================================================ Regras Oficiais IFAB, Substituições e Disputa de Pênaltis

        void AddStoppageTime(float matchMins)
        {
            addedSeconds += matchMins * (Mathf.Max(30f, HalfSeconds) / 45f);
        }

        void ClearBackPassRestriction()
        {
            deliberateFootPassTeam = null;
            if (Times != null)
            {
                foreach (var t in Times)
                    if (t != null && t.goleiro != null) t.goleiro.forbidHands = false;
            }
        }

        Vector3 ClampIndirectInBox(Vector3 p, TimeInfo defending)
        {
            // Regra 13 IFAB: tiro livre indireto dentro da pequena área avança até a linha da pequena área paralela ao gol (5,5 m)
            float sgn = Mathf.Sign(defending.OwnGoal.x);
            float maxX = Arena.HalfLength - 5.6f;
            float x = sgn > 0f ? Mathf.Min(p.x, maxX) : Mathf.Max(p.x, -maxX);
            return new Vector3(x, 0f, Mathf.Clamp(p.z, -19.5f, 19.5f));
        }

        void FlushPendingAdvantageCard(bool showBanner)
        {
            if (advPendingYellow == null) return;
            var p = advPendingYellow;
            advPendingYellow = null;
            if (p.expulso) return;
            if (showBanner) GiveCard(p, false);
            else
            {
                p.amarelos++;
                p.time.amarelos++;
                if (p.amarelos >= 2) { p.time.vermelhos++; SendOff(p); }
            }
        }

        bool IsDOGSO(MatchPlayer offender, MatchPlayer victim, Vector3 at)
        {
            if (victim == null || offender == null) return false;
            var att = victim.time;
            float fwd = att.Fwd(at);
            if (fwd < Arena.HalfLength - 32f || Mathf.Abs(at.z) > 17f) return false;
            int defendersAhead = 0;
            foreach (var d in offender.time.jogadores)
            {
                if (d == offender || d.expulso) continue;
                if (att.Fwd(d.Pos) > fwd + 0.8f) defendersAhead++;
            }
            return defendersAhead == 0;
        }

        // ============================================================ VAR

        void ClearVar() { varIncidents.Clear(); varPlayers.Clear(); varSpots.Clear(); }

        void RecordVarIncident(MatchPlayer offender, MatchPlayer victim, Vector3 at, float severity)
        {
            if (!GameSettings.VarAtivo || offender == null || victim == null || Times == null) return;
            VarReview.Limpar(varIncidents, Time.time);
            int id = ++varNextId;
            varIncidents.Add(new VarIncident
            {
                tempo = Time.time, timeInfrator = offender.time == Times[0] ? 0 : 1,
                naArea = InPenaltyArea(at, offender.time), gravidade = severity, id = id
            });
            varPlayers[id] = new[] { offender, victim };
            varSpots[id] = Flat(at);
        }

        /// <summary>VAR no gol: se o time que marcou cometeu uma falta não vista pouco antes, anula e dá falta ao adversário.</summary>
        bool TryVarDisallowGoal(TimeInfo scoringTeam)
        {
            if (!GameSettings.VarAtivo || varIncidents.Count == 0) return false;
            int idx = VarReview.FaltaQueAnulaGol(varIncidents, Time.time, scoringTeam == Times[0] ? 0 : 1);
            if (idx < 0) return false;
            var inc = varIncidents[idx];
            MatchPlayer[] pl; Vector3 spot;
            if (!varPlayers.TryGetValue(inc.id, out pl) || !varSpots.TryGetValue(inc.id, out spot)) return false;
            var offender = pl[0];
            var victimTeam = OpponentOf(scoringTeam);
            ClearVar();
            if (offender != null && offender.time != null) offender.time.faltas++;
            Whistle(1);
            AddStoppageTime(0.75f);
            Show("VAR  •  GOL ANULADO  •  falta de " + (offender != null ? offender.Rotulo : scoringTeam.sigla), UiKit.Yellow, 3.2f);
            StartRestart(TipoReinicio.Falta, victimTeam, spot, false, 2.0f);
            return true;
        }

        /// <summary>VAR em jogo corrido: revisa pênalti não marcado ou vermelho direto não visto.</summary>
        void UpdateVar()
        {
            if (!GameSettings.VarAtivo || varIncidents.Count == 0 || Phase != Fase.Jogo) return;
            VarReview.Limpar(varIncidents, Time.time);
            int idx = VarReview.ProximoPendente(varIncidents, Time.time);
            if (idx < 0) return;
            var inc = varIncidents[idx];
            var decisao = VarReview.Revisar(inc);
            MatchPlayer[] pl; Vector3 spot;
            if (!varPlayers.TryGetValue(inc.id, out pl) || !varSpots.TryGetValue(inc.id, out spot)) { varIncidents.RemoveAt(idx); return; }
            var offender = pl[0]; var victim = pl[1];
            ClearVar();
            if (offender == null || victim == null || offender.expulso) return;
            Whistle(1);
            AddStoppageTime(0.75f);
            offender.time.faltas++;
            if (decisao == VarDecisao.Penalti)
            {
                Show("VAR  •  PÊNALTI!", UiKit.Red, 2.6f);
                if (inc.gravidade >= VarReview.GravidadeVermelho) GiveCard(offender, true);
                else if (inc.gravidade > 0.58f) GiveCard(offender, false);
                StartRestart(TipoReinicio.Penalti, victim.time, offender.time.OwnGoal + offender.time.Forward * 11f, false, 2.5f);
            }
            else if (decisao == VarDecisao.VermelhoDireto)
            {
                Show("VAR  •  CARTÃO VERMELHO", UiKit.Red, 2.6f);
                GiveCard(offender, true);
                StartRestart(TipoReinicio.Falta, victim.time, spot, false, 1.5f);
            }
        }

        /// <summary>IA adaptativa: observa o estilo do usuário e ajusta levemente a tática do adversário a cada 45 s.</summary>
        void UpdateAdaptiveAI(float dt)
        {
            if (adaptiveStrength <= 0f || Times == null || Times.Length < 2) return;
            var user = Times[userTeam];
            var ai = Times[1 - userTeam];
            if (user == null || ai == null) return;
            adaptive.RegistrarPosse(Owner != null && Owner.time == user, dt, Owner != null ? Mathf.Abs(Owner.Pos.z) : 0f, Arena.HalfWidth);
            adaptiveNext -= dt;
            if (adaptiveNext > 0f) return;
            adaptiveNext = 45f;
            if (adaptiveBase == null) adaptiveBase = new[] { ai.pressao, ai.linhaDefensiva, ai.largura };
            var s = adaptive.Sugerir(adaptiveStrength);
            ai.pressao = Mathf.Clamp01(adaptiveBase[0] + s.pressao);
            ai.linhaDefensiva = Mathf.Clamp01(adaptiveBase[1] + s.linhaDefensiva);
            ai.largura = Mathf.Clamp01(adaptiveBase[2] + s.largura);
        }

        void UpdateIFABRules(float dt)
        {
            UpdateVar();
            // 1) Regra 12 IFAB: janela real de Vantagem (~3 s) — se a vantagem não se concretizar, apita a falta original
            if (advUntil > 0f)
            {
                if (Time.time >= advUntil)
                {
                    advUntil = -1f;
                }
                else if (advTeam != null && ((Owner != null && Owner.time != advTeam) || (KeeperHolding != null && KeeperHolding.time != advTeam)))
                {
                    advUntil = -1f;
                    Whistle(1);
                    AddStoppageTime(0.35f);
                    if (advPendingYellow != null)
                    {
                        var y = advPendingYellow;
                        advPendingYellow = null;
                        GiveCard(y, false);
                    }
                    else if (advOffender != null)
                    {
                        Show("FALTA (sem vantagem)  •  " + advOffender.Rotulo, Color.white, 1.8f);
                    }
                    StartRestart(TipoReinicio.Falta, advTeam, advSpot, false, 1.3f);
                    return;
                }
            }

            // 2) Regra 12 IFAB (atualização 2025/2026): goleiro segurando a bola com as mãos por mais de 8 s -> Escanteio adversário
            if (KeeperHolding != null && KeeperHolding.gk != null && KeeperHolding.gk.HeldDuration > 8.0f)
            {
                var gkTeam = KeeperHolding.time;
                var att = OpponentOf(gkTeam);
                ball.Release();
                gkTeam.goleiro.ResetTo(gkTeam.OwnGoal + gkTeam.Forward * 1.5f);
                KeeperHolding = null;
                keeperWasHolding = false;
                att.escanteios++;
                Whistle(1);
                Show("8 SEGUNDOS DO GOLEIRO  •  ESCANTEIO", UiKit.Yellow, 2.2f);
                AddStoppageTime(0.35f);
                float sideZ = Mathf.Sign(BallPos.z == 0f ? 1f : BallPos.z);
                Vector3 corner = new Vector3(att.attackDir * (Arena.HalfLength - 0.4f), 0f, sideZ * (Arena.HalfWidth - 0.4f));
                StartRestart(TipoReinicio.Escanteio, att, corner, false, 1.6f);
                return;
            }

            // 3) Regra 9 IFAB: bola atinge o árbitro em velocidade e interfere na jogada -> Bola ao Chão
            if (MainReferee != null && Time.time > refHitCooldown && !ball.IsHeld && Time.time - ball.LastKickTime > 0.12f)
            {
                Vector3 rp = MainReferee.transform.position;
                if (BallPos.y < 1.85f && BallVel.magnitude > 4.8f && Flat(BallPos - rp).magnitude < 0.38f)
                {
                    refHitCooldown = Time.time + 5f;
                    Whistle(1);
                    TimeInfo dropTeam = LastPossession ?? Times[0];
                    if (InPenaltyArea(BallPos, Times[0])) dropTeam = Times[0];
                    else if (InPenaltyArea(BallPos, Times[1])) dropTeam = Times[1];
                    Show("TOQUE NO ÁRBITRO  •  BOLA AO CHÃO", UiKit.Yellow, 2.0f);
                    AddStoppageTime(0.25f);
                    StartRestart(TipoReinicio.BolaAoChao, dropTeam, Flat(rp), false, 1.4f);
                    return;
                }
            }
        }

        bool SameSubStoppage(TimeInfo t)
        {
            int last = t.indice == 0 ? lastTeamSubStoppageA : lastTeamSubStoppageB;
            return last == subStoppageId && subStoppageId > 0;
        }

        public bool CanUserSubstitute()
        {
            if (!Active || UserTeam == null || Phase == Fase.Fim || Phase == Fase.DisputaPenaltis) return false;
            bool freeWindow = Phase == Fase.Intervalo || SameSubStoppage(UserTeam);
            return UserTeam.PodeSubstituir(freeWindow) && UserTeam.jogadores.Count > 0;
        }

        public string UserSubLabel()
        {
            if (UserTeam == null) return "-";
            int rem = TimeInfo.MaxSubstituicoes - UserTeam.substituicoes;
            int win = TimeInfo.MaxJanelasSub - UserTeam.janelasSub;
            if (rem <= 0 || (win <= 0 && Phase != Fase.Intervalo && !SameSubStoppage(UserTeam))) return "Esgotadas";
            return rem + "/" + TimeInfo.MaxSubstituicoes + " (" + win + " jan.)";
        }

        public bool PerformUserSubstitution()
        {
            if (!CanUserSubstitute()) return false;
            var t = UserTeam;
            bool intervalo = Phase == Fase.Intervalo;
            MatchPlayer worst = null;
            float worstScore = 99f;
            foreach (var m in t.jogadores)
            {
                if (m.expulso || m.pc == null) continue;
                float s = m.stamina - m.lesao * 1.4f - m.amarelos * 0.18f;
                if (s < worstScore) { worstScore = s; worst = m; }
            }
            if (worst == null) return false;
            if (!intervalo && Phase == Fase.Jogo) subStoppageId++;
            return SubstituteForPlayer(t, worst, intervalo);
        }

        void TryAISubstitutions(TimeInfo t, bool intervalo)
        {
            int maxThisStop = intervalo ? 2 : 1;
            for (int k = 0; k < maxThisStop; k++)
            {
                bool freeWindow = intervalo || SameSubStoppage(t);
                if (!t.PodeSubstituir(freeWindow)) break;
                MatchPlayer target = null;
                float worst = intervalo ? 0.64f : 0.48f;
                foreach (var m in t.jogadores)
                {
                    if (m.expulso || m.pc == null) continue;
                    float score = m.stamina - m.lesao * 1.5f - (m.amarelos > 0 ? 0.12f : 0f);
                    if (score < worst) { worst = score; target = m; }
                }
                if (target == null) break;
                SubstituteForPlayer(t, target, intervalo);
            }
        }

        bool SubstituteForPlayer(TimeInfo t, MatchPlayer outMp, bool intervalo)
        {
            if (t == null || outMp == null || t.reservas.Count == 0) return false;
            bool freeWindow = intervalo || SameSubStoppage(t);
            if (!t.PodeSubstituir(freeWindow)) return false;

            // Escolhe o suplente da função mais próxima
            int bestIdx = 0;
            float bestFit = -9f;
            for (int i = 0; i < t.reservas.Count; i++)
            {
                var r = t.reservas[i];
                float fit = r.funcao == outMp.funcao ? 2f : (MesmoSetor(r.funcao, outMp.funcao) ? 1f : 0f);
                fit += r.atr.Media * 0.5f;
                if (fit > bestFit) { bestFit = fit; bestIdx = i; }
            }
            var sub = t.reservas[bestIdx];
            t.reservas.RemoveAt(bestIdx);

            t.substituicoes++;
            if (!freeWindow)
            {
                t.janelasSub++;
                if (t.indice == 0) lastTeamSubStoppageA = subStoppageId;
                else lastTeamSubStoppageB = subStoppageId;
            }

            bool wasHuman = outMp == Human;
            Slot slot = outMp.slot;
            string oldLabel = outMp.Rotulo;

            Vector3 spawnPos = intervalo
                ? t.ToWorld(Mathf.Min(slot.x * 0.9f, -0.04f), slot.z)
                : new Vector3(0f, 0f, -Arena.HalfWidth + 0.4f);

            var rng = new System.Random(Random.Range(0, int.MaxValue));
            var go = Instantiate(playerPrefab, spawnPos, Quaternion.LookRotation(intervalo ? t.Forward : Vector3.forward));
            spawned.Add(go);
            ApplyKit(go, KitMaterial(playerPrefab, TexturaJogador(t, sub.visual)));
            PlayerLook.Aplicar(go, sub.aparencia, 1.78f, false, propMaterial, hairMats);
            sub.aparencia.rosto = FaceShapes.Aplicar(go, rng);

            var pc = go.GetComponent<PlayerController>();
            pc.ball = ball;
            pc.cameraTransform = mainCamera.transform;
            pc.attackDir = t.attackDir;
            pc.matchControls = true;
            pc.aiControlled = true;
            pc.InputEnabled = false;
            pc.ballAuthority = false;

            var mp = go.AddComponent<MatchPlayer>();
            mp.pc = pc;
            mp.time = t;
            mp.slot = slot;
            mp.funcao = slot.funcao;
            mp.numero = sub.numero;
            mp.nome = sub.nome;
            mp.atr = sub.atr;
            mp.aparencia = sub.aparencia;
            mp.men = sub.men;
            mp.modeloB = false;
            mp.stamina = 1f;
            mp.ApplyPhysical();
            go.name = t.sigla + " " + mp.numero + " " + mp.nome;
            pc.OnBodyContact += (other, comp, n, closing) => OnBodyContact(mp, other, comp, n, closing);
            pc.OnSlideBall += p => OnSlideBall(mp);
            pc.canShoot = () => CanHumanShoot(mp);

            if (Owner == outMp) Owner = mp;
            if (Restart != null && Restart.taker == outMp) Restart.taker = mp;

            t.jogadores.Remove(outMp);
            all.Remove(outMp);
            outMp.expulso = true;
            if (intervalo) outMp.gameObject.SetActive(false);
            else StartCoroutine(WalkOff(outMp));

            t.jogadores.Add(mp);
            all.Add(mp);
            byPc[pc] = mp;
            prevVel[mp] = Vector3.zero;

            if (wasHuman) SetHuman(mp);
            if (!intervalo) AddStoppageTime(0.5f);
            Show("⇄ SUBSTITUIÇÃO (" + t.sigla + ")  •  entra " + mp.Rotulo + ", sai " + oldLabel, UiKit.Cyan, 2.6f);
            return true;
        }

        static bool MesmoSetor(Funcao a, Funcao b)
        {
            bool defA = a == Funcao.Zagueiro || a == Funcao.Lateral;
            bool defB = b == Funcao.Zagueiro || b == Funcao.Lateral;
            if (defA && defB) return true;
            bool midA = a == Funcao.Volante || a == Funcao.Meia || a == Funcao.MeiaAberto;
            bool midB = b == Funcao.Volante || b == Funcao.Meia || b == Funcao.MeiaAberto;
            if (midA && midB) return true;
            bool attA = a == Funcao.Ponta || a == Funcao.Atacante;
            bool attB = b == Funcao.Ponta || b == Funcao.Atacante;
            return attA && attB;
        }

        // ------------------------------------------------------------ Disputa de Pênaltis (Regra 10 IFAB: desempate ABAB 5 + alternadas)

        public bool TiedAtFullTime
        {
            get { return Active && Phase == Fase.Fim && Times != null && Times[0].gols == Times[1].gols && !shootoutFinished; }
        }

        public void StartPenaltyShootout()
        {
            if (Times == null) return;
            Phase = Fase.DisputaPenaltis;
            phaseTime = 0f;
            shootoutFinished = false;
            shootoutShotActive = false;
            shootoutWaitingHuman = false;
            penTurn = 0;
            penKicksA = 0;
            penKicksB = 0;
            penHistoryA = "";
            penHistoryB = "";
            Times[0].penaltisConvertidos = 0;
            Times[1].penaltisConvertidos = 0;

            // Posiciona o elenco no círculo central observando a disputa no gol +X
            for (int ti = 0; ti < 2; ti++)
            {
                var t = Times[ti];
                if (t.goleiro != null)
                {
                    t.goleiro.humanControlled = false;
                    t.goleiro.ResetTo(new Vector3(-8f, 0f, ti == 0 ? -12f : 12f));
                }
                for (int i = 0; i < t.jogadores.Count; i++)
                {
                    var m = t.jogadores[i];
                    if (m.pc == null || m.expulso) continue;
                    m.pc.aiControlled = true;
                    m.pc.InputEnabled = false;
                    float z = (i - 4.5f) * 1.4f + (ti == 0 ? -8f : 8f);
                    m.pc.Teleport(new Vector3(ti == 0 ? -1.5f : 1.5f, 0f, z), new Vector3(Arena.HalfLength, 0f, 0f));
                }
            }
            if (MainReferee != null) MainReferee.transform.position = new Vector3(Arena.HalfLength - 14f, 0f, 11f);
            SetupNextShootoutKick();
        }

        void SetupNextShootoutKick()
        {
            if (Times == null) return;
            // Restaura o cobrador e goleiro anteriores ao meio de campo
            foreach (var t in Times)
            {
                if (t.goleiro != null)
                {
                    t.goleiro.humanControlled = false;
                    t.goleiro.ResetTo(new Vector3(-8f, 0f, t.indice == 0 ? -12f : 12f));
                }
            }
            if (penKicker != null && penKicker.pc != null && !penKicker.expulso)
            {
                penKicker.pc.aiControlled = true;
                penKicker.pc.InputEnabled = false;
                penKicker.pc.Teleport(new Vector3(penKicker.time.indice == 0 ? -1.5f : 1.5f, 0f, 0f), new Vector3(Arena.HalfLength, 0f, 0f));
            }

            int attIdx = penTurn % 2;
            penAttackingTeam = Times[attIdx];
            var defTeam = Times[1 - attIdx];

            // Ordena os melhores batedores disponíveis e roda a lista
            var takers = new List<MatchPlayer>();
            foreach (var m in penAttackingTeam.jogadores) if (!m.expulso && m.pc != null) takers.Add(m);
            takers.Sort((a, b) => (b.atr.finalizacao * 0.7f + b.men.compostura * 0.3f).CompareTo(a.atr.finalizacao * 0.7f + a.men.compostura * 0.3f));
            if (takers.Count == 0) { EndShootout(); return; }
            int round = penTurn / 2;
            penKicker = takers[round % takers.Count];

            // Ambos os times cobram no gol +X (padrão oficial IFAB de disputa de pênaltis em uma única baliza)
            Vector3 spot = new Vector3(Arena.HalfLength - 11f, Arena.BallRadius, 0f);
            ball.PlaceAt(spot);
            seenKick = ball.LastKickTime;

            if (defTeam.goleiro != null)
            {
                defTeam.goleiro.side = 1f;
                defTeam.goleiro.ResetTo(new Vector3(Arena.HalfLength - 0.25f, 0f, 0f));
            }

            penKicker.pc.attackDir = 1f;
            penKicker.pc.Teleport(new Vector3(spot.x - 2.2f, 0f, 0f), new Vector3(Arena.HalfLength, 0f, 0f));

            shootoutShotActive = false;
            penStepTimer = 0f;
            Whistle(1);

            if (penAttackingTeam == UserTeam)
            {
                if (touch != null) { touch.goalkeeperMode = false; touch.matchMode = false; }
                cameraRig.matchMode = false;
                cameraRig.goalkeeperRole = false;
                SetHuman(penKicker);
                cameraRig.attackDir = 1f;
                cameraRig.keeper = defTeam.goleiro != null ? defTeam.goleiro.transform : null;
                cameraRig.mode = CameraRig.Modo.AtrasDoJogador;
                cameraRig.Snap();
                shootoutWaitingHuman = true;
                Show("SUA COBRANÇA  •  " + penKicker.Rotulo, penAttackingTeam.cor, 2.0f);
            }
            else
            {
                shootoutWaitingHuman = false;
                if (Human != null && Human.pc != null) { Human.pc.InputEnabled = false; Human.pc.aiControlled = true; }
                if (defTeam == UserTeam && defTeam.goleiro != null)
                {
                    defTeam.goleiro.humanControlled = true;
                    if (touch != null) { touch.matchMode = false; touch.goalkeeperMode = true; }
                    cameraRig.matchMode = false;
                    cameraRig.goalkeeperRole = true;
                    cameraRig.player = penKicker.transform;
                    cameraRig.keeper = defTeam.goleiro.transform;
                    cameraRig.mode = CameraRig.Modo.Goleiro;
                    cameraRig.Snap();
                    Show("DEFENDA O PÊNALTI!  •  " + penKicker.Rotulo, defTeam.cor, 2.0f);
                }
            }
        }

        void UpdatePenaltyShootout(float dt)
        {
            penStepTimer += dt;
            if (!shootoutShotActive)
            {
                if (shootoutWaitingHuman)
                {
                    if (penStepTimer > 12f && penKicker != null && penKicker.pc != null)
                    {
                        shootoutWaitingHuman = false;
                        shootoutShotActive = true;
                        penStepTimer = 0f;
                        float z = (Random.value < 0.5f ? -1f : 1f) * Random.Range(1.1f, Arena.GoalHalfWidth - 0.5f);
                        penKicker.pc.AIShoot(TipoChute.Colocado, 0.72f, z);
                    }
                    return;
                }
                // Cobrança da IA após breve preparação
                if (penStepTimer >= 1.45f && penKicker != null && penKicker.pc != null)
                {
                    shootoutShotActive = true;
                    penStepTimer = 0f;
                    float z = (Random.value < 0.5f ? -1f : 1f) * Random.Range(0.9f, Arena.GoalHalfWidth - 0.35f);
                    TipoChute tc = Random.value < 0.55f ? TipoChute.Colocado : TipoChute.Forte;
                    penKicker.pc.AIShoot(tc, Random.Range(0.62f, 0.88f), z);
                }
                return;
            }

            // Avalia o desfecho da cobrança (gol, defesa, trave/fora ou bola amortecida)
            Vector3 b = BallPos;
            float R = Arena.BallRadius;
            if (b.x > Arena.HalfLength + R && Mathf.Abs(b.z) < Arena.GoalHalfWidth - R * 0.45f && b.y < Arena.GoalHeight - R * 0.25f)
            {
                FinishShootoutKick(true);
                return;
            }
            bool outOrSaved = ball.IsHeld || b.x > Arena.HalfLength + R || Mathf.Abs(b.z) > Arena.HalfWidth ||
                              (penStepTimer > 0.7f && (BallVel.magnitude < 0.8f || BallVel.x < -0.5f)) || penStepTimer > 4.2f;
            if (outOrSaved)
            {
                FinishShootoutKick(false);
            }
        }

        void FinishShootoutKick(bool scored)
        {
            shootoutShotActive = false;
            if (penAttackingTeam.indice == 0)
            {
                penKicksA++;
                if (scored) Times[0].penaltisConvertidos++;
                penHistoryA += scored ? "● " : "○ ";
            }
            else
            {
                penKicksB++;
                if (scored) Times[1].penaltisConvertidos++;
                penHistoryB += scored ? "● " : "○ ";
            }

            if (scored)
            {
                Whistle(1);
                if (ProceduralAudio.Instance != null) ProceduralAudio.Instance.CrowdReaction(1f);
                if (ParticleEffectsManager.Instance != null && ball != null) ParticleEffectsManager.Instance.PlayGoalCelebration(ball.transform.position);
                Show("GOL DE PÊNALTI!  •  " + penKicker.Rotulo, penAttackingTeam.cor, 1.8f);
            }
            else if (!ball.IsHeld)
            {
                Show("PRA FORA!  •  " + penKicker.Rotulo, UiKit.Yellow, 1.8f);
            }

            penTurn++;
            if (IsShootoutClinched())
            {
                StartCoroutine(DelayedEndShootout());
            }
            else
            {
                StartCoroutine(DelayedNextShootoutKick());
            }
        }

        bool IsShootoutClinched()
        {
            int sA = Times[0].penaltisConvertidos;
            int sB = Times[1].penaltisConvertidos;
            if (penKicksA <= 5 && penKicksB <= 5 && (penKicksA < 5 || penKicksB < 5))
            {
                int remA = 5 - penKicksA;
                int remB = 5 - penKicksB;
                if (sA > sB + remB) return true;
                if (sB > sA + remA) return true;
                return false;
            }
            return penKicksA == penKicksB && sA != sB;
        }

        System.Collections.IEnumerator DelayedNextShootoutKick()
        {
            yield return new WaitForSeconds(2.1f);
            if (Active && Phase == Fase.DisputaPenaltis) SetupNextShootoutKick();
        }

        System.Collections.IEnumerator DelayedEndShootout()
        {
            yield return new WaitForSeconds(2.3f);
            if (Active) EndShootout();
        }

        void EndShootout()
        {
            foreach (var t in Times)
            {
                if (t.goleiro != null) { t.goleiro.humanControlled = false; t.goleiro.side = -t.attackDir; }
                foreach (var m in t.jogadores) if (m.pc != null) { m.pc.attackDir = t.attackDir; m.pc.InputEnabled = false; m.pc.aiControlled = true; }
            }
            if (touch != null) { touch.goalkeeperMode = false; touch.matchMode = true; }
            cameraRig.matchMode = true;
            cameraRig.goalkeeperRole = false;
            shootoutFinished = true;
            Phase = Fase.Fim;
            phaseTime = 2.6f;
            Whistle(3);
            var winner = Times[0].penaltisConvertidos > Times[1].penaltisConvertidos ? Times[0] : Times[1];
            if (ProceduralAudio.Instance != null) ProceduralAudio.Instance.CrowdReaction(1f);
            Show("VENCEDOR NOS PÊNALTIS: " + winner.nome.ToUpper(), winner.cor, 3.5f);
        }

        public void RequestRestartMatch() { if (OnRestartRequested != null) OnRestartRequested(); }
        public void RequestExit() { if (OnExitRequested != null) OnExitRequested(); }
    }
}
