using UnityEngine;

namespace Craquez
{
    /// <summary>
    /// Câmeras do treino. Padrão: atrás do atacante, enquadrando a corrida para o gol.
    /// Outras: dinâmica baixa, transmissão de TV, aérea, atrás do gol e (modo goleiro) atrás do goleiro.
    /// </summary>
    public class CameraRig : MonoBehaviour
    {
        public enum Modo { AtrasDoJogador = 0, Dinamica = 1, TV = 2, Aerea = 3, AtrasDoGol = 4, Goleiro = 5, Menu = 6, VisaoJogador = 7, Comemoracao = 8, LateralProxima = 9, Estadio = 10, EstadioProximo = 11, RenteAoJogo = 12 }

        public static readonly Modo[] ModosAtacante = { Modo.AtrasDoJogador, Modo.RenteAoJogo, Modo.Estadio, Modo.EstadioProximo, Modo.Dinamica, Modo.TV, Modo.LateralProxima, Modo.Aerea, Modo.AtrasDoGol };
        public static readonly Modo[] ModosGoleiro = { Modo.Goleiro, Modo.RenteAoJogo, Modo.Estadio, Modo.EstadioProximo, Modo.AtrasDoGol, Modo.TV, Modo.LateralProxima, Modo.Aerea };
        public static readonly Modo[] ModosPartida = { Modo.Estadio, Modo.RenteAoJogo, Modo.EstadioProximo, Modo.TV, Modo.LateralProxima, Modo.AtrasDoJogador, Modo.Aerea, Modo.Dinamica };

        public static string Nome(Modo m)
        {
            switch (m)
            {
                case Modo.Estadio: return "Estádio Panorâmica";
                case Modo.EstadioProximo: return "Estádio Próxima";
                case Modo.RenteAoJogo: return "Rente ao Jogo (muito próxima)";
                case Modo.AtrasDoJogador: return "Atrás do Atacante";
                case Modo.Dinamica: return "Dinâmica (baixa)";
                case Modo.TV: return "Transmissão TV";
                case Modo.LateralProxima: return "Lateral Próxima (2 lados)";
                case Modo.Aerea: return "Aérea";
                case Modo.AtrasDoGol: return "Atrás do Gol";
                case Modo.Goleiro: return "Goleiro";
                case Modo.VisaoJogador: return "Visão do Jogador";
                case Modo.Comemoracao: return "Comemoração";
                default: return "Menu";
            }
        }

        public Transform player;
        public Transform keeper;
        public BallPhysics ball;
        public Modo mode = Modo.AtrasDoJogador;
        public bool goalkeeperRole;
        [Header("Partida")]
        public bool matchMode;
        [Tooltip("+1 = o jogador controlado ataca o gol em +X; -1 = em -X.")]
        public float attackDir = 1f;
        [Header("Bola parada (lateral, escanteio, tiro de meta, falta)")]
        public bool setPieceActive;
        public Vector3 setPieceFocus;
        public float setPieceStrength = 1f;
        float spBlend;
        [Tooltip("Cabeça do jogador controlado (visão do jogador).")]
        public Transform povHead;
        PovHeadHider hider;

        Camera cam;
        Vector3 vel;
        Vector3 lookPoint;
        Vector3 ballLead;
        Vector2 peek;
        float smoothedHeadY;
        Transform cachedPlayer;
        Transform autoPovHead;
        float shake;
        float orbit;

        void Awake()
        {
            cam = GetComponent<Camera>();
            WeatherSystem.OnLightning += OnThunder;
            BallPhysics.OnPostHit += OnPostShake;
        }

        void OnDestroy()
        {
            WeatherSystem.OnLightning -= OnThunder;
            BallPhysics.OnPostHit -= OnPostShake;
            UpdateHeadHider(false);
        }

        void OnThunder(float v) { shake = Mathf.Max(shake, 0.06f * v); }
        void OnPostShake(float v) { shake = Mathf.Max(shake, 0.045f * v); }

        public void Cycle()
        {
            var list = matchMode ? ModosPartida : (goalkeeperRole ? ModosGoleiro : ModosAtacante);
            int i = System.Array.IndexOf(list, mode);
            mode = list[(i + 1 + list.Length) % list.Length];
        }

        public void Snap()
        {
            ballLead = Vector3.zero;
            peek = Vector2.zero;
            smoothedHeadY = 0f;
            Vector3 pos, look; float fov;
            Desired(out pos, out look, out fov);
            transform.position = pos;
            lookPoint = look;
            Vector3 fwd = look - pos;
            if (fwd.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(fwd);
            if (cam != null) cam.fieldOfView = fov;
            vel = Vector3.zero;
        }

        Transform ActiveHead()
        {
            if (povHead != null) return povHead;
            if (player != cachedPlayer)
            {
                cachedPlayer = player;
                var s = player != null ? player.GetComponent<MixamoBoneSockets>() : null;
                autoPovHead = s != null ? s.Head : null;
            }
            return autoPovHead;
        }

        static void ClampInsideFence(ref Vector3 p)
        {
            p.x = Mathf.Clamp(p.x, -(Arena.FenceX - 0.6f), Arena.FenceX - 0.6f);
            p.z = Mathf.Clamp(p.z, -(Arena.FenceZ - 0.6f), Arena.FenceZ - 0.6f);
            if (p.y < 0.65f) p.y = 0.65f;
        }

        void Desired(out Vector3 pos, out Vector3 look, out float fov)
        {
            float ad = attackDir >= 0f ? 1f : -1f;
            Vector3 goal = new Vector3(ad * Arena.HalfLength, 1.0f, 0f);
            Vector3 pp = player != null ? player.position : Vector3.zero;
            Vector3 bp = ball != null ? ball.transform.position : pp;
            Vector3 kp = keeper != null ? keeper.position : Arena.AttackGoalCenter;
            switch (mode)
            {
                case Modo.Estadio:
                    {
                        // Estádio Panorâmica (padrão EA FC / eFootball) com zoom ampliado:
                        // Tribuna central com visão tática ampla e zoom reforçado sobre jogadores, uniformes e bola.
                        float leadX = bp.x + ballLead.x * 0.88f + peek.x * 9f;
                        float leadZ = bp.z + ballLead.z * 0.62f + peek.y * 5f;
                        float boxFactor = Mathf.InverseLerp(20f, 47f, Mathf.Abs(bp.x));
                        float camX = Mathf.Clamp(Mathf.Lerp(leadX, pp.x, 0.12f) * 0.60f, -28.5f, 28.5f);
                        float lookX = Mathf.Clamp(leadX * 0.78f, -39.5f, 39.5f);
                        float lookZ = Mathf.Clamp(leadZ * 0.40f, -11.5f, 12.5f) + 1.1f;
                        pos = new Vector3(camX, Mathf.Lerp(20.4f, 18.2f, boxFactor), -Arena.HalfWidth - Mathf.Lerp(15.2f, 13.2f, boxFactor));
                        look = new Vector3(lookX, 0.58f, lookZ);
                        float aspect = cam != null && cam.aspect > 0.5f ? cam.aspect : 1.7778f;
                        float baseV = 2f * Mathf.Atan(0.555f / Mathf.Min(aspect, 1.85f)) * Mathf.Rad2Deg;
                        fov = Mathf.Clamp(Mathf.Lerp(baseV, baseV - 2.5f, boxFactor), 30.5f, 39f);
                        break;
                    }
                case Modo.EstadioProximo:
                    {
                        // Estádio Próxima: tribuna central ainda mais próxima da ação com zoom bem pronunciado
                        float leadX = bp.x + ballLead.x * 0.90f + peek.x * 8f;
                        float leadZ = bp.z + ballLead.z * 0.68f + peek.y * 5f;
                        float boxFactor = Mathf.InverseLerp(20f, 47f, Mathf.Abs(bp.x));
                        float camX = Mathf.Clamp(Mathf.Lerp(leadX, pp.x, 0.14f) * 0.68f, -32f, 32f);
                        float lookX = Mathf.Clamp(leadX * 0.84f, -42.5f, 42.5f);
                        float lookZ = Mathf.Clamp(leadZ * 0.48f, -14f, 15f) + 0.9f;
                        pos = new Vector3(camX, Mathf.Lerp(17.8f, 15.8f, boxFactor), -Arena.HalfWidth - Mathf.Lerp(12.2f, 10.4f, boxFactor));
                        look = new Vector3(lookX, 0.62f, lookZ);
                        float aspect = cam != null && cam.aspect > 0.5f ? cam.aspect : 1.7778f;
                        float baseV2 = 2f * Mathf.Atan(0.465f / Mathf.Min(aspect, 1.85f)) * Mathf.Rad2Deg;
                        fov = Mathf.Clamp(Mathf.Lerp(baseV2, baseV2 - 2.4f, boxFactor), 26f, 33.5f);
                        break;
                    }
                case Modo.TV when matchMode:
                    {
                        // transmissão TV com zoom ampliado: acompanha o lance de perto com foco cinematográfico
                        float leadX = bp.x + ballLead.x + peek.x * 7f;
                        float leadZ = bp.z + ballLead.z * 0.75f + peek.y * 4.5f;
                        float x = Mathf.Clamp(Mathf.Lerp(leadX, pp.x, 0.14f), -43f, 43f);
                        look = new Vector3(Mathf.Clamp(leadX, -48.5f, 48.5f), 0.65f, Mathf.Clamp(leadZ, -26f, 26f) * 0.78f);
                        float boxZoom = Mathf.InverseLerp(26f, 48f, Mathf.Abs(bp.x));
                        Vector3 far = new Vector3(x, 18.8f, -Arena.HalfWidth - 19.5f);
                        pos = look + (far - look) * Mathf.Lerp(0.68f, 0.57f, boxZoom);
                        fov = Mathf.Lerp(27.5f, 24.5f, boxZoom);
                        break;
                    }
                case Modo.RenteAoJogo:
                    {
                        // câmera bem próxima: baixa, logo atrás e ao lado da ação, jogadores em tamanho grande
                        Vector3 fo = new Vector3(ad, 0f, 0f);
                        Vector3 focus = bp + ballLead * 0.6f + new Vector3(peek.x * 3f, 0f, peek.y * 2f);
                        focus.y = 0.9f;
                        pos = focus - fo * 7.5f + new Vector3(0f, 3.4f, -3.2f);
                        ClampInsideFence(ref pos);
                        look = focus + fo * 3.2f;
                        fov = 52f;
                        break;
                    }
                case Modo.LateralProxima:
                    {
                        // câmera lateral próxima com zoom reforçado: jogadores grandes e nítidos vendo os dois lados de frente
                        float cx = Mathf.Clamp((bp.x + ballLead.x) * 0.36f + peek.x * 6f, -16.5f, 16.5f);
                        float cz = Mathf.Clamp(bp.z * 0.28f + peek.y * 3f, -6.5f, 7.5f) + 1.6f;
                        pos = new Vector3(cx, 11.2f, -Arena.HalfWidth - 8.2f);
                        ClampInsideFence(ref pos);
                        look = new Vector3(cx * 1.12f, 0.62f, cz);
                        float aspect = cam != null && cam.aspect > 0.5f ? cam.aspect : 1.7778f;
                        fov = Mathf.Clamp(2f * Mathf.Atan(0.84f / aspect) * Mathf.Rad2Deg, 44f, 54f);
                        break;
                    }
                case Modo.VisaoJogador:
                    {
                        Transform headTf = ActiveHead();
                        Vector3 rawHead = headTf != null ? headTf.position : pp + Vector3.up * 1.66f;
                        if (smoothedHeadY <= 0.01f || Mathf.Abs(rawHead.y - smoothedHeadY) > 0.6f) smoothedHeadY = rawHead.y;
                        else smoothedHeadY = Mathf.Lerp(smoothedHeadY, rawHead.y, 1f - Mathf.Exp(-10f * Time.deltaTime));
                        Vector3 head = new Vector3(rawHead.x, smoothedHeadY, rawHead.z);
                        Vector3 f = player != null ? player.forward : Vector3.right * ad;
                        f.y = 0f;
                        f = f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.right * ad;
                        if (peek.sqrMagnitude > 0.001f) f = Quaternion.Euler(0f, peek.x * 38f, 0f) * f;
                        pos = head + f * 0.13f + Vector3.up * 0.05f;
                        Vector3 ahead = pos + f * 12f + Vector3.down * (1.05f - peek.y * 2.4f);
                        Vector3 toB = bp - pos; toB.y = 0f;
                        float vis = toB.sqrMagnitude > 0.1f ? Mathf.Clamp01((Vector3.Dot(toB.normalized, f) - 0.1f) / 0.65f) : 0f;
                        look = Vector3.Lerp(ahead, bp + Vector3.up * 0.2f, vis * 0.52f);
                        fov = 72f;
                        break;
                    }
                case Modo.Comemoracao:
                    {
                        Vector3 f = player != null ? player.forward : Vector3.right;
                        f.y = 0f;
                        f = f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.right;
                        pos = pp + f * 4.5f + Vector3.up * 1.9f + Vector3.Cross(Vector3.up, f) * 1.2f;
                        ClampInsideFence(ref pos);
                        look = pp + Vector3.up * 1.2f;
                        fov = 46f;
                        break;
                    }
                case Modo.TV:
                    {
                        float focusX = Mathf.Lerp(pp.x, bp.x + ballLead.x * 0.7f, 0.55f) + peek.x * 6f;
                        float x = Mathf.Clamp(focusX, -38f, 46f);
                        pos = new Vector3(x - 3.5f, 15.2f, -Arena.HalfWidth - 13.8f);
                        look = new Vector3(focusX + 2.5f, 0.58f, (Mathf.Lerp(pp.z, bp.z, 0.5f) + peek.y * 4f) * 0.8f);
                        fov = 26.5f;
                        break;
                    }
                case Modo.Aerea:
                    {
                        Vector3 c = Vector3.Lerp(pp, bp + ballLead * 0.6f, 0.5f);
                        pos = new Vector3(c.x - 11.5f * ad + peek.x * 5f, 24.5f, c.z * 0.68f + peek.y * 5f);
                        look = new Vector3(c.x + 3.5f * ad + peek.x * 5f, 0.2f, c.z * 0.82f + peek.y * 5f);
                        fov = 39f;
                        break;
                    }
                case Modo.AtrasDoGol:
                    {
                        pos = Arena.AttackGoalCenter + new Vector3(8.5f, 4.2f, Mathf.Clamp(bp.z * 0.25f, -3.5f, 3.5f));
                        ClampInsideFence(ref pos);
                        look = new Vector3(Mathf.Lerp(bp.x, Arena.HalfLength - 12f, 0.3f), 0.8f, bp.z * 0.7f);
                        fov = 50f;
                        break;
                    }
                case Modo.Goleiro:
                    {
                        float gkSide = Mathf.Abs(kp.x) > 1f ? Mathf.Sign(kp.x) : 1f;
                        Vector3 toBall = bp - kp; toBall.y = 0f;
                        Vector3 dir = toBall.sqrMagnitude > 0.5f ? toBall.normalized : -Vector3.right * gkSide;
                        pos = kp - dir * 4.5f + Vector3.up * 2.6f;
                        pos.x = gkSide > 0f
                            ? Mathf.Min(pos.x, Arena.HalfLength + 1.6f)
                            : Mathf.Max(pos.x, -Arena.HalfLength - 1.6f);
                        ClampInsideFence(ref pos);
                        look = Vector3.Lerp(kp + Vector3.up * 1.2f, bp + ballLead * 0.35f, 0.62f);
                        fov = 58f;
                        break;
                    }
                case Modo.Dinamica:
                    {
                        Vector3 toGoal = goal - pp; toGoal.y = 0f;
                        float bylineBlend = Mathf.InverseLerp(3.5f, 15f, Mathf.Abs(goal.x - pp.x));
                        Vector3 goalDir = toGoal.sqrMagnitude > 1f ? toGoal.normalized : Vector3.right * ad;
                        Vector3 dir = Vector3.Slerp(Vector3.right * ad, goalDir, bylineBlend).normalized;
                        Vector3 side = Vector3.Cross(Vector3.up, dir);
                        pos = pp - dir * 3.6f + Vector3.up * 1.48f + side * 1.05f;
                        ClampInsideFence(ref pos);
                        look = pp + dir * (6f + peek.y * 3f) + side * (peek.x * 3.2f) + Vector3.up * 1.0f;
                        fov = 60f;
                        break;
                    }
                case Modo.Menu:
                    {
                        orbit += Time.deltaTime * 4f;
                        Vector3 c = new Vector3(38f, 0f, 0f);
                        pos = c + Quaternion.Euler(0f, orbit, 0f) * new Vector3(-26f, 9f, -18f);
                        look = Arena.AttackGoalCenter + new Vector3(-10f, 1.2f, 0f);
                        fov = 45f;
                        break;
                    }
                default:
                    {
                        // atrás do atacante, enquadrando a corrida até o gol sem chicotear na linha de fundo
                        Vector3 toGoal = goal - pp; toGoal.y = 0f;
                        float bylineBlend = Mathf.InverseLerp(4f, 16f, Mathf.Abs(goal.x - pp.x));
                        Vector3 goalDir = toGoal.sqrMagnitude > 1f ? toGoal.normalized : Vector3.right * ad;
                        Vector3 dir = matchMode ? Vector3.right * ad : Vector3.Slerp(Vector3.right * ad, goalDir, bylineBlend).normalized;
                        Vector3 side = Vector3.Cross(Vector3.up, dir);
                        float dist = matchMode ? 9f : Mathf.Lerp(5.0f, 6.4f, Mathf.Clamp01(toGoal.magnitude / 35f));
                        pos = pp - dir * dist + Vector3.up * (matchMode ? 4.2f : 2.35f) + side * Mathf.Clamp((bp - pp).z * 0.15f, -1.2f, 1.2f);
                        ClampInsideFence(ref pos);
                        Vector3 baseLook = Vector3.Lerp(pp + Vector3.up * 1.0f + dir * 4.5f,
                            matchMode ? Vector3.Lerp(pp, bp + ballLead * 0.5f, 0.5f) + dir * 6f : goal, 0.14f);
                        look = baseLook + side * (peek.x * 3.5f) + dir * (peek.y * 3.0f);
                        fov = matchMode ? 58f : 54f;
                        break;
                    }
            }
        }

        /// <summary>
        /// Bola parada: aproxima o ponto de mira da cobrança, afasta a câmera, sobe e abre o campo de visão,
        /// para que a linha lateral/escanteio apareça inteira em vez de ficar cortada ou escondida.
        /// </summary>
        void ApplySetPiece(ref Vector3 pos, ref Vector3 look, ref float fov)
        {
            if (mode == Modo.VisaoJogador || mode == Modo.Comemoracao || mode == Modo.Menu) return;
            float b = Mathf.SmoothStep(0f, 1f, spBlend) * Mathf.Clamp01(setPieceStrength);
            Vector3 f = new Vector3(setPieceFocus.x, 0.6f, setPieceFocus.z);

            // mira entre o lance e a cobrança (puxa mais para o ponto da bola parada)
            Vector3 newLook = Vector3.Lerp(look, f, 0.7f * b);
            newLook.y = Mathf.Lerp(look.y, 0.6f, b);

            // recua ao longo da linha câmera→mira e sobe
            Vector3 back = pos - look;
            Vector3 newPos = newLook + back * (1f + 0.42f * b);
            newPos.y = pos.y + 5.5f * b;

            // câmeras que ficam dentro do estádio não podem atravessar a cerca
            if (mode == Modo.RenteAoJogo || mode == Modo.LateralProxima || mode == Modo.Dinamica || mode == Modo.Aerea ||
                mode == Modo.AtrasDoGol || mode == Modo.Goleiro || mode == Modo.AtrasDoJogador)
                ClampInsideFence(ref newPos);

            pos = newPos;
            look = newLook;
            fov = Mathf.Min(fov + 9f * b, 62f);
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            Vector3 targetLead = Vector3.zero;
            if (ball != null && !ball.IsHeld)
            {
                Vector3 bv = ball.Velocity;
                targetLead = Vector3.ClampMagnitude(new Vector3(bv.x, 0f, bv.z) * 0.22f, 4.5f);
            }
            ballLead = Vector3.Lerp(ballLead, targetLead, 1f - Mathf.Exp(-4.5f * dt));
            peek = Vector2.Lerp(peek, InputBridge.Look, 1f - Mathf.Exp(-8f * dt));

            Vector3 pos, look; float fov;
            Desired(out pos, out look, out fov);
            spBlend = Mathf.MoveTowards(spBlend, (matchMode && setPieceActive) ? 1f : 0f, dt * 1.6f);
            if (spBlend > 0.001f) ApplySetPiece(ref pos, ref look, ref fov);
            bool pov = mode == Modo.VisaoJogador;
            UpdateHeadHider(pov);
            if (cam != null) cam.nearClipPlane = pov ? 0.05f : 0.1f;
            float smooth = mode == Modo.Menu ? 0.5f : (mode == Modo.Dinamica ? 0.12f : (pov ? 0.03f : 0.20f));
            transform.position = Vector3.SmoothDamp(transform.position, pos, ref vel, smooth);
            lookPoint = Vector3.Lerp(lookPoint, look, 1f - Mathf.Exp(-(pov ? 11f : 6.5f) * dt));
            Vector3 fwd = lookPoint - transform.position;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.right;
            Quaternion q = Quaternion.LookRotation(fwd);
            if (shake > 0f)
            {
                q *= Quaternion.Euler(Random.insideUnitSphere * shake * 20f);
                shake = Mathf.MoveTowards(shake, 0f, dt * 0.16f);
            }
            transform.rotation = q;
            if (cam != null) cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fov, 1f - Mathf.Exp(-4.5f * dt));
        }

        /// <summary>Na visão do jogador, oculta apenas as malhas da cabeça e cabelo (mantendo sombra e sem deformar o pescoço).</summary>
        void UpdateHeadHider(bool pov)
        {
            Transform targetRoot = pov ? player : null;
            if (hider != null && (targetRoot == null || hider.targetRoot != targetRoot))
            {
                hider.Restore();
                Destroy(hider);
                hider = null;
            }
            if (targetRoot != null && hider == null)
            {
                hider = targetRoot.gameObject.AddComponent<PovHeadHider>();
                hider.Bind(targetRoot);
            }
        }
    }

    /// <summary>
    /// Oculta a cabeça e o corte de cabelo 3D na visão em primeira pessoa usando ShadowsOnly:
    /// a câmera não vê o interior da malha, a sombra da cabeça continua no gramado e o pescoço não deforma.
    /// </summary>
    [DefaultExecutionOrder(2000)]
    public class PovHeadHider : MonoBehaviour
    {
        public Transform targetRoot;
        readonly System.Collections.Generic.List<Renderer> renderers = new System.Collections.Generic.List<Renderer>();
        readonly System.Collections.Generic.List<UnityEngine.Rendering.ShadowCastingMode> modes = new System.Collections.Generic.List<UnityEngine.Rendering.ShadowCastingMode>();

        public void Bind(Transform root)
        {
            targetRoot = root;
            renderers.Clear();
            modes.Clear();
            if (root == null) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || PlayerLook.EhCorpo(r)) continue;
                renderers.Add(r);
                modes.Add(r.shadowCastingMode);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            }
        }

        void LateUpdate()
        {
            for (int i = 0; i < renderers.Count; i++)
                if (renderers[i] != null)
                    renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
        }

        public void Restore()
        {
            for (int i = 0; i < renderers.Count; i++)
                if (renderers[i] != null)
                    renderers[i].shadowCastingMode = modes[i];
            renderers.Clear();
            modes.Clear();
        }

        void OnDestroy() { Restore(); }
    }
}
