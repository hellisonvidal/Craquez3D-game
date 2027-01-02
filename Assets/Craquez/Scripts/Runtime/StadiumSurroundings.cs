using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Craquez
{
    /// <summary>
    /// Cenário 3D externo ao estádio (malhas estáticas combinadas, sem colliders):
    /// - esplanada pavimentada e avenidas de acesso no entorno das arquibancadas;
    /// - relevo panorâmico 360° com parques, colinas verdes e cadeia de montanhas no horizonte;
    /// - skyline urbano 3D com textura procedural de fachadas e janelas iluminadas;
    /// - bosque de árvores 3D (troncos e copas em múltiplos níveis);
    /// - 4 torres metálicas de iluminação alinhadas aos refletores da arena.
    /// </summary>
    public class StadiumSurroundings : MonoBehaviour
    {
        public static StadiumSurroundings Instance { get; private set; }

        Material plazaMat;
        Material terrainMat;
        Material mountainMat;
        Material buildingMat;
        Material trunkMat;
        Material foliageMat;
        Material steelMat;
        Material lampPanelMat;
        Texture2D facadeAlbedo;
        Texture2D facadeEmission;

        public static StadiumSurroundings Build(Transform parent, Material grassTemplate, Material postTemplate)
        {
            var go = new GameObject("CenarioExterno");
            go.transform.SetParent(parent, false);
            var s = go.AddComponent<StadiumSurroundings>();
            s.Construct(grassTemplate, postTemplate);
            return s;
        }

        void Awake()
        {
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (facadeAlbedo != null) Destroy(facadeAlbedo);
            if (facadeEmission != null) Destroy(facadeEmission);
        }

        public void ApplyWeather(Clima clima, float floodIntensity)
        {
            bool duskOrStorm = clima != Clima.Sol;
            float wet = clima == Clima.Tempestade ? 0.92f : (clima == Clima.Chuva ? 0.65f : 0f);

            if (plazaMat != null)
            {
                Color basePlaza = Color.Lerp(new Color(0.50f, 0.52f, 0.54f), new Color(0.30f, 0.33f, 0.37f), wet);
                plazaMat.SetColor("_BaseColor", basePlaza);
                if (plazaMat.HasProperty("_Smoothness"))
                    plazaMat.SetFloat("_Smoothness", Mathf.Lerp(0.18f, 0.62f, wet));
            }

            if (terrainMat != null)
            {
                Color baseGreen = Color.Lerp(new Color(0.28f, 0.46f, 0.23f), new Color(0.20f, 0.34f, 0.18f), wet);
                terrainMat.SetColor("_BaseColor", baseGreen);
                if (terrainMat.HasProperty("_Smoothness"))
                    terrainMat.SetFloat("_Smoothness", Mathf.Lerp(0.08f, 0.26f, wet));
            }

            if (mountainMat != null)
            {
                Color ridge = clima == Clima.Tempestade
                    ? new Color(0.22f, 0.28f, 0.33f)
                    : (clima == Clima.Chuva ? new Color(0.30f, 0.38f, 0.36f) : new Color(0.30f, 0.44f, 0.32f));
                mountainMat.SetColor("_BaseColor", ridge);
            }

            if (foliageMat != null)
            {
                Color leaf = Color.Lerp(new Color(0.24f, 0.45f, 0.20f), new Color(0.17f, 0.33f, 0.16f), wet);
                foliageMat.SetColor("_BaseColor", leaf);
            }

            if (buildingMat != null && buildingMat.HasProperty("_EmissionColor"))
            {
                float winGlow = clima == Clima.Tempestade ? 1.35f : (clima == Clima.Chuva ? 0.85f : 0.14f);
                buildingMat.EnableKeyword("_EMISSION");
                buildingMat.SetColor("_EmissionColor", new Color(1.0f, 0.86f, 0.62f) * winGlow);
            }

            if (lampPanelMat != null)
            {
                bool lit = floodIntensity > 0.01f || duskOrStorm;
                Color panelCol = lit
                    ? new Color(1f, 0.97f, 0.90f) * Mathf.Clamp(1.3f + floodIntensity * 0.9f, 1.3f, 3.2f)
                    : new Color(0.75f, 0.78f, 0.82f);
                if (lampPanelMat.HasProperty("_BaseColor")) lampPanelMat.SetColor("_BaseColor", panelCol);
                if (lampPanelMat.HasProperty("_Color")) lampPanelMat.SetColor("_Color", panelCol);
                if (lampPanelMat.HasProperty("_EmissionColor"))
                {
                    lampPanelMat.EnableKeyword("_EMISSION");
                    lampPanelMat.SetColor("_EmissionColor", lit ? panelCol : Color.black);
                }
            }
        }

        void Construct(Material grassTemplate, Material postTemplate)
        {
            Shader litShader = postTemplate != null ? postTemplate.shader : (grassTemplate != null ? grassTemplate.shader : Shader.Find("Universal Render Pipeline/Lit"));
            if (litShader == null) litShader = Shader.Find("Standard");

            plazaMat = CreateLit(litShader, "EsplanadaMat", new Color(0.50f, 0.52f, 0.54f), 0.20f, 0f);
            terrainMat = CreateLit(litShader, "ColinasMat", new Color(0.28f, 0.46f, 0.23f), 0.10f, 0f);
            if (grassTemplate != null && grassTemplate.HasProperty("_BaseMap") && grassTemplate.GetTexture("_BaseMap") != null)
            {
                terrainMat.SetTexture("_BaseMap", grassTemplate.GetTexture("_BaseMap"));
                terrainMat.SetTextureScale("_BaseMap", new Vector2(1f, 1f));
            }
            mountainMat = CreateLit(litShader, "SerraMat", new Color(0.30f, 0.44f, 0.32f), 0.06f, 0f);
            trunkMat = CreateLit(litShader, "TroncoMat", new Color(0.34f, 0.24f, 0.16f), 0.12f, 0f);
            foliageMat = CreateLit(litShader, "CopaArvoreMat", new Color(0.24f, 0.45f, 0.20f), 0.14f, 0f);
            steelMat = CreateLit(litShader, "TorreMetalMat", new Color(0.62f, 0.65f, 0.69f), 0.58f, 0.35f);

            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
            lampPanelMat = unlitShader != null ? new Material(unlitShader) { name = "PainelRefletorMat" } : CreateLit(litShader, "PainelRefletorMat", Color.white, 0.9f, 0f);
            if (lampPanelMat.HasProperty("_BaseColor")) lampPanelMat.SetColor("_BaseColor", new Color(0.82f, 0.85f, 0.88f));

            BuildFacadeTextures(out facadeAlbedo, out facadeEmission);
            buildingMat = CreateLit(litShader, "EdificiosMat", new Color(0.86f, 0.88f, 0.91f), 0.36f, 0.08f);
            buildingMat.SetTexture("_BaseMap", facadeAlbedo);
            if (buildingMat.HasProperty("_EmissionMap"))
            {
                buildingMat.SetTexture("_EmissionMap", facadeEmission);
                buildingMat.EnableKeyword("_EMISSION");
                buildingMat.SetColor("_EmissionColor", new Color(1f, 0.86f, 0.62f) * 0.16f);
            }

            CreateMeshObject("Esplanada", BuildPlazaMesh(), plazaMat, ShadowCastingMode.Off, true);
            CreateMeshObject("TerrenoColinas", BuildTerrainRingMesh(118f, 94f, 540f, 540f, 72, 14, false), terrainMat, ShadowCastingMode.Off, true);
            CreateMeshObject("SerraHorizonte", BuildTerrainRingMesh(510f, 510f, 1180f, 1180f, 72, 10, true), mountainMat, ShadowCastingMode.Off, false);

            Mesh buildingsMesh = BuildCitySkylineMesh();
            CreateMeshObject("SkylineUrbano", buildingsMesh, buildingMat, ShadowCastingMode.On, true);

            Mesh trunksMesh, canopiesMesh;
            BuildParkTreesMeshes(out trunksMesh, out canopiesMesh);
            CreateMeshObject("BosqueTroncos", trunksMesh, trunkMat, ShadowCastingMode.On, true);
            CreateMeshObject("BosqueCopas", canopiesMesh, foliageMat, ShadowCastingMode.On, true);

            Mesh towerFrameMesh, towerLampMesh;
            BuildFloodlightTowers(out towerFrameMesh, out towerLampMesh);
            CreateMeshObject("TorresEstrutura", towerFrameMesh, steelMat, ShadowCastingMode.On, true);
            CreateMeshObject("TorresPaineis", towerLampMesh, lampPanelMat, ShadowCastingMode.Off, false);

            if (WeatherSystem.Instance != null && WeatherSystem.Instance.P != null)
                ApplyWeather(WeatherSystem.Instance.Current, WeatherSystem.Instance.P.floodlights);
            else
                ApplyWeather(Clima.Sol, 0f);
        }

        static Material CreateLit(Shader shader, string matName, Color baseColor, float smoothness, float metallic)
        {
            var m = new Material(shader) { name = matName };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor);
            if (m.HasProperty("_Color")) m.SetColor("_Color", baseColor);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            return m;
        }

        void CreateMeshObject(string objName, Mesh mesh, Material mat, ShadowCastingMode castShadows, bool receiveShadows)
        {
            var go = new GameObject(objName);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = castShadows;
            mr.receiveShadows = receiveShadows;
        }

        // ------------------------------------------------------------------ Esplanada e avenidas

        static Mesh BuildPlazaMesh()
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            const int segs = 64;
            const float inX = 63f, inZ = 46f;
            const float outX = 124f, outZ = 98f;
            const float yIn = -0.14f, yOut = -0.22f;

            for (int i = 0; i <= segs; i++)
            {
                float u = (float)i / segs;
                float a = u * Mathf.PI * 2f;
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                // Superelipse suave acompanhando o formato retangular arredondado do estádio
                float sq = 1f / Mathf.Pow(Mathf.Pow(Mathf.Abs(ca), 2.6f) + Mathf.Pow(Mathf.Abs(sa), 2.6f), 1f / 2.6f);
                float mixIn = Mathf.Lerp(1f, sq, 0.55f);
                float mixOut = Mathf.Lerp(1f, sq, 0.30f);

                Vector3 p0 = new Vector3(ca * inX * mixIn, yIn, sa * inZ * mixIn);
                Vector3 p1 = new Vector3(ca * outX * mixOut, yOut, sa * outZ * mixOut);
                verts.Add(p0); verts.Add(p1);
                norms.Add(Vector3.up); norms.Add(Vector3.up);
                uvs.Add(new Vector2(p0.x * 0.08f, p0.z * 0.08f));
                uvs.Add(new Vector2(p1.x * 0.08f, p1.z * 0.08f));
            }

            for (int i = 0; i < segs; i++)
            {
                int k = i * 2;
                AddQuadOriented(verts, tris, k, k + 1, k + 2, k + 3, Vector3.up);
            }

            // 4 alamedas de acesso conectando a esplanada aos bairros vizinhos
            AddFlatWalkway(verts, norms, uvs, tris, new Vector3(120f, -0.20f, -9f), new Vector3(255f, -0.20f, 9f));
            AddFlatWalkway(verts, norms, uvs, tris, new Vector3(-255f, -0.20f, -9f), new Vector3(-120f, -0.20f, 9f));
            AddFlatWalkway(verts, norms, uvs, tris, new Vector3(-10f, -0.20f, 94f), new Vector3(10f, -0.20f, 240f));
            AddFlatWalkway(verts, norms, uvs, tris, new Vector3(-10f, -0.20f, -240f), new Vector3(10f, -0.20f, -94f));

            return FinalizeMesh("EsplanadaExterna", verts, norms, uvs, tris, false);
        }

        static void AddFlatWalkway(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, Vector3 min, Vector3 max)
        {
            int b = v.Count;
            v.Add(new Vector3(min.x, min.y, min.z));
            v.Add(new Vector3(max.x, min.y, min.z));
            v.Add(new Vector3(min.x, min.y, max.z));
            v.Add(new Vector3(max.x, min.y, max.z));
            for (int i = 0; i < 4; i++)
            {
                n.Add(Vector3.up);
                uv.Add(new Vector2(v[b + i].x * 0.08f, v[b + i].z * 0.08f));
            }
            AddQuadOriented(v, t, b, b + 1, b + 2, b + 3, Vector3.up);
        }

        // ------------------------------------------------------------------ Terreno, colinas e serra 360°

        static float SampleLandscapeElevation(float x, float z, float angle, float ring01, bool mountainLayer)
        {
            if (!mountainLayer)
            {
                // Mantém plano junto à esplanada e às avenidas (ring01 < 0.22) e ergue colinas orgânicas além de ~210 m
                float rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((ring01 - 0.20f) / 0.80f));
                float avenueMask = 1f - 0.65f * Mathf.Exp(-Mathf.Min(x * x, z * z) * 0.0008f) * (1f - ring01);
                float h = 16f + 13f * Mathf.Sin(angle * 3f + 0.7f)
                              + 8.5f * Mathf.Cos(angle * 5f - 1.2f)
                              + 5.0f * Mathf.Sin(angle * 8f + ring01 * 4.2f)
                              + 4.5f * Mathf.Cos(x * 0.014f + z * 0.017f);
                return -0.24f + Mathf.Max(0f, h) * rise * rise * avenueMask;
            }
            else
            {
                float baseNear = 22f + 11f * Mathf.Sin(angle * 3f + 0.7f) + 7f * Mathf.Cos(angle * 5f - 1.2f);
                float peak = 58f + 36f * Mathf.Sin(angle * 2f + 1.9f)
                                 + 24f * Mathf.Cos(angle * 4f + 0.4f)
                                 + 16f * Mathf.Sin(angle * 7f - 0.8f)
                                 + 10f * Mathf.Cos(angle * 11f + ring01 * 3.1f);
                float ridge = Mathf.Sin(Mathf.Clamp01(ring01) * Mathf.PI * 0.86f);
                return Mathf.Lerp(baseNear, Mathf.Max(24f, peak), ridge);
            }
        }

        static Mesh BuildTerrainRingMesh(float inRx, float inRz, float outRx, float outRz, int angSegs, int radSegs, bool mountainLayer)
        {
            int cols = angSegs + 1;
            int rows = radSegs + 1;
            var verts = new List<Vector3>(cols * rows);
            var norms = new List<Vector3>(cols * rows);
            var uvs = new List<Vector2>(cols * rows);
            var tris = new List<int>(angSegs * radSegs * 6);

            for (int r = 0; r <= radSegs; r++)
            {
                float tr = (float)r / radSegs;
                // Distribuição quadrática suave: maior definição perto do estádio, passos largos no horizonte
                float curvedT = Mathf.Lerp(tr, tr * tr, 0.42f);
                float rx = Mathf.Lerp(inRx, outRx, curvedT);
                float rz = Mathf.Lerp(inRz, outRz, curvedT);

                for (int i = 0; i <= angSegs; i++)
                {
                    float u = (float)i / angSegs;
                    float ang = u * Mathf.PI * 2f;
                    float ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
                    float x = ca * rx;
                    float z = sa * rz;
                    float y = SampleLandscapeElevation(x, z, ang, curvedT, mountainLayer);
                    verts.Add(new Vector3(x, y, z));
                    norms.Add(Vector3.up);
                    uvs.Add(new Vector2(x * 0.025f, z * 0.025f));
                }
            }

            for (int r = 0; r < radSegs; r++)
            {
                for (int i = 0; i < angSegs; i++)
                {
                    int k = r * cols + i;
                    int kNext = k + 1;
                    int kOut = k + cols;
                    int kOutNext = kOut + 1;
                    AddQuadOriented(verts, tris, k, kNext, kOut, kOutNext, Vector3.up);
                }
            }

            return FinalizeMesh(mountainLayer ? "SerraHorizonte" : "TerrenoColinas", verts, norms, uvs, tris, true);
        }

        // ------------------------------------------------------------------ Skyline urbano 3D

        static void BuildFacadeTextures(out Texture2D albedo, out Texture2D emission)
        {
            const int size = 256;
            albedo = new Texture2D(size, size, TextureFormat.RGBA32, true);
            emission = new Texture2D(size, size, TextureFormat.RGBA32, true);
            albedo.wrapMode = TextureWrapMode.Repeat;
            emission.wrapMode = TextureWrapMode.Repeat;
            albedo.filterMode = FilterMode.Trilinear;
            emission.filterMode = FilterMode.Bilinear;

            var colsA = new Color32[size * size];
            var colsE = new Color32[size * size];
            var rng = new System.Random(2027);

            // Grade de 16 x 16 janelas por repetição da textura
            var litRoom = new byte[16 * 16];
            for (int i = 0; i < litRoom.Length; i++)
                litRoom[i] = (byte)(rng.NextDouble() < 0.46 ? (150 + rng.Next(105)) : 0);

            for (int y = 0; y < size; y++)
            {
                int cellY = (y / 16) & 15;
                int subY = y & 15;
                bool floorSlab = subY < 3 || subY > 13;
                for (int x = 0; x < size; x++)
                {
                    int cellX = (x / 16) & 15;
                    int subX = x & 15;
                    bool mullion = subX < 3 || subX > 13;
                    int idx = y * size + x;

                    // Variação discreta entre colunas arquitetônicas
                    int facadeTone = 176 + ((cellX * 19 + cellY * 7) % 34);
                    if (floorSlab || mullion)
                    {
                        byte c = (byte)Mathf.Clamp(facadeTone, 145, 222);
                        colsA[idx] = new Color32(c, (byte)(c + 2), (byte)(c + 5), 255);
                        colsE[idx] = new Color32(0, 0, 0, 255);
                    }
                    else
                    {
                        byte glow = litRoom[cellY * 16 + cellX];
                        if (glow > 0)
                        {
                            colsA[idx] = new Color32(215, 208, 184, 255);
                            colsE[idx] = new Color32(glow, (byte)(glow * 0.88f), (byte)(glow * 0.65f), 255);
                        }
                        else
                        {
                            // Vidro espelhado azulado escuro
                            colsA[idx] = new Color32(64, 82, 102, 255);
                            colsE[idx] = new Color32(0, 0, 0, 255);
                        }
                    }
                }
            }

            albedo.SetPixels32(colsA);
            albedo.Apply(true, false);
            emission.SetPixels32(colsE);
            emission.Apply(true, false);
        }

        static Mesh BuildCitySkylineMesh()
        {
            var verts = new List<Vector3>(2048);
            var norms = new List<Vector3>(2048);
            var uvs = new List<Vector2>(2048);
            var tris = new List<int>(3600);
            var rng = new System.Random(1304);

            // Anel urbano distribuído em blocos ao redor do complexo esportivo (deixando alamedas e parques respirarem)
            const int sectors = 44;
            for (int i = 0; i < sectors; i++)
            {
                float baseAng = (i + 0.5f) * Mathf.PI * 2f / sectors;
                // Preserva corredores abertos nas 4 avenidas cardeais e alguns respiros paisagísticos
                float ca = Mathf.Cos(baseAng), sa = Mathf.Sin(baseAng);
                if (Mathf.Abs(ca) > 0.985f || Mathf.Abs(sa) > 0.985f) continue;
                if (i % 7 == 3) continue;

                int depthTiers = (i % 2 == 0) ? 2 : 1;
                for (int tier = 0; tier < depthTiers; tier++)
                {
                    float jitterA = ((float)rng.NextDouble() - 0.5f) * 0.06f;
                    float ang = baseAng + jitterA;
                    float dist = (tier == 0 ? 172f : 258f) + (float)rng.NextDouble() * 48f;
                    // Ajusta raio elíptico ao formato do estádio
                    float rx = dist * 1.08f;
                    float rz = dist * 0.92f;
                    float bx = Mathf.Cos(ang) * rx;
                    float bz = Mathf.Sin(ang) * rz;

                    float groundY = SampleLandscapeElevation(bx, bz, ang, Mathf.Clamp01((dist - 118f) / 420f), false) - 1.2f;
                    float w = 15f + (float)rng.NextDouble() * 17f;
                    float d = 14f + (float)rng.NextDouble() * 15f;
                    float h = (tier == 0 ? 18f : 28f) + (float)rng.NextDouble() * (tier == 0 ? 28f : 42f);
                    float yaw = ang * Mathf.Rad2Deg + 90f + ((float)rng.NextDouble() - 0.5f) * 24f;

                    AddBuildingBox(verts, norms, uvs, tris, new Vector3(bx, groundY, bz), yaw, w, h, d, true);
                    if (h > 34f && rng.NextDouble() < 0.65)
                    {
                        AddBuildingBox(verts, norms, uvs, tris, new Vector3(bx, groundY + h, bz), yaw, w * 0.58f, 4.5f + (float)rng.NextDouble() * 5f, d * 0.58f, false);
                    }
                }
            }

            return FinalizeMesh("SkylineUrbano", verts, norms, uvs, tris, false);
        }

        static void AddBuildingBox(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, Vector3 baseCenter, float yawDeg, float w, float h, float d, bool facadeUv)
        {
            Quaternion rot = Quaternion.Euler(0f, yawDeg, 0f);
            float hw = w * 0.5f, hd = d * 0.5f;
            Vector3 c0 = baseCenter + rot * new Vector3(-hw, 0f, -hd);
            Vector3 c1 = baseCenter + rot * new Vector3(hw, 0f, -hd);
            Vector3 c2 = baseCenter + rot * new Vector3(hw, 0f, hd);
            Vector3 c3 = baseCenter + rot * new Vector3(-hw, 0f, hd);
            Vector3 upH = new Vector3(0f, h, 0f);

            float uvScale = facadeUv ? (1f / 26f) : 0.02f;
            AddWallQuad(v, n, uv, t, c0, c1, c0 + upH, c1 + upH, rot * Vector3.back, w * uvScale, h * uvScale);
            AddWallQuad(v, n, uv, t, c1, c2, c1 + upH, c2 + upH, rot * Vector3.right, d * uvScale, h * uvScale);
            AddWallQuad(v, n, uv, t, c2, c3, c2 + upH, c3 + upH, rot * Vector3.forward, w * uvScale, h * uvScale);
            AddWallQuad(v, n, uv, t, c3, c0, c3 + upH, c0 + upH, rot * Vector3.left, d * uvScale, h * uvScale);
            // Cobertura (UV no friso de concreto sem janelas)
            AddRoofQuad(v, n, uv, t, c0 + upH, c1 + upH, c3 + upH, c2 + upH);
        }

        static void AddWallQuad(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, Vector3 bl, Vector3 br, Vector3 tl, Vector3 tr, Vector3 normal, float uMax, float vMax)
        {
            int b = v.Count;
            v.Add(bl); v.Add(br); v.Add(tl); v.Add(tr);
            for (int i = 0; i < 4; i++) n.Add(normal);
            uv.Add(new Vector2(0f, 0f));
            uv.Add(new Vector2(uMax, 0f));
            uv.Add(new Vector2(0f, vMax));
            uv.Add(new Vector2(uMax, vMax));
            AddQuadOriented(v, t, b, b + 1, b + 2, b + 3, normal);
        }

        static void AddRoofQuad(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int k = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            for (int i = 0; i < 4; i++)
            {
                n.Add(Vector3.up);
                uv.Add(new Vector2(0.01f, 0.01f)); // canto de concreto neutro na textura
            }
            AddQuadOriented(v, t, k, k + 1, k + 2, k + 3, Vector3.up);
        }

        // ------------------------------------------------------------------ Bosque de árvores 3D

        static void BuildParkTreesMeshes(out Mesh trunksMesh, out Mesh canopiesMesh)
        {
            var tv = new List<Vector3>(1500);
            var tn = new List<Vector3>(1500);
            var tuv = new List<Vector2>(1500);
            var tt = new List<int>(2400);

            var cv = new List<Vector3>(2600);
            var cn = new List<Vector3>(2600);
            var cuv = new List<Vector2>(2600);
            var ct = new List<int>(4800);

            var rng = new System.Random(7731);
            const int treeCount = 104;
            for (int i = 0; i < treeCount; i++)
            {
                float ang = (i + (float)rng.NextDouble() * 0.85f) * Mathf.PI * 2f / treeCount;
                float ring = (i % 3 == 0) ? (104f + (float)rng.NextDouble() * 24f) : (134f + (float)rng.NextDouble() * 108f);
                float x = Mathf.Cos(ang) * ring * 1.12f;
                float z = Mathf.Sin(ang) * ring * 0.90f;

                // Evita colocar árvores no meio das 4 alamedas de acesso
                if ((Mathf.Abs(z) < 12f && Mathf.Abs(x) > 100f) || (Mathf.Abs(x) < 13f && Mathf.Abs(z) > 85f))
                    continue;

                float distNorm = Mathf.Clamp01((Mathf.Sqrt(x * x + z * z) - 118f) / 420f);
                float y = (ring < 122f) ? -0.18f : SampleLandscapeElevation(x, z, ang, distNorm, false) - 0.15f;
                float scale = 0.85f + (float)rng.NextDouble() * 0.65f;

                Vector3 root = new Vector3(x, y, z);
                float trunkH = 3.2f * scale;
                AddTaperedPrism(tv, tn, tuv, tt, root, trunkH, 0.34f * scale, 0.18f * scale, 6);

                // Copa orgânica em duas camadas poliédricas
                AddCanopyDome(cv, cn, cuv, ct, root + new Vector3(0f, trunkH + 1.2f * scale, 0f), 2.7f * scale, 2.3f * scale, ang * 3.1f);
                AddCanopyDome(cv, cn, cuv, ct, root + new Vector3(0.25f * scale, trunkH + 3.0f * scale, -0.18f * scale), 1.95f * scale, 1.85f * scale, ang * 5.7f + 1.1f);
            }

            trunksMesh = FinalizeMesh("BosqueTroncos", tv, tn, tuv, tt, false);
            canopiesMesh = FinalizeMesh("BosqueCopas", cv, cn, cuv, ct, false);
        }

        static void AddTaperedPrism(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, Vector3 basePos, float height, float rBot, float rTop, int sides)
        {
            int start = v.Count;
            for (int i = 0; i <= sides; i++)
            {
                float u = (float)i / sides;
                float a = u * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v.Add(basePos + dir * rBot);
                v.Add(basePos + new Vector3(0f, height, 0f) + dir * rTop);
                n.Add(dir);
                n.Add(dir);
                uv.Add(new Vector2(u, 0f));
                uv.Add(new Vector2(u, 1f));
            }
            for (int i = 0; i < sides; i++)
            {
                int k = start + i * 2;
                Vector3 outward = n[k];
                AddQuadOriented(v, t, k, k + 2, k + 1, k + 3, outward);
            }
        }

        static void AddCanopyDome(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, Vector3 center, float radiusXZ, float radiusY, float phase)
        {
            const int lon = 7;
            const int lat = 4;
            int start = v.Count;
            int cols = lon + 1;

            for (int j = 0; j <= lat; j++)
            {
                float fv = (float)j / lat;
                float phi = Mathf.Lerp(0.08f, Mathf.PI * 0.88f, fv);
                float sp = Mathf.Sin(phi), cp = Mathf.Cos(phi);
                for (int i = 0; i <= lon; i++)
                {
                    float fu = (float)i / lon;
                    float theta = fu * Mathf.PI * 2f + phase;
                    float wobble = 1f + 0.12f * Mathf.Sin(theta * 3f + phi * 2f);
                    Vector3 unit = new Vector3(sp * Mathf.Cos(theta), cp, sp * Mathf.Sin(theta));
                    Vector3 pos = center + new Vector3(unit.x * radiusXZ * wobble, unit.y * radiusY, unit.z * radiusXZ * wobble);
                    v.Add(pos);
                    n.Add(Vector3.Slerp(unit.normalized, Vector3.up, 0.25f).normalized);
                    uv.Add(new Vector2(fu, fv));
                }
            }

            for (int j = 0; j < lat; j++)
            {
                for (int i = 0; i < lon; i++)
                {
                    int k = start + j * cols + i;
                    Vector3 outward = (v[k] - center).normalized;
                    if (outward.sqrMagnitude < 0.001f) outward = Vector3.up;
                    AddQuadOriented(v, t, k, k + 1, k + cols, k + cols + 1, outward);
                }
            }
        }

        // ------------------------------------------------------------------ 4 Torres físicas de iluminação

        static void BuildFloodlightTowers(out Mesh frameMesh, out Mesh lampMesh)
        {
            var fv = new List<Vector3>(512);
            var fn = new List<Vector3>(512);
            var fuv = new List<Vector2>(512);
            var ft = new List<int>(900);

            var lv = new List<Vector3>(64);
            var ln = new List<Vector3>(64);
            var luv = new List<Vector2>(64);
            var lt = new List<int>(96);

            // Alinhadas exatamente atrás dos refletores do WeatherSystem (±58, 27, ±42)
            Vector3[] bases =
            {
                new Vector3(61.5f, -0.15f, 44.5f),
                new Vector3(-61.5f, -0.15f, 44.5f),
                new Vector3(61.5f, -0.15f, -44.5f),
                new Vector3(-61.5f, -0.15f, -44.5f)
            };

            for (int i = 0; i < bases.Length; i++)
            {
                Vector3 b = bases[i];
                AddTaperedPrism(fv, fn, fuv, ft, b, 27.5f, 0.85f, 0.42f, 8);

                Vector3 headCenter = new Vector3(b.x, 27.4f, b.z);
                Vector3 aimTarget = new Vector3(b.x * 0.35f, 0f, b.z * 0.18f);
                Quaternion headRot = Quaternion.LookRotation((aimTarget - headCenter).normalized, Vector3.up);

                // Moldura traseira do painel de refletores
                const float pw = 7.4f, ph = 3.4f, pd = 0.55f;
                AddOrientedBox(fv, fn, fuv, ft, headCenter - headRot * new Vector3(0f, 0f, pd * 0.6f), headRot, new Vector3(pw, ph, pd));

                // Painel luminoso frontal voltado para o gramado
                Vector3 frontOrigin = headCenter + headRot * new Vector3(0f, 0f, 0.06f);
                Vector3 right = headRot * Vector3.right * (pw * 0.46f);
                Vector3 up = headRot * Vector3.up * (ph * 0.43f);
                Vector3 forward = headRot * Vector3.forward;
                AddWallQuad(lv, ln, luv, lt,
                    frontOrigin - right - up,
                    frontOrigin + right - up,
                    frontOrigin - right + up,
                    frontOrigin + right + up,
                    forward, 1f, 1f);
            }

            frameMesh = FinalizeMesh("TorresEstrutura", fv, fn, fuv, ft, false);
            lampMesh = FinalizeMesh("TorresPaineis", lv, ln, luv, lt, false);
        }

        static void AddOrientedBox(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, Vector3 center, Quaternion rot, Vector3 size)
        {
            Vector3 hx = rot * new Vector3(size.x * 0.5f, 0f, 0f);
            Vector3 hy = rot * new Vector3(0f, size.y * 0.5f, 0f);
            Vector3 hz = rot * new Vector3(0f, 0f, size.z * 0.5f);

            AddWallQuad(v, n, uv, t, center - hx - hy + hz, center + hx - hy + hz, center - hx + hy + hz, center + hx + hy + hz, rot * Vector3.forward, 1f, 1f);
            AddWallQuad(v, n, uv, t, center + hx - hy - hz, center - hx - hy - hz, center + hx + hy - hz, center - hx + hy - hz, rot * Vector3.back, 1f, 1f);
            AddWallQuad(v, n, uv, t, center + hx - hy + hz, center + hx - hy - hz, center + hx + hy + hz, center + hx + hy - hz, rot * Vector3.right, 1f, 1f);
            AddWallQuad(v, n, uv, t, center - hx - hy - hz, center - hx - hy + hz, center - hx + hy - hz, center - hx + hy + hz, rot * Vector3.left, 1f, 1f);
            AddWallQuad(v, n, uv, t, center - hx + hy + hz, center + hx + hy + hz, center - hx + hy - hz, center + hx + hy - hz, rot * Vector3.up, 1f, 1f);
            AddWallQuad(v, n, uv, t, center - hx - hy - hz, center + hx - hy - hz, center - hx - hy + hz, center + hx - hy + hz, rot * Vector3.down, 1f, 1f);
        }

        // ------------------------------------------------------------------ Helpers geométricos

        static void AddTriOriented(List<Vector3> v, List<int> t, int a, int b, int c, Vector3 desiredNormal)
        {
            Vector3 cross = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            if (Vector3.Dot(cross, desiredNormal) >= 0f)
            {
                t.Add(a); t.Add(b); t.Add(c);
            }
            else
            {
                t.Add(a); t.Add(c); t.Add(b);
            }
        }

        static void AddQuadOriented(List<Vector3> v, List<int> t, int bl, int br, int tl, int tr, Vector3 desiredNormal)
        {
            AddTriOriented(v, t, bl, tl, br, desiredNormal);
            AddTriOriented(v, t, br, tl, tr, desiredNormal);
        }

        static Mesh FinalizeMesh(string meshName, List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris, bool recalcNormals)
        {
            var m = new Mesh { name = meshName };
            if (verts.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            if (recalcNormals) m.RecalculateNormals();
            else m.SetNormals(norms);
            m.RecalculateBounds();
            return m;
        }
    }
}
