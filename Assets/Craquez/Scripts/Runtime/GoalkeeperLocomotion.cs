using UnityEngine;

namespace Craquez
{
    /// <summary>
    /// Mantido apenas por compatibilidade de tipos com GoalkeeperDebug.
    /// A locomoção 2D (Mixamo: GK_Pronto, GK_DeslocarEsq/Dir, GK_Andar, GK_Correr, GK_Recuar)
    /// é dirigida diretamente pelo <see cref="GoalkeeperAI"/> no Animator real do filho "Modelo",
    /// sem adicionar um segundo Animator vazio na raiz nem sobrescrever braços/mãos por IK em LateUpdate.
    /// </summary>
    public class GoalkeeperLocomotion : MonoBehaviour
    {
        public enum GKAnimState
        {
            Idle = 0,          // GK_Pronto / GK_Espera
            WalkForward = 1,   // GK_Andar
            RunForward = 2,    // GK_Correr
            WalkBack = 3,      // GK_Recuar
            SidestepRight = 4, // GK_DeslocarDir
            SidestepLeft = 5,  // GK_DeslocarEsq
            Orient = 6         // GK_Orientar
        }
    }
}