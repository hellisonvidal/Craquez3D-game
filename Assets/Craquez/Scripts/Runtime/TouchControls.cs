using System.Collections.Generic;
using UnityEngine;

namespace Craquez
{
    /// <summary>
    /// Controles de toque estilo eFootball Mobile Clássico (4 botões em diamante ergonômico + gestos de deslizar):
    /// - Esquerda: Analógico virtual (Flutuante, Fixo ou Ancorado).
    /// - Direita (Com a Bola - Ataque):
    ///     * CHUTE (baixo/direita): tocar/segurar = Chute; deslizar p/ baixo = Chute Colocado; deslizar p/ cima = Cavadinha.
    ///     * PASSE (esquerda): tocar/segurar = Passe Rasteiro; deslizar p/ cima = Passe Alto / Cruzamento.
    ///     * ENFIADA (topo): tocar/segurar = Passe em Profundidade; deslizar p/ cima = Profundidade Alta.
    ///     * CORRER (direita/topo): segurar = Correr (Dash); toque duplo = Finta / Drible.
    /// - Direita (Sem a Bola - Defesa):
    ///     * PRESSÃO (esquerda): segurar = Pressão e bote; deslizar p/ cima = Cercar (Match-up).
    ///     * CARRINHO (baixo/direita): Carrinho; deslizar p/ cima = Saída do Goleiro.
    ///     * TROCAR (topo): Trocar Jogador (Cursor).
    ///     * CORRER (direita/topo): Correr (Dash).
    /// - Modo Goleiro (Treino): MERGULHO, DEFESA, SALTAR, SAIR.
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
        enum LayoutMode { Classic, Compact }

        class Button
        {
            public string trainLabel, gkLabel, atkLabel, defLabel;
            public string atkUpHint, atkDownHint, defUpHint;
            public Vector2 center; // em frações de altura da tela a partir do canto inferior direito
            public float radius;
            public int finger = int.MinValue;
            public Vector2 pressStart, curPos;
            public SwipeDir swipe;
            public bool held;
            public bool lockedAtk;
            public bool wasModeLocked;
            public float pressAnim;
            public float hoverAnim;
            public Color atkColor, defColor;
        }

        readonly List<PointerPoint> pointers = new List<PointerPoint>();
        readonly HashSet<int> seen = new HashSet<int>();

        // Diamante de 4 botões estilo eFootball Mobile Clássico - layout ergonômico otimizado para alcance do polegar
        // Posições baseadas em zonas de alcance natural do polegar (estudos de UX mobile)
        // Layout melhorado: melhor espaçamento, hitboxes maiores, responsivo a tablets
        readonly Button btnBottomRight = new Button
        {
            trainLabel = "CHUTE", gkLabel = "MERGULHAR", atkLabel = "CHUTE", defLabel = "CARRINHO",
            atkUpHint = "▲ CAVADINHA", atkDownHint = "▼ COLOCADO", defUpHint = "▲ GOLEIRO",
            center = new Vector2(0.15f, 0.17f), radius = 0.10f,
            atkColor = UiKit.Red, defColor = new Color(0.92f, 0.35f, 0.25f)
        };
        readonly Button btnLeft = new Button
        {
            trainLabel = "RASTEIRO", gkLabel = "DEFESA", atkLabel = "PASSE", defLabel = "PRESSÃO",
            atkUpHint = "▲ CRUZAR", atkDownHint = "", defUpHint = "▲ CERCAR",
            center = new Vector2(0.40f, 0.19f), radius = 0.092f,
            atkColor = UiKit.Blue, defColor = UiKit.Green
        };
        readonly Button btnTop = new Button
        {
            trainLabel = "COLOCADO", gkLabel = "SALTAR", atkLabel = "ENFIADA", defLabel = "TROCAR",
            atkUpHint = "▲ COBERTURA", atkDownHint = "", defUpHint = "",
            center = new Vector2(0.27f, 0.40f), radius = 0.09f,
            atkColor = UiKit.Yellow, defColor = new Color(0.20f, 0.78f, 0.90f)
        };
        readonly Button btnRight = new Button
        {
            trainLabel = "CORRER", gkLabel = "SAIR", atkLabel = "CORRER", defLabel = "CORRER",
            atkUpHint = "", atkDownHint = "", defUpHint = "",
            center = new Vector2(0.11f, 0.43f), radius = 0.092f,
            atkColor = UiKit.Green, defColor = UiKit.Green
        };
        Button[] buttons;

        int stickFinger = int.MinValue;
        Vector2 stickOrigin, stickPos;
        bool stickSprint;
        bool padHidden;
        float lastDashTapTime = -10f;
        float skillPulseUntil = -10f;

        // Layout responsivo
        float Scale { get { return GameSettings.EscalaControles * GetTabletScale(); } }
        float GetTabletScale()
        {
            // Aumenta ligeiramente em tablets (aspect ratio mais quadrado)
            float aspect = (float)Screen.width / Screen.height;
            return aspect < 1.6f ? 1.1f : 1f;
        }

        Vector2 StickHome
        {
            get
            {
                float H = Screen.height;
                // Posição otimizada: mais baixa para alcance do polegar esquerdo
                return new Vector2(H * 0.22f * Scale, H * 0.22f * Scale);
            }
        }

        public bool Showing { get { return visible && !padHidden; } }
        GUIStyle labelStyle, subStyle, hintStyle;
        int styleH;

        void Awake()
        {
            buttons = new[] { btnBottomRight, btnLeft, btnTop, btnRight };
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
                    if (atk && b == btnBottomRight) return "CAVADINHA";
                    if (atk && b == btnLeft) return "CRUZAR";
                    if (atk && b == btnTop) return "ALTO △";
                    if (!atk && b == btnLeft) return "CERCAR";
                    if (!atk && b == btnBottomRight) return "GOLEIRO";
                }
                else if (b.held && b.swipe == SwipeDir.Down && atk && b == btnBottomRight)
                {
                    return "COLOCADO";
                }
                return atk ? b.atkLabel : b.defLabel;
            }
            if (goalkeeperMode) return b.gkLabel;
            if (b.held && b == btnBottomRight)
            {
                if (b.swipe == SwipeDir.Up) return "CAVADINHA";
                if (b.swipe == SwipeDir.Down) return "COLOCADO";
            }
            return b.trainLabel;
        }

        Vector2 ButtonScreen(Button b)
        {
            float h = Screen.height * Scale;
            return new Vector2(Screen.width - b.center.x * h, b.center.y * h);
        }

        float ButtonRadius(Button b) { return b.radius * Screen.height * Scale; }
        float StickRadius { get { return Screen.height * 0.11f * Scale; } }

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
            foreach (var b in buttons) { b.held = false; b.hoverAnim = Mathf.MoveTowards(b.hoverAnim, 0f, Time.unscaledDeltaTime * 8f); }
            seen.Clear();

            // Threshold de swipe ajustado: mais sensível para gestos curtos, menos para gestos longos
            float swipeThreshold = Screen.height * 0.038f * Scale;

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
                        b.hoverAnim = Mathf.MoveTowards(b.hoverAnim, 1f, Time.unscaledDeltaTime * 10f);
                        b.curPos = p.position;
                        float dy = p.position.y - b.pressStart.y;
                        if (dy > swipeThreshold) b.swipe = SwipeDir.Up;
                        else if (dy < -swipeThreshold) b.swipe = SwipeDir.Down;
                        else b.swipe = SwipeDir.None;
                        claimed = true;
                        break;
                    }
                }
                if (claimed) continue;
                if (InTopHudBar(p.position)) continue;

                // Hover detection para feedback visual
                foreach (var b in buttons)
                {
                    if (b.finger == int.MinValue)
                    {
                        float d = Vector2.Distance(p.position, ButtonScreen(b));
                        float r = ButtonRadius(b);
                        if (d < r * 1.2f)
                            b.hoverAnim = Mathf.MoveTowards(b.hoverAnim, 0.5f, Time.unscaledDeltaTime * 10f);
                    }
                }

                Button best = null; float bestD = float.MaxValue;
                foreach (var b in buttons)
                {
                    if (b.finger != int.MinValue) continue;
                    float d = Vector2.Distance(p.position, ButtonScreen(b));
                    float radius = ButtonRadius(b);
                    // Hitbox aumentada para melhor responsividade, mas com prioridade para o mais próximo
                    if (d < radius * 1.6f && d < bestD) { best = b; bestD = d; }
                }
                if (best != null)
                {
                    best.finger = p.id;
                    best.held = true;
                    best.hoverAnim = 1f;
                    best.pressStart = p.position;
                    best.curPos = p.position;
                    best.swipe = SwipeDir.None;
                    best.lockedAtk = liveAtk;
                    best.wasModeLocked = true;
                    if (best == btnRight)
                    {
                        float now = Time.unscaledTime;
                        if (now - lastDashTapTime < 0.28f) skillPulseUntil = now + 0.12f;
                        lastDashTapTime = now;
                    }
                    continue;
                }
                // Área do analógico expandida e mais acessível - evita conflito com botões
                if (stickFinger == int.MinValue && p.position.x < Screen.width * 0.48f && p.position.y < Screen.height * 0.8f)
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
            foreach (var b in buttons) b.pressAnim = Mathf.MoveTowards(b.pressAnim, b.held ? 1f : 0f, dt * 14f);

            ClearVirtual();
            InputBridge.VirtualMove = move;
            InputBridge.VirtualSprint = btnRight.held || stickSprint;
            if (Time.unscaledTime < skillPulseUntil && (!matchMode || liveAtk))
                InputBridge.VirtualSkill = true;

            if (matchMode)
            {
                // ==================== LAYOUT UNIFICADO: MESMOS BOTÕES COM E SEM A BOLA ====================
                // Com a bola (Ataque):     CHUTE (inf. dir) | PASSE (esq) | ENFIADA (topo) | CORRER (dir/topo)
                // Sem a bola (Defesa):     BOTE/PRESSÃO (inf. dir) | PRESSÃO/CERCAR (esq) | TROCAR (topo) | CORRER (dir/topo)
                // Deslizar p/ cima no CHUTE = CAVADINHA (ataque) / SAÍDA GOLEIRO (defesa)
                // Deslizar p/ baixo no CHUTE = COLOCADO (ataque)
                // Deslizar p/ cima no PASSE = CRUZAR/ALTO (ataque) / CERCAR (defesa)
                // Deslizar p/ cima na ENFIADA = COBERTURA (ataque)
                // Toque duplo em CORRER = ADIANTADA/FINTA

                bool hasBall = liveAtk; // Em matchMode, liveAtk indica se o time do usuário tem a bola

                // Botão principal inferior direito: CHUTE (ataque) / BOTE/PRESSÃO (defesa)
                if (btnBottomRight.held)
                {
                    if (hasBall)
                    {
                        // ATAQUE: CHUTE
                        InputBridge.VirtualShoot = true;
                        if (btnBottomRight.swipe == SwipeDir.Down) InputBridge.VirtualSkill = true; // COLOCADO
                        else if (btnBottomRight.swipe == SwipeDir.Up) InputBridge.VirtualKnock = true; // CAVADINHA
                    }
                    else
                    {
                        // DEFESA: BOTE (tap) / PRESSÃO (segurar) / SAÍDA GOLEIRO (swipe up)
                        if (btnBottomRight.swipe == SwipeDir.Up) InputBridge.VirtualKeeperRush = true;
                        else { InputBridge.VirtualPressure = true; InputBridge.VirtualLow = true; }
                    }
                }

                // Botão esquerdo: PASSE (ataque) / PRESSÃO+CERCAR (defesa)
                if (btnLeft.held)
                {
                    if (hasBall)
                    {
                        // ATAQUE: PASSE
                        if (btnLeft.swipe == SwipeDir.Up) InputBridge.VirtualCross = true; // CRUZAR/ALTO
                        else { InputBridge.VirtualPass = true; InputBridge.VirtualLow = true; } // PASSE RASTEIRO
                    }
                    else
                    {
                        // DEFESA: PRESSÃO (tap) / CERCAR/MATCH-UP (swipe up)
                        if (btnLeft.swipe == SwipeDir.Up) InputBridge.VirtualMatchUp = true;
                        else { InputBridge.VirtualPressure = true; InputBridge.VirtualLow = true; }
                    }
                }

                // Botão topo: ENFIADA (ataque) / TROCAR JOGADOR (defesa)
                if (btnTop.held)
                {
                    if (hasBall)
                    {
                        // ATAQUE: ENFIADA
                        InputBridge.VirtualThroughBall = true;
                        InputBridge.VirtualChip = true;
                        if (btnTop.swipe == SwipeDir.Up) InputBridge.VirtualLoftedThrough = true; // COBERTURA
                    }
                    else
                    {
                        // DEFESA: TROCAR CURSOR
                        InputBridge.VirtualSwitch = true;
                        InputBridge.VirtualKnock = true;
                    }
                }

                // Botão direita/topo: CORRER (Dash) - IGUAL EM AMBOS
                // Toque duplo em CORRER já detectado acima (skillPulseUntil)
            }
            else if (goalkeeperMode)
            {
                // MODO GOLEIRO (Treino)
                InputBridge.VirtualShoot = btnBottomRight.held;    // MERGULHAR
                InputBridge.VirtualFinesse = btnLeft.held;        // DEFESA
                InputBridge.VirtualChip = btnTop.held;            // SALTAR
                // CORRER = SAIR DO GOL
            }
            else
            {
                // Arena de Treino (Atacante)
                if (btnBottomRight.held)
                {
                    if (btnBottomRight.swipe == SwipeDir.Down) InputBridge.VirtualFinesse = true;
                    else if (btnBottomRight.swipe == SwipeDir.Up) InputBridge.VirtualChip = true;
                    else InputBridge.VirtualShoot = true;
                }
                InputBridge.VirtualLow = btnLeft.held;
                InputBridge.VirtualFinesse = InputBridge.VirtualFinesse || btnTop.held;
            }
        }

        /// <summary>Retorna true se o ponto (tela, origem embaixo) está sobre um controle de toque.</summary>
        public bool Covers(Vector2 screenPos)
        {
            if (!Showing) return false;
            foreach (var b in buttons) if (Vector2.Distance(screenPos, ButtonScreen(b)) < ButtonRadius(b) * 1.6f) return true;
            // Analógico
            float R = StickRadius;
            Vector2 o = stickFinger != int.MinValue ? stickOrigin : StickHome;
            Vector2 og = new Vector2(o.x, Screen.height - o.y);
            if (Vector2.Distance(screenPos, og) < R * 1.2f) return true;
            return false;
        }

        public void Draw()
        {
            if (!Showing) return;
            float H = Screen.height;
            float W = Screen.width;
            if (labelStyle == null || styleH != Screen.height)
            {
                styleH = Screen.height;
                labelStyle = new GUIStyle(GUI.skin.label)
                {
                    font = Compat.DefaultFont(),
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    fontSize = Mathf.RoundToInt(H * 0.021f),
                    wordWrap = false,
                    clipping = TextClipping.Overflow
                };
                subStyle = new GUIStyle(labelStyle)
                {
                    fontSize = Mathf.RoundToInt(H * 0.013f),
                    fontStyle = FontStyle.Normal
                };
                hintStyle = new GUIStyle(labelStyle)
                {
                    fontSize = Mathf.RoundToInt(H * 0.011f),
                    fontStyle = FontStyle.Normal
                };
            }

            // Analógico esquerdo - visual aprimorado
            float R = StickRadius;
            Vector2 o = stickFinger != int.MinValue ? stickOrigin : StickHome;
            Vector2 k = o;
            if (stickFinger != int.MinValue)
            {
                Vector2 dk = stickPos - o;
                k = o + Vector2.ClampMagnitude(dk, R);
            }
            Vector2 og = new Vector2(o.x, H - o.y), kg = new Vector2(k.x, H - k.y);
            float act = stickFinger != int.MinValue ? 1f : 0.45f;

            // Sombra da base
            UiKit.Disc(og + new Vector2(0f, R * 0.08f), R * 1.06f, new Color(0f, 0f, 0f, 0.25f * act));
            // Base do analógico
            UiKit.Disc(og, R, new Color(0.02f, 0.05f, 0.14f, 0.4f * act));
            // Anel externo
            UiKit.RingAt(og, R, new Color(1f, 1f, 1f, 0.35f * act));
            // Anel médio (zona de sprint)
            if (GameSettings.CorrerNoAnalogico)
                UiKit.RingAt(og, R * 0.65f, new Color(1f, 1f, 1f, 0.1f * act));
            // Anel de sprint (borda externa)
            if (GameSettings.CorrerNoAnalogico)
                UiKit.RingAt(og, R * 1.12f, stickSprint ? UiKit.A(UiKit.Green, 0.9f) : new Color(1f, 1f, 1f, 0.08f * act));
            // Stick (knob) com sombra
            UiKit.Disc(kg + new Vector2(0f, R * 0.06f), R * 0.4f, new Color(0f, 0f, 0f, 0.3f * act));
            UiKit.Disc(kg, R * 0.4f, new Color(1f, 1f, 1f, 0.85f * act));
            UiKit.RingAt(kg, R * 0.4f, UiKit.A(UiKit.Cyan, 0.95f * act));
            // Indicador de direção quando ativo
            if (stickFinger != int.MinValue)
            {
                Vector2 dir = (kg - og).normalized;
                Vector2 tip = og + dir * R * 0.72f;
                UiKit.RingAt(tip, R * 0.15f, UiKit.A(UiKit.Cyan, 0.7f * act));
            }

            // 4 botões eFootball à direita - layout em diamante ergonômico
            foreach (var b in buttons)
            {
                bool atk = ButtonAttacking(b);
                Color baseCol = (!matchMode || atk) ? b.atkColor : b.defColor;
                Vector2 c = ButtonScreen(b);
                Vector2 g = new Vector2(c.x, H - c.y);

                // Offset visual durante swipe
                if (b.held && b.swipe != SwipeDir.None)
                    g.y += (b.swipe == SwipeDir.Up ? -1f : 1f) * H * 0.01f;

                float r = ButtonRadius(b) * (1f - 0.06f * b.pressAnim);

                // Sombra projetada (mais pronunciada quando pressionado)
                float shadowOffset = r * 0.07f + r * 0.04f * b.pressAnim;
                UiKit.Disc(g + new Vector2(0f, shadowOffset), r * 1.08f, new Color(0f, 0f, 0f, 0.35f * (0.7f + 0.3f * b.pressAnim)));

                // Preenchimento principal com animação de pressão
                Color fillBase = UiKit.A(baseCol, b.held ? 0.9f : (0.5f + 0.35f * b.hoverAnim));
                Color fillPressed = UiKit.A(baseCol, 0.98f);
                Color fill = Color.Lerp(fillBase, fillPressed, b.pressAnim);
                UiKit.Disc(g, r, fill);

                // Brilho superior (highlight)
                UiKit.Disc(g - new Vector2(0f, r * 0.22f), r * 0.55f, new Color(1f, 1f, 1f, 0.1f + 0.12f * b.pressAnim + 0.05f * b.hoverAnim));

                // Anel externo
                float ringAlpha = 0.5f + 0.4f * b.pressAnim + 0.2f * b.hoverAnim;
                UiKit.RingAt(g, r, new Color(1f, 1f, 1f, ringAlpha));

                // Anel interno sutil
                UiKit.RingAt(g, r * 0.7f, new Color(1f, 1f, 1f, 0.15f * (1f - b.pressAnim) + 0.05f * b.hoverAnim));

                // Label do botão
                string text = Label(b);
                int keep = labelStyle.fontSize;
                if (b == btnBottomRight) labelStyle.fontSize = Mathf.RoundToInt(keep * 1.12f);
                // Sombra do texto
                UiKit.Text(new Rect(g.x - r * 1.55f + 1f, g.y - r + 1f, r * 3.1f, r * 2f), text, labelStyle, new Color(0f, 0f, 0f, 0.6f), 0f);
                UiKit.Text(new Rect(g.x - r * 1.55f, g.y - r, r * 3.1f, r * 2f), text, labelStyle, Color.white, Mathf.Max(1f, H * 0.002f));
                labelStyle.fontSize = keep;

                // Indicadores de gesto (swipe) - mais visíveis e animados
                if (!b.held && matchMode)
                {
                    float pulse = 0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * 4f);
                    string upHint = atk ? b.atkUpHint : b.defUpHint;
                    if (!string.IsNullOrEmpty(upHint))
                    {
                        UiKit.Text(new Rect(g.x - r * 1.4f, g.y - r * 1.35f, r * 2.8f, r * 0.35f), "▲", subStyle, new Color(1f, 1f, 1f, 0.5f * pulse), 0f);
                        UiKit.Text(new Rect(g.x - r * 1.4f, g.y - r * 1.55f, r * 2.8f, r * 0.3f), upHint, hintStyle, new Color(1f, 1f, 1f, 0.4f * pulse), 0f);
                    }
                    if (atk && !string.IsNullOrEmpty(b.atkDownHint))
                    {
                        UiKit.Text(new Rect(g.x - r * 1.4f, g.y + r * 1.05f, r * 2.8f, r * 0.35f), "▼", subStyle, new Color(1f, 1f, 1f, 0.5f * pulse), 0f);
                        UiKit.Text(new Rect(g.x - r * 1.4f, g.y + r * 1.25f, r * 2.8f, r * 0.3f), b.atkDownHint, hintStyle, new Color(1f, 1f, 1f, 0.4f * pulse), 0f);
                    }
                }

                // Feedback visual de swipe ativo
                if (b.held && b.swipe != SwipeDir.None)
                {
                    string swipeText = b.swipe == SwipeDir.Up ? "▲" : "▼";
                    float swipeAlpha = 0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * 10f);
                    UiKit.Text(new Rect(g.x - r, g.y - r * 0.5f, r * 2f, r), swipeText, labelStyle, new Color(1f, 1f, 1f, swipeAlpha), 0f);
                }

                // Pulse duplo toque (correr/finta)
                if (b == btnRight && Time.unscaledTime < skillPulseUntil && (!matchMode || atk))
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 20f);
                    UiKit.RingAt(g, r * (1f + 0.15f * pulse), UiKit.A(UiKit.Yellow, 0.8f * pulse));
                    UiKit.RingAt(g, r * (1f + 0.3f * pulse), UiKit.A(UiKit.Yellow, 0.4f * pulse));
                }
            }
        }
    }
}