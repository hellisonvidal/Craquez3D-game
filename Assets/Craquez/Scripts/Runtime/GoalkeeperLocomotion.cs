using UnityEngine;

namespace Craquez
{
    /// <summary>
    /// Configura e controla a locomoção do goleiro usando as animações específicas do Mixamo (GK_Pronto, GK_Andar, GK_Correr, GK_DeslocarDir/Esq, GK_Recuar).
    /// Substitui o BlendTree genérico "Locomocao" por um sistema de estados que transiciona suavemente entre:
    /// - Parado/Prontidão (GK_Pronto / GK_Espera)
    /// - Caminhada para frente/trás (GK_Andar / GK_Recuar)
    /// - Corrida (GK_Correr)
    /// - Deslocamento lateral (GK_DeslocarDir / GK_DeslocarEsq)
    /// - Orientação (GK_Orientar)
    /// Também adiciona animação procedural dos braços durante a locomoção.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class GoalkeeperLocomotion : MonoBehaviour
    {
        Animator anim;
        GoalkeeperAI gk;

        // Hashes dos parâmetros do Animator
        static readonly int LateralHash = Animator.StringToHash("Lateral");
        static readonly int ForwardHash = Animator.StringToHash("Forward");
        static readonly int MirrorHash = Animator.StringToHash("Mirror");
        static readonly int SpeedHash = Animator.StringToHash("Speed");
        static readonly int GKStateHash = Animator.StringToHash("GKState");

        // Hashes dos estados de animação
        static readonly int GK_ProntoHash = Animator.StringToHash("GK_Pronto");
        static readonly int GK_EsperaHash = Animator.StringToHash("GK_Espera");
        static readonly int GK_AndarHash = Animator.StringToHash("GK_Andar");
        static readonly int GK_CorrerHash = Animator.StringToHash("GK_Correr");
        static readonly int GK_RecuarHash = Animator.StringToHash("GK_Recuar");
        static readonly int GK_DeslocarDirHash = Animator.StringToHash("GK_DeslocarDir");
        static readonly int GK_DeslocarEsqHash = Animator.StringToHash("GK_DeslocarEsq");
        static readonly int GK_OrientarHash = Animator.StringToHash("GK_Orientar");

        // Controle de transição
        int currentStateHash = -1;
        float stateTransitionTime = 0f;
        const float TRANSITION_DURATION = 0.15f;

        // Animação procedural dos braços
        float armSwingPhase = 0f;
        float armSwingAmplitude = 0f;
        Vector3 lastPosition;
        bool wasMoving = false;

        // Referências para IK dos braços
        Transform leftHand, rightHand, leftForearm, rightForearm, chest, hips;

        public enum GKAnimState
        {
            Idle = 0,        // GK_Pronto / GK_Espera
            WalkForward = 1, // GK_Andar
            RunForward = 2,  // GK_Correr
            WalkBack = 3,    // GK_Recuar
            SidestepRight = 4, // GK_DeslocarDir
            SidestepLeft = 5,  // GK_DeslocarEsq
            Orient = 6       // GK_Orientar
        }

        void Awake()
        {
            anim = GetComponent<Animator>();
            gk = GetComponent<GoalkeeperAI>();

            if (anim != null)
            {
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                // Garante que os parâmetros existem
                EnsureAnimatorParameters();

                // Captura referências dos ossos para IK procedural dos braços
                var sockets = GetComponent<MixamoBoneSockets>();
                if (sockets != null)
                {
                    leftHand = sockets.Hand_L;
                    rightHand = sockets.Hand_R;
                    leftForearm = sockets.ForeArm_L;
                    rightForearm = sockets.ForeArm_R;
                    chest = sockets.Chest;
                    hips = sockets.Hips;
                }
            }

            lastPosition = transform.position;
        }

        void EnsureAnimatorParameters()
        {
            // Verifica se o parâmetro GKState existe, se não, avisa (precisa ser adicionado no Controller)
            bool hasGKState = false;
            foreach (var p in anim.parameters)
            {
                if (p.nameHash == GKStateHash) { hasGKState = true; break; }
            }
            if (!hasGKState)
            {
                Debug.LogWarning("[GoalkeeperLocomotion] Parâmetro 'GKState' não encontrado no Animator Controller. " +
                    "Adicione um parâmetro Int chamado 'GKState' no Controller para controle de estado completo.");
            }
        }

        bool HasAnimatorParameter(int nameHash)
        {
            foreach (var p in anim.parameters)
            {
                if (p.nameHash == nameHash) return true;
            }
            return false;
        }

        void LateUpdate()
        {
            if (anim == null || gk == null) return;

            // Só controla locomoção quando o goleiro está posicionando ou recuperando (em pé)
            bool canControlLoco = gk.State == GoalkeeperAI.Estado.Posicionando ||
                                  gk.State == GoalkeeperAI.Estado.Recuperando;

            if (!canControlLoco)
            {
                // Durante defesas/mergulhos, o GoalkeeperAI controla as animações diretamente
                UpdateArmIK(0f);
                return;
            }

            UpdateLocomotionState();
            UpdateArmSwing();
            UpdateArmIK(armSwingAmplitude);
        }

        void UpdateLocomotionState()
        {
            Vector3 velocity = gk.Velocity;
            float speed = velocity.magnitude;
            float lateralSpeed = Vector3.Dot(velocity, transform.right);
            float forwardSpeed = Vector3.Dot(velocity, transform.forward);

            // Determina o estado de animação baseado na velocidade e direção
            GKAnimState targetState = DetermineAnimState(speed, lateralSpeed, forwardSpeed);
            int targetStateHash = GetStateHash(targetState);

            // Transição suave entre estados
            if (targetStateHash != currentStateHash)
            {
                if (currentStateHash != -1 && Time.time - stateTransitionTime < TRANSITION_DURATION)
                {
                    // Ainda em transição, mantém o estado anterior
                }
                else
                {
                    CrossFadeToState(targetStateHash, targetState);
                    currentStateHash = targetStateHash;
                    stateTransitionTime = Time.time;
                }
            }

            // Atualiza parâmetros do blend tree (para compatibilidade com Locomocao genérico)
            anim.SetFloat(LateralHash, lateralSpeed * 1.75f, 0.1f, Time.deltaTime);
            anim.SetFloat(ForwardHash, forwardSpeed * 1.35f, 0.1f, Time.deltaTime);
            anim.SetFloat(SpeedHash, speed, 0.1f, Time.deltaTime);

            // Espelhamento para deslocamento lateral
            bool mirror = lateralSpeed < -0.1f;
            anim.SetBool(MirrorHash, mirror);

            // Parâmetro GKState para máquina de estados (se existir)
            if (HasAnimatorParameter(GKStateHash))
                anim.SetInteger(GKStateHash, (int)targetState);
        }

        GKAnimState DetermineAnimState(float speed, float lateralSpeed, float forwardSpeed)
        {
            // Parado ou muito lento
            if (speed < 0.3f)
            {
                // Alterna entre Pronto e Espera para variar
                return (Time.time % 10f < 5f) ? GKAnimState.Idle : GKAnimState.Orient;
            }

            // Deslocamento lateral significativo (shuffle/sidestep do goleiro)
            float absLat = Mathf.Abs(lateralSpeed);
            float absFwd = Mathf.Abs(forwardSpeed);

            if (absLat > absFwd * 1.5f && absLat > 0.5f)
            {
                return lateralSpeed > 0 ? GKAnimState.SidestepRight : GKAnimState.SidestepLeft;
            }

            // Movimento para frente
            if (forwardSpeed > 0.3f)
            {
                return speed > 3.5f ? GKAnimState.RunForward : GKAnimState.WalkForward;
            }

            // Movimento para trás
            if (forwardSpeed < -0.3f)
            {
                return GKAnimState.WalkBack;
            }

            // Movimento diagonal ou misto - usa deslocamento lateral
            if (absLat > 0.3f)
            {
                return lateralSpeed > 0 ? GKAnimState.SidestepRight : GKAnimState.SidestepLeft;
            }

            return GKAnimState.Idle;
        }

        int GetStateHash(GKAnimState state)
        {
            switch (state)
            {
                case GKAnimState.Idle: return GK_ProntoHash;
                case GKAnimState.WalkForward: return GK_AndarHash;
                case GKAnimState.RunForward: return GK_CorrerHash;
                case GKAnimState.WalkBack: return GK_RecuarHash;
                case GKAnimState.SidestepRight: return GK_DeslocarDirHash;
                case GKAnimState.SidestepLeft: return GK_DeslocarEsqHash;
                case GKAnimState.Orient: return GK_OrientarHash;
                default: return GK_ProntoHash;
            }
        }

        void CrossFadeToState(int stateHash, GKAnimState state)
        {
            string stateName = GetStateName(state);
            if (anim.HasState(0, stateHash))
            {
                float duration = (state == GKAnimState.Idle || state == GKAnimState.Orient) ? 0.25f : 0.12f;
                anim.CrossFadeInFixedTime(stateName, duration);
            }
            else
            {
                // Fallback para Locomocao se o estado específico não existir
                anim.CrossFadeInFixedTime("Locomocao", 0.15f);
            }
        }

        string GetStateName(GKAnimState state)
        {
            switch (state)
            {
                case GKAnimState.Idle: return "GK_Pronto";
                case GKAnimState.WalkForward: return "GK_Andar";
                case GKAnimState.RunForward: return "GK_Correr";
                case GKAnimState.WalkBack: return "GK_Recuar";
                case GKAnimState.SidestepRight: return "GK_DeslocarDir";
                case GKAnimState.SidestepLeft: return "GK_DeslocarEsq";
                case GKAnimState.Orient: return "GK_Orientar";
                default: return "GK_Pronto";
            }
        }

        void UpdateArmSwing()
        {
            Vector3 currentPos = transform.position;
            Vector3 deltaPos = currentPos - lastPosition;
            float speed = deltaPos.magnitude / Mathf.Max(Time.deltaTime, 0.001f);
            lastPosition = currentPos;

            bool isMoving = speed > 0.3f;

            if (isMoving)
            {
                // Frequência do balanço dos braços proporcional à velocidade
                float swingFreq = Mathf.Lerp(1.5f, 3.5f, Mathf.Clamp01(speed / 6f));
                armSwingPhase += swingFreq * Time.deltaTime * 2f * Mathf.PI;

                // Amplitude baseada na velocidade
                armSwingAmplitude = Mathf.Lerp(0.2f, 1f, Mathf.Clamp01(speed / 5f));
            }
            else
            {
                // Para suavemente quando para
                armSwingAmplitude = Mathf.MoveTowards(armSwingAmplitude, 0f, Time.deltaTime * 3f);
                armSwingPhase = 0f;
            }

            wasMoving = isMoving;
        }

        void UpdateArmIK(float amplitude)
        {
            if (amplitude <= 0.01f)
            {
                // Sem movimento dos braços - deixa o LookAt do GoalkeeperAI cuidar
                if (anim != null)
                {
                    anim.SetIKPositionWeight(AvatarIKGoal.LeftHand, 0f);
                    anim.SetIKPositionWeight(AvatarIKGoal.RightHand, 0f);
                    anim.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, 0f);
                    anim.SetIKHintPositionWeight(AvatarIKHint.RightElbow, 0f);
                }
                return;
            }

            if (leftHand == null || rightHand == null || chest == null) return;

            // Posição base dos ombros (aproximada pelo Chest)
            Vector3 chestPos = chest.position;
            Vector3 forward = transform.forward;
            Vector3 right = transform.right;
            Vector3 up = Vector3.up;

            // Balanço natural dos braços: oposto às pernas (contra-lateral)
            // Braço esquerdo avança quando perna direita avança, e vice-versa
            float swing = Mathf.Sin(armSwingPhase) * amplitude * 0.35f;

            // Posição alvo da mão esquerda
            Vector3 leftTarget = chestPos
                + forward * (0.25f + swing * 0.5f)
                - right * 0.25f
                + up * (-0.1f + Mathf.Abs(swing) * 0.05f);

            // Posição alvo da mão direita (oposta)
            Vector3 rightTarget = chestPos
                + forward * (0.25f - swing * 0.5f)
                + right * 0.25f
                + up * (-0.1f + Mathf.Abs(swing) * 0.05f);

            // Aplica IK
            float ikWeight = Mathf.Clamp01(amplitude * 0.8f);
            anim.SetIKPositionWeight(AvatarIKGoal.LeftHand, ikWeight);
            anim.SetIKPositionWeight(AvatarIKGoal.RightHand, ikWeight);
            anim.SetIKPosition(AvatarIKGoal.LeftHand, leftTarget);
            anim.SetIKPosition(AvatarIKGoal.RightHand, rightTarget);

            // Cotovelos para fora para evitar cruzamento
            anim.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, ikWeight * 0.5f);
            anim.SetIKHintPositionWeight(AvatarIKHint.RightElbow, ikWeight * 0.5f);
            anim.SetIKHintPosition(AvatarIKHint.LeftElbow, leftTarget - right * 0.3f + up * 0.1f);
            anim.SetIKHintPosition(AvatarIKHint.RightElbow, rightTarget + right * 0.3f + up * 0.1f);
        }
    }
}