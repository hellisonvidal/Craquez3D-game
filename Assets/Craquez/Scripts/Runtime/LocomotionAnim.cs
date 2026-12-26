using UnityEngine;

namespace Craquez
{
    /// <summary>
    /// Liga a velocidade real do personagem ao blend de locomoção sem os pés deslizarem:
    /// - divide pela escala do corpo (um jogador mais alto cobre mais chão a cada passada);
    /// - em movimento lento mantém o anel interno de caminhada/deslocamento (evita diluir com o clipe parado) e reduz o ritmo proporcionalmente;
    /// - acima do clipe mais rápido de cada direção acelera a reprodução (só na locomoção).
    /// </summary>
    public static class LocomotionAnim
    {
        static readonly int LocoState = Animator.StringToHash("Locomocao");

        public static void Drive(Animator anim, int speedHash, float speed, float bodyScale, float topSpeed, float dt, float damp)
        {
            if (anim == null) return;
            float s = speed / Mathf.Max(0.5f, bodyScale);
            float slowRate = 1f;
            if (s < 0.18f)
            {
                // Parado de verdade: zera rápido para não misturar frações de caminhada/deslocamento lateral com os pés parados
                float cur = anim.GetFloat(speedHash);
                float next = Mathf.MoveTowards(cur, 0f, 18f * Mathf.Max(dt, 0.001f));
                anim.SetFloat(speedHash, next < 0.03f ? 0f : next);
                s = 0f;
            }
            else
            {
                // movimento lento: mantém o passo de caminhada (em vez de misturar com o idle, que desliza)
                // e reduz o ritmo do clipe proporcionalmente à velocidade real
                const float walkMin = 1.4f;
                const float minRate = 0.55f;
                float blend;
                if (s < walkMin * minRate) { blend = s / minRate; slowRate = minRate; }
                else if (s < walkMin) { blend = walkMin; slowRate = s / walkMin; }
                else blend = s;
                anim.SetFloat(speedHash, blend, damp, dt);
            }
            bool loco = !anim.IsInTransition(0) && anim.GetCurrentAnimatorStateInfo(0).shortNameHash == LocoState;
            if (!loco) { anim.speed = 1f; return; } // chutes, quedas e gestos sempre no ritmo original
            float rate = slowRate < 1f ? slowRate : topSpeed > 0.5f && s > topSpeed ? Mathf.Min(s / topSpeed, 1.75f) : 1f;
            anim.speed = Mathf.MoveTowards(anim.speed, rate, 8f * Mathf.Max(dt, 0.001f));
        }

        /// <summary>
        /// Aciona um BlendTree 2D (FreeformDirectional2D em Lateral x Forward) onde cada clipe está posicionado
        /// exatamente na velocidade real da sua passada (nativeSpeed * timeScale), eliminando deslizamento frontal, lateral e de costas.
        /// </summary>
        public static void Drive2D(
            Animator anim,
            int lateralHash,
            int forwardHash,
            int speedHash,
            Vector3 worldVelocity,
            Transform root,
            float walkFwdSpeed,
            float topFwdSpeed,
            float sideSpeed,
            float backSpeed,
            float dt,
            float damp)
        {
            if (anim == null || root == null) return;
            float stepDt = Mathf.Max(dt, 0.001f);
            float bodyScale = Mathf.Max(0.5f, root.localScale.y);
            float lat = Vector3.Dot(worldVelocity, root.right) / bodyScale;
            float fwd = Vector3.Dot(worldVelocity, root.forward) / bodyScale;
            float s = Mathf.Sqrt(lat * lat + fwd * fwd);
            float rate = 1f;

            if (s < 0.18f)
            {
                float curLat = anim.GetFloat(lateralHash);
                float curFwd = anim.GetFloat(forwardHash);
                float nextLat = Mathf.MoveTowards(curLat, 0f, 18f * stepDt);
                float nextFwd = Mathf.MoveTowards(curFwd, 0f, 18f * stepDt);
                anim.SetFloat(lateralHash, Mathf.Abs(nextLat) < 0.03f ? 0f : nextLat);
                anim.SetFloat(forwardHash, Mathf.Abs(nextFwd) < 0.03f ? 0f : nextFwd);
                if (speedHash != 0)
                {
                    float curSpd = anim.GetFloat(speedHash);
                    float nextSpd = Mathf.MoveTowards(curSpd, 0f, 18f * stepDt);
                    anim.SetFloat(speedHash, nextSpd < 0.03f ? 0f : nextSpd);
                }
            }
            else
            {
                float ux = lat / s;
                float uy = fwd / s;
                // Em corrida/sprint para a frente fazendo curva, o atleta corre de frente inclinando o tronco (não agacha de lado):
                // projeta gradualmente no eixo frontal para preservar 100% da amplitude da passada de Correr/Disparada.
                if (uy > 0.30f && s > 2.8f)
                {
                    float fwdRunBias = Mathf.InverseLerp(2.8f, 4.2f, s) * Mathf.InverseLerp(0.30f, 0.62f, uy);
                    ux = Mathf.Lerp(ux, 0f, fwdRunBias);
                    float nrm = Mathf.Sqrt(ux * ux + uy * uy);
                    if (nrm > 1e-4f) { ux /= nrm; uy /= nrm; }
                }
                float absAngle = Mathf.Atan2(Mathf.Abs(ux), uy);
                float walkF = Mathf.Max(0.5f, walkFwdSpeed);
                float topF = Mathf.Max(walkF, topFwdSpeed);
                float side = Mathf.Max(0.5f, sideSpeed);
                float back = Mathf.Max(0.5f, backSpeed);

                float rMin, rMax;
                if (uy >= 0f)
                {
                    float t = absAngle * (2f / Mathf.PI);
                    rMin = Mathf.Lerp(walkF, side, t);
                    rMax = Mathf.Lerp(topF, side, t);
                }
                else
                {
                    float t = (absAngle - 0.5f * Mathf.PI) * (2f / Mathf.PI);
                    rMin = Mathf.Lerp(side, back, t);
                    rMax = rMin;
                }
                rMax = Mathf.Max(rMin, rMax);

                const float minRate = 0.55f;
                float paramRadius;
                if (s < rMin * minRate)
                {
                    paramRadius = s / minRate;
                    rate = minRate;
                }
                else if (s < rMin)
                {
                    paramRadius = rMin;
                    rate = s / rMin;
                }
                else if (s <= rMax)
                {
                    paramRadius = s;
                    rate = 1f;
                }
                else
                {
                    paramRadius = rMax;
                    rate = Mathf.Min(s / rMax, 1.75f);
                }

                anim.SetFloat(lateralHash, ux * paramRadius, damp, stepDt);
                anim.SetFloat(forwardHash, uy * paramRadius, damp, stepDt);
                if (speedHash != 0) anim.SetFloat(speedHash, paramRadius, damp, stepDt);
            }

            bool loco = !anim.IsInTransition(0) && anim.GetCurrentAnimatorStateInfo(0).shortNameHash == LocoState;
            if (!loco) { anim.speed = 1f; return; }
            anim.speed = Mathf.MoveTowards(anim.speed, rate, 8f * stepDt);
        }
    }
}
