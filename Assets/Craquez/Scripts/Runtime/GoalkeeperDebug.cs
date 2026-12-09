using UnityEngine;

namespace Craquez
{
    /// <summary>
    /// Script de debug para testar e visualizar as animações do goleiro.
    /// Adicione ao GameObject do goleiro para testar as animações no Editor.
    /// </summary>
    public class GoalkeeperDebug : MonoBehaviour
    {
        GoalkeeperAI gk;
        GoalkeeperLocomotion gkLoco;
        Animator anim;

        [Header("Teste de Animações")]
        public bool testAnimations = false;
        public GoalkeeperLocomotion.GKAnimState testState = GoalkeeperLocomotion.GKAnimState.Idle;
        public float testSpeed = 0f;
        public float testLateralSpeed = 0f;
        public float testForwardSpeed = 0f;

        [Header("Debug Visual")]
        public bool showVelocity = true;
        public bool showCapsule = true;
        public bool showIKTargets = true;

        void Awake()
        {
            gk = GetComponent<GoalkeeperAI>();
            gkLoco = GetComponent<GoalkeeperLocomotion>();
            anim = GetComponentInChildren<Animator>();
        }

        void OnGUI()
        {
            if (!testAnimations) return;

            GUILayout.BeginArea(new Rect(10, 10, 300, 400));
            GUILayout.Label("=== GOLEIRO DEBUG ===");
            GUILayout.Label($"Estado IA: {gk?.State}");
            GUILayout.Label($"Quadrantes: {gk?.ActiveQuadrant}");
            GUILayout.Label($"Velocidade: {gk?.Velocity.magnitude:F2}");
            GUILayout.Label($"Mergulhando: {gk?.diving}");

            if (anim != null)
            {
                var st = anim.GetCurrentAnimatorStateInfo(0);
                GUILayout.Label($"Anim State: {st.shortNameHash} ({st.normalizedTime:F2})");
                GUILayout.Label($"Lateral: {anim.GetFloat("Lateral"):F2}");
                GUILayout.Label($"Forward: {anim.GetFloat("Forward"):F2}");
                GUILayout.Label($"Speed: {anim.GetFloat("Speed"):F2}");
                GUILayout.Label($"Mirror: {anim.GetBool("Mirror")}");
            }

            GUILayout.Space(10);
            GUILayout.Label("--- Testar Animação ---");
            testState = (GoalkeeperLocomotion.GKAnimState)GUILayout.Toolbar((int)testState, System.Enum.GetNames(typeof(GoalkeeperLocomotion.GKAnimState)));
            testSpeed = GUILayout.HorizontalSlider(testSpeed, 0f, 8f);
            testLateralSpeed = GUILayout.HorizontalSlider(testLateralSpeed, -5f, 5f);
            testForwardSpeed = GUILayout.HorizontalSlider(testForwardSpeed, -5f, 5f);

            if (GUILayout.Button("Forçar Estado"))
            {
                ForceAnimationState(testState);
            }

            if (GUILayout.Button("Resetar"))
            {
                gk?.ResetTo(transform.position);
            }

            GUILayout.EndArea();
        }

        void ForceAnimationState(GoalkeeperLocomotion.GKAnimState state)
        {
            if (anim == null) return;

            string stateName = "";
            switch (state)
            {
                case GoalkeeperLocomotion.GKAnimState.Idle: stateName = "GK_Pronto"; break;
                case GoalkeeperLocomotion.GKAnimState.WalkForward: stateName = "GK_Andar"; break;
                case GoalkeeperLocomotion.GKAnimState.RunForward: stateName = "GK_Correr"; break;
                case GoalkeeperLocomotion.GKAnimState.WalkBack: stateName = "GK_Recuar"; break;
                case GoalkeeperLocomotion.GKAnimState.SidestepRight: stateName = "GK_DeslocarDir"; break;
                case GoalkeeperLocomotion.GKAnimState.SidestepLeft: stateName = "GK_DeslocarEsq"; break;
                case GoalkeeperLocomotion.GKAnimState.Orient: stateName = "GK_Orientar"; break;
            }

            if (anim.HasState(0, Animator.StringToHash(stateName)))
            {
                anim.CrossFadeInFixedTime(stateName, 0.1f);
                Debug.Log($"[GoalkeeperDebug] Forçado estado: {stateName}");
            }
            else
            {
                Debug.LogWarning($"[GoalkeeperDebug] Estado não encontrado: {stateName}");
            }
        }

        void OnDrawGizmos()
        {
            if (gk == null) return;

            // Desenha velocidade
            if (showVelocity && gk.Velocity.magnitude > 0.1f)
            {
                Gizmos.color = Color.green;
                Gizmos.DrawRay(transform.position, gk.Velocity);
            }

            // Desenha cápsula do goleiro
            if (showCapsule)
            {
                var capsule = GetComponent<CapsuleCollider>();
                if (capsule != null)
                {
                    Gizmos.color = capsule.direction == 1 ? Color.blue : Color.red;
                    Gizmos.DrawWireSphere(transform.position + capsule.center, capsule.radius);
                }
            }

            // Desenha targets de IK
            if (showIKTargets && gkLoco != null)
            {
                var sockets = GetComponent<MixamoBoneSockets>();
                if (sockets != null && sockets.Chest != null)
                {
                    Gizmos.color = Color.yellow;
                    Gizmos.DrawWireSphere(sockets.Chest.position, 0.1f);
                }
            }
        }
    }
}