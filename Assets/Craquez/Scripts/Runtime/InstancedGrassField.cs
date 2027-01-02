using UnityEngine;
using UnityEngine.Rendering;

namespace Craquez
{
    /// <summary>
    /// Grama 3D instanciada via GPU (Graphics.DrawMeshInstanced):
    /// - tufos 3D com 7 lâminas curvas e afiladas por instância;
    /// - sincronizada com as 24 faixas de corte claro/escuro do PitchBuilder, relevo, vento e molhamento;
    /// - recebe o mapa de sombras em tempo real (jogadores, bola, traves e refletores);
    /// - janela ancorada em grade mundial ao redor do foco da câmera (zero GC por quadro e sem "nadar" ao mover a câmera).
    /// </summary>
    public class InstancedGrassField : MonoBehaviour
    {
        public static InstancedGrassField Instance { get; private set; }

        const int BatchSize = 1023;
        const int MaxBatchesPerGroup = 5; // até 5.115 tufos por grupo (20.460 tufos / ~143.000 lâminas de capacidade)
        const int BladesPerTuft = 7;
        const int VertsPerBlade = 5;

        struct BatchGroup
        {
            public Matrix4x4[][] batches;
            public int totalCount;

            public void Allocate()
            {
                batches = new Matrix4x4[MaxBatchesPerGroup][];
                for (int i = 0; i < MaxBatchesPerGroup; i++)
                    batches[i] = new Matrix4x4[BatchSize];
                totalCount = 0;
            }

            public void Clear()
            {
                totalCount = 0;
            }

            public void Add(ref Matrix4x4 m)
            {
                int b = totalCount / BatchSize;
                if (b >= MaxBatchesPerGroup) return;
                int idx = totalCount - b * BatchSize;
                batches[b][idx] = m;
                totalCount++;
            }

            public void Draw(Mesh mesh, Material mat)
            {
                if (totalCount <= 0 || mesh == null || mat == null) return;
                int remaining = totalCount;
                int b = 0;
                while (remaining > 0 && b < MaxBatchesPerGroup)
                {
                    int n = remaining > BatchSize ? BatchSize : remaining;
                    Graphics.DrawMeshInstanced(mesh, 0, mat, batches[b], n, null, ShadowCastingMode.Off, true, 0, null, LightProbeUsage.Off);
                    remaining -= n;
                    b++;
                }
            }
        }

        Camera targetCamera;
        Material srcLightMat;
        Material srcDarkMat;
        Material instLightMat;
        Material instDarkMat;

        Mesh tuftMeshA;
        Mesh tuftMeshB;
        Vector3[] restVertsA, workVertsA;
        Vector3[] restVertsB, workVertsB;
        float[] flexA, flexB;

        BatchGroup lightGroupA, lightGroupB;
        BatchGroup darkGroupA, darkGroupB;

        int lastCellX = int.MinValue;
        int lastCellZ = int.MinValue;
        QualidadeGrafica lastQuality = (QualidadeGrafica)(-1);
        int lastPuddleCount = -1;
        bool forceRebuild = true;
        float windPhase;

        public static InstancedGrassField Build(Transform parent, Camera cam, Material grassLight, Material grassDark)
        {
            var go = new GameObject("GramaInstanciada");
            go.transform.SetParent(parent, false);
            var f = go.AddComponent<InstancedGrassField>();
            f.Init(cam, grassLight, grassDark);
            return f;
        }

        void Awake()
        {
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (instLightMat != null) Destroy(instLightMat);
            if (instDarkMat != null) Destroy(instDarkMat);
            if (tuftMeshA != null) Destroy(tuftMeshA);
            if (tuftMeshB != null) Destroy(tuftMeshB);
        }

        void Init(Camera cam, Material grassLight, Material grassDark)
        {
            targetCamera = cam;
            srcLightMat = grassLight;
            srcDarkMat = grassDark;

            instLightMat = CreateInstancedGrassMaterial(grassLight, "GramaInstanciadaClara");
            instDarkMat = CreateInstancedGrassMaterial(grassDark, "GramaInstanciadaEscura");

            tuftMeshA = BuildTuftMesh("TufoGramaA", 0.25f, out restVertsA, out workVertsA, out flexA);
            tuftMeshB = BuildTuftMesh("TufoGramaB", 1.82f, out restVertsB, out workVertsB, out flexB);

            lightGroupA.Allocate();
            lightGroupB.Allocate();
            darkGroupA.Allocate();
            darkGroupB.Allocate();

            SyncMaterials();
            forceRebuild = true;
        }

        static Material CreateInstancedGrassMaterial(Material source, string matName)
        {
            if (source == null) return null;
            var m = new Material(source)
            {
                name = matName,
                enableInstancing = true
            };
            // Renderiza os dois lados das lâminas 3D com normais voltadas ao céu
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
            return m;
        }

        /// <summary>Sincroniza cor e brilho de grama molhada com o WeatherSystem.</summary>
        public void SyncMaterials()
        {
            CopySurfaceProps(srcLightMat, instLightMat, 1.05f);
            CopySurfaceProps(srcDarkMat, instDarkMat, 1.04f);
        }

        public void InvalidateGrid()
        {
            forceRebuild = true;
        }

        static void CopySurfaceProps(Material src, Material dst, float tipBoost)
        {
            if (src == null || dst == null) return;
            dst.enableInstancing = true;
            if (src.HasProperty("_BaseColor") && dst.HasProperty("_BaseColor"))
            {
                Color c = src.GetColor("_BaseColor");
                dst.SetColor("_BaseColor", new Color(
                    Mathf.Clamp01(c.r * tipBoost),
                    Mathf.Clamp01(c.g * (tipBoost + 0.02f)),
                    Mathf.Clamp01(c.b * tipBoost),
                    1f));
            }
            if (src.HasProperty("_Smoothness") && dst.HasProperty("_Smoothness"))
                dst.SetFloat("_Smoothness", Mathf.Clamp01(src.GetFloat("_Smoothness") + 0.04f));
        }

        void LateUpdate()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
                if (targetCamera == null) return;
            }
            if (instLightMat == null || instDarkMat == null) return;

            QualidadeGrafica q = GameSettings.Qualidade;
            int gridN;
            float step;
            switch (q)
            {
                case QualidadeGrafica.Baixa:
                    gridN = 38;   // ~1.444 tufos (~10.100 lâminas 3D)
                    step = 0.68f;
                    break;
                case QualidadeGrafica.Media:
                    gridN = 62;   // ~3.844 tufos (~26.900 lâminas 3D)
                    step = 0.62f;
                    break;
                default:
                    gridN = 88;   // ~7.744 tufos (~54.200 lâminas 3D)
                    step = 0.56f;
                    break;
            }

            // Projeta o centro da janela de grama à frente da câmera para cobrir todo o primeiro e segundo planos visíveis
            Vector3 camPos = targetCamera.transform.position;
            Vector3 camFwd = targetCamera.transform.forward;
            Vector3 flatFwd = new Vector3(camFwd.x, 0f, camFwd.z);
            if (flatFwd.sqrMagnitude > 0.001f) flatFwd.Normalize();
            float forwardLead = Mathf.Clamp(camPos.y * 0.95f + 6.5f, 6f, gridN * step * 0.34f);

            float focusX = Mathf.Clamp(camPos.x + flatFwd.x * forwardLead, -56f, 56f);
            float focusZ = Mathf.Clamp(camPos.z + flatFwd.z * forwardLead, -38f, 38f);

            int cellX = Mathf.RoundToInt(focusX / step);
            int cellZ = Mathf.RoundToInt(focusZ / step);
            int puddleCount = PuddleField.Instance != null ? PuddleField.Instance.Count : 0;

            if (forceRebuild || q != lastQuality || puddleCount != lastPuddleCount ||
                Mathf.Abs(cellX - lastCellX) >= 3 || Mathf.Abs(cellZ - lastCellZ) >= 3)
            {
                RebuildBatches(cellX, cellZ, gridN, step);
                lastCellX = cellX;
                lastCellZ = cellZ;
                lastQuality = q;
                lastPuddleCount = puddleCount;
                forceRebuild = false;
            }

            UpdateWindSway();

            lightGroupA.Draw(tuftMeshA, instLightMat);
            lightGroupB.Draw(tuftMeshB, instLightMat);
            darkGroupA.Draw(tuftMeshA, instDarkMat);
            darkGroupB.Draw(tuftMeshB, instDarkMat);
        }

        void UpdateWindSway()
        {
            Vector3 wind = WeatherSystem.Instance != null ? WeatherSystem.Instance.Wind : new Vector3(1.1f, 0f, 0.4f);
            windPhase += Time.deltaTime * (1.8f + wind.magnitude * 0.28f);

            float swayScale = Mathf.Clamp(wind.magnitude * 0.0024f, 0.0025f, 0.036f);
            Vector3 dir = wind.sqrMagnitude > 0.001f ? new Vector3(wind.x, 0f, wind.z).normalized : Vector3.right;
            Vector3 perp = new Vector3(-dir.z, 0f, dir.x);

            float gustA = Mathf.Sin(windPhase) * 0.35f + 0.75f;
            float gustB = Mathf.Sin(windPhase * 1.17f + 1.3f) * 0.35f + 0.75f;

            Vector3 bendA = dir * (swayScale * gustA) + perp * (swayScale * 0.28f * Mathf.Cos(windPhase * 0.8f));
            Vector3 bendB = dir * (swayScale * gustB) - perp * (swayScale * 0.28f * Mathf.Sin(windPhase * 0.9f));

            ApplyMeshBend(tuftMeshA, restVertsA, workVertsA, flexA, bendA);
            ApplyMeshBend(tuftMeshB, restVertsB, workVertsB, flexB, bendB);
        }

        static void ApplyMeshBend(Mesh mesh, Vector3[] rest, Vector3[] work, float[] flex, Vector3 bend)
        {
            for (int i = 0; i < rest.Length; i++)
            {
                float f = flex[i];
                if (f <= 0f)
                {
                    work[i] = rest[i];
                }
                else
                {
                    Vector3 p = rest[i];
                    // Inclina suavemente e abaixa milimetricamente a ponta para preservar o comprimento da lâmina
                    float droop = (bend.x * bend.x + bend.z * bend.z) * 3.5f * f;
                    work[i] = new Vector3(p.x + bend.x * f, Mathf.Max(0.002f, p.y - droop), p.z + bend.z * f);
                }
            }
            mesh.vertices = work;
        }

        void RebuildBatches(int centerCellX, int centerCellZ, int gridN, float step)
        {
            lightGroupA.Clear();
            lightGroupB.Clear();
            darkGroupA.Clear();
            darkGroupB.Clear();

            const float maxFieldX = 64.5f;
            const float maxFieldZ = 46.5f;
            const int bands = 24;
            float bandW = Arena.Length / 18f;
            float x0 = -bands * 0.5f * bandW;

            int halfN = gridN / 2;
            float maxRadius = halfN * step;
            float fadeStart = maxRadius * 0.74f;
            float centerWorldX = centerCellX * step;
            float centerWorldZ = centerCellZ * step;
            PuddleField pf = PuddleField.Instance;

            for (int dz = -halfN; dz < halfN; dz++)
            {
                int gz = centerCellZ + dz;
                for (int dx = -halfN; dx < halfN; dx++)
                {
                    int gx = centerCellX + dx;

                    // Hash determinístico por célula mundial: a grama fica 100% ancorada no solo quando a câmera anda
                    uint h = HashCell(gx, gz);
                    float jx = ((h & 0xFFu) / 255f - 0.5f) * step * 0.86f;
                    float jz = (((h >> 8) & 0xFFu) / 255f - 0.5f) * step * 0.86f;

                    float wx = gx * step + jx;
                    float wz = gz * step + jz;

                    if (Mathf.Abs(wx) > maxFieldX || Mathf.Abs(wz) > maxFieldZ) continue;

                    float rx = wx - centerWorldX;
                    float rz = wz - centerWorldZ;
                    float dist = Mathf.Sqrt(rx * rx + rz * rz);
                    if (dist >= maxRadius) continue;

                    // Mantém as linhas brancas oficiais nítidas e limpas
                    if (IsOnPitchMarking(wx, wz)) continue;

                    float scaleXZ = Mathf.Lerp(0.84f, 1.28f, ((h >> 16) & 0xFFu) / 255f);
                    float scaleY = Mathf.Lerp(0.76f, 1.36f, ((h >> 24) & 0x7Fu) / 127f);

                    // Atenua altura suavemente na borda externa da janela para transição invisível
                    if (dist > fadeStart)
                    {
                        float t = 1f - Mathf.Clamp01((dist - fadeStart) / Mathf.Max(0.01f, maxRadius - fadeStart));
                        scaleY *= t * t * (3f - 2f * t);
                        if (scaleY < 0.14f) continue;
                    }

                    // Achata ou submerge lâminas dentro das poças d'água
                    if (pf != null && pf.Count > 0)
                    {
                        float puddleDepth;
                        if (pf.Query(new Vector3(wx, 0f, wz), out puddleDepth))
                        {
                            if (puddleDepth > 0.62f) continue;
                            scaleY *= Mathf.Lerp(0.75f, 0.18f, puddleDepth / 0.62f);
                        }
                    }

                    float wy = PitchBuilder.SampleHeight(wx, wz) - 0.0015f;
                    Matrix4x4 mat = Matrix4x4.TRS(new Vector3(wx, wy, wz), Quaternion.identity, new Vector3(scaleXZ, scaleY, scaleXZ));

                    int bandIdx = Mathf.Clamp(Mathf.FloorToInt((wx - x0) / bandW), 0, bands - 1);
                    bool isLight = (bandIdx & 1) == 0;
                    bool variantB = (h & 0x80000000u) != 0u;

                    if (isLight)
                    {
                        if (variantB) lightGroupB.Add(ref mat);
                        else lightGroupA.Add(ref mat);
                    }
                    else
                    {
                        if (variantB) darkGroupB.Add(ref mat);
                        else darkGroupA.Add(ref mat);
                    }
                }
            }
        }

        static uint HashCell(int x, int z)
        {
            unchecked
            {
                uint hx = (uint)(x * 73856093);
                uint hz = (uint)(z * 19349663);
                uint h = hx ^ hz ^ 0x9E3779B9u;
                h ^= h >> 16;
                h *= 0x85EBCA6Bu;
                h ^= h >> 13;
                h *= 0xC2B2AE35u;
                h ^= h >> 16;
                return h;
            }
        }

        static bool IsOnPitchMarking(float x, float z)
        {
            const float margin = 0.13f;
            float ax = Mathf.Abs(x);
            float az = Mathf.Abs(z);
            float L = Arena.HalfLength;
            float W = Arena.HalfWidth;

            // Linhas laterais, de fundo e central
            if (az <= W + margin && Mathf.Abs(az - (W - 0.06f)) < margin) return true;
            if (ax <= L + margin && Mathf.Abs(ax - (L - 0.06f)) < margin) return true;
            if (az <= W + margin && ax < margin) return true;

            // Círculo central
            float centerDist = Mathf.Sqrt(x * x + z * z);
            if (Mathf.Abs(centerDist - 9.15f) < margin || centerDist < 0.24f) return true;

            // Grandes e pequenas áreas
            float depthFromGoal = L - ax;
            if (depthFromGoal >= -margin && depthFromGoal <= 16.5f + margin)
            {
                if (Mathf.Abs(az - 20.10f) < margin) return true;
                if (az <= 20.16f + margin && Mathf.Abs(depthFromGoal - 16.5f) < margin) return true;
            }
            if (depthFromGoal >= -margin && depthFromGoal <= 5.5f + margin)
            {
                if (Mathf.Abs(az - 9.10f) < margin) return true;
                if (az <= 9.16f + margin && Mathf.Abs(depthFromGoal - 5.5f) < margin) return true;
            }
            return false;
        }

        static Mesh BuildTuftMesh(string meshName, float seedAngle, out Vector3[] restVerts, out Vector3[] workVerts, out float[] flexWeights)
        {
            int totalVerts = BladesPerTuft * VertsPerBlade;
            restVerts = new Vector3[totalVerts];
            workVerts = new Vector3[totalVerts];
            flexWeights = new float[totalVerts];
            var norms = new Vector3[totalVerts];
            var uvs = new Vector2[totalVerts];
            var tris = new int[BladesPerTuft * 9];

            for (int b = 0; b < BladesPerTuft; b++)
            {
                // Ângulo áureo (~137,5°) distribui as 7 lâminas organicamente em 360° sem repetição visual
                float yaw = seedAngle + b * 2.399963f;
                float radius = (b == 0) ? 0.015f : (0.048f + (b % 3) * 0.038f + b * 0.008f);
                Vector3 fwd = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
                Vector3 side = new Vector3(-fwd.z, 0f, fwd.x);

                Vector3 root = fwd * radius;
                float bladeH = 0.056f + ((b * 37) % 11) * 0.0026f; // ~5,6 cm a ~8,2 cm
                float halfW0 = 0.0135f;
                float halfW1 = 0.0080f;
                float archMid = 0.012f + (b % 2) * 0.005f;
                float archTip = 0.026f + (b % 3) * 0.006f;

                int vi = b * VertsPerBlade;
                restVerts[vi + 0] = root - side * halfW0;
                restVerts[vi + 1] = root + side * halfW0;
                restVerts[vi + 2] = root - side * halfW1 + fwd * archMid + new Vector3(0f, bladeH * 0.52f, 0f);
                restVerts[vi + 3] = root + side * halfW1 + fwd * archMid + new Vector3(0f, bladeH * 0.52f, 0f);
                restVerts[vi + 4] = root + fwd * archTip + new Vector3(0f, bladeH, 0f);

                flexWeights[vi + 0] = 0f;
                flexWeights[vi + 1] = 0f;
                flexWeights[vi + 2] = 0.36f;
                flexWeights[vi + 3] = 0.36f;
                flexWeights[vi + 4] = 1.00f;

                // Normais suavemente voltadas ao céu (+Y) para sombreamento natural sem faces escuras em _Cull = 0
                Vector3 nBase = Vector3.Slerp(-fwd, Vector3.up, 0.78f).normalized;
                Vector3 nTip = Vector3.Slerp(fwd, Vector3.up, 0.86f).normalized;
                norms[vi + 0] = nBase;
                norms[vi + 1] = nBase;
                norms[vi + 2] = Vector3.Slerp(nBase, nTip, 0.5f).normalized;
                norms[vi + 3] = Vector3.Slerp(nBase, nTip, 0.5f).normalized;
                norms[vi + 4] = nTip;

                uvs[vi + 0] = new Vector2(0f, 0f);
                uvs[vi + 1] = new Vector2(1f, 0f);
                uvs[vi + 2] = new Vector2(0.15f, 0.5f);
                uvs[vi + 3] = new Vector2(0.85f, 0.5f);
                uvs[vi + 4] = new Vector2(0.5f, 1f);

                int ti = b * 9;
                tris[ti + 0] = vi + 0; tris[ti + 1] = vi + 2; tris[ti + 2] = vi + 1;
                tris[ti + 3] = vi + 1; tris[ti + 4] = vi + 2; tris[ti + 5] = vi + 3;
                tris[ti + 6] = vi + 2; tris[ti + 7] = vi + 4; tris[ti + 8] = vi + 3;
            }

            System.Array.Copy(restVerts, workVerts, totalVerts);
            var m = new Mesh { name = meshName };
            m.MarkDynamic();
            m.vertices = workVerts;
            m.normals = norms;
            m.uv = uvs;
            m.triangles = tris;
            m.bounds = new Bounds(new Vector3(0f, 0.05f, 0f), new Vector3(0.45f, 0.20f, 0.45f));
            return m;
        }
    }
}
