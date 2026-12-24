using System;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Craquez
{
    /// <summary>
    /// Sistema Completo de Física, Posicionamento, Motion Warping e Defesa dos Goleiros (GK System):
    /// - Camada 1: Root com CapsuleCollider na Layer PlayerBody (ignora colisão direta com a Bola para não rebater de forma artificial;
    ///   ajusta a cápsula horizontalmente durante o voo para não flutuar em pé nem afundar no chão).
    /// - Camada 2 & 3: Rig Mixamo com MixamoBoneSockets (`Foot_R`, `Foot_L`, `Hand_R`, `Hand_L`, `Chest`, `GK_CatchSocket`).
    /// - Posicionamento em Arco (GK_Alert): Strafe/Sidestep sobre a bissetriz entre o centro do gol e a bola, encarando a bola.
    /// - Predição Matemática do Ponto de Interceptação (`TimeToImpact`, `DeltaX`, `HeightY`).
    /// - Seleção Automática de Animação Mixamo por Quadrante:
    ///     * Perto do corpo (`|DeltaX| < 0.6m`): `GK_Catch` (peito/mãos) ou `GK_FootSave` (rasteira).
    ///     * Distância média/longa (`0.6m <= |DeltaX| <= 2.8m`): `Dive_Low` (`Y < 0.6m`), `Dive_Mid` (`0.6m <= Y <= 1.4m`) ou `Dive_High` (`Y > 1.4m`).
    /// - Física do Salto (Dive Impulse + Motion Warping): Impulso controlado na janela de propulsão (`0.10` a `0.45` do tempo normalizado).
    /// - Resolução da Defesa (Encaixe no `GK_CatchSocket` vs. Espalmada direcionada para as laterais/linha de fundo com redução de 50%–70% da energia cinética).
    /// </summary>
    public class GoalkeeperAI : MonoBehaviour
    {
        public enum Estado
        {
            Posicionando = 0, // GK_Alert (Strafe/Sidestep sobre o arco da bissetriz)
            Defendendo = 1,   // GK_Diving / GK_Saving (Janela ativa de salto e interceptação)
            Recuperando = 2,  // GK_GettingUp (Retorno à base em pé)
            ComBola = 3       // GK_HoldingBall (Bola encaixada no GK_CatchSocket)
        }

        public enum QuadranteDefesa
        {
            Nenhum = 0,
            GK_Catch,
            GK_FootSave,
            Dive_Low,
            Dive_Mid,
            Dive_High
        }

        public BallPhysics ball;

        [Header("Lado do campo")]
        [Tooltip("+1 = defende o gol em +X (treino); -1 = defende o gol em -X.")]
        public float side = 1f;
        [Tooltip("Distância do gol em que sai para pegar bola solta e lenta.")]
        public float sweepRange = 9.2f;
        /// <summary>Partida: distância do adversário mais próximo de um ponto (para decidir sair do gol).</summary>
        [NonSerialized] public Func<Vector3, float> opponentDistance;
        /// <summary>Partida: companheiro para quem repor a bola (null = direção aleatória para o campo).</summary>
        [NonSerialized] public Func<Vector3?> distributionTarget;
        /// <summary>Regra 12 (recuo deliberado com o pé): impede o goleiro de usar as mãos, jogando com os pés.</summary>
        [NonSerialized] public bool forbidHands;
        /// <summary>Verdadeiro quando este é o goleiro do time do usuário na partida (permite reposição manual e saída com △).</summary>
        [NonSerialized] public bool userTeamKeeper;
        /// <summary>Comando de saída do goleiro na defesa (segurar △ / Y no estilo eFootball).</summary>
        [NonSerialized] public bool externalRushRequest;
        /// <summary>Direção mirada pelo usuário ao repor a bola com o goleiro.</summary>
        [NonSerialized] public Vector3 userAimDir;
        public Vector3 Velocity { get { return velocity; } }
        public bool HoldingBall { get { return State == Estado.ComBola && ball != null && ball.IsHeld; } }
        public float HeldDuration { get { return HoldingBall ? stateTime : 0f; } }
        Vector3 Out { get { return new Vector3(-Mathf.Sign(side), 0f, 0f); } }

        public bool InsideOwnPenaltyArea(Vector3 p)
        {
            float sgn = Mathf.Sign(side);
            float depthFromGoalLine = Arena.HalfLength - p.x * sgn;
            return depthFromGoalLine >= -1.5f && depthFromGoalLine <= 16.5f && Mathf.Abs(p.z) <= 20.16f;
        }

        [Header("Física de Locomoção e Arco (GK_Alert)")]
        public float maxShuffleSpeed = 4.5f;
        [Tooltip("Velocidade real (m/s) da passada de cada clipe do blend 2D, calibrada no CraquezSetup.")]
        public float locoShuffleSpeed = 1.45f, locoWalkSpeed = 1.4f, locoRunSpeed = 3.8f, locoBackSpeed = 1.5f;
        public float shuffleAcceleration = 18f;
        public float shuffleDeceleration = 25f;

        [Header("Física do Salto (Dive Impulse + Motion Warping)")]
        public float maxDiveTravel = 2.8f;      // Alcance lateral máximo (0.6m <= |DeltaX| <= 2.8m)
        public float maxDiveSpeed = 7.4f;       // Explosão/velocidade máxima no impulso (m/s)
        [Tooltip("Raio da Esfera de Interceptação das Luvas centrada no ponto médio entre Hand_L e Hand_R.")]
        public float handReach = 0.28f;

        [Header("Controle Humano (Modo Goleiro)")]
        public bool humanControlled;
        public Transform cameraTransform;
        bool prevDive, prevJump, prevBlock, prevSlide;
        bool shotInFlight;

        /// <summary>true = encaixou (GK_HoldingBall), false = espalmou/rebateu para lateral ou linha de fundo.</summary>
        public event Action<bool> OnSave;

        public Estado State { get; private set; }
        public QuadranteDefesa ActiveQuadrant { get; private set; }
        public MixamoBoneSockets Sockets { get { return sockets; } }

        Animator anim;
        MixamoBoneSockets sockets;
        CapsuleCollider bodyCapsule;
        Rigidbody rootBody;
        FootGrounder grounder;

        Transform lHand, rHand, lFore, rFore, chest, hips, lFoot, rFoot;
        Vector3 velocity;
        float reactAt = -1f;
        float stateTime;
        bool resolved;
        float ikWeight;
        float recoverTime = 0.6f;
        Vector3 ikTarget;

        // Dados de Predição e Motion Warping do Salto
        Vector3 diveFrom, diveTo, predictedHitPoint;
        float timeToImpact;
        float diveStart, diveDuration, diveHeight;
        public bool diving;
        float diveSide; // +1 = Direita do goleiro, -1 = Esquerda do goleiro
        float gkSplashTimer;
        bool gkSplashLeft;
        float lastFootstepTime;

        static readonly int LateralHash = Animator.StringToHash("Lateral");
        static readonly int ForwardHash = Animator.StringToHash("Forward");
        static readonly int AlertHash = Animator.StringToHash("Alert");
        static readonly int MirrorHash = Animator.StringToHash("Mirror");
        static readonly int DiveSpeedHash = Animator.StringToHash("DiveSpeed");
        bool hasAlertParam;
        bool arcSettled;
        string pendingGesture;
        float gestureHoldUntil;
        float nextOrientAt = 6f;

        Vector3 GoalCenter { get { return new Vector3(Mathf.Sign(side) * Arena.HalfLength, 0f, 0f); } }

        void Awake()
        {
            Arena.ConfigurePhysicsLayers();
            ConfigureLayer1Capsule();

            // Seleciona explicitamente o Animator Humanoid com controlador (no filho "Modelo"),
            // evitando qualquer Animator vazio na raiz do GameObject.
            var anims = GetComponentsInChildren<Animator>(true);
            foreach (var a in anims)
                if (a != null && a.isHuman && a.runtimeAnimatorController != null) { anim = a; break; }
            if (anim == null)
                foreach (var a in anims)
                    if (a != null && a.isHuman) { anim = a; break; }
            if (anim == null) anim = GetComponentInChildren<Animator>();

            sockets = GetComponent<MixamoBoneSockets>();
            if (sockets == null) sockets = gameObject.AddComponent<MixamoBoneSockets>();
            sockets.InitializeSockets();

            if (anim != null)
            {
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var relay = anim.GetComponent<IKRelay>();
                if (relay == null) relay = anim.gameObject.AddComponent<IKRelay>();
                relay.onIK = OnIK;

                if (anim.runtimeAnimatorController != null)
                {
                    foreach (var par in anim.parameters)
                        if (par.nameHash == AlertHash && par.type == AnimatorControllerParameterType.Float) hasAlertParam = true;
                }

                // Remove quaisquer SphereColliders brutos residuais nos ossos (evita "mãos de alface" e rebotes aleatórios)
                foreach (var c in anim.GetComponentsInChildren<Collider>(true))
                {
                    if (c.gameObject != gameObject) Destroy(c);
                }
            }

            lHand = sockets.Hand_L;
            rHand = sockets.Hand_R;
            lFore = sockets.ForeArm_L;
            rFore = sockets.ForeArm_R;
            chest = sockets.Chest;
            hips = sockets.Hips;
            lFoot = sockets.Toe_L != null ? sockets.Toe_L : sockets.Foot_L;
            rFoot = sockets.Toe_R != null ? sockets.Toe_R : sockets.Foot_R;
        }

        /// <summary>
        /// Camada 1 - Root / Capsule Collider:
        /// Ignora colisão física direta com a Bola (Layer: PlayerBody x Layer: Ball) e ajusta sua orientação durante o voo.
        /// Usa as dimensões do prefab (baseadas na altura real do modelo escalonado).
        /// </summary>
        void ConfigureLayer1Capsule()
        {
            gameObject.layer = Arena.LayerPlayerBody;
            bodyCapsule = GetComponent<CapsuleCollider>();
            if (bodyCapsule == null) bodyCapsule = gameObject.AddComponent<CapsuleCollider>();

            // Usa as dimensões já configuradas no prefab
            if (bodyCapsule.height <= 0.1f || bodyCapsule.center.y <= 0.1f)
            {
                // Fallback: calcula baseado no FootGrounder
                var grounder = GetComponent<FootGrounder>();
                float h = grounder != null ? grounder.height : 1.90f;
                bodyCapsule.direction = 1;
                bodyCapsule.height = h;
                bodyCapsule.center = new Vector3(0f, h * 0.5f, 0f);
                bodyCapsule.radius = 0.25f;
            }

            // Guarda as dimensões originais em pé para restaurar depois do mergulho
            originalCapsuleHeight = bodyCapsule.height;
            originalCapsuleCenter = bodyCapsule.center;
            originalCapsuleRadius = bodyCapsule.radius;

            rootBody = GetComponent<Rigidbody>();
            if (rootBody == null) rootBody = gameObject.AddComponent<Rigidbody>();
            rootBody.isKinematic = true;
            rootBody.useGravity = false;
            rootBody.interpolation = RigidbodyInterpolation.None;

            if (ball != null && ball.Sphere != null)
                Physics.IgnoreCollision(bodyCapsule, ball.Sphere, true);
        }

        float originalCapsuleHeight = 1.90f;
        float originalCapsuleRadius = 0.25f;
        Vector3 originalCapsuleCenter = new Vector3(0f, 0.95f, 0f);

        /// <summary>
        /// Alterna a cápsula entre vertical (em pé) e horizontalizada durante a ponte (mergulho)
        /// para que o corpo horizontalizado não flutue em pé nem afunde no chão.
        /// Usa as dimensões originais do prefab como base e ajusta o centro para acompanhar o quadril (Hips) durante o mergulho.
        /// </summary>
        void SetCapsuleStanding(bool standing)
        {
            if (bodyCapsule == null) return;
            if (standing)
            {
                bodyCapsule.direction = 1; // Vertical (Y)
                bodyCapsule.radius = originalCapsuleRadius;
                bodyCapsule.height = originalCapsuleHeight;
                bodyCapsule.center = originalCapsuleCenter;
            }
            else
            {
                bodyCapsule.direction = 0; // Horizontal (X - eixo lateral do mergulho)
                // Cápsula horizontalizada: altura = diâmetro original, centro ajustado para a altura do quadril durante o mergulho
                bodyCapsule.radius = originalCapsuleRadius * 0.95f;
                bodyCapsule.height = originalCapsuleHeight * 0.92f; // Ligeiramente menor para não afundar
                bodyCapsule.center = new Vector3(0f, originalCapsuleCenter.y * 0.48f, 0f); // Centro mais baixo durante o mergulho
            }
        }

        /// <summary>
        /// Atualiza o centro da cápsula horizontal durante o mergulho para acompanhar a posição do quadril (Hips),
        /// garantindo que o collider físico acompanhe a malha visual e evite flutuar ou afundar.
        /// </summary>
        void UpdateDiveCapsule()
        {
            if (bodyCapsule == null || !diving || bodyCapsule.direction != 0) return;
            if (hips == null) return;

            // Posição do quadril em coordenadas locais do goleiro
            Vector3 hipsLocal = transform.InverseTransformPoint(hips.position);
            // Ajusta o centro da cápsula para seguir o quadril (apenas Y, mantém X/Z no centro)
            bodyCapsule.center = new Vector3(0f, hipsLocal.y, 0f);
        }

        void OnEnable() { BallPhysics.OnShot += HandleShot; }
        void OnDisable() { BallPhysics.OnShot -= HandleShot; }

        public void ResetTo(Vector3 pos)
        {
            pos.y = 0f;
            transform.position = pos;
            transform.rotation = Quaternion.LookRotation(Out);
            velocity = Vector3.zero;
            State = Estado.Posicionando;
            ActiveQuadrant = QuadranteDefesa.Nenhum;
            reactAt = -1f;
            shotInFlight = false;
            diving = false;
            resolved = false;
            repo = Reposicao.Nenhuma;
            retrieveAt = -1f;
            forbidHands = false;
            ikWeight = 0f;
            SetCapsuleStanding(true);
            if (sockets != null)
            {
                sockets.lockHipsHorizontalInPlace = true;
                sockets.UpdateSockets(0f);
            }
            if (anim != null)
            {
                anim.SetFloat(LateralHash, 0f);
                anim.SetFloat(ForwardHash, 0f);
                anim.SetBool(MirrorHash, false);
                anim.Play("Locomocao", 0, 0f);
            }
        }

        // ------------------------------------------------------------ Predição da Trajetória e Seleção de Quadrante

        void HandleShot(BallPhysics.ShotInfo info)
        {
            if (State == Estado.ComBola || humanControlled) return;
            float sgn = Mathf.Sign(side);
            // Ignora passes lentos ou toques fracos que não constituem finalização rumo a este gol
            if (info.velocity.x * sgn <= 5.5f || info.velocity.magnitude < 6.5f) return;

            var ws = WeatherSystem.Instance;
            Vector3 wind = ws != null ? ws.Wind : Vector3.zero;
            Vector3 hit; float t;
            float planeX = transform.position.x;
            if (!BallPhysics.PredictPlaneCrossing(info.origin, info.velocity, info.spin, wind, planeX, 2.5f, out hit, out t)) return;
            if (t <= 0.04f || t > 2.4f) return;
            if (Mathf.Abs(hit.z) > Arena.GoalHalfWidth + 2.2f || hit.y > Arena.GoalHeight + 1.3f) return;

            shotInFlight = true;
            float reaction = Random.Range(0.14f, 0.22f);
            if (ws != null && ws.P != null) reaction += ws.P.gkReaction * 0.75f;

            // Acompanha em pé no início de chutes de longa distância e inicia o mergulho/salto
            // na janela certa (~0,42 s antes da chegada), evitando cair antes de a bola chegar.
            float waitBeforeDive = Mathf.Max(reaction, t - 0.42f);
            reactAt = Time.time + Mathf.Min(waitBeforeDive, Mathf.Max(0.06f, t - 0.10f));
            resolved = false;
        }

        /// <summary>
        /// Calcula matematicamente onde e em quantos segundos (TimeToImpact) a bola cruzará o plano de defesa,
        /// e seleciona a animação do Mixamo pelo quadrante (DeltaX e HeightY).
        /// </summary>
        void React()
        {
            reactAt = -1f;
            if (ball == null || ball.IsHeld || State == Estado.ComBola || humanControlled) return;
            float sgn = Mathf.Sign(this.side);
            Vector3 bp = ball.Body.position;
            Vector3 bv = ball.Velocity;
            // Não pula se a bola parou, foi desviada para longe ou ainda está sendo conduzida nos pés do atacante
            if (bv.x * sgn <= 4.5f || bv.magnitude < 5.5f) { shotInFlight = false; return; }
            float nearOpp = opponentDistance != null ? opponentDistance(bp) : 99f;
            if (nearOpp < 1.35f && Time.time - ball.LastKickTime > 0.25f) { shotInFlight = false; return; }

            var ws = WeatherSystem.Instance;
            Vector3 wind = ws != null ? ws.Wind : Vector3.zero;
            Vector3 hit; float tImpact;
            Vector3 pos = transform.position;

            if (!BallPhysics.PredictPlaneCrossing(bp, bv, ball.Body.angularVelocity, wind, pos.x, 2.4f, out hit, out tImpact))
                return;
            if (tImpact <= 0.02f || Mathf.Abs(hit.z) > Arena.GoalHalfWidth + 1.2f || hit.y > Arena.GoalHeight + 0.85f)
                return; // Bola claramente para fora: apenas acompanha

            // Ainda falta tempo suficiente para o goleiro se deslocar em pé antes de mergulhar
            if (tImpact > 0.56f)
            {
                reactAt = Time.time + Mathf.Clamp(tImpact - 0.42f, 0.06f, 0.45f);
                return;
            }

            timeToImpact = Mathf.Max(0.08f, tImpact);
            predictedHitPoint = hit;
            ikTarget = hit;

            // Deslocamento lateral no referencial do goleiro (DeltaX) e altura prevista (HeightY)
            float deltaX = Vector3.Dot(hit - pos, transform.right);
            float absDeltaX = Mathf.Abs(deltaX);
            float heightY = hit.y;
            float diveDir = Mathf.Sign(deltaX == 0f ? 1f : deltaX);

            // --- Seleção Automática de Animação Mixamo por Quadrante:
            // 1. Perto do corpo (|DeltaX| < 0.60m): GK_Catch (peito/mãos) ou GK_FootSave (rasteira)
            if (absDeltaX < 0.60f)
            {
                if (heightY < 0.35f)
                {
                    // GK_FootSave only for very low balls very close to body (< 0.35m height, < 0.60m lateral)
                    ActiveQuadrant = QuadranteDefesa.GK_FootSave;
                    StartQuadrantSave(ActiveQuadrant, diveDir, Mathf.Clamp(absDeltaX, 0.1f, 0.45f), Mathf.Clamp(timeToImpact, 0.20f, 0.45f), 0f);
                }
                else if (heightY <= 1.65f)
                {
                    // GK_Catch for low-to-mid height balls near body (0.35m - 1.65m)
                    ActiveQuadrant = QuadranteDefesa.GK_Catch;
                    BeginDefend();
                    diving = false;
                    SetCapsuleStanding(true);
                    PlayCatchBlock();
                }
                else
                {
                    // High balls near body: vertical jump with lateral adjustment
                    ActiveQuadrant = QuadranteDefesa.Dive_High;
                    StartJump(deltaX * 0.65f, Mathf.Clamp(timeToImpact, 0.24f, 0.55f), Mathf.Clamp(heightY - 1.65f, 0.25f, 0.75f));
                }
                return;
            }

            // 2. Distância média/longa (0.60m <= |DeltaX| <= 2.8m+): Dive_Low, Dive_Mid ou Dive_High
            if (heightY < 0.6f)
                ActiveQuadrant = QuadranteDefesa.Dive_Low;
            else if (heightY <= 1.4f)
                ActiveQuadrant = QuadranteDefesa.Dive_Mid;
            else
                ActiveQuadrant = QuadranteDefesa.Dive_High;

            // Bola alta com deslocamento lateral moderado (<= 1.35m): usa salto vertical com impulsão (GK_Salto)
            if (ActiveQuadrant == QuadranteDefesa.Dive_High && absDeltaX <= 1.35f)
            {
                float jumpLateral = Mathf.Clamp(deltaX * 0.78f, -1.1f, 1.1f);
                StartJump(jumpLateral, Mathf.Clamp(timeToImpact, 0.28f, 0.58f), Mathf.Clamp(heightY - 1.85f, 0.08f, 0.48f));
                return;
            }

            // No voo as mãos alcançam ~0.78m além do centro do quadril; o Motion Warping desloca a cápsula até o alcance físico
            float wantedTravel = Mathf.Clamp(absDeltaX - 0.72f, 0.25f, maxDiveTravel);
            float maxReachableInTime = maxDiveSpeed * Mathf.Max(timeToImpact, 0.18f);
            float travel = Mathf.Min(wantedTravel, maxReachableInTime);

            float targetApexY = ActiveQuadrant == QuadranteDefesa.Dive_Low
                ? Mathf.Clamp(heightY * 0.25f, 0.02f, 0.16f)
                : (ActiveQuadrant == QuadranteDefesa.Dive_Mid
                    ? Mathf.Clamp(heightY - 0.55f, 0.16f, 0.58f)
                    : Mathf.Clamp(heightY - 0.65f, 0.48f, 0.92f));

            StartQuadrantSave(ActiveQuadrant, diveDir, travel, Mathf.Clamp(timeToImpact, 0.24f, 0.65f), targetApexY);
        }

        void PlayCatchBlock()
        {
            if (anim != null)
            {
                anim.SetBool(MirrorHash, false);
                anim.CrossFadeInFixedTime("GK_Defesa", 0.06f);
            }
        }

        void BeginDefend()
        {
            State = Estado.Defendendo;
            stateTime = 0f;
            resolved = false;
            if (sockets != null) sockets.lockHipsHorizontalInPlace = false;
        }

        void StartQuadrantSave(QuadranteDefesa quadrant, float side, float travel, float duration, float apexHeight)
        {
            BeginDefend();
            diving = true;
            diveSide = side;
            diveFrom = transform.position;
            diveTo = diveFrom + transform.right * (side * travel);
            // Garante que o goleiro não atravesse as traves durante o Motion Warping
            diveTo.z = Mathf.Clamp(diveTo.z, -Arena.GoalHalfWidth + 0.35f, Arena.GoalHalfWidth - 0.35f);
            diveDuration = Mathf.Max(0.20f, duration);
            diveHeight = apexHeight;
            diveStart = Time.time;

            SetCapsuleStanding(quadrant == QuadranteDefesa.GK_FootSave);

            // Particle: Dive dust
            if (ParticleEffectsManager.Instance != null)
            {
                ParticleEffectsManager.Instance.PlayGoalkeeperDive(diveFrom, transform.right * side, Mathf.Clamp01(travel / maxDiveTravel));
            }

            if (anim != null)
            {
                anim.SetBool(MirrorHash, side < 0f);
                if (quadrant == QuadranteDefesa.GK_FootSave)
                {
                    anim.CrossFadeInFixedTime("GK_Carrinho", 0.05f, 0, 0.02f);
                }
                else
                {
                    // Ajusta a velocidade da animação para que a janela de extensão máxima (center 0.40) coincida com TimeToImpact
                    // Extension window is 0.35-0.45, center at 0.40 normalized time
                    float animSpeed = Mathf.Clamp(0.40f / Mathf.Max(0.16f, duration), 0.85f, 2.1f);
                    anim.SetFloat(DiveSpeedHash, animSpeed);
                    anim.CrossFadeInFixedTime("GK_Mergulho", 0.05f, 0, 0.02f);
                }
            }
        }

        void StartJump(float lateralOffset, float duration, float height)
        {
            BeginDefend();
            diving = true;
            diveSide = Mathf.Sign(lateralOffset == 0f ? 1f : lateralOffset);
            diveFrom = transform.position;
            diveTo = diveFrom + transform.right * lateralOffset;
            diveDuration = Mathf.Max(0.22f, duration);
            diveHeight = height;
            diveStart = Time.time;
            SetCapsuleStanding(true);

            // Particle: Jump/Dive dust
            if (ParticleEffectsManager.Instance != null)
            {
                ParticleEffectsManager.Instance.PlayGoalkeeperDive(diveFrom, transform.right * diveSide, Mathf.Clamp01(Mathf.Abs(lateralOffset) / maxDiveTravel));
            }

            if (anim != null)
            {
                anim.SetBool(MirrorHash, lateralOffset < 0f);
                string jumpState = Mathf.Abs(lateralOffset) < 0.45f ? "GK_Soco" : "GK_Salto";
                anim.CrossFadeInFixedTime(jumpState, 0.07f, 0, 0.05f);
            }
        }

        // ------------------------------------------------------------ Controle Humano (Modo Goleiro)

        Vector3 HumanStickWorld()
        {
            Vector2 mv = InputBridge.Move;
            Vector3 f = Vector3.forward, r = Vector3.right;
            if (cameraTransform != null)
            {
                f = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
                r = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;
            }
            return f * mv.y + r * mv.x;
        }

        void UpdateHuman(float dt)
        {
            ikWeight = Mathf.MoveTowards(ikWeight, 0f, dt * 3f);
            Vector3 stick = HumanStickWorld();
            bool dive = InputBridge.Shoot, jump = InputBridge.Chip, block = InputBridge.Finesse, slide = InputBridge.SlideTackle;
            bool diveDown = dive && !prevDive, jumpDown = jump && !prevJump, blockDown = block && !prevBlock, slideDown = slide && !prevSlide;
            prevDive = dive; prevJump = jump; prevBlock = block; prevSlide = slide;

            float predictedY = 0.8f;
            float predictedTime = 0.40f;
            if (ball != null && shotInFlight && !ball.IsHeld)
            {
                var ws = WeatherSystem.Instance;
                Vector3 hit; float t;
                if (BallPhysics.PredictPlaneCrossing(ball.Body.position, ball.Velocity, ball.Body.angularVelocity,
                        ws != null ? ws.Wind : Vector3.zero, transform.position.x, 2.5f, out hit, out t))
                {
                    predictedY = hit.y;
                    predictedTime = Mathf.Clamp(t, 0.24f, 0.55f);
                    ikTarget = hit;
                }
            }

            if (diveDown)
            {
                float lat = Vector3.Dot(stick, transform.right);
                if (Mathf.Abs(lat) < 0.22f)
                {
                    ActiveQuadrant = QuadranteDefesa.GK_Catch;
                    BeginDefend();
                    diving = false;
                    PlayCatchBlock();
                    if (ball != null) ikTarget = ball.transform.position;
                }
                else
                {
                    ActiveQuadrant = predictedY < 0.6f ? QuadranteDefesa.Dive_Low : (predictedY <= 1.4f ? QuadranteDefesa.Dive_Mid : QuadranteDefesa.Dive_High);
                    float travel = Mathf.Lerp(0.75f, maxDiveTravel, Mathf.Clamp01(Mathf.Abs(lat)));
                    float apex = Mathf.Clamp(predictedY - 0.5f, 0.1f, 1.05f);
                    StartQuadrantSave(ActiveQuadrant, Mathf.Sign(lat), travel, predictedTime, apex);
                }
                return;
            }
            if (jumpDown)
            {
                ActiveQuadrant = QuadranteDefesa.Dive_High;
                StartJump(Vector3.Dot(stick, transform.right) * 0.7f, 0.42f, 0.55f);
                return;
            }
            if (blockDown)
            {
                ActiveQuadrant = QuadranteDefesa.GK_Catch;
                BeginDefend();
                diving = false;
                PlayCatchBlock();
                if (ball != null) ikTarget = ball.transform.position;
                return;
            }
            // Carrinho do goleiro (Slide Tackle) - Botão ○ / B ou deslizar BOTE p/ baixo no toque
            if (slideDown)
            {
                float lat = Vector3.Dot(stick, transform.right);
                if (Mathf.Abs(lat) < 0.22f)
                {
                    // Carrinho reto para frente (pé esticado)
                    ActiveQuadrant = QuadranteDefesa.GK_FootSave;
                    float travel = 0.6f;
                    float apex = 0.05f;
                    StartQuadrantSave(ActiveQuadrant, 1f, travel, 0.3f, apex);
                }
                else
                {
                    // Carrinho lateral
                    ActiveQuadrant = QuadranteDefesa.GK_FootSave;
                    float travel = Mathf.Lerp(0.75f, maxDiveTravel * 0.7f, Mathf.Clamp01(Mathf.Abs(lat)));
                    float apex = 0.05f;
                    StartQuadrantSave(ActiveQuadrant, Mathf.Sign(lat), travel, 0.3f, apex);
                }
                return;
            }

            float max = InputBridge.Sprint ? 6.2f : maxShuffleSpeed;
            Vector3 desired = stick * max;
            float accel = desired.magnitude < velocity.magnitude ? shuffleDeceleration : shuffleAcceleration;
            velocity = Vector3.MoveTowards(velocity, desired, accel * dt);

            Vector3 p = transform.position + velocity * dt;
            Vector3 g = GoalCenter;
            float sg = Mathf.Sign(side);
            p.x = g.x - sg * Mathf.Clamp((g.x - p.x) * sg, 0.3f, 16.5f);
            p.z = Mathf.Clamp(p.z, -20f, 20f);
            p.y = 0f;

            // Evita sobreposição com outros jogadores
            p = ResolvePlayerCollisions(p);

            transform.position = p;

            // Footstep sounds/particles for human-controlled goalkeeper
            float gkSpeed = velocity.magnitude;
            if (gkSpeed > 1.0f && Time.time - lastFootstepTime > 0.35f)
            {
                float stepInterval = gkSpeed > maxShuffleSpeed * 0.8f ? 0.3f : 0.4f;
                if (Time.time - lastFootstepTime > stepInterval)
                {
                    Vector3 footPos = gkSplashLeft
                        ? (sockets != null ? sockets.LeftFootContactPosition : transform.position - transform.right * 0.14f)
                        : (sockets != null ? sockets.RightFootContactPosition : transform.position + transform.right * 0.14f);

                    if (ParticleEffectsManager.Instance != null)
                        ParticleEffectsManager.Instance.PlayFootstepDust(footPos, gkSpeed);

                    if (AudioManager.Instance != null)
                        AudioManager.Instance.PlayFootstep(footPos, gkSpeed, gkSpeed > maxShuffleSpeed * 0.8f);

                    lastFootstepTime = Time.time;
                    gkSplashLeft = !gkSplashLeft;
                }
            }

            if (ball != null)
            {
                Vector3 look = ball.transform.position - p; look.y = 0f;
                if (look.sqrMagnitude > 0.01f && Vector3.Dot(look.normalized, Out) > 0.1f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(look), 420f * dt);
            }

            if (ball != null && !ball.IsHeld &&
                Vector3.Distance(ball.transform.position, transform.position + transform.forward * 0.4f) < 0.75f &&
                ball.Velocity.magnitude < 5.5f && ball.transform.position.y < 1.6f)
            {
                Grab();
            }
        }

        // ------------------------------------------------------------ Máquina de Estados Principal

        void Update()
        {
            float dt = Time.deltaTime;
            stateTime += dt;

            if (ball != null && ball.Sphere != null && bodyCapsule != null)
                Physics.IgnoreCollision(bodyCapsule, ball.Sphere, true);

            if (reactAt > 0f && Time.time >= reactAt) React();
            UpdateDistribution();

            switch (State)
            {
                case Estado.Posicionando:
                    if (humanControlled) UpdateHuman(dt);
                    else UpdateArcPositioning(dt);
                    break;

                case Estado.Defendendo:
                    UpdateDefending(dt);
                    break;

                case Estado.Recuperando:
                    velocity = Vector3.zero;
                    ikWeight = Mathf.MoveTowards(ikWeight, 0f, dt * 3.5f);
                    if (stateTime > recoverTime)
                    {
                        State = Estado.Posicionando;
                        ActiveQuadrant = QuadranteDefesa.Nenhum;
                        stateTime = 0f;
                        SetCapsuleStanding(true);
                        if (sockets != null) sockets.lockHipsHorizontalInPlace = true;
                        if (anim != null) anim.SetBool(MirrorHash, false);
                        if (!string.IsNullOrEmpty(pendingGesture))
                        {
                            string g = pendingGesture;
                            pendingGesture = null;
                            PlayGesture(g);
                        }
                    }
                    break;

                case Estado.ComBola:
                    if (repo == Reposicao.Arremesso || repo == Reposicao.Chutao || diving)
                        velocity = Vector3.zero;
                    ikWeight = Mathf.MoveTowards(ikWeight, 0f, dt * 6f);
                    if (diving && stateTime > 0.95f && repo == Reposicao.Nenhuma)
                    {
                        diving = false;
                        SetCapsuleStanding(true);
                        if (anim != null) anim.CrossFadeInFixedTime("GK_Levantar", 0.25f);
                    }
                    if (sockets != null) sockets.UpdateSockets(0f);
                    if (ball != null && ball.IsHeld && sockets != null && sockets.GK_CatchSocket != null)
                        ikTarget = sockets.GK_CatchSocket.position;
                    break;
            }

            if (anim != null)
            {
                if (!anim.enabled) anim.enabled = true;
                if (velocity.sqrMagnitude < 0.002f) velocity = Vector3.zero;
                if (hasAlertParam)
                {
                    float ballDist = ball != null
                        ? Vector3.Distance(new Vector3(ball.transform.position.x, 0f, ball.transform.position.z), GoalCenter)
                        : 50f;
                    float targetAlert = (State == Estado.ComBola) ? 0f : Mathf.InverseLerp(34f, 20f, ballDist);
                    anim.SetFloat(AlertHash, targetAlert, 0.22f, dt);
                }
                LocomotionAnim.Drive2D(anim, LateralHash, ForwardHash, 0, velocity, transform, locoWalkSpeed, locoRunSpeed, locoShuffleSpeed, locoBackSpeed, dt, 0.045f);
            }

            bool ready = State == Estado.Posicionando && !diving;
            if (grounder == null) grounder = GetComponent<FootGrounder>();
            if (grounder != null)
                grounder.grounding = ready || (State == Estado.Defendendo && !diving) || (State == Estado.ComBola && !diving);

            // Não força IK estático nos braços durante o posicionamento normal para preservar GK_Pronto/DeslocarEsq/Dir

            // Passadas e respingos do goleiro em poças d'água
            gkSplashTimer -= dt;
            var pfGk = PuddleField.Instance;
            float gkDepth;
            if (pfGk != null && velocity.magnitude > 0.8f && gkSplashTimer <= 0f && pfGk.SurfaceAt(transform.position, out gkDepth) != Superficie.Grama)
            {
                gkSplashLeft = !gkSplashLeft;
                Vector3 foot = gkSplashLeft
                    ? (sockets != null ? sockets.LeftFootContactPosition : transform.position - transform.right * 0.14f)
                    : (sockets != null ? sockets.RightFootContactPosition : transform.position + transform.right * 0.14f);
                pfGk.FootStep(foot, Mathf.Clamp01(velocity.magnitude / maxShuffleSpeed) * Mathf.Max(0.4f, gkDepth));
                gkSplashTimer = Mathf.Lerp(0.38f, 0.20f, Mathf.Clamp01(velocity.magnitude / maxShuffleSpeed));
            }
        }

        float nextThreatScan;

        /// <summary>
        /// Posicionamento em Arco (Bissetriz do Gol - GK_Alert) + Leitura Proativa de Ameaças:
        /// - Fecha o ângulo sobre a bissetriz;
        /// - Intercepta cruzamentos na pequena área (GK_Salto / GK_Soco);
        /// - Reage a cabeçadas, desvios e bolas enfiadas (mesmo sem OnShot);
        /// - Sai nos pés do atacante no 1x1 ou quando o usuário segura △ (Saída do Goleiro eFootball).
        /// </summary>
        void UpdateArcPositioning(float dt)
        {
            ikWeight = Mathf.MoveTowards(ikWeight, 0f, dt * 3f);
            if (ball == null) return;

            Vector3 bp = ball.transform.position;
            Vector3 bv = ball.IsHeld ? Vector3.zero : ball.Velocity;
            Vector3 g = GoalCenter;
            float sgn = Mathf.Sign(side);
            Vector3 toBall = bp - g; toBall.y = 0f;
            float dist = toBall.magnitude;

            // 1) Leitura contínua de finalizações desviadas, cabeçadas e rebotes rumo ao gol
            // NUNCA aciona mergulho enquanto o atacante ainda está conduzindo a bola nos pés (antes de chutar!)
            if (!ball.IsHeld && reactAt < 0f && Time.time >= nextThreatScan)
            {
                nextThreatScan = Time.time + 0.06f;
                float nearOppThreat = opponentDistance != null ? opponentDistance(bp) : 99f;
                bool recentlyKicked = Time.time - ball.LastKickTime < 1.6f;
                bool clearlyFreeShot = (nearOppThreat > 1.55f || bp.y > 0.55f) && bv.x * sgn > 8.5f && bv.magnitude > 9.5f;
                if (dist < 32f && ((recentlyKicked && bv.x * sgn > 6.5f && bv.magnitude > 7.5f) || clearlyFreeShot))
                {
                    var ws = WeatherSystem.Instance;
                    Vector3 wind = ws != null ? ws.Wind : Vector3.zero;
                    Vector3 hit; float tHit;
                    if (BallPhysics.PredictPlaneCrossing(bp, bv, ball.Body.angularVelocity, wind, transform.position.x, 1.35f, out hit, out tHit))
                    {
                        if (tHit > 0.05f && tHit < 0.62f && Mathf.Abs(hit.z) <= Arena.GoalHalfWidth + 0.9f && hit.y <= Arena.GoalHeight + 0.65f)
                        {
                            shotInFlight = true;
                            resolved = false;
                            float wait = Mathf.Max(0.06f, tHit - 0.40f);
                            reactAt = Time.time + Mathf.Min(wait, Mathf.Max(0.04f, tHit - 0.10f));
                        }
                    }
                }
            }

            // 2) Interceptação aérea de cruzamentos na pequena área / entrada da área
            bool claimingCross = false;
            Vector3 crossSpot = Vector3.zero;
            if (!ball.IsHeld && bp.y > 0.9f && dist < 24f && Mathf.Abs(bv.z) + Mathf.Abs(bv.x) > 3.5f)
            {
                float gAcc = -Physics.gravity.y;
                float disc = bv.y * bv.y + 2f * gAcc * Mathf.Max(0f, bp.y - 2.05f);
                if (disc > 0f)
                {
                    float tHigh = (bv.y + Mathf.Sqrt(disc)) / gAcc;
                    if (tHigh > 0.12f && tHigh < 1.35f)
                    {
                        Vector3 catchPt = bp + new Vector3(bv.x, 0f, bv.z) * tHigh;
                        float depth = Arena.HalfLength - catchPt.x * sgn;
                        if (depth >= -0.5f && depth <= 8.2f && Mathf.Abs(catchPt.z) <= 8.5f)
                        {
                            float dGk = Vector3.Distance(new Vector3(transform.position.x, 0f, transform.position.z), new Vector3(catchPt.x, 0f, catchPt.z));
                            if (dGk / 5.8f <= tHigh + 0.18f)
                            {
                                claimingCross = true;
                                crossSpot = new Vector3(catchPt.x, 0f, catchPt.z);
                                if (dGk < 1.25f && bp.y >= 1.55f && bp.y <= 2.75f && Vector3.Distance(bp, transform.position + Vector3.up * 1.6f) < 1.85f)
                                {
                                    float nearOpp = opponentDistance != null ? opponentDistance(crossSpot) : 9f;
                                    predictedHitPoint = bp;
                                    ikTarget = bp;
                                    float lat = Vector3.Dot(bp - transform.position, transform.right);
                                    ActiveQuadrant = QuadranteDefesa.Dive_High;
                                    if (nearOpp < 1.6f || forbidHands || !InsideOwnPenaltyArea(bp))
                                    {
                                        // Área congestionada: afasta de soco!
                                        StartJump(Mathf.Clamp(lat * 0.5f, -0.4f, 0.4f), 0.36f, 0.42f);
                                        PunchClear(bp);
                                    }
                                    else
                                    {
                                        StartJump(Mathf.Clamp(lat * 0.7f, -0.95f, 0.95f), 0.38f, 0.38f);
                                        Grab();
                                    }
                                    return;
                                }
                            }
                        }
                    }
                }
            }

            // Gesto ativo (GK_Orientar, GK_Frustracao, GK_Espera): permanece plantado sem deslizar, mas interrompe na hora se surgir perigo
            if (Time.time < gestureHoldUntil)
            {
                if (shotInFlight || reactAt > 0f || claimingCross || externalRushRequest || dist < 17f)
                {
                    gestureHoldUntil = 0f;
                    if (anim != null) anim.CrossFadeInFixedTime("Locomocao", 0.14f);
                }
                else
                {
                    velocity = Vector3.zero;
                    Vector3 gLook = bp - transform.position; gLook.y = 0f;
                    if (gLook.sqrMagnitude > 0.01f)
                        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(gLook), 320f * dt);
                    return;
                }
            }

            // Calcula o arco da bissetriz entre o centro do gol e os postes
            Vector3 leftPost = g + new Vector3(0f, 0f, Arena.GoalHalfWidth);
            Vector3 rightPost = g + new Vector3(0f, 0f, -Arena.GoalHalfWidth);
            Vector3 dirCenter = dist > 0.01f ? toBall / dist : Out;
            Vector3 dirBisector = dirCenter;
            if (dist > 1.0f)
            {
                Vector3 toL = (bp - leftPost).normalized;
                Vector3 toR = (bp - rightPost).normalized;
                Vector3 bis = (toL + toR);
                if (bis.sqrMagnitude > 1e-4f) dirBisector = Vector3.Lerp(dirCenter, bis.normalized, 0.5f).normalized;
            }

            Vector3 target;
            if (claimingCross)
            {
                target = crossSpot;
            }
            else if (toBall.x * sgn > -0.5f || dist < 0.5f)
            {
                target = g + new Vector3(-0.55f * sgn, 0f, Mathf.Clamp(bp.z, -2.6f, 2.6f));
            }
            else
            {
                // Avança um pouco mais no arco quando a bola entra na grande área para fechar o ângulo
                float arcScale = dist < 16.5f ? 0.165f : 0.115f;
                float arcRadius = Mathf.Clamp(dist * arcScale, 0.65f, 4.4f);
                target = g + dirBisector * arcRadius;
            }
            if (!claimingCross)
            {
                if ((g.x - target.x) * sgn < 0.42f) target.x = g.x - sgn * 0.42f;
                target.z = Mathf.Clamp(target.z, -Arena.GoalHalfWidth + 0.40f, Arena.GoalHalfWidth - 0.40f);
            }
            target.y = 0f;

            // 3) Saída do gol: bola solta na área, 1x1 cara a cara ou comando manual △ (externalRushRequest)
            bool rushingOut = false;
            if (!ball.IsHeld && !claimingCross && dist < 21f && Time.time >= ownKickIgnoreUntil)
            {
                float nearestOpp = opponentDistance != null ? opponentDistance(bp) : 99f;
                float myDist = Vector3.Distance(transform.position, new Vector3(bp.x, 0f, bp.z));
                bool looseSweep = bp.y < 1.2f && bv.magnitude < 6.5f && dist < sweepRange + 2.5f && myDist / 6.6f < nearestOpp / 7.4f + 0.30f;
                bool manualRush = externalRushRequest && dist < 24f;
                bool oneOnOne = InsideOwnPenaltyArea(bp) && dist < 12.5f && bp.y < 1.0f && bv.magnitude < 9.5f && nearestOpp < 2.2f && myDist < 6.8f;

                if (looseSweep || manualRush || oneOnOne)
                {
                    rushingOut = true;
                    // Fecha a linha entre a bola e o centro do gol
                    Vector3 rushSpot = new Vector3(bp.x, 0f, bp.z) + (bv.magnitude > 1f ? new Vector3(bv.x, 0f, bv.z) * 0.14f : Vector3.zero);
                    if (manualRush)
                        rushSpot.x = Mathf.Clamp(rushSpot.x, -Arena.HalfLength + 0.6f, Arena.HalfLength - 0.6f);
                    target = Vector3.Lerp(rushSpot, g, oneOnOne && !looseSweep && !manualRush ? 0.16f : 0.0f);

                    if (myDist < 0.92f && bp.y < 1.35f)
                    {
                        if (nearestOpp < 1.5f && !forbidHands && InsideOwnPenaltyArea(bp) && InsideOwnPenaltyArea(transform.position))
                        {
                            // Abafamento rápido nos pés do atacante (GK_Carrinho + encaixe!)
                            ActiveQuadrant = QuadranteDefesa.GK_FootSave;
                            Grab();
                            return;
                        }
                        Grab();
                        return;
                    }
                }
            }

            Vector3 toTarget = target - transform.position; toTarget.y = 0f;
            float distToTarget = toTarget.magnitude;
            float enterStop = (rushingOut || claimingCross) ? 0.06f : (dist < 22f ? 0.12f : 0.22f);
            float exitStop = (rushingOut || claimingCross) ? 0.10f : (dist < 22f ? 0.26f : 0.48f);
            if (distToTarget <= enterStop) arcSettled = true;
            else if (arcSettled && distToTarget > exitStop) arcSettled = false;

            bool calmFarWalk = !rushingOut && !claimingCross && dist > 30f;
            float maxSpeed = (rushingOut || claimingCross) ? 6.4f : (calmFarWalk ? 1.85f : maxShuffleSpeed);
            Vector3 desired = (arcSettled && !rushingOut && !claimingCross)
                ? Vector3.zero
                : Vector3.ClampMagnitude(toTarget * (rushingOut ? 4.4f : (calmFarWalk ? 2.4f : 3.4f)), maxSpeed);
            float accel = desired.magnitude < velocity.magnitude ? shuffleDeceleration : (calmFarWalk ? 9f : shuffleAcceleration);
            velocity = Vector3.MoveTowards(velocity, desired, accel * dt);

            // Plantado e bola intermediária: orienta a defesa (GK_Orientar) ou relaxa os braços (GK_Espera) periodicamente
            if (arcSettled && !rushingOut && !claimingCross && !ball.IsHeld && dist > 23f && dist < 48f && Time.time >= nextOrientAt)
            {
                nextOrientAt = Time.time + Random.Range(12f, 20f);
                PlayGesture(dist > 36f && Random.value < 0.45f ? "GK_Espera" : "GK_Orientar");
            }

            Vector3 p = transform.position + velocity * dt;
            // Impede entrar para trás da rede ou atravessar as traves
            if ((g.x - p.x) * sgn < 0.25f && Mathf.Abs(p.z) < Arena.GoalHalfWidth + 0.35f)
                p.x = g.x - sgn * 0.25f;
            p = ResolvePlayerCollisions(p);
            p.y = 0f;
            transform.position = p;

            float gkSpeed = velocity.magnitude;
            if (gkSpeed > 1.0f && Time.time - lastFootstepTime > 0.35f)
            {
                float stepInterval = gkSpeed > maxShuffleSpeed * 0.8f ? 0.28f : 0.38f;
                if (Time.time - lastFootstepTime > stepInterval)
                {
                    Vector3 footPos = gkSplashLeft
                        ? (sockets != null ? sockets.LeftFootContactPosition : transform.position - transform.right * 0.14f)
                        : (sockets != null ? sockets.RightFootContactPosition : transform.position + transform.right * 0.14f);

                    if (ParticleEffectsManager.Instance != null)
                        ParticleEffectsManager.Instance.PlayFootstepDust(footPos, gkSpeed);
                    if (AudioManager.Instance != null)
                        AudioManager.Instance.PlayFootstep(footPos, gkSpeed, gkSpeed > maxShuffleSpeed * 0.8f);

                    lastFootstepTime = Time.time;
                    gkSplashLeft = !gkSplashLeft;
                }
            }

            Vector3 look = bp - transform.position; look.y = 0f;
            if (look.sqrMagnitude < 0.01f) look = Out;
            if (!rushingOut && Vector3.Dot(look.normalized, Out) < 0.1f)
                look = Vector3.Lerp(look.normalized, Out, 0.6f);
            // Com a bola longe, caminha virando naturalmente o corpo na direção da passada (usa GK_Andar em vez de deslizar de lado agachado)
            if (calmFarWalk && gkSpeed > 0.35f)
                look = Vector3.Slerp(look.normalized, velocity.normalized, 0.72f);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(look), 420f * dt);
        }

        void PunchClear(Vector3 bp)
        {
            resolved = true;
            shotInFlight = false;
            float latSign = Mathf.Abs(bp.z) > 0.2f ? Mathf.Sign(bp.z) : (Random.value < 0.5f ? 1f : -1f);
            Vector3 punchDir = (Out * 0.78f + new Vector3(0f, 0.46f, latSign * 0.55f)).normalized;
            float spd = Random.Range(14f, 18.5f);
            ball.Deflect(punchDir * spd, Vector3.Cross(Vector3.up, punchDir) * 20f);
            if (ParticleEffectsManager.Instance != null)
                ParticleEffectsManager.Instance.PlayKickImpact(bp, punchDir, 0.65f);
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayGoalkeeperSave(bp, 0.7f);
            if (OnSave != null) OnSave(false);
        }

        /// <summary>
        /// Física do Salto (Dive Impulse + Arco Parabólico Realista):
        /// Impulso concentrado na janela [0.08..0.55], arco parabólico suave com gravidade e proteção contra atravessar traves/rede.
        /// </summary>
        void UpdateDefending(float dt)
        {
            velocity = Vector3.zero;
            ikWeight = Mathf.MoveTowards(ikWeight, 0f, dt * 8f);

            if (ball != null && !ball.IsHeld)
            {
                float d = Vector3.Distance(ball.transform.position, transform.position);
                if (d < 4.8f)
                {
                    Vector3 liveTarget = Vector3.Lerp(predictedHitPoint, ball.transform.position, Mathf.Clamp01(1f - d / 3.2f));
                    ikTarget = Vector3.Lerp(ikTarget, liveTarget, 1f - Mathf.Exp(-28f * dt));
                }
            }

            if (diving)
            {
                float elapsed = Time.time - diveStart;
                float k = Mathf.Clamp01(elapsed / Mathf.Max(0.15f, diveDuration));

                float warpProgress;
                if (k < 0.08f)
                {
                    warpProgress = (k / 0.08f) * 0.10f;
                }
                else if (k <= 0.58f)
                {
                    float phase = (k - 0.08f) / 0.50f;
                    float easeOut = 1f - (1f - phase) * (1f - phase);
                    warpProgress = Mathf.Lerp(0.10f, 0.95f, easeOut);
                }
                else
                {
                    float tail = (k - 0.58f) / 0.42f;
                    warpProgress = Mathf.Lerp(0.95f, 1.0f, tail);
                }

                Vector3 p = Vector3.Lerp(diveFrom, diveTo, warpProgress);
                float sgn = Mathf.Sign(side);
                float gx = GoalCenter.x;
                // Mantém o corpo sempre à frente da linha do gol/traves para nunca atravessar a trave ou a rede
                if ((gx - p.x) * sgn < 0.28f) p.x = gx - sgn * 0.28f;
                if (Mathf.Abs(gx - p.x) < 1.2f)
                    p.z = Mathf.Clamp(p.z, -Arena.GoalHalfWidth + 0.38f, Arena.GoalHalfWidth - 0.38f);

                if (ActiveQuadrant == QuadranteDefesa.Dive_Mid || ActiveQuadrant == QuadranteDefesa.Dive_High)
                {
                    // Trajetória parabólica balística realista 4*h*u*(1-u) até o pouso suave em y = 0
                    float uFlight = Mathf.Clamp01((k - 0.05f) / 0.82f);
                    float maxH = Mathf.Clamp(diveHeight, 0f, 0.65f);
                    p.y = maxH * 4f * uFlight * (1f - uFlight);
                }
                else
                {
                    p.y = 0f;
                }
                transform.position = p;

                // Atualiza a cápsula horizontal para acompanhar o quadril durante o mergulho
                UpdateDiveCapsule();
            }

            bool wasDive = diving && anim != null &&
                           (anim.GetCurrentAnimatorStateInfo(0).IsName("GK_Mergulho") ||
                            anim.GetNextAnimatorStateInfo(0).IsName("GK_Mergulho") ||
                            anim.GetCurrentAnimatorStateInfo(0).IsName("GK_Carrinho") ||
                            anim.GetNextAnimatorStateInfo(0).IsName("GK_Carrinho"));
            float total = diving ? Mathf.Clamp(diveDuration + 0.38f, 0.72f, 1.08f) : 0.65f;
            if (stateTime > total)
            {
                State = Estado.Recuperando;
                stateTime = 0f;
                Vector3 p = transform.position; p.y = 0f; transform.position = p;
                diving = false;
                SetCapsuleStanding(true);

                if (wasDive)
                {
                    recoverTime = 0.72f;
                    if (anim != null) anim.CrossFadeInFixedTime("GK_Levantar", 0.16f);
                }
                else
                {
                    recoverTime = 0.38f;
                    if (anim != null)
                    {
                        anim.SetBool(MirrorHash, false);
                        anim.CrossFadeInFixedTime("Locomocao", 0.22f);
                    }
                }
            }
        }

        // ------------------------------------------------------------ Esfera de Interceptação das Luvas (CCD / Segment-Sphere) e Resolução

        Vector3 prevBall;
        bool havePrev;

        Vector3 Palm(Transform hand, Transform fore)
        {
            if (hand == null) return Vector3.one * 999f;
            if (fore == null) return hand.position;
            Vector3 d = hand.position - fore.position;
            return hand.position + (d.sqrMagnitude > 1e-6f ? d.normalized * 0.08f : Vector3.zero);
        }

        static float SegDist(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector3.Distance(p, a + ab * t);
        }

        void FixedUpdate()
        {
            // Bola saindo para o campo (+Out) não é chute contra o próprio gol: evita que o goleiro agarre seu próprio tiro de meta!
            bool movingTowardOwnGoal = ball != null && ball.Velocity.x * Mathf.Sign(side) > 0.6f;
            bool activeShot = ball != null && !ball.IsHeld && State != Estado.ComBola && !resolved &&
                              (State == Estado.Defendendo ||
                               ((shotInFlight || Time.time - ball.LastKickTime < 3.5f) && movingTowardOwnGoal));
            if (!activeShot)
            {
                havePrev = false;
                return;
            }

            Vector3 bp = ball.Body.position;
            Vector3 a = havePrev ? prevBall : bp;
            prevBall = bp;
            havePrev = true;

            if (sockets != null) sockets.UpdateSockets(0f);

            float rb = Arena.BallRadius;
            Vector3 leftPalm = sockets != null ? sockets.LeftPalmCenter : Palm(lHand, lFore);
            Vector3 rightPalm = sockets != null ? sockets.RightPalmCenter : Palm(rHand, rFore);
            Vector3 glovesMid = sockets != null ? sockets.GlovesMidpoint : (leftPalm + rightPalm) * 0.5f;

            // 1. Esfera de Interceptação das Luvas (centrada no ponto médio entre Hand_L e Hand_R + palmas individuais)
            float dMid = SegDist(glovesMid, a, bp);
            float dl = SegDist(leftPalm, a, bp);
            float dr = SegDist(rightPalm, a, bp);
            float dGloveMin = Mathf.Min(dMid, Mathf.Min(dl, dr));

            // 2. Tronco/Peito (mixamorig:Spine2 / Hips) e Pés (bloqueia chutes diretos no corpo mesmo antes do mergulho)
            float dc = chest != null ? SegDist(chest.position, a, bp) : 99f;
            float dh = hips != null ? SegDist(hips.position, a, bp) : 99f;
            float dFootL = lFoot != null ? SegDist(lFoot.position, a, bp) : 99f;
            float dFootR = rFoot != null ? SegDist(rFoot.position, a, bp) : 99f;

            bool hand = dGloveMin < (handReach + rb + 0.06f);
            bool body = Mathf.Min(dc, dh) < (0.34f + rb) ||
                        Mathf.Min(dFootL, dFootR) < (0.22f + rb);

            // 3. Verificação contínua no cruzamento do plano frontal do goleiro (previne tunneling em chutes de 30+ m/s a 30 FPS)
            if (!hand && !body && lHand != null && rHand != null)
            {
                float px = transform.position.x - 0.15f * Mathf.Sign(side);
                if ((a.x - px) * (bp.x - px) <= 0f)
                {
                    float k = Mathf.Abs(bp.x - a.x) > 1e-5f ? (px - a.x) / (bp.x - a.x) : 0f;
                    Vector3 crossPt = Vector3.Lerp(a, bp, k);
                    float nearGlove = Mathf.Min(Vector3.Distance(crossPt, glovesMid),
                                      Mathf.Min(Vector3.Distance(crossPt, leftPalm), Vector3.Distance(crossPt, rightPalm)));
                    if (nearGlove < handReach + rb + 0.22f) hand = true;
                    else if (chest != null && Vector3.Distance(crossPt, chest.position) < 0.36f + rb) body = true;
                }
            }

            if (hand || body)
            {
                if (State != Estado.Defendendo)
                {
                    BeginDefend();
                    diving = false;
                    PlayCatchBlock();
                }
                Resolve(hand, glovesMid);
            }
        }

        /// <summary>
        /// Resolução da Defesa:
        /// - Defesa Firme (Catch): Zera velocidade linear/angular da bola e prende ao GK_CatchSocket (GK_HoldingBall).
        /// - Espalmada / Rebote (Parry/Deflect): Direciona o vetor refletido para as laterais ou linha de fundo
        ///   (nunca de volta para o pé do atacante no meio da área), reduzindo a energia cinética em 50%–70%.
        /// </summary>
        void Resolve(bool handContact, Vector3 glovesMid)
        {
            resolved = true;
            shotInFlight = false;
            var ws = WeatherSystem.Instance;
            float catchSpeed = (ws != null && ws.P != null) ? ws.P.gkCatchSpeed : 21f;
            float fumble = (ws != null && ws.P != null) ? ws.P.gkFumble : 0.04f;

            Vector3 bp = ball.Body.position;
            Vector3 v = ball.Velocity;
            float speed = v.magnitude;
            float spin = ball.Body.angularVelocity.magnitude;

            // Qualidade do encaixe (1.0 = centro do GK_CatchSocket/mãos, menor no limite do Dive_High / ponta dos dedos)
            float distFromGloveCenter = Vector3.Distance(bp, glovesMid);
            float quality = handContact
                ? Mathf.Clamp01(1f - distFromGloveCenter / (handReach + 0.32f))
                : (ActiveQuadrant == QuadranteDefesa.GK_FootSave ? 0.25f : 0.82f);

            if (diving)
            {
                float stretch01 = Mathf.Clamp01(Vector3.Distance(diveFrom, transform.position) / Mathf.Max(0.5f, maxDiveTravel));
                quality *= Mathf.Lerp(1f, 0.55f, stretch01);
                if (ActiveQuadrant == QuadranteDefesa.Dive_High && stretch01 > 0.65f)
                    quality *= 0.65f; //Dive_High no limite do alcance favorece espalmada sobre o travessão/escanteio
            }

            float difficulty = speed / catchSpeed + spin / 130f + (1f - quality) * 0.85f;
            bool handsAllowed = !forbidHands && InsideOwnPenaltyArea(bp) && InsideOwnPenaltyArea(transform.position);
            bool canCatch = handsAllowed &&
                            ActiveQuadrant != QuadranteDefesa.GK_FootSave &&
                            difficulty < 1.0f &&
                            Random.value > fumble * (0.45f + difficulty);

            if (canCatch)
            {
                forbidHands = false;
                // --- DEFESA FIRME (Catch no GK_CatchSocket)
                HoldBallInCatchSocket();

                // Force ball position to catch socket to prevent floating
                if (ball != null && ball.IsHeld && sockets != null && sockets.GK_CatchSocket != null)
                {
                    ball.PlaceAt(sockets.GK_CatchSocket.position);
                    ball.HoldAtSocket(sockets.GK_CatchSocket);
                }

                // Particle & Audio: Catch save
                if (ParticleEffectsManager.Instance != null)
                {
                    ParticleEffectsManager.Instance.PlayKickImpact(bp, -v.normalized, Mathf.Clamp01(speed / 30f));
                }
                if (AudioManager.Instance != null)
                {
                    AudioManager.Instance.PlayGoalkeeperSave(bp, Mathf.Clamp01(speed / 30f));
                }

                GameSettings.Vibrar();
                if (OnSave != null) OnSave(true);
                return;
            }

            // --- ESPALMADA / REBOTE SEGURO (Parry / Deflect)
            // Direciona para as laterais (|Z|) ou linha de fundo (+X acima/ao lado da trave), NUNCA para o meio da área
            float lateralSign = diving && Mathf.Abs(diveSide) > 0.1f
                ? Mathf.Sign(bp.z != 0f ? bp.z : (transform.right * diveSide).z)
                : (Mathf.Abs(bp.z - transform.position.z) > 0.05f ? Mathf.Sign(bp.z - transform.position.z) : (Random.value < 0.5f ? 1f : -1f));
            if (lateralSign == 0f) lateralSign = 1f;

            Vector3 sideWorld = new Vector3(0f, 0f, lateralSign); // Direção da linha lateral
            Vector3 fieldOutward = Out * 0.35f;   // Levemente diagonal mas dominado pela lateral

            // Reduz a energia cinética em 50% a 70% => velocidade final entre 55% e 70% da velocidade de entrada
            float speedRetention = Mathf.Sqrt(Random.Range(0.30f, 0.50f));
            float outSpeed = Mathf.Max(4.8f, speed * speedRetention);

            Vector3 parryDir;
            if (ActiveQuadrant == QuadranteDefesa.Dive_High && bp.y > Arena.GoalHeight - 0.55f)
            {
                // Espalmada por cima do travessão / linha de fundo (escanteio alto)
                parryDir = (new Vector3(0.45f * Mathf.Sign(side), 0.72f, lateralSign * 0.65f)).normalized;
            }
            else
            {
                // Espalmada firme para as laterais da área (longe do centro da grande área)
                float upComp = ActiveQuadrant == QuadranteDefesa.Dive_Low ? Random.Range(0.08f, 0.22f) : Random.Range(0.18f, 0.42f);
                parryDir = (sideWorld * 0.88f + fieldOutward + Vector3.up * upComp).normalized;
            }

            Vector3 nv = parryDir * outSpeed;
            Vector3 outSpin = Vector3.Cross(Vector3.up, parryDir) * (outSpeed / Arena.BallRadius) * 0.6f;

            forbidHands = false;
            ball.Deflect(nv, outSpin);

            // Particle & Audio: Deflect/Parry save
            if (ParticleEffectsManager.Instance != null)
            {
                ParticleEffectsManager.Instance.PlayKickImpact(bp, parryDir, Mathf.Clamp01(outSpeed / 25f));
            }
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlayGoalkeeperSave(bp, Mathf.Clamp01(outSpeed / 25f));
            }

            if (ProceduralAudio.Instance != null) ProceduralAudio.Instance.Kick(bp, 0.45f);
            GameSettings.Vibrar();
            if (OnSave != null) OnSave(false);
        }

        void HoldBallInCatchSocket()
        {
            if (sockets != null)
            {
                sockets.UpdateSockets(0f);
                if (sockets.GK_CatchSocket != null)
                {
                    // Ensure ball is firmly held at the catch socket with proper local offset
                    ball.HoldAtSocket(sockets.GK_CatchSocket);
                    // Force ball position to match socket exactly to prevent floating
                    if (!ball.IsHeld || Vector3.Distance(ball.transform.position, sockets.GK_CatchSocket.position) > 0.05f)
                    {
                        ball.PlaceAt(sockets.GK_CatchSocket.position);
                        ball.HoldAtSocket(sockets.GK_CatchSocket);
                    }
                }
                else
                {
                    // Fallback: hold at hand midpoint with proper height
                    Vector3 holdPos = transform.position + transform.forward * 0.35f + Vector3.up * (diving ? Mathf.Max(0.5f, diveHeight + 0.5f) : 1.2f);
                    ball.Hold(transform, transform.InverseTransformPoint(holdPos));
                }
            }
            else
            {
                Vector3 holdPos = transform.position + transform.forward * 0.35f + Vector3.up * (diving ? Mathf.Max(0.5f, diveHeight + 0.5f) : 1.2f);
                ball.Hold(transform, transform.InverseTransformPoint(holdPos));
            }
            State = Estado.ComBola;
            stateTime = 0f;

            // Audio: Catch sound
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlayIFXConfirmation();
            }
        }

        // ------------------------------------------------------------ Reposição de bola (arremesso com as mãos, chutão ou tiro de meta)

        enum Reposicao { Nenhuma, Segurando, Arremesso, Chutao, TiroDeMeta }
        Reposicao repo = Reposicao.Nenhuma;
        float repoStart, repoAt;
        bool repoReleased;
        float retrieveAt = -1f;
        Vector3 goalKickSpot;

        /// <summary>Depois de um gol: o goleiro pega a bola no fundo da rede e repõe em jogo.</summary>
        public void RetrieveAndDistribute()
        {
            retrieveAt = Time.time + 0.9f;
        }

        Vector3? repoTarget;
        public Vector3? RepoTarget => repoTarget;

        /// <summary>Partida (bola recuperada): pega a bola com as mãos e repõe.</summary>
        public void TakeBallInHands()
        {
            diving = false;
            resolved = true;
            shotInFlight = false;
            SetCapsuleStanding(true);
            if (anim != null) { anim.SetBool(MirrorHash, false); anim.CrossFadeInFixedTime("Locomocao", 0.1f); }
            HoldBallInCatchSocket();
            repo = Reposicao.Nenhuma;
        }

        float ownKickIgnoreUntil = -10f;

        enum EtapaTiroMeta { BuscandoBola, PegandoBola, LevandoBola, ColocandoBola, Pronto }
        EtapaTiroMeta goalKickStage = EtapaTiroMeta.Pronto;
        float goalKickStageTime;
        bool goalKickBallGrabbed;

        /// <summary>Verdadeiro quando o goleiro já buscou, depositou a bola na pequena área e recuou para bater o tiro de meta.</summary>
        public bool GoalKickReady { get { return repo == Reposicao.TiroDeMeta && goalKickStage == EtapaTiroMeta.Pronto && !repoReleased; } }

        Vector3 SafeGoalKickLoosePos(Vector3 raw)
        {
            float sgn = Mathf.Sign(side);
            Vector3 p = raw;
            // Evita ficar preso dentro dos postes/rede do gol: contorna pela lateral externa da trave se estiver atrás do gol
            if (Mathf.Abs(p.z) < Arena.GoalHalfWidth + 0.55f && p.x * sgn > Arena.HalfLength - 0.15f)
            {
                float zOut = (Mathf.Abs(p.z) > 0.1f ? Mathf.Sign(p.z) : 1f) * (Arena.GoalHalfWidth + 1.05f);
                p.z = zOut;
            }
            p.x = Mathf.Clamp(p.x, -Arena.FenceX + 1.1f, Arena.FenceX - 1.1f);
            p.z = Mathf.Clamp(p.z, -Arena.FenceZ + 1.1f, Arena.FenceZ - 1.1f);
            p.y = Arena.BallRadius;
            return p;
        }

        /// <summary>Regra 16 IFAB (Tiro de Meta atual): goleiro vai atrás da bola que saiu, pega com as mãos, leva e deposita na pequena área para bater com o pé.</summary>
        public void TakeGoalKick(Vector3 ballSpot, bool retrieveLooseBall = false)
        {
            diving = false;
            resolved = true;
            shotInFlight = false;
            SetCapsuleStanding(true);
            goalKickSpot = new Vector3(ballSpot.x, Arena.BallRadius, ballSpot.z);
            repoTarget = distributionTarget != null ? distributionTarget() : null;
            State = Estado.ComBola;
            stateTime = 0f;
            repo = Reposicao.TiroDeMeta;
            repoReleased = false;

            if (retrieveLooseBall && ball != null)
            {
                forbidHands = false; // Bola fora de jogo: o goleiro busca com as mãos e deposita na pequena área!
                Vector3 loose = SafeGoalKickLoosePos(ball.transform.position);
                // Amortecimento suave da bola fora de campo para o goleiro buscá-la sem correr até a arquibancada
                Vector3 curV = ball.IsHeld ? Vector3.zero : ball.Velocity;
                if (Vector3.Distance(ball.transform.position, loose) > 0.6f || curV.magnitude > 4.5f)
                {
                    ball.PlaceAt(loose);
                    ball.Deflect(new Vector3(curV.x, 0f, curV.z) * 0.22f, Vector3.zero);
                }
                float dLoose = Vector3.Distance(new Vector3(transform.position.x, 0f, transform.position.z), new Vector3(loose.x, 0f, loose.z));
                if (dLoose > 8.5f)
                {
                    Vector3 fromDir = (new Vector3(transform.position.x, 0f, transform.position.z) - new Vector3(loose.x, 0f, loose.z));
                    fromDir = fromDir.sqrMagnitude > 0.04f ? fromDir.normalized : -Out;
                    Vector3 startNear = new Vector3(loose.x, 0f, loose.z) + fromDir * 5.8f;
                    startNear.x = Mathf.Clamp(startNear.x, -Arena.FenceX + 1.2f, Arena.FenceX - 1.2f);
                    startNear.z = Mathf.Clamp(startNear.z, -Arena.FenceZ + 1.2f, Arena.FenceZ - 1.2f);
                    transform.position = startNear;
                }
                goalKickStage = EtapaTiroMeta.BuscandoBola;
                goalKickStageTime = 0f;
                goalKickBallGrabbed = false;
                repoStart = Time.time;
                repoAt = 99f;
                if (anim != null) { anim.SetBool(MirrorHash, false); anim.CrossFadeInFixedTime("Locomocao", 0.12f); }
                return;
            }

            // Ensure opponents are outside penalty area before placing ball (Regra 16 IFAB)
            EnforceGoalKickSpacing();

            FinishGoalKickPlacement();
        }

        /// <summary>
        /// Regra 16 IFAB: adversários devem ficar fora da grande área até a bola estar em jogo no tiro de meta.
        /// </summary>
        void EnforceGoalKickSpacing()
        {
            if (MatchSession.Instance == null) return;

            float sgn = Mathf.Sign(side);
            // Penalty area bounds (per FIFA: 16.5m from goal line, 40.32m wide)
            float penaltyAreaDepth = 16.5f;
            float penaltyAreaWidth = 20.16f;
            Vector3 goalCenter = new Vector3(sgn * Arena.HalfLength, 0f, 0f);

            var match = MatchSession.Instance;
            foreach (var m in match.All)
            {
                if (m == null || !m.Disponivel || m.time == null) continue;
                // Check if this is an opponent of the goalkeeper's team
                // The goalkeeper's team defends the goal at -side * Arena.HalfLength
                // Opponent team attacks in direction side
                if (m.time.attackDir * sgn > 0) // opponent team attacks this goal
                {
                    Vector3 pos = m.Pos;
                    float depthFromGoal = Mathf.Abs(pos.x - goalCenter.x);
                    float widthFromCenter = Mathf.Abs(pos.z);

                    if (depthFromGoal < penaltyAreaDepth && widthFromCenter < penaltyAreaWidth)
                    {
                        // Push opponent outside penalty area
                        float minDepth = penaltyAreaDepth + 1f; // add some buffer
                        float targetX = goalCenter.x + sgn * minDepth;
                        float targetZ = Mathf.Clamp(pos.z, -penaltyAreaWidth - 1f, penaltyAreaWidth + 1f);

                        Vector3 targetPos = new Vector3(targetX, 0f, targetZ);
                        if (m.pc != null && m.pc.aiControlled)
                        {
                            m.pc.aiMoveWorld = (targetPos - m.Pos).normalized * 4f;
                        }
                        else
                        {
                            m.transform.position = targetPos;
                        }
                    }
                }
            }
        }

        void FinishGoalKickPlacement()
        {
            forbidHands = true; // Bola depositada no gramado: cobrança SEMPRE com os pés (Regra 16 IFAB)!
            if (ball != null)
            {
                if (ball.IsHeld) ball.Release();
                ball.PlaceAt(goalKickSpot);
            }
            Vector3 d = FieldDirection();
            Vector3 standPos = new Vector3(goalKickSpot.x, 0f, goalKickSpot.z) - d * 1.45f;
            standPos.x = Mathf.Clamp(standPos.x, -Arena.HalfLength - 1.5f, Arena.HalfLength + 1.5f);
            transform.position = standPos;
            transform.rotation = Quaternion.LookRotation(d);
            velocity = Vector3.zero;
            goalKickStage = EtapaTiroMeta.Pronto;
            goalKickStageTime = 0f;
            repoStart = Time.time;
            repoAt = userTeamKeeper ? 6.2f : 0.95f;
            repoReleased = false;
            if (anim != null) { anim.SetBool(MirrorHash, false); anim.CrossFadeInFixedTime("Locomocao", 0.12f); }
        }

        string GoalKickAnimState()
        {
            return (anim != null && anim.HasState(0, Animator.StringToHash("GK_TiroDeMeta"))) ? "GK_TiroDeMeta" : "GK_Chutao";
        }

        /// <summary>Aciona imediatamente a reposição do goleiro do usuário (mãos ou tiro de meta) para o alvo escolhido.</summary>
        public bool RequestUserDistribution(Vector3 targetWorld, bool longKick)
        {
            if (State != Estado.ComBola || diving) return false;

            if (repo == Reposicao.TiroDeMeta)
            {
                if (repoReleased) return false;
                // Se o goleiro ainda estiver buscando/levando a bola e o usuário apertar passe/chute, conclui o posicionamento na hora para não travar o ritmo!
                if (goalKickStage != EtapaTiroMeta.Pronto)
                {
                    FinishGoalKickPlacement();
                }
                repoTarget = targetWorld;
                Vector3 lookGk = targetWorld - transform.position; lookGk.y = 0f;
                if (lookGk.sqrMagnitude > 0.1f) transform.rotation = Quaternion.LookRotation(lookGk);
                repoStart = Time.time;
                repoAt = 0.38f;
                if (anim != null) anim.CrossFadeInFixedTime(GoalKickAnimState(), 0.08f);
                return true;
            }

            repoTarget = targetWorld;
            Vector3 look = targetWorld - transform.position; look.y = 0f;
            if (look.sqrMagnitude > 0.1f) transform.rotation = Quaternion.LookRotation(look);

            if (repo == Reposicao.Nenhuma && ball != null && ball.IsHeld)
            {
                repoStart = Time.time;
                repoReleased = false;
                repo = longKick ? Reposicao.Chutao : Reposicao.Arremesso;
                repoAt = longKick ? 0.42f : 0.46f;
                if (anim != null) anim.CrossFadeInFixedTime(longKick ? "GK_Chutao" : "GK_Lancar", 0.10f);
                return true;
            }
            return false;
        }

        void BeginDistribution()
        {
            repoStart = Time.time;
            repoReleased = false;
            repoTarget = distributionTarget != null ? distributionTarget() : null;
            bool punt = Random.value < 0.45f;
            if (repoTarget.HasValue)
            {
                float d = Vector3.Distance(transform.position, repoTarget.Value);
                punt = d > 30f;
                Vector3 look = repoTarget.Value - transform.position; look.y = 0f;
                if (look.sqrMagnitude > 0.1f) transform.rotation = Quaternion.LookRotation(look);
            }
            repo = punt ? Reposicao.Chutao : Reposicao.Arremesso;
            repoAt = punt ? 0.46f : 0.56f;
            if (anim != null) anim.CrossFadeInFixedTime(punt ? "GK_Chutao" : "GK_Lancar", 0.12f);
        }

        public Vector3 FieldDirection()
        {
            if (repoTarget.HasValue)
            {
                Vector3 d = repoTarget.Value - transform.position; d.y = 0f;
                if (d.sqrMagnitude > 1f) return d.normalized;
            }
            float ang = Random.Range(-28f, 28f);
            return Quaternion.Euler(0f, ang, 0f) * Out;
        }

        /// <summary>Velocidade horizontal para a reposição chegar ao companheiro (ou um padrão).</summary>
        public float RepoSpeed(float def, float flightTime)
        {
            if (!repoTarget.HasValue) return def;
            Vector3 d = repoTarget.Value - transform.position; d.y = 0f;
            return Mathf.Clamp(d.magnitude / flightTime * 1.05f, 6f, 30f);
        }

        void HoldCarryBallInHands()
        {
            if (ball == null) return;
            if (sockets != null)
            {
                sockets.UpdateSockets(0f);
                if (sockets.GK_CatchSocket != null)
                {
                    // Ensure ball is firmly held at the catch socket while carrying
                    ball.HoldAtSocket(sockets.GK_CatchSocket);
                    if (!ball.IsHeld || Vector3.Distance(ball.transform.position, sockets.GK_CatchSocket.position) > 0.05f)
                    {
                        ball.PlaceAt(sockets.GK_CatchSocket.position);
                        ball.HoldAtSocket(sockets.GK_CatchSocket);
                    }
                    return;
                }
                // Fallback to hand midpoint if no catch socket
                Vector3 midHands = (sockets.LeftPalmCenter + sockets.RightPalmCenter) * 0.5f;
                Vector3 localOff = transform.InverseTransformPoint(midHands);
                ball.Hold(transform, localOff);
                return;
            }
            ball.Hold(transform, new Vector3(0f, 1.05f, 0.34f));
        }

        void MoveKeeperDuringGoalKickPrep(Vector3 targetWorld, float speed, float dt)
        {
            Vector3 cur = transform.position;
            Vector3 to = new Vector3(targetWorld.x - cur.x, 0f, targetWorld.z - cur.z);
            float dist = to.magnitude;
            if (dist < 0.04f)
            {
                velocity = Vector3.zero;
                return;
            }
            Vector3 dir = to / dist;
            // Desvia lateralmente da trave/rede caso a linha reta passe por dentro do gol
            float sgn = Mathf.Sign(side);
            Vector3 next = cur + dir * Mathf.Min(speed * dt, dist);
            if (next.x * sgn > Arena.HalfLength - 0.35f && Mathf.Abs(next.z) < Arena.GoalHalfWidth + 0.55f)
            {
                float zSide = Mathf.Sign(cur.z == 0f ? (targetWorld.z == 0f ? 1f : targetWorld.z) : cur.z);
                dir = (new Vector3(-sgn * 0.25f, 0f, zSide)).normalized;
                next = cur + dir * (speed * dt);
            }
            next.y = 0f;
            velocity = (next - cur) / Mathf.Max(dt, 1e-4f);
            transform.position = next;
            if (dir.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), 460f * dt);
        }

        void UpdateDistribution()
        {
            if (retrieveAt > 0f && Time.time >= retrieveAt && ball != null)
            {
                retrieveAt = -1f;
                diving = false;
                SetCapsuleStanding(true);
                if (anim != null) anim.CrossFadeInFixedTime("Locomocao", 0.1f);
                transform.rotation = Quaternion.LookRotation(Out);
                HoldBallInCatchSocket();
                repo = Reposicao.Nenhuma;
            }
            if (ball == null) return;

            if (repo == Reposicao.Nenhuma)
            {
                if (State != Estado.ComBola) return;
                float dtHold = Time.deltaTime;
                // Goleiro do time do usuário espera o comando do usuário (só repõe automaticamente perto de 6,8s p/ evitar infração de 8s)
                float wait = userTeamKeeper ? 6.8f : ((diving || stateTime > 1.2f) ? 1.55f : 1.15f);
                // Caminha com a bola nas mãos (GK_Andar) avançando alguns passos rumo à entrada da área antes de repor
                if (!diving && ball.IsHeld && stateTime > 0.25f && stateTime < wait - 0.25f)
                {
                    Vector3 launchSpot = GoalCenter + Out * 5.0f + new Vector3(0f, 0f, Mathf.Clamp(transform.position.z * 0.65f, -3.6f, 3.6f));
                    Vector3 toLaunch = new Vector3(launchSpot.x - transform.position.x, 0f, launchSpot.z - transform.position.z);
                    if (toLaunch.magnitude > 0.55f)
                    {
                        Vector3 walkVel = toLaunch.normalized * Mathf.Min(1.55f, toLaunch.magnitude * 1.8f);
                        velocity = Vector3.MoveTowards(velocity, walkVel, 8f * dtHold);
                        Vector3 nextPos = transform.position + velocity * dtHold;
                        nextPos.y = 0f;
                        transform.position = nextPos;
                    }
                    else
                    {
                        velocity = Vector3.MoveTowards(velocity, Vector3.zero, 12f * dtHold);
                    }
                }
                else
                {
                    velocity = Vector3.MoveTowards(velocity, Vector3.zero, 14f * dtHold);
                }

                Vector3 faceHold = (userTeamKeeper && userAimDir.sqrMagnitude > 0.04f) ? userAimDir : (velocity.sqrMagnitude > 0.04f ? velocity : Out);
                faceHold.y = 0f;
                if (!diving && faceHold.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(faceHold), 320f * dtHold);

                // Ensure ball stays firmly in hands while waiting
                if (ball.IsHeld && sockets != null && sockets.GK_CatchSocket != null)
                {
                    ball.PlaceAt(sockets.GK_CatchSocket.position);
                    ball.HoldAtSocket(sockets.GK_CatchSocket);
                }
                if (ball.IsHeld && stateTime > wait) BeginDistribution();
                return;
            }

            float dt = Time.deltaTime;
            float t = Time.time - repoStart;
            if (repo == Reposicao.TiroDeMeta)
            {
                // Transição realista de bola parada: buscar a bola -> abaixar e pegar -> levar até a pequena área -> depositar no gramado -> recuar
                if (goalKickStage != EtapaTiroMeta.Pronto)
                {
                    goalKickStageTime += dt;
                    if (t > 5.4f)
                    {
                        FinishGoalKickPlacement();
                        return;
                    }
                    if (goalKickStage == EtapaTiroMeta.BuscandoBola)
                    {
                        Vector3 loose = SafeGoalKickLoosePos(ball.transform.position);
                        float dBall = Vector3.Distance(new Vector3(transform.position.x, 0f, transform.position.z), new Vector3(loose.x, 0f, loose.z));
                        if (dBall <= 0.68f)
                        {
                            velocity = Vector3.zero;
                            Vector3 faceB = new Vector3(loose.x - transform.position.x, 0f, loose.z - transform.position.z);
                            if (faceB.sqrMagnitude > 0.005f) transform.rotation = Quaternion.LookRotation(faceB);
                            goalKickStage = EtapaTiroMeta.PegandoBola;
                            goalKickStageTime = 0f;
                            goalKickBallGrabbed = false;
                            if (anim != null)
                            {
                                string pickSt = anim.HasState(0, Animator.StringToHash("GK_PegarBola")) ? "GK_PegarBola" : "GK_PosicionarBola";
                                anim.CrossFadeInFixedTime(pickSt, 0.08f);
                            }
                        }
                        else
                        {
                            MoveKeeperDuringGoalKickPrep(loose, 2.55f, dt);
                        }
                        return;
                    }
                    if (goalKickStage == EtapaTiroMeta.PegandoBola)
                    {
                        velocity = Vector3.zero;
                        if (!goalKickBallGrabbed && goalKickStageTime >= 0.24f)
                        {
                            goalKickBallGrabbed = true;
                            HoldCarryBallInHands();
                        }
                        if (goalKickStageTime >= 0.52f)
                        {
                            if (!ball.IsHeld) HoldCarryBallInHands();
                            goalKickStage = EtapaTiroMeta.LevandoBola;
                            goalKickStageTime = 0f;
                            if (anim != null) anim.CrossFadeInFixedTime("Locomocao", 0.12f);
                        }
                        return;
                    }
                    if (goalKickStage == EtapaTiroMeta.LevandoBola)
                    {
                        HoldCarryBallInHands();
                        Vector3 placeStand = new Vector3(goalKickSpot.x, 0f, goalKickSpot.z) - Out * 0.48f;
                        float dSpot = Vector3.Distance(new Vector3(transform.position.x, 0f, transform.position.z), placeStand);
                        if (dSpot <= 0.52f)
                        {
                            velocity = Vector3.zero;
                            transform.rotation = Quaternion.LookRotation(Out);
                            goalKickStage = EtapaTiroMeta.ColocandoBola;
                            goalKickStageTime = 0f;
                            if (anim != null && anim.HasState(0, Animator.StringToHash("GK_PosicionarBola")))
                                anim.CrossFadeInFixedTime("GK_PosicionarBola", 0.08f);
                        }
                        else
                        {
                            MoveKeeperDuringGoalKickPrep(placeStand, 1.90f, dt);
                        }
                        return;
                    }
                    if (goalKickStage == EtapaTiroMeta.ColocandoBola)
                    {
                        velocity = Vector3.zero;
                        if (goalKickStageTime >= 0.24f && ball.IsHeld)
                        {
                            ball.Release();
                            ball.PlaceAt(goalKickSpot);
                        }
                        if (goalKickStageTime >= 0.48f)
                        {
                            FinishGoalKickPlacement();
                        }
                        return;
                    }
                }

                forbidHands = true;
                // Garante que a bola permaneça cravada no gramado na pequena área até o pé bater nela (nunca nas mãos!)
                if (!repoReleased && (ball.IsHeld || Vector3.Distance(ball.transform.position, goalKickSpot) > 0.08f))
                    ball.PlaceAt(goalKickSpot);

                if (userTeamKeeper && !repoReleased && t < repoAt - 0.55f && userAimDir.sqrMagnitude > 0.04f)
                {
                    Vector3 baseSpot = new Vector3(goalKickSpot.x, 0f, goalKickSpot.z);
                    Vector3 aimN = userAimDir.normalized;
                    Vector3 desiredStand = baseSpot - aimN * 1.45f;
                    Vector3 diff = desiredStand - transform.position; diff.y = 0f;
                    velocity = diff.magnitude > 0.04f ? Vector3.ClampMagnitude(diff * 5f, 2.1f) : Vector3.zero;
                    transform.position += velocity * dt;
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(aimN), 320f * dt);
                }
                else if (!repoReleased && t >= repoAt - 0.42f)
                {
                    // Passada de aproximação (run-up) até a bola no gramado e disparo de GK_TiroDeMeta (mãos livres!)
                    Vector3 toBall = new Vector3(goalKickSpot.x, 0f, goalKickSpot.z) - transform.position;
                    toBall.y = 0f;
                    if (toBall.magnitude > 0.52f && t < repoAt - 0.16f)
                    {
                        velocity = toBall.normalized * Mathf.Min(2.4f, (toBall.magnitude - 0.52f) * 6f);
                        transform.position += velocity * dt;
                    }
                    else
                    {
                        velocity = Vector3.zero;
                    }
                    if (t >= repoAt - 0.30f && t < repoAt - 0.20f && anim != null)
                        anim.CrossFadeInFixedTime(GoalKickAnimState(), 0.08f);
                }
                else
                {
                    velocity = Vector3.zero;
                }
                if (!repoReleased && t >= repoAt)
                {
                    repoReleased = true;
                    velocity = Vector3.zero;
                    if (!repoTarget.HasValue && distributionTarget != null) repoTarget = distributionTarget();
                    Vector3 d = FieldDirection();
                    transform.rotation = Quaternion.LookRotation(d);
                    ball.PlaceAt(goalKickSpot);
                    float dist = repoTarget.HasValue ? Vector3.Distance(goalKickSpot, repoTarget.Value) : 38f;
                    Vector3 v, sp;
                    if (dist < 26f)
                    {
                        // Saída curta pelo chão com o pé (permitida inclusive dentro da própria grande área pela Regra 16 atual)
                        float spd = Mathf.Clamp(10.0f + dist * 0.40f, 10.5f, 19.5f);
                        v = d * spd + Vector3.up * 0.20f;
                        sp = Vector3.Cross(Vector3.up, d) * (spd / Arena.BallRadius) * 0.90f;
                    }
                    else
                    {
                        float up = Random.Range(9.8f, 12.6f);
                        float tFlight = 2f * up / 9.81f * 0.92f;
                        v = d * RepoSpeed(Random.Range(21f, 26f), tFlight) + Vector3.up * up;
                        sp = Vector3.Cross(d, Vector3.up) * 22f;
                    }
                    ownKickIgnoreUntil = Time.time + 1.8f;
                    forbidHands = true; // Regra 16 IFAB: o goleiro não pode tocar na bola novamente (muito menos com as mãos) antes de outro atleta!
                    ball.Kick(v, sp);
                    if (AudioManager.Instance != null) AudioManager.Instance.PlayKick(goalKickSpot, 0.85f);
                    if (ProceduralAudio.Instance != null) ProceduralAudio.Instance.Kick(goalKickSpot, 0.85f);
                }
                if (t > repoAt + 0.55f)
                {
                    repo = Reposicao.Nenhuma;
                    State = Estado.Posicionando;
                    stateTime = 0f;
                    ActiveQuadrant = QuadranteDefesa.Nenhum;
                    if (sockets != null) sockets.lockHipsHorizontalInPlace = true;
                    if (anim != null) { anim.SetBool(MirrorHash, false); anim.CrossFadeInFixedTime("Locomocao", 0.25f); }
                }
                return;
            }

            if (repo == Reposicao.Arremesso)
            {
                if (!repoReleased && t >= repoAt)
                {
                    repoReleased = true;
                    Vector3 d = FieldDirection();
                    Vector3 throwPos = rHand != null ? rHand.position + transform.forward * 0.16f : transform.position + transform.forward * 0.5f + Vector3.up * 1.5f;
                    throwPos.y = Mathf.Max(throwPos.y, 1.25f);
                    ball.PlaceAt(throwPos);
                    float up = Random.Range(4.5f, 6.5f);
                    float tFlight = 2f * up / 9.81f + 0.15f;
                    ball.Deflect(d * RepoSpeed(Random.Range(12f, 16f), tFlight) + Vector3.up * up, Vector3.zero);

                    // Audio: Throw sound
                    if (AudioManager.Instance != null)
                    {
                        AudioManager.Instance.PlayIFXSelect();
                    }
                }
            }
            else
            {
                if (!repoReleased && t >= 0.14f && t < repoAt)
                {
                    // solta a bola para quicar na frente do pé
                    if (ball.IsHeld) ball.Deflect(transform.forward * 0.6f + Vector3.down * 0.2f, Vector3.zero);
                }
                if (!repoReleased && t >= repoAt)
                {
                    repoReleased = true;
                    Vector3 foot = rFoot != null ? rFoot.position : transform.position + transform.forward * 0.4f;
                    Vector3 p = foot + transform.forward * 0.18f; p.y = Mathf.Max(foot.y, 0.18f);
                    Vector3 d = FieldDirection();
                    ball.PlaceAt(p);
                    float up = Random.Range(11f, 14f);
                    float tFlight = 2f * up / 9.81f * 0.92f;
                    ball.Deflect(d * RepoSpeed(Random.Range(19f, 24f), tFlight) + Vector3.up * up, Vector3.Cross(d, Vector3.up) * 25f);

                    // Audio: Goal kick sound
                    if (AudioManager.Instance != null)
                    {
                        AudioManager.Instance.PlayKick(p, 0.9f);
                    }
                    if (ProceduralAudio.Instance != null) ProceduralAudio.Instance.Kick(p, 0.9f);
                }
            }

            if (t > 1.1f)
            {
                repo = Reposicao.Nenhuma;
                State = Estado.Posicionando;
                stateTime = 0f;
                ActiveQuadrant = QuadranteDefesa.Nenhum;
                if (sockets != null) sockets.lockHipsHorizontalInPlace = true;
                if (anim != null) { anim.SetBool(MirrorHash, false); anim.CrossFadeInFixedTime("Locomocao", 0.3f); }
            }
        }

        /// <summary>Gesto do goleiro (GK_Frustracao após gol sofrido, GK_Orientar na barreira/marcação, GK_Espera): agenda caso esteja levantando e trava deslocamento para não deslizar.</summary>
        public void PlayGesture(string state)
        {
            if (anim == null || string.IsNullOrEmpty(state)) return;
            if (State == Estado.Defendendo || State == Estado.Recuperando || diving)
            {
                pendingGesture = state;
                return;
            }
            if (State == Estado.Posicionando && anim.HasState(0, Animator.StringToHash(state)))
            {
                velocity = Vector3.zero;
                gestureHoldUntil = Time.time + (state == "GK_Frustracao" ? 1.85f : 1.35f);
                anim.CrossFadeInFixedTime(state, 0.18f);
            }
        }

        void Grab()
        {
            bool handsAllowed = !forbidHands && ball != null &&
                                InsideOwnPenaltyArea(ball.transform.position) &&
                                InsideOwnPenaltyArea(transform.position);
            if (!handsAllowed)
            {
                ClearWithFoot();
                return;
            }
            diving = false;
            SetCapsuleStanding(true);
            HoldBallInCatchSocket();
            if (OnSave != null) OnSave(true);
        }

        /// <summary>Regra 12: fora da área ou em recuo deliberado com o pé, o goleiro joga com os pés em vez de segurar com as mãos.</summary>
        void ClearWithFoot()
        {
            if (ball == null || ball.IsHeld) return;
            forbidHands = false;
            diving = false;
            SetCapsuleStanding(true);
            repoTarget = distributionTarget != null ? distributionTarget() : null;
            Vector3 d = FieldDirection();
            transform.rotation = Quaternion.LookRotation(d);
            if (anim != null) { anim.SetBool(MirrorHash, false); anim.CrossFadeInFixedTime("GK_Chutao", 0.08f); }
            float dist = repoTarget.HasValue ? Vector3.Distance(transform.position, repoTarget.Value) : 34f;
            Vector3 v = dist < 24f
                ? d * Mathf.Clamp(9f + dist * 0.35f, 10f, 17f) + Vector3.up * 0.3f
                : d * Random.Range(18f, 23f) + Vector3.up * Random.Range(7f, 10f);
            ball.Kick(v, Vector3.Cross(Vector3.up, d) * 18f);
            State = Estado.Recuperando;
            recoverTime = 0.55f;
            stateTime = 0f;
            if (ProceduralAudio.Instance != null) ProceduralAudio.Instance.Kick(ball.transform.position, 0.7f);
        }

        static readonly Collider[] gkOverlapBuf = new Collider[12];

        /// <summary>
        /// Resolve colisão entre jogadores sem alocar memória na heap e respeitando escala e orientação real da cápsula.
        /// </summary>
        Vector3 ResolvePlayerCollisions(Vector3 proposedPos)
        {
            if (bodyCapsule == null) return proposedPos;
            float sc = Mathf.Max(0.5f, transform.lossyScale.y);
            float r = bodyCapsule.radius * sc;
            float h = bodyCapsule.height * sc;
            Vector3 a = proposedPos + Vector3.up * (r + 0.05f);
            Vector3 b = proposedPos + Vector3.up * Mathf.Max(r + 0.06f, h - r);
            int n = Physics.OverlapCapsuleNonAlloc(a, b, r, gkOverlapBuf, 1 << Arena.LayerPlayerBody, QueryTriggerInteraction.Ignore);

            Vector3 result = proposedPos;
            for (int i = 0; i < n; i++)
            {
                var hit = gkOverlapBuf[i];
                if (hit == bodyCapsule || hit == null) continue;
                if (hit.attachedRigidbody != null && hit.attachedRigidbody.isKinematic)
                {
                    Vector3 dir = result - hit.transform.position;
                    dir.y = 0f;
                    if (dir.sqrMagnitude < 1e-4f) dir = transform.right * 0.01f;
                    float osc = Mathf.Max(0.5f, hit.transform.lossyScale.y);
                    float otherR = hit is CapsuleCollider cc && cc.direction == 1 ? cc.radius * osc : hit.bounds.extents.x;
                    float dist = dir.magnitude;
                    float overlap = (r + otherR) - dist;
                    if (overlap > 0f)
                    {
                        result += (dir / dist) * (overlap + 0.015f);
                    }
                }
            }
            return result;
        }

        // ------------------------------------------------------------ IK das Luvas e Postura

        void OnIK(int layer)
        {
            if (anim == null || ball == null) return;
            if (State == Estado.Posicionando)
            {
                anim.SetLookAtWeight(0.65f, 0.12f, 0.55f, 0f, 0.25f);
                anim.SetLookAtPosition(ball.transform.position);
            }
            else
            {
                anim.SetLookAtWeight(0f);
            }
            DiveHandsIK();
        }

        /// <summary>
        /// Mãos nas defesas (mergulho, salto, soco e encaixe em pé):
        /// guia as duas luvas suavemente até a bola na janela de contato sem travar os braços durante a locomoção Mixamo.
        /// </summary>
        void DiveHandsIK()
        {
            AnimatorStateInfo st = anim.GetCurrentAnimatorStateInfo(0);
            bool diveClip = State == Estado.Defendendo && diving && (st.IsName("GK_Mergulho") || st.IsName("GK_Salto") || st.IsName("GK_Soco"));
            bool catchClip = State == Estado.Defendendo && !diving && st.IsName("GK_Defesa");
            float w = 0f;
            if (diveClip)
            {
                float t = st.normalizedTime;
                w = Mathf.Clamp01((t - 0.08f) / 0.17f) * (1f - Mathf.Clamp01((t - 0.72f) / 0.2f));
            }
            else if (catchClip)
            {
                float t = st.normalizedTime;
                w = 0.6f * Mathf.Clamp01((t - 0.06f) / 0.14f) * (1f - Mathf.Clamp01((t - 0.55f) / 0.20f));
            }
            // bola encaixada: as duas luvas seguram a bola nas laterais (não flutua à frente do peito)
            bool holdPose = State == Estado.ComBola && ball.IsHeld &&
                            !st.IsName("GK_Lancar") && !st.IsName("GK_Chutao") && !st.IsName("GK_Levantar") && !st.IsName("GK_Caido");
            if (holdPose)
            {
                Vector3 bc = ball.transform.position;
                Vector3 sp = transform.right * 0.12f;
                Transform ch = sockets != null && sockets.Chest != null ? sockets.Chest : transform;
                holdIK = Mathf.MoveTowards(holdIK, 1f, Time.deltaTime * 6f);
                anim.SetIKPositionWeight(AvatarIKGoal.LeftHand, holdIK);
                anim.SetIKPositionWeight(AvatarIKGoal.RightHand, holdIK);
                anim.SetIKPosition(AvatarIKGoal.LeftHand, bc - sp);
                anim.SetIKPosition(AvatarIKGoal.RightHand, bc + sp);
                anim.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, holdIK * 0.5f);
                anim.SetIKHintPositionWeight(AvatarIKHint.RightElbow, holdIK * 0.5f);
                anim.SetIKHintPosition(AvatarIKHint.LeftElbow, Vector3.Lerp(ch.position, bc - sp, 0.5f) - transform.right * 0.2f - Vector3.up * 0.15f);
                anim.SetIKHintPosition(AvatarIKHint.RightElbow, Vector3.Lerp(ch.position, bc + sp, 0.5f) + transform.right * 0.2f - Vector3.up * 0.15f);
                return;
            }
            holdIK = Mathf.MoveTowards(holdIK, 0f, Time.deltaTime * 8f);
            handIK = Mathf.MoveTowards(handIK, w, Time.deltaTime * 8f);
            if (handIK <= 0.001f)
            {
                anim.SetIKPositionWeight(AvatarIKGoal.LeftHand, 0f);
                anim.SetIKPositionWeight(AvatarIKGoal.RightHand, 0f);
                anim.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, 0f);
                anim.SetIKHintPositionWeight(AvatarIKHint.RightElbow, 0f);
                return;
            }
            Vector3 bpos = ball.transform.position;
            Vector3 target = (bpos - transform.position).sqrMagnitude < 9f || predictedHitPoint == Vector3.zero ? bpos : predictedHitPoint;
            // não estica além do alcance real do braço a partir do peito
            Transform chestT = sockets != null && sockets.Chest != null ? sockets.Chest : transform;
            Vector3 fromChest = target - chestT.position;
            float maxReach = (catchClip ? 0.85f : 1.05f) * Mathf.Max(0.5f, transform.lossyScale.y);
            if (fromChest.magnitude > maxReach) target = chestT.position + fromChest.normalized * maxReach;
            target -= transform.forward * 0.06f;                              // mãos um pouco atrás da bola

            if (catchClip)
            {
                Vector3 spread = transform.right * 0.11f;
                Vector3 lTarget = target - spread;
                Vector3 rTarget = target + spread;
                anim.SetIKPositionWeight(AvatarIKGoal.LeftHand, handIK);
                anim.SetIKPositionWeight(AvatarIKGoal.RightHand, handIK);
                anim.SetIKPosition(AvatarIKGoal.LeftHand, lTarget);
                anim.SetIKPosition(AvatarIKGoal.RightHand, rTarget);
                anim.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, handIK * 0.45f);
                anim.SetIKHintPositionWeight(AvatarIKHint.RightElbow, handIK * 0.45f);
                anim.SetIKHintPosition(AvatarIKHint.LeftElbow, Vector3.Lerp(chestT.position, lTarget, 0.5f) - transform.right * 0.22f - Vector3.up * 0.12f);
                anim.SetIKHintPosition(AvatarIKHint.RightElbow, Vector3.Lerp(chestT.position, rTarget, 0.5f) + transform.right * 0.22f - Vector3.up * 0.12f);
                return;
            }

            float side = diveSide == 0f ? 1f : diveSide;                      // +1 = mergulho para a direita do goleiro
            Vector3 up = Vector3.up * 0.09f;
            Vector3 along = transform.right * side * 0.03f;
            Vector3 lowHand = target - up + along, highHand = target + up - along;
            AvatarIKGoal lowGoal = side > 0f ? AvatarIKGoal.RightHand : AvatarIKGoal.LeftHand;
            AvatarIKGoal highGoal = side > 0f ? AvatarIKGoal.LeftHand : AvatarIKGoal.RightHand;
            anim.SetIKPositionWeight(lowGoal, handIK);
            anim.SetIKPositionWeight(highGoal, handIK);
            anim.SetIKPosition(lowGoal, lowHand);
            anim.SetIKPosition(highGoal, highHand);
            // cotovelos para fora (lado de cima / de baixo), impedindo que os antebraços se cruzem
            anim.SetIKHintPositionWeight(side > 0f ? AvatarIKHint.RightElbow : AvatarIKHint.LeftElbow, handIK * 0.6f);
            anim.SetIKHintPositionWeight(side > 0f ? AvatarIKHint.LeftElbow : AvatarIKHint.RightElbow, handIK * 0.6f);
            anim.SetIKHintPosition(side > 0f ? AvatarIKHint.RightElbow : AvatarIKHint.LeftElbow, Vector3.Lerp(chestT.position, lowHand, 0.5f) - Vector3.up * 0.25f);
            anim.SetIKHintPosition(side > 0f ? AvatarIKHint.LeftElbow : AvatarIKHint.RightElbow, Vector3.Lerp(chestT.position, highHand, 0.5f) + Vector3.up * 0.25f);
        }

        float handIK;
        float holdIK;
    }
}
