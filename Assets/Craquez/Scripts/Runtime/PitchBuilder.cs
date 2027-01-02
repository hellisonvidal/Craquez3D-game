using System.Collections.Generic;
using UnityEngine;

namespace Craquez
{
    /// <summary>
    /// Constrói o gramado em escala real (105 x 68 m) com faixas de corte, todas as marcações oficiais,
    /// o collider do chão e o "alambrado" invisível que segura a bola dentro do complexo.
    /// </summary>
    public static class PitchBuilder
    {
        public const float LineWidth = 0.12f;
        const float LineOffsetY = 0.0046f;

        /// <summary>
        /// Altura detalhada da superfície do gramado:
        /// - dentro das quatro linhas mantém micro-ondulação milimétrica (±1,8 mm) compatível com física, chuteiras e poças;
        /// - fora das linhas aplica caimento suave de drenagem rumo às canaletas das arquibancadas.
        /// </summary>
        public static float SampleHeight(float x, float z)
        {
            float ax = Mathf.Abs(x);
            float az = Mathf.Abs(z);
            float micro = 0.0016f * Mathf.Sin(x * 0.19f + z * 0.13f) + 0.0010f * Mathf.Cos(x * 0.37f - z * 0.29f);

            float overX = Mathf.Max(0f, ax - (Arena.HalfLength + 1.2f)) / 14.3f;
            float overZ = Mathf.Max(0f, az - (Arena.HalfWidth + 1.2f)) / 14.8f;
            float apron = Mathf.Clamp01(Mathf.Max(overX, overZ));
            float runoff = -0.042f * apron * apron;
            return micro * (1f - apron * 0.6f) + runoff;
        }

        /// <summary>Normal suave da malha detalhada do gramado (diferenças finitas + micro-textura).</summary>
        public static Vector3 SampleNormal(float x, float z)
        {
            const float e = 0.35f;
            float hL = SampleHeight(x - e, z);
            float hR = SampleHeight(x + e, z);
            float hD = SampleHeight(x, z - e);
            float hU = SampleHeight(x, z + e);
            return new Vector3(hL - hR, 2f * e, hD - hU).normalized;
        }

        public static GameObject Build(Transform parent, Material grassLight, Material grassDark, Material lines, out Renderer[] grassRenderers)
        {
            var root = new GameObject("Campo");
            root.transform.SetParent(parent, false);

            // ---------- gramado em malha detalhada com faixas de corte (24 faixas x 4 cols x 64 linhas = 12.288 triângulos)
            const float sizeX = 136f, sizeZ = 100f;
            const int bands = 24;                       // 105 m / 18 faixas ≈ 5,83 m, estendido além das linhas
            const int segXPerBand = 4;
            const int segZ = 64;
            float bandW = Arena.Length / 18f;

            var verts = new List<Vector3>(bands * (segXPerBand + 1) * (segZ + 1));
            var uvs = new List<Vector2>(bands * (segXPerBand + 1) * (segZ + 1));
            var normals = new List<Vector3>(bands * (segXPerBand + 1) * (segZ + 1));
            var tris0 = new List<int>(bands * segXPerBand * segZ * 3);
            var tris1 = new List<int>(bands * segXPerBand * segZ * 3);
            float x0 = -bands * 0.5f * bandW;

            for (int b = 0; b < bands; b++)
            {
                float xa = Mathf.Max(-sizeX * 0.5f, x0 + b * bandW);
                float xb = Mathf.Min(sizeX * 0.5f, x0 + (b + 1) * bandW);
                if (b == 0) xa = -sizeX * 0.5f;
                if (b == bands - 1) xb = sizeX * 0.5f;
                if (xb <= xa) continue;

                int start = verts.Count;
                int stride = segXPerBand + 1;
                for (int j = 0; j <= segZ; j++)
                {
                    float z = -sizeZ * 0.5f + sizeZ * j / segZ;
                    for (int ix = 0; ix <= segXPerBand; ix++)
                    {
                        float x = Mathf.Lerp(xa, xb, (float)ix / segXPerBand);
                        float y = SampleHeight(x, z);
                        verts.Add(new Vector3(x, y, z));
                        uvs.Add(new Vector2(x / 3.6f, z / 3.6f));
                        normals.Add(SampleNormal(x, z));
                    }
                }

                var t = (b % 2 == 0) ? tris0 : tris1;
                for (int j = 0; j < segZ; j++)
                {
                    int row0 = start + j * stride;
                    int row1 = row0 + stride;
                    for (int ix = 0; ix < segXPerBand; ix++)
                    {
                        int i0 = row0 + ix;
                        int i1 = i0 + 1;
                        int i2 = row1 + ix;
                        int i3 = i2 + 1;
                        t.Add(i0); t.Add(i2); t.Add(i1);
                        t.Add(i1); t.Add(i2); t.Add(i3);
                    }
                }
            }

            var mesh = new Mesh { name = "GramadoDetalhado" };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(tris0, 0);
            mesh.SetTriangles(tris1, 1);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();

            var grass = new GameObject("Gramado");
            grass.transform.SetParent(root.transform, false);
            grass.AddComponent<MeshFilter>().sharedMesh = mesh;
            var gr = grass.AddComponent<MeshRenderer>();
            gr.sharedMaterials = new[] { grassLight, grassDark };
            gr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            gr.receiveShadows = true;
            grassRenderers = new Renderer[] { gr };

            // ---------- marcações de alta definição acompanhando a malha detalhada
            var lineGo = new GameObject("Marcacoes");
            lineGo.transform.SetParent(root.transform, false);
            lineGo.AddComponent<MeshFilter>().sharedMesh = BuildLines();
            var lr = lineGo.AddComponent<MeshRenderer>();
            lr.sharedMaterial = lines;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = true;

            // ---------- chão físico
            var ground = new GameObject("ChaoFisico");
            ground.transform.SetParent(root.transform, false);
            var box = ground.AddComponent<BoxCollider>();
            box.size = new Vector3(300f, 2f, 300f);
            box.center = new Vector3(0f, -1f, 0f);
            // o contato bola–gramado (quique, atrito, rolamento) é resolvido em BallPhysics; aqui só sustenta
            Compat.SetPhysicsMaterial(box, "Gramado", 0f, 0f, 0f, 2);

            // ---------- alambrado invisível (36 m de altura + teto invisível: impede 100% que a bola saia do complexo)
            AddWall(root.transform, new Vector3(Arena.FenceX + 0.5f, 18f, 0f), new Vector3(1.5f, 36f, Arena.FenceZ * 2f + 3f));
            AddWall(root.transform, new Vector3(-Arena.FenceX - 0.5f, 18f, 0f), new Vector3(1.5f, 36f, Arena.FenceZ * 2f + 3f));
            AddWall(root.transform, new Vector3(0f, 18f, Arena.FenceZ + 0.5f), new Vector3(Arena.FenceX * 2f + 3f, 36f, 1.5f));
            AddWall(root.transform, new Vector3(0f, 18f, -Arena.FenceZ - 0.5f), new Vector3(Arena.FenceX * 2f + 3f, 36f, 1.5f));
            AddWall(root.transform, new Vector3(0f, 36.5f, 0f), new Vector3(Arena.FenceX * 2f + 3f, 1.5f, Arena.FenceZ * 2f + 3f));
            return root;
        }

        static void AddWall(Transform parent, Vector3 center, Vector3 size)
        {
            var go = new GameObject("Alambrado");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            var c = go.AddComponent<BoxCollider>();
            c.size = size;
            Compat.SetPhysicsMaterial(c, "Alambrado", 0.5f, 0.5f, 0.25f, false);
        }

        // ------------------------------------------------------------------ linhas (alta definição)

        static float LineSurfaceY(float x, float z)
        {
            return SampleHeight(x, z) + LineOffsetY;
        }

        static Mesh BuildLines()
        {
            var v = new List<Vector3>(2048);
            var t = new List<int>(4096);
            float L = Arena.HalfLength, W = Arena.HalfWidth, h = LineWidth * 0.5f;

            // linhas laterais e de fundo (a largura da linha fica dentro do campo)
            Rect(v, t, -L, -W, L, -W + LineWidth);
            Rect(v, t, -L, W - LineWidth, L, W);
            Rect(v, t, -L, -W, -L + LineWidth, W);
            Rect(v, t, L - LineWidth, -W, L, W);
            // linha do meio
            Rect(v, t, -h, -W, h, W);
            // círculo central e marca (passo angular fino de 1,5°)
            Arc(v, t, Vector2.zero, 9.15f, 0f, 360f);
            Disc(v, t, Vector2.zero, 0.15f);

            for (int s = -1; s <= 1; s += 2)
            {
                float gx = s * L;
                // grande área: 16,5 m de profundidade, 40,32 m de largura
                Box(v, t, gx, s, 16.5f, 20.16f);
                // pequena área: 5,5 m x 18,32 m
                Box(v, t, gx, s, 5.5f, 9.16f);
                // marca do pênalti (11 m)
                Vector2 spot = new Vector2(gx - s * 11f, 0f);
                Disc(v, t, spot, 0.12f);
                // meia-lua: arco de 9,15 m fora da grande área
                float ang = Mathf.Acos(5.5f / 9.15f) * Mathf.Rad2Deg;
                float baseAng = s > 0 ? 180f : 0f;
                Arc(v, t, spot, 9.15f, baseAng - ang, baseAng + ang);
                // escanteios (raio 1 m)
                Arc(v, t, new Vector2(gx, W), 1f, s > 0 ? 180f : 270f, s > 0 ? 270f : 360f);
                Arc(v, t, new Vector2(gx, -W), 1f, s > 0 ? 90f : 0f, s > 0 ? 180f : 90f);
            }

            var m = new Mesh { name = "MarcacoesDetalhadas" };
            m.SetVertices(v);
            var n = new List<Vector3>(v.Count);
            var uv = new List<Vector2>(v.Count);
            for (int i = 0; i < v.Count; i++)
            {
                n.Add(SampleNormal(v[i].x, v[i].z));
                uv.Add(new Vector2(v[i].x * 0.25f, v[i].z * 0.25f));
            }
            m.SetNormals(n);
            m.SetUVs(0, uv);
            m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }

        static void Box(List<Vector3> v, List<int> t, float gx, int s, float depth, float halfW)
        {
            float inner = gx - s * depth;
            float xa = Mathf.Min(gx, inner), xb = Mathf.Max(gx, inner);
            Rect(v, t, xa, halfW - LineWidth, xb, halfW);
            Rect(v, t, xa, -halfW, xb, -halfW + LineWidth);
            float lx = inner - (s > 0 ? 0f : LineWidth);
            Rect(v, t, lx, -halfW, lx + LineWidth, halfW);
        }

        static void Rect(List<Vector3> v, List<int> t, float x0, float z0, float x1, float z1)
        {
            float dx = Mathf.Abs(x1 - x0);
            float dz = Mathf.Abs(z1 - z0);
            int segX = Mathf.Max(1, Mathf.CeilToInt(dx / 2.2f));
            int segZ = Mathf.Max(1, Mathf.CeilToInt(dz / 2.2f));
            int start = v.Count;
            int stride = segX + 1;
            for (int iz = 0; iz <= segZ; iz++)
            {
                float z = Mathf.Lerp(z0, z1, (float)iz / segZ);
                for (int ix = 0; ix <= segX; ix++)
                {
                    float x = Mathf.Lerp(x0, x1, (float)ix / segX);
                    v.Add(new Vector3(x, LineSurfaceY(x, z), z));
                }
            }
            for (int iz = 0; iz < segZ; iz++)
            {
                int r0 = start + iz * stride;
                int r1 = r0 + stride;
                for (int ix = 0; ix < segX; ix++)
                {
                    AddQuadUp(v, t, r0 + ix, r0 + ix + 1, r1 + ix, r1 + ix + 1);
                }
            }
        }

        static void Arc(List<Vector3> v, List<int> t, Vector2 c, float r, float a0, float a1)
        {
            int seg = Mathf.Max(16, Mathf.CeilToInt(Mathf.Abs(a1 - a0) / 1.5f));
            float ri = r - LineWidth * 0.5f, ro = r + LineWidth * 0.5f;
            int start = v.Count;
            for (int i = 0; i <= seg; i++)
            {
                float a = Mathf.Lerp(a0, a1, (float)i / seg) * Mathf.Deg2Rad;
                Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                float xi = c.x + d.x * ri, zi = c.y + d.y * ri;
                float xo = c.x + d.x * ro, zo = c.y + d.y * ro;
                v.Add(new Vector3(xi, LineSurfaceY(xi, zi), zi));
                v.Add(new Vector3(xo, LineSurfaceY(xo, zo), zo));
            }
            for (int i = 0; i < seg; i++)
            {
                int k = start + i * 2;
                // ordem que gera normal para cima independentemente do sentido
                AddQuadUp(v, t, k, k + 1, k + 2, k + 3);
            }
        }

        static void Disc(List<Vector3> v, List<int> t, Vector2 c, float r)
        {
            const int seg = 32;
            int ci = v.Count;
            v.Add(new Vector3(c.x, LineSurfaceY(c.x, c.y), c.y));
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                float px = c.x + Mathf.Cos(a) * r;
                float pz = c.y + Mathf.Sin(a) * r;
                v.Add(new Vector3(px, LineSurfaceY(px, pz), pz));
            }
            for (int i = 0; i < seg; i++) AddTriUp(v, t, ci, ci + 1 + i, ci + 2 + i);
        }

        static void AddTriUp(List<Vector3> v, List<int> t, int a, int b, int c)
        {
            Vector3 n = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            if (n.y >= 0f) { t.Add(a); t.Add(b); t.Add(c); }
            else { t.Add(a); t.Add(c); t.Add(b); }
        }

        static void AddQuadUp(List<Vector3> v, List<int> t, int a, int b, int c, int d)
        {
            AddTriUp(v, t, a, c, b);
            AddTriUp(v, t, b, c, d);
        }
    }
}
