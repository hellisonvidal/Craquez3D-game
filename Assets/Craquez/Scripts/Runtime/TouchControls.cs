using System.Collections.Generic;
using UnityEngine;

namespace Craquez
{
    /// <summary>
    /// Controles de toque estilo eFootball Mobile Clássico (losango ergonômico de 4 botões + gestos de deslizar):
    /// - Esquerda: Analógico virtual respeitando Screen.safeArea (Flutuante, Fixo ou Ancorado).
    /// - Direita (Com a Bola - Ataque):
    ///     * PASSE (baixo): tocar/segurar = Passe Rasteiro; deslizar p/ cima = Cruzamento / Passe Alto.
    ///     * CHUTE (esquerda): tocar/segurar = Chute; deslizar p/ baixo = Colocado; deslizar p/ cima = Cavadinha.
    ///     * ENFIADA (topo): tocar/segurar = Passe em Profundidade; deslizar p/ cima = Profundidade Alta.
    ///     * CORRER (direita): segurar = Correr (Dash); toque duplo / deslizar p/ cima = Finta / Drible.
    /// - Direita (Sem a Bola - Defesa):
    ///     * PRESSÃO (baixo): segurar = Pressão e bote assistido; deslizar p/ cima = Cercar (Match-up).
    ///     * BOTE (esquerda): tocar = Bote em pé; deslizar p/ baixo = Carrinho; deslizar p/ cima = Saída do Goleiro.
    ///     * TROCAR (topo): Trocar Jogador (Cursor).
    ///     * CORRER (direita): Correr (Dash).
    /// - Modo Goleiro (Treino): MERGULHAR, DEFESA, SALTAR, SAIR.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class TouchControls : MonoBehaviour
    {
        public Texture2D circle;
        public bool visible;
        public bool goalkeeperMode;
        [Tooltip("Partida 11 x 11: alterna dinamicamente os 4 botões clássicos do eFootball entre Ataque e Defesa.")]
        public bool matchMode;
        public System.Func<bool> matchHasBall;

        enum SwipeDir { None = 0, Up = 1, Down = 2 }

        class Button
        {
            public string trainLabel, gkLabel, atkLabel, defLabel;
            public string atkUpHint, atkDownHint, defUpHint, defDownHint;
            public Vector2 diamondOffset; // deslocamento a partir do centro do losango (em frações da altura segura)
            public float radius;
            public int finger = int.MinValue;
            public Vector2 pressStart, curPos;
            public SwipeDir swipe;
            public bool held;
            public bool lockedAtk;
            public bool wasModeLocked;
            public float pressAnim;
            public Color atkColor, defColor;
        }

        readonly List<PointerPoint> pointers = new List<PointerPoint>();
        readonly HashSet<int> seen = new HashSet<int>();

        // Losango simétrico estilo gamepad / eFootball Mobile Clássico (zero sobreposição de áreas de toque):
        // Centro do losango ancorado no canto inferior direito da área segura (safeArea)
        readonly Button btnBottom = new Button
        {
            trainLabel = "RASTEIRO", gkLabel = "DEFESA", atkLabel = "PASSE", defLabel = "PRESSÃO",
            atkUpHint = "▲ CRUZAR", atkDownHint = "", defUpHint = "▲ CERCAR", defDownHint = "",
            diamondOffset = new Vector2(0f, -0.122f), radius = 0.072f,
            atkColor = UiKit.Blue, defColor = UiKit.Green
        };
        readonly Button btnLeft = new Button
        {
            trainLabel = "CHUTE", gkLabel = "MERGULHAR", atkLabel = "CHUTE", defLabel = "BOTE",
            atkUpHint = "▲ CAVADINHA", atkDownHint = "▼ COLOCADO", defUpHint = "▲ GOLEIRO", defDownHint = "▼ CARRINHO",
            diamondOffset = new Vector2(-0.126f, 0f), radius = 0.076f,
            atkColor = UiKit.Red, defColor = new Color(0.94f, 0.42f, 0.22f)
        };
        readonly Button btnTop = new Button
        {
            trainLabel = "COLOCADO", gkLabel = "SALTAR", atkLabel = "ENFIADA", defLabel = "TROCAR",
            atkUpHint = "▲ COBERTURA", atkDownHint = "", defUpHint = "", defDownHint = "",
            diamondOffset = new Vector2(0f, 0.122f), radius = 0.070f,
            atkColor = UiKit.Yellow, defColor = new Color(0.20f, 0.78f, 0.92f)
        };
        readonly Button btnRight = new Button
        {
            trainLabel = "CORRER", gkLabel = "SAIR", atkLabel = "CORRER", defLabel = "CORRER",
            atkUpHint = "▲ FINTA", atkDownHint = "", defUpHint = "", defDownHint = "",
            diamondOffset = new Vector2(0.126f, 0f), radius = 0.073f,
            atkColor = UiKit.Green, defColor = UiKit.Green
        };
        Button[] buttons;

        int stickFinger = int.MinValue;
        Vector2 stickOrigin, stickPos;
        bool stickSprint;
        bool padHidden;
        float lastDashTapTime = -10f;
        float skillPulseUntil = -10f;

        float Scale { get { return GameSettings.EscalaControles; } }

        static Rect SafeScreenRect()
        {
            Rect sa = Screen.safeArea;
            if (sa.width < 64f || sa.height < 64f) return new Rect(0f, 0f, Screen.width, Screen.height);
            return sa;
        }

        Vector2 DiamondCenter()
        {
            Rect sa = SafeScreenRect();
            float H = sa.height;
            float spreadScale = Mathf.Lerp(1f, Scale, 0.65f);
            float marginRight = H * 0.235f * spreadScale;
            float marginBottom = H * 0.245f * spreadScale;
            // Garante que a borda esquerda do losango nunca invada o minimapa central (W * 0.66)
            float minCenterX = Screen.width * 0.66f + H * 0.21f * spreadScale;
            float cx = Mathf.Max(minCenterX, sa.xMax - marginRight);
            cx = Mathf.Min(cx, sa.xMax - H * 0.205f * Scale);
            float cy = sa.yMin + marginBottom;
            return new Vector2(cx, cy);
        }

        Vector2 StickHome
        {
            get
            {
                Rect sa = SafeScreenRect();
                float H = sa.height;
                float s = Mathf.Lerp(1f, Scale, 0.65f);
                return new Vector2(sa.xMin + H * 0.235f * s, sa.yMin + H * 0.245f * s);
            }
        }

        public bool Showing { get { return visible && !padHidden; } }
        GUIStyle labelStyle, subStyle;
        int styleH;

        void Awake()
        {
            buttons = new[] { btnBottom, btnLeft, btnTop, btnRight };
            visible = Application.isMobilePlatform && !Platform.IsTv;
        }

        void OnDisable() { ClearVirtual(); }

        static void ClearVirtual()
        {
            InputBridge.VirtualMove = Vector2.zero;
            InputBridge.VirtualShoot = InputBridge.VirtualFinesse = InputBridge.VirtualChip = InputBridge.VirtualSprint = false;
            InputBridge.VirtualLow = InputBridge.VirtualSkill = InputBridge.VirtualKnock = false;
            InputBridge.VirtualPass = InputBridge.VirtualThroughBall = InputBridge.VirtualCross = InputBridge.VirtualLoftedThrough = false;
            InputBridge.VirtualMatchUp = InputBridge.VirtualSlide = InputBridge.VirtualPressure = InputBridge.VirtualSwitch = InputBridge.VirtualKeeperRush = false;
        }

        bool IsAttackingNow()
        {
            return matchMode && matchHasBall != null && matchHasBall();
        }

        bool ButtonAttacking(Button b)
        {
            if (!matchMode) return true;
            return b.wasModeLocked ? b.lockedAtk : IsAttackingNow();
        }

        string Label(Button b)
        {
            if (matchMode)
            {
                bool atk = ButtonAttacking(b);
                if (b.held && b.swipe == SwipeDir.Up)
                {
                    if (atk && b == btnLeft) return "CAVADINHA";
                    if (atk && b == btnBottom) return "CRUZAR";
                    if (atk && b == btnTop) return "COBERTURA";
                    if (atk && b == btnRight) return "FINTA";
                    if (!atk && b == btnBottom) return "CERCAR";
                    if (!atk && b == btnLeft) return "GOLEIRO";
                }
                else if (b.held && b.swipe == SwipeDir.Down)
                {
                    if (atk && b == btnLeft) return "COLOCADO";
                    if (!atk && b == btnLeft) return "CARRINHO";
                }
                // Em modo defesa, mostra ambos os rótulos no botão esquerdo para maior clareza
                if (!atk && b == btnLeft && !b.held)
                {
                    return "BOTE\nCARRINHO";
                }
                return atk ? b.atkLabel : b.defLabel;
            }
            if (goalkeeperMode) return b.gkLabel;
            if (b.held && b == btnLeft)
            {
                if (b.swipe == SwipeDir.Up) return "CAVADINHA";
                if (b.swipe == SwipeDir.Down) return "COLOCADO";
            }
            return b.trainLabel;
        }

        Vector2 ButtonScreen(Button b)
        {
            Rect sa = SafeScreenRect();
            float h = sa.height * Mathf.Lerp(1f, Scale, 0.78f);
            return DiamondCenter() + b.diamondOffset * h;
        }

        float ButtonRadius(Button b)
        {
            return b.radius * SafeScreenRect().height * Mathf.Lerp(1f, Scale, 0.78f);
        }

        float StickRadius { get { return SafeScreenRect().height * 0.115f * Mathf.Lerp(1f, Scale, 0.78f); } }

        static bool InTopHudBar(Vector2 pos)
        {
            float s = Screen.height / 1080f;
            return pos.y > Screen.height - 96f * s && pos.x > Screen.width - 440f * s;
        }

        void Update()
        {
            if (InputBridge.ToggleTouchPressed) visible = !visible;
            if (!visible) { ClearVirtual(); stickFinger = int.MinValue; return; }

            InputBridge.GetPointers(pointers);
            if (InputBridge.GamepadActive) padHidden = true;
            if (pointers.Count > 0) padHidden = false;
            if (padHidden)
            {
                ClearVirtual();
                stickFinger = int.MinValue;
                foreach (var b in buttons) { b.finger = int.MinValue; b.wasModeLocked = false; b.swipe = SwipeDir.None; }
                return;
            }

            bool liveAtk = IsAttackingNow();
            bool stickAlive = false;
            foreach (var b in buttons) b.held = false;
            seen.Clear();

            float swipeThreshold = SafeScreenRect().height * 0.038f * Mathf.Lerp(1f, Scale, 0.7f);

            foreach (var p in pointers)
            {
                seen.Add(p.id);
                if (p.id == stickFinger) { stickAlive = true; stickPos = p.position; continue; }
                bool claimed = false;
                foreach (var b in buttons)
                {
                    if (b.finger == p.id)
                    {
                        b.held = true;
                        b.curPos = p.position;
                        float dy = p.position.y - b.pressStart.y;
                        SwipeDir nextSwipe = dy > swipeThreshold ? SwipeDir.Up : (dy < -swipeThreshold ? SwipeDir.Down : SwipeDir.None);
                        if (b == btnRight && nextSwipe == SwipeDir.Up && b.swipe != SwipeDir.Up)
                            skillPulseUntil = Time.unscaledTime + 0.16f;
                        b.swipe = nextSwipe;
                        claimed = true;
                        break;
                    }
                }
                if (claimed) continue;
                if (InTopHudBar(p.position)) continue;

                Button best = null; float bestD = float.MaxValue;
                foreach (var b in buttons)
                {
                    if (b.finger != int.MinValue) continue;
                    float d = Vector2.Distance(p.position, ButtonScreen(b));
                    // 1.18 * raio: área generosa porém estritamente sem sobreposição com os vizinhos do losango
                    if (d < ButtonRadius(b) * 1.18f && d < bestD) { best = b; bestD = d; }
                }
                if (best != null)
                {
                    best.finger = p.id;
                    best.held = true;
                    best.pressStart = p.position;
                    best.curPos = p.position;
                    best.swipe = SwipeDir.None;
                    best.lockedAtk = liveAtk;
                    best.wasModeLocked = true;
                    if (best == btnRight)
                    {
                        float now = Time.unscaledTime;
                        if (now - lastDashTapTime < 0.28f) skillPulseUntil = now + 0.14f;
                        lastDashTapTime = now;
                    }
                    continue;
                }
                if (stickFinger == int.MinValue && p.position.x < Screen.width * 0.46f && p.position.y < Screen.height * 0.82f)
                {
                    stickFinger = p.id; stickPos = p.position; stickAlive = true; stickSprint = false;
                    stickOrigin = GameSettings.Joystick == ModoJoystick.Fixo ? StickHome : p.position;
                }
            }

            foreach (var b in buttons)
            {
                if (b.finger != int.MinValue && !seen.Contains(b.finger))
                {
                    b.finger = int.MinValue;
                    b.wasModeLocked = false;
                    b.swipe = SwipeDir.None;
                }
            }
            if (!stickAlive) { stickFinger = int.MinValue; stickSprint = false; }

            Vector2 move = Vector2.zero;
            if (stickFinger != int.MinValue)
            {
                Vector2 d = stickPos - stickOrigin;
                float r = StickRadius;
                float raw = d.magnitude / r;
                if (GameSettings.CorrerNoAnalogico)
                {
                    if (raw > 1.12f) stickSprint = true;
                    else if (raw < 0.8f) stickSprint = false;
                }
                else stickSprint = false;
                if (d.magnitude > r)
                {
                    if (GameSettings.Joystick == ModoJoystick.Flutuante) { stickOrigin = stickPos - d.normalized * r; d = stickPos - stickOrigin; }
                    else d = d.normalized * r;
                }
                float m = d.magnitude / r;
                const float dead = 0.05f;
                move = m > dead ? d.normalized * Mathf.Pow(Mathf.Clamp01((m - dead) / (0.85f - dead)), 0.8f) : Vector2.zero;
            }
            float dt = Time.unscaledDeltaTime;
            foreach (var b in buttons) b.pressAnim = Mathf.MoveTowards(b.pressAnim, b.held ? 1f : 0f, dt * 12f);

            ClearVirtual();
            InputBridge.VirtualMove = move;
            InputBridge.VirtualSprint = btnRight.held || stickSprint;
            if (Time.unscaledTime < skillPulseUntil && (!matchMode || liveAtk))
                InputBridge.VirtualSkill = true;

            if (matchMode)
            {
                // Botão Esquerdo do losango: CHUTE (ataque) / BOTE ou CARRINHO (defesa)
                if (btnLeft.held)
                {
                    if (ButtonAttacking(btnLeft))
                    {
                        InputBridge.VirtualShoot = true;
                        if (btnLeft.swipe == SwipeDir.Down) InputBridge.VirtualSkill = true; // R1 + Chute = Colocado
                        else if (btnLeft.swipe == SwipeDir.Up) InputBridge.VirtualKnock = true; // L1 + Chute = Cavadinha
                    }
                    else
                    {
                        if (btnLeft.swipe == SwipeDir.Up) InputBridge.VirtualKeeperRush = true;
                        else if (btnLeft.swipe == SwipeDir.Down) InputBridge.VirtualSlide = true;
                        else InputBridge.VirtualShoot = true; // Bote em pé limpo (Standing Tackle)
                    }
                }
                // Botão Inferior do losango: PASSE (ataque) / PRESSÃO (defesa)
                if (btnBottom.held)
                {
                    if (ButtonAttacking(btnBottom))
                    {
                        if (btnBottom.swipe == SwipeDir.Up) InputBridge.VirtualCross = true;
                        else { InputBridge.VirtualPass = true; InputBridge.VirtualLow = true; }
                    }
                    else
                    {
                        if (btnBottom.swipe == SwipeDir.Up) InputBridge.VirtualMatchUp = true;
                        else { InputBridge.VirtualPressure = true; InputBridge.VirtualLow = true; }
                    }
                }
                // Botão Topo do losango: ENFIADA (ataque) / TROCAR (defesa)
                if (btnTop.held)
                {
                    if (ButtonAttacking(btnTop))
                    {
                        InputBridge.VirtualThroughBall = true;
                        InputBridge.VirtualChip = true;
                        if (btnTop.swipe == SwipeDir.Up) InputBridge.VirtualLoftedThrough = true;
                    }
                    else
                    {
                        InputBridge.VirtualSwitch = true;
                        InputBridge.VirtualKnock = true;
                    }
                }
            }
            else if (goalkeeperMode)
            {
                InputBridge.VirtualShoot = btnLeft.held;
                InputBridge.VirtualFinesse = btnBottom.held;
                InputBridge.VirtualChip = btnTop.held;
                InputBridge.VirtualSlide = btnLeft.held && btnLeft.swipe == SwipeDir.Down;
            }
            else
            {
                // Arena de Treino (Atacante)
                if (btnLeft.held)
                {
                    if (btnLeft.swipe == SwipeDir.Down) InputBridge.VirtualFinesse = true;
                    else if (btnLeft.swipe == SwipeDir.Up) InputBridge.VirtualChip = true;
                    else InputBridge.VirtualShoot = true;
                }
                InputBridge.VirtualLow = btnBottom.held;
                InputBridge.VirtualFinesse = InputBridge.VirtualFinesse || btnTop.held;
            }
        }

        /// <summary>Retorna true se o ponto (tela, origem embaixo) está sobre um controle de toque.</summary>
        public bool Covers(Vector2 screenPos)
        {
            if (!Showing) return false;
            Vector2 stickCenter = stickFinger != int.MinValue ? stickOrigin : StickHome;
            if (Vector2.Distance(screenPos, stickCenter) < StickRadius * 1.35f) return true;
            foreach (var b in buttons) if (Vector2.Distance(screenPos, ButtonScreen(b)) < ButtonRadius(b) * 1.25f) return true;
            return false;
        }

        public void Draw()
        {
            if (!Showing) return;
            float H = Screen.height;
            if (labelStyle == null || styleH != Screen.height)
            {
                styleH = Screen.height;
                labelStyle = new GUIStyle(GUI.skin.label)
                {
                    font = Compat.DefaultFont(),
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    fontSize = Mathf.RoundToInt(H * 0.0195f),
                    wordWrap = false,
                    clipping = TextClipping.Overflow
                };
                subStyle = new GUIStyle(labelStyle)
                {
                    fontSize = Mathf.RoundToInt(H * 0.0125f),
                };
            }

            // Analógico esquerdo
            float R = StickRadius;
            Vector2 o = stickFinger != int.MinValue ? stickOrigin : StickHome;
            Vector2 k = o;
            if (stickFinger != int.MinValue)
            {
                Vector2 dk = stickPos - o;
                k = o + Vector2.ClampMagnitude(dk, R);
            }
            Vector2 og = new Vector2(o.x, H - o.y), kg = new Vector2(k.x, H - k.y);
            float act = stickFinger != int.MinValue ? 1f : 0.62f;
            UiKit.Disc(og, R * 1.04f, new Color(0.02f, 0.05f, 0.14f, 0.44f * act));
            UiKit.RingAt(og, R, new Color(1f, 1f, 1f, 0.42f * act));
            UiKit.RingAt(og, R * 0.58f, new Color(1f, 1f, 1f, 0.14f * act));
            if (GameSettings.CorrerNoAnalogico)
                UiKit.RingAt(og, R * 1.12f, stickSprint ? UiKit.A(UiKit.Green, 0.95f) : new Color(1f, 1f, 1f, 0.12f * act));
            UiKit.Disc(kg, R * 0.40f, new Color(1f, 1f, 1f, 0.82f * act));
            UiKit.RingAt(kg, R * 0.40f, UiKit.A(UiKit.Cyan, 0.92f * act));

            // Guia central discreta do losango de botões
            Vector2 dc = DiamondCenter();
            UiKit.Disc(new Vector2(dc.x, H - dc.y), H * 0.008f, new Color(1f, 1f, 1f, 0.16f));

            // 4 botões eFootball em losango à direita
            foreach (var b in buttons)
            {
                bool atk = ButtonAttacking(b);
                Color baseCol = (!matchMode || atk) ? b.atkColor : b.defColor;
                Vector2 c = ButtonScreen(b);
                Vector2 g = new Vector2(c.x, H - c.y);
                if (b.held && b.swipe != SwipeDir.None)
                    g.y += (b.swipe == SwipeDir.Up ? -1f : 1f) * H * 0.011f;

                float r = ButtonRadius(b) * (1f - 0.06f * b.pressAnim);
                // Sombra e base escura translúcida para alto contraste sobre o gramado e camisas claras
                UiKit.Disc(g + new Vector2(0f, r * 0.08f), r * 1.06f, new Color(0.01f, 0.03f, 0.09f, 0.52f));
                Color fill = Color.Lerp(UiKit.A(baseCol, 0.62f), UiKit.A(baseCol, 0.95f), b.pressAnim);
                UiKit.Disc(g, r, fill);
                UiKit.Disc(g, r * 0.78f, new Color(0.02f, 0.05f, 0.12f, 0.24f * (1f - b.pressAnim)));
                UiKit.RingAt(g, r, b.held && b.swipe != SwipeDir.None ? UiKit.Yellow : new Color(1f, 1f, 1f, 0.72f + 0.28f * b.pressAnim));

                string text = Label(b);
                int keep = labelStyle.fontSize;
                if (b == btnLeft && (!matchMode || atk)) labelStyle.fontSize = Mathf.RoundToInt(keep * 1.08f);

                // Para botão esquerdo em defesa, usa fonte menor para caber duas linhas
                bool isDefLeftBtn = matchMode && !atk && b == btnLeft && !b.held;
                if (isDefLeftBtn) labelStyle.fontSize = Mathf.RoundToInt(keep * 0.85f);

                UiKit.Text(new Rect(g.x - r * 1.45f, g.y - r, r * 2.9f, r * 2f), text, labelStyle, Color.white, Mathf.Max(1f, H * 0.0022f));
                labelStyle.fontSize = keep;

                // Sub-rótulos legíveis dos gestos de deslizar (ex.: ▲ CRUZAR, ▼ COLOCADO, ▼ CARRINHO)
                if (!b.held && (matchMode || (!goalkeeperMode && b == btnLeft)))
                {
                    string upHint = (!matchMode || atk) ? b.atkUpHint : b.defUpHint;
                    string downHint = (!matchMode || atk) ? b.atkDownHint : b.defDownHint;

                    // Em modo defesa, destaca o carrinho com cor mais viva
                    Color hintColor = new Color(1f, 1f, 1f, 0.85f);
                    if (matchMode && !atk && b == btnLeft && !string.IsNullOrEmpty(downHint))
                        hintColor = new Color(1f, 0.6f, 0.2f, 0.95f); // Laranja para carrinho

                    if (!string.IsNullOrEmpty(upHint))
                        UiKit.Text(new Rect(g.x - r * 1.5f, g.y - r * 1.34f, r * 3f, r * 0.36f), upHint, subStyle, new Color(1f, 1f, 1f, 0.78f), 1f);
                    if (!string.IsNullOrEmpty(downHint))
                        UiKit.Text(new Rect(g.x - r * 1.5f, g.y + r * 0.98f, r * 3f, r * 0.36f), downHint, subStyle, hintColor, 1f);
                }
            }
        }
    }
}
