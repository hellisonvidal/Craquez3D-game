using System.Collections.Generic;
using UnityEngine;

namespace Craquez
{
    /// <summary>Marca um collider como painel da rede.</summary>
    public class GoalNetPanel : MonoBehaviour
    {
        public GoalNet net;
    }

    /// <summary>
    /// Gol oficial (7,32 x 2,44 m) com traves cilíndricas, rede em malha deformável
    /// e volume interno que amortece a bola como uma rede real.
    /// O gol é construído no espaço local: +X aponta para FORA do campo (profundidade da rede).
    /// </summary>
    public class GoalNet : MonoBehaviour
    {
        static readonly List<GoalNet> all = new List<GoalNet>();

        // geometria da rede (local): teto até 1,0 m de profundidade, fundo inclinado até 2,0 m no chão
        const float RoofDepth = 1.0f;
        const float BottomDepth = Arena.NetDepth;
        const float H = Arena.GoalHeight + Arena.PostRadius;
        const float W = Arena.GoalHalfWidth + Arena.PostRadius;

        class Panel
        {
            public Mesh mesh;
            public Vector3[] rest;
            public Vector3[] offset;
            public Vector3[] vel;
            public Vector3[] work;
            public Vector3[] normals;
            public Vector3 outward; // normal para fora do gol (local)
            public bool dirty;
        }

        readonly List<Panel> panels = new List<Panel>();
        float sleepTimer;

        public static GoalNet Build(Transform parent, string name, Vector3 position, float yaw, Material postMat, Material netMat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            var g = go.AddComponent<GoalNet>();
            g.BuildFrame(postMat);
            g.BuildNet(netMat);
            all.Add(g);
            return g;
        }

        void OnDestroy() { all.Remove(this); }

        // -------------------------------------------------------------- estrutura (malha tubular detalhada)

        void BuildFrame(Material postMat)
        {
            float r = Arena.PostRadius;
            // traves e travessão em malha tubular de alta definição (28 segmentos) + juntas esféricas nos ângulos superiores (sem Z-fighting)
            Cyl("TraveEsq", new Vector3(0f, H * 0.5f, W), new Vector3(0f, 0f, 0f), H, r, postMat, true, 28);
            Cyl("TraveDir", new Vector3(0f, H * 0.5f, -W), new Vector3(0f, 0f, 0f), H, r, postMat, true, 28);
            Cyl("Travessao", new Vector3(0f, H, 0f), new Vector3(90f, 0f, 0f), W * 2f, r, postMat, true, 28);
            JointSphere("CantoSupEsq", new Vector3(0f, H, W), r * 1.015f, postMat);
            JointSphere("CantoSupDir", new Vector3(0f, H, -W), r * 1.015f, postMat);

            // suportes traseiros (finos, não colidem com a bola de forma relevante)
            float sr = 0.025f;
            float supportY = H - r * 0.25f;
            Cyl("SuporteTetoE", new Vector3(RoofDepth * 0.5f, supportY, W), new Vector3(0f, 0f, 90f), RoofDepth, sr, postMat, false, 16);
            Cyl("SuporteTetoD", new Vector3(RoofDepth * 0.5f, supportY, -W), new Vector3(0f, 0f, 90f), RoofDepth, sr, postMat, false, 16);
            JointSphere("JuntaTetoE", new Vector3(RoofDepth, supportY, W), sr * 1.08f, postMat);
            JointSphere("JuntaTetoD", new Vector3(RoofDepth, supportY, -W), sr * 1.08f, postMat);

            float dx = BottomDepth - RoofDepth;
            float len = Mathf.Sqrt(dx * dx + supportY * supportY);
            float ang = Mathf.Atan2(dx, supportY) * Mathf.Rad2Deg;
            Cyl("SuporteFundoE", new Vector3(RoofDepth + dx * 0.5f, supportY * 0.5f, W), new Vector3(0f, 0f, ang), len, sr, postMat, false, 16);
            Cyl("SuporteFundoD", new Vector3(RoofDepth + dx * 0.5f, supportY * 0.5f, -W), new Vector3(0f, 0f, ang), len, sr, postMat, false, 16);
            Cyl("BaseFundo", new Vector3(BottomDepth, sr, 0f), new Vector3(90f, 0f, 0f), W * 2f, sr, postMat, false, 14);
            Cyl("BaseE", new Vector3(BottomDepth * 0.5f, sr, W), new Vector3(0f, 0f, 90f), BottomDepth, sr, postMat, false, 14);
            Cyl("BaseD", new Vector3(BottomDepth * 0.5f, sr, -W), new Vector3(0f, 0f, 90f), BottomDepth, sr, postMat, false, 14);
        }

        void Cyl(string n, Vector3 localPos, Vector3 euler, float length, float radius, Material mat, bool collide, int radialSegs)
        {
            var c = new GameObject(n);
            c.transform.SetParent(transform, false);
            c.transform.localPosition = localPos;
            c.transform.localRotation = Quaternion.Euler(euler);
            c.AddComponent<MeshFilter>().sharedMesh = BuildTubeMesh(n, radius, length, radialSegs, collide ? 4 : 1);
            var mr = c.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;
            if (!collide) return;

            var cap = c.AddComponent<CapsuleCollider>();
            cap.radius = radius;
            cap.height = length + radius * 2f;
            cap.direction = 1;
            Compat.SetPhysicsMaterial(cap, "Trave", 0.2f, 0.2f, 0.75f, false);
        }

        void JointSphere(string n, Vector3 localPos, float radius, Material mat)
        {
            var s = new GameObject(n);
            s.transform.SetParent(transform, false);
            s.transform.localPosition = localPos;
            s.AddComponent<MeshFilter>().sharedMesh = BuildSphereMesh(n, radius, 20, 12);
            var mr = s.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;
        }

        static Mesh BuildTubeMesh(string meshName, float radius, float length, int radialSegs, int heightSegs)
        {
            int cols = radialSegs + 1;
            int rows = heightSegs + 1;
            var verts = new Vector3[cols * rows];
            var norms = new Vector3[verts.Length];
            var uvs = new Vector2[verts.Length];
            float halfL = length * 0.5f;
            for (int y = 0; y <= heightSegs; y++)
            {
                float ty = (float)y / heightSegs;
                float py = Mathf.Lerp(-halfL, halfL, ty);
                for (int i = 0; i <= radialSegs; i++)
                {
                    float u = (float)i / radialSegs;
                    float ang = u * Mathf.PI * 2f;
                    float nx = Mathf.Cos(ang);
                    float nz = Mathf.Sin(ang);
                    int idx = y * cols + i;
                    verts[idx] = new Vector3(nx * radius, py, nz * radius);
                    norms[idx] = new Vector3(nx, 0f, nz);
                    uvs[idx] = new Vector2(u, ty * length);
                }
            }
            var tris = new int[radialSegs * heightSegs * 6];
            int ti = 0;
            for (int y = 0; y < heightSegs; y++)
            {
                for (int i = 0; i < radialSegs; i++)
                {
                    int k = y * cols + i;
                    int kNext = k + 1;
                    int kUp = k + cols;
                    int kUpNext = kUp + 1;
                    // Em coordenadas canhotas do Unity, (k, kUp, kNext) gera normal apontando para fora (+nx, 0, +nz)
                    tris[ti++] = k; tris[ti++] = kUp; tris[ti++] = kNext;
                    tris[ti++] = kNext; tris[ti++] = kUp; tris[ti++] = kUpNext;
                }
            }
            var m = new Mesh { name = meshName };
            m.vertices = verts;
            m.normals = norms;
            m.uv = uvs;
            m.triangles = tris;
            m.RecalculateBounds();
            return m;
        }

        static Mesh BuildSphereMesh(string meshName, float radius, int lonSegs, int latSegs)
        {
            int cols = lonSegs + 1;
            int rows = latSegs + 1;
            var verts = new Vector3[cols * rows];
            var norms = new Vector3[verts.Length];
            var uvs = new Vector2[verts.Length];
            for (int lat = 0; lat <= latSegs; lat++)
            {
                float v = (float)lat / latSegs;
                float phi = v * Mathf.PI;
                float sinPhi = Mathf.Sin(phi);
                float cosPhi = Mathf.Cos(phi);
                for (int lon = 0; lon <= lonSegs; lon++)
                {
                    float u = (float)lon / lonSegs;
                    float theta = u * Mathf.PI * 2f;
                    Vector3 n = new Vector3(sinPhi * Mathf.Cos(theta), cosPhi, sinPhi * Mathf.Sin(theta));
                    int idx = lat * cols + lon;
                    verts[idx] = n * radius;
                    norms[idx] = n;
                    uvs[idx] = new Vector2(u, 1f - v);
                }
            }
            var tris = new List<int>(lonSegs * latSegs * 6);
            for (int lat = 0; lat < latSegs; lat++)
            {
                for (int lon = 0; lon < lonSegs; lon++)
                {
                    int k = lat * cols + lon;
                    int kNext = k + 1;
                    int kDown = k + cols;
                    int kDownNext = kDown + 1;
                    tris.Add(k); tris.Add(kNext); tris.Add(kDown);
                    tris.Add(kNext); tris.Add(kDownNext); tris.Add(kDown);
                }
            }
            var m = new Mesh { name = meshName };
            m.vertices = verts;
            m.normals = norms;
            m.uv = uvs;
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        // -------------------------------------------------------------- rede (malha detalhada sem sombreamento preto no topo)

        void BuildNet(Material netMat)
        {
            // Ancora o teto da rede levemente abaixo da crista do travessão para não cruzar o cilindro metálico nem gerar Z-fighting
            float netTopY = H - Arena.PostRadius * 0.32f;
            float netSideZ = W - Arena.PostRadius * 0.18f;

            // teto (24 x 10 células) com normal estritamente para cima (+Y)
            AddPanel("RedeTeto",
                new Vector3(Arena.PostRadius * 0.35f, netTopY, -netSideZ),
                new Vector3(Arena.PostRadius * 0.35f, netTopY, netSideZ),
                new Vector3(RoofDepth, netTopY, -netSideZ),
                new Vector3(RoofDepth, netTopY, netSideZ),
                24, 10, Vector3.up, netMat);

            // fundo inclinado (24 x 16 células) com normal apontando para fora e para cima
            Vector3 outBack = new Vector3(netTopY, BottomDepth - RoofDepth, 0f).normalized;
            AddPanel("RedeFundo",
                new Vector3(RoofDepth, netTopY, -netSideZ),
                new Vector3(RoofDepth, netTopY, netSideZ),
                new Vector3(BottomDepth, 0f, -netSideZ),
                new Vector3(BottomDepth, 0f, netSideZ),
                24, 16, outBack, netMat);

            // laterais (14 x 16 células: frente-alto, fundo-alto, frente-chão, fundo-chão)
            for (int s = -1; s <= 1; s += 2)
            {
                float z = s * netSideZ;
                AddSidePanel(s > 0 ? "RedeLateralE" : "RedeLateralD", z, netTopY, new Vector3(0f, 0f, s), netMat);
            }

            // colliders levemente por fora da malha visual (a bola afunda um pouco antes de parar)
            AddBoxCollider("ColTeto", new Vector3(RoofDepth * 0.5f + 0.1f, H + 0.12f, 0f), new Vector3(RoofDepth + 0.2f, 0.06f, W * 2f + 0.3f), Quaternion.identity);
            float dx = BottomDepth - RoofDepth;
            float len = Mathf.Sqrt(dx * dx + H * H);
            float ang = Mathf.Atan2(dx, H) * Mathf.Rad2Deg;
            AddBoxCollider("ColFundo", new Vector3(RoofDepth + dx * 0.5f + 0.15f, H * 0.5f, 0f), new Vector3(0.06f, len + 0.2f, W * 2f + 0.3f), Quaternion.Euler(0f, 0f, ang));
            AddBoxCollider("ColLatE", new Vector3(BottomDepth * 0.5f + 0.05f, H * 0.5f, W + 0.15f), new Vector3(BottomDepth + 0.1f, H + 0.1f, 0.06f), Quaternion.identity);
            AddBoxCollider("ColLatD", new Vector3(BottomDepth * 0.5f + 0.05f, H * 0.5f, -W - 0.15f), new Vector3(BottomDepth + 0.1f, H + 0.1f, 0.06f), Quaternion.identity);
        }

        void AddBoxCollider(string n, Vector3 pos, Vector3 size, Quaternion rot)
        {
            var go = new GameObject(n);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            var b = go.AddComponent<BoxCollider>();
            b.size = size;
            Compat.SetPhysicsMaterial(b, "Rede", 1f, 1f, 0.05f, false);
            go.AddComponent<GoalNetPanel>().net = this;
        }

        void AddPanel(string n, Vector3 a, Vector3 b, Vector3 c, Vector3 d, int nu, int nv, Vector3 outward, Material mat)
        {
            // a-b: borda "u" de cima/frente; c-d: borda oposta
            var verts = new Vector3[(nu + 1) * (nv + 1)];
            var uvs = new Vector2[verts.Length];
            for (int j = 0; j <= nv; j++)
                for (int i = 0; i <= nu; i++)
                {
                    float u = (float)i / nu, v = (float)j / nv;
                    Vector3 p = Vector3.Lerp(Vector3.Lerp(a, b, u), Vector3.Lerp(c, d, u), v);
                    verts[j * (nu + 1) + i] = p;
                }
            FinishPanel(n, verts, uvs, nu, nv, outward, mat);
        }

        void AddSidePanel(string n, float z, float topY, Vector3 outward, Material mat)
        {
            int nu = 14, nv = 16;
            var verts = new Vector3[(nu + 1) * (nv + 1)];
            var uvs = new Vector2[verts.Length];
            float xFront = Arena.PostRadius * 0.35f;
            for (int j = 0; j <= nv; j++)
                for (int i = 0; i <= nu; i++)
                {
                    float u = (float)i / nu, v = (float)j / nv;
                    float y = Mathf.Lerp(topY, 0f, v);
                    // profundidade máxima nesta altura (teto até 1 m, fundo inclinado até 2 m no chão)
                    float maxD = RoofDepth + (BottomDepth - RoofDepth) * (1f - y / Mathf.Max(0.01f, topY));
                    verts[j * (nu + 1) + i] = new Vector3(Mathf.Lerp(xFront, maxD, u), y, z);
                }
            FinishPanel(n, verts, uvs, nu, nv, outward, mat);
        }

        static void AddOrientedTri(List<int> tris, Vector3[] verts, int i0, int i1, int i2, Vector3 outward)
        {
            Vector3 triN = Vector3.Cross(verts[i1] - verts[i0], verts[i2] - verts[i0]);
            if (Vector3.Dot(triN, outward) >= 0f)
            {
                tris.Add(i0); tris.Add(i1); tris.Add(i2);
            }
            else
            {
                tris.Add(i0); tris.Add(i2); tris.Add(i1);
            }
        }

        void FinishPanel(string n, Vector3[] verts, Vector2[] uvs, int nu, int nv, Vector3 outward, Material mat)
        {
            Vector3 outDir = outward.sqrMagnitude > 0.0001f ? outward.normalized : Vector3.up;
            // UV em metros (a textura tem 8 células por repetição => malha de ~12 cm)
            Vector3 axisA = Mathf.Abs(outDir.z) > 0.5f ? Vector3.right : Vector3.forward;
            Vector3 axisB = Vector3.Cross(outDir, axisA).normalized;
            for (int i = 0; i < verts.Length; i++)
                uvs[i] = new Vector2(Vector3.Dot(verts[i], axisA), Vector3.Dot(verts[i], axisB));

            var tris = new List<int>(nu * nv * 6);
            for (int j = 0; j < nv; j++)
                for (int i = 0; i < nu; i++)
                {
                    int k = j * (nu + 1) + i;
                    AddOrientedTri(tris, verts, k, k + nu + 1, k + 1, outDir);
                    AddOrientedTri(tris, verts, k + 1, k + nu + 1, k + nu + 2, outDir);
                }

            // Normais voltadas para fora com leve inclinação celeste (+Y) para iluminação limpa e uniforme nos fios translúcidos de nylon
            Vector3 litNormal = Vector3.Slerp(outDir, Vector3.up, 0.42f).normalized;
            var norms = new Vector3[verts.Length];
            for (int i = 0; i < norms.Length; i++) norms[i] = litNormal;

            var m = new Mesh { name = n };
            m.MarkDynamic();
            m.vertices = verts;
            m.normals = norms;
            m.uv = uvs;
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            var go = new GameObject(n);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            // Fios de nylon finos não projetam nem acumulam manchas pretas de shadow map no teto do gol (as traves metálicas projetam sombras reais)
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            var p = new Panel
            {
                mesh = m, rest = (Vector3[])verts.Clone(), offset = new Vector3[verts.Length],
                vel = new Vector3[verts.Length], work = new Vector3[verts.Length], normals = norms, outward = outDir
            };
            panels.Add(p);
        }

        /// <summary>Estufa a rede no ponto de impacto (efeito visual).</summary>
        public void Bulge(Vector3 worldPoint, Vector3 worldVelocity)
        {
            Vector3 lp = transform.InverseTransformPoint(worldPoint);
            Vector3 lv = transform.InverseTransformDirection(worldVelocity);
            float strength = Mathf.Clamp(lv.magnitude * 0.06f, 0.05f, 1.4f);
            foreach (var p in panels)
            {
                for (int i = 0; i < p.rest.Length; i++)
                {
                    float d = Vector3.Distance(p.rest[i] + p.offset[i], lp);
                    if (d > 1.1f) continue;
                    float f = 1f - d / 1.1f;
                    f = f * f * (3f - 2f * f);
                    // empurra para fora do gol (na direção do movimento da bola)
                    Vector3 push = p.outward * Mathf.Max(0.2f, Vector3.Dot(lv.normalized, p.outward));
                    p.vel[i] += push * strength * f * 9f;
                }
                p.dirty = true;
            }
            sleepTimer = 3f;
        }

        void Update()
        {
            if (sleepTimer <= 0f) return;
            float dt = Mathf.Min(Time.deltaTime, 0.033f);
            sleepTimer -= dt;
            const float k = 60f, damp = 7f;
            foreach (var p in panels)
            {
                if (!p.dirty) continue;
                for (int i = 0; i < p.rest.Length; i++)
                {
                    Vector3 acc = -k * p.offset[i] - damp * p.vel[i];
                    p.vel[i] += acc * dt;
                    p.offset[i] += p.vel[i] * dt;
                    // limita a deformação máxima
                    if (p.offset[i].sqrMagnitude > 0.36f) p.offset[i] = p.offset[i].normalized * 0.6f;
                    p.work[i] = p.rest[i] + p.offset[i];
                }
                p.mesh.vertices = p.work;
                p.mesh.normals = p.normals;
                p.mesh.RecalculateBounds();
                if (sleepTimer <= 0f) p.dirty = false;
            }
        }

        // -------------------------------------------------------------- física

        /// <summary>Retorna true se a posição (mundo) está dentro do volume interno do gol (atrás da linha).</summary>
        public bool InsideVolume(Vector3 world, out Vector3 local)
        {
            local = transform.InverseTransformPoint(world);
            if (local.x < Arena.BallRadius * 0.5f) return false;
            if (Mathf.Abs(local.z) > Arena.GoalHalfWidth + 0.2f) return false;
            if (local.y > Arena.GoalHeight + 0.2f) return false;
            float maxD = RoofDepth + (BottomDepth - RoofDepth) * (1f - Mathf.Clamp01(local.y / H));
            return local.x < maxD + 0.25f;
        }

        public static void ConstrainAll(BallPhysics ball, float dt)
        {
            for (int i = 0; i < all.Count; i++) all[i].Constrain(ball, dt);
        }

        void Constrain(BallPhysics ball, float dt)
        {
            Vector3 local;
            if (!InsideVolume(ball.Body.position, out local)) return;
            // dentro da rede o ar e o contato com a malha dissipam energia rapidamente
            Vector3 v = Compat.GetVelocity(ball.Body);
            Vector3 lv = transform.InverseTransformDirection(v);
            float depth01 = Mathf.Clamp01(local.x / RoofDepth);
            float k = Mathf.Lerp(1.5f, 6f, depth01);
            lv.x *= Mathf.Exp(-k * dt);
            lv.z *= Mathf.Exp(-k * 0.6f * dt);
            if (lv.y > 0f) lv.y *= Mathf.Exp(-k * dt);
            Compat.SetVelocity(ball.Body, transform.TransformDirection(lv));
        }
    }
}
