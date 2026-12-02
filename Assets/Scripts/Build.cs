using UnityEngine;

// Runtime mesh/material helpers (stand-ins for the Three.js geometries/materials).
public static class Build
{
    static Material litBase, unlitBase, unlitTransparentBase;

    // Base materials live in Resources so their URP shader variants are included in builds.
    static Material Load(ref Material cache, string name)
    {
        if (cache == null) cache = Resources.Load<Material>("OrbitMaterials/" + name);
        return cache;
    }

    public static Material Lit(Color color, float roughness = 0.5f, float metalness = 0f)
    {
        var m = new Material(Load(ref litBase, "Lit")) { color = color };
        m.SetFloat("_Smoothness", 1f - roughness);
        m.SetFloat("_Metallic", metalness);
        return m;
    }

    public static Material Unlit(Color color) => new Material(Load(ref unlitBase, "Unlit")) { color = color };

    public static Material UnlitTransparent(Color color) =>
        new Material(Load(ref unlitTransparentBase, "UnlitTransparent")) { color = color };

    public static GameObject Prim(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Material mat, string name = null)
    {
        var go = GameObject.CreatePrimitive(type);
        Object.Destroy(go.GetComponent<Collider>()); // gameplay uses cylinder maths, not physics
        if (name != null) go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }

    // Instance of Assets/Resources/Prefabs/<prefab>.prefab (looks only; gameplay sizes are in GameTuning).
    public static Transform Spawn(string prefab, Transform parent)
    {
        var p = Resources.Load<GameObject>("Prefabs/" + prefab);
        if (p == null) throw new MissingReferenceException($"[OrbitBreaker] 프리팹이 없습니다: Assets/Resources/Prefabs/{prefab}.prefab");
        var go = Object.Instantiate(p, parent, false);
        go.name = p.name;
        return go.transform;
    }

    // Child the code animates; a renamed/removed child is a clear error instead of a silent null.
    public static Transform Child(Transform root, string path)
    {
        var c = root.Find(path);
        if (c == null) throw new MissingReferenceException($"[OrbitBreaker] 프리팹 '{root.name}'에 코드가 쓰는 자식 '{path}'이(가) 없습니다. 이름을 되돌려 주세요.");
        return c;
    }

    // Per-instance copy of a child's material (code changes its colour; the prefab's material asset stays untouched).
    public static Material OwnMaterial(Transform root, string path) => Child(root, path).GetComponent<Renderer>().material;

    public static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }

    // Open-ended cylinder side, centred at origin, UV u around / v up.
    public static Mesh CylinderSide(float radius, float height, int segments)
    {
        var verts = new Vector3[(segments + 1) * 2];
        var normals = new Vector3[verts.Length];
        var uvs = new Vector2[verts.Length];
        var tris = new int[segments * 6];
        for (int i = 0; i <= segments; i++)
        {
            float u = (float)i / segments;
            float t = u * Mathf.PI * 2f;
            Vector3 n = CylMath.Outward(t);
            verts[i * 2] = n * radius + Vector3.down * height * 0.5f;
            verts[i * 2 + 1] = n * radius + Vector3.up * height * 0.5f;
            normals[i * 2] = normals[i * 2 + 1] = n;
            uvs[i * 2] = new Vector2(u, 0f);
            uvs[i * 2 + 1] = new Vector2(u, 1f);
        }
        for (int i = 0; i < segments; i++)
        {
            int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
            // +theta runs clockwise seen from above; this winding faces outward.
            tris[i * 6] = a; tris[i * 6 + 1] = b; tris[i * 6 + 2] = c;
            tris[i * 6 + 3] = c; tris[i * 6 + 4] = b; tris[i * 6 + 5] = d;
        }
        var mesh = new Mesh { name = "CylinderSide", vertices = verts, normals = normals, uv = uvs, triangles = tris };
        mesh.RecalculateBounds();
        return mesh;
    }

    // Torus lying in the local XZ plane.
    public static Mesh Torus(float radius, float tube, int radialSeg, int tubularSeg)
    {
        var verts = new Vector3[(radialSeg + 1) * (tubularSeg + 1)];
        var normals = new Vector3[verts.Length];
        var tris = new int[radialSeg * tubularSeg * 6];
        int k = 0;
        for (int j = 0; j <= tubularSeg; j++)
        {
            float u = (float)j / tubularSeg * Mathf.PI * 2f;
            var ring = new Vector3(Mathf.Cos(u), 0f, Mathf.Sin(u));
            for (int i = 0; i <= radialSeg; i++)
            {
                float v = (float)i / radialSeg * Mathf.PI * 2f;
                Vector3 n = ring * Mathf.Cos(v) + Vector3.up * Mathf.Sin(v);
                verts[k] = ring * radius + n * tube;
                normals[k++] = n;
            }
        }
        k = 0;
        for (int j = 0; j < tubularSeg; j++)
            for (int i = 0; i < radialSeg; i++)
            {
                int a = j * (radialSeg + 1) + i, b = a + radialSeg + 1;
                tris[k++] = a; tris[k++] = a + 1; tris[k++] = b;
                tris[k++] = b; tris[k++] = a + 1; tris[k++] = b + 1;
            }
        var mesh = new Mesh { name = "Torus", vertices = verts, normals = normals, triangles = tris };
        mesh.RecalculateBounds();
        return mesh;
    }

    // Port of createCylinderTexture(): dark metal panels, rings and rivets.
    public static Texture2D CylinderTexture()
    {
        const int W = 1024, H = 512;
        var px = new Color[W * H];
        Color bg = GameConstants.Hex(0x0c1526);
        for (int i = 0; i < px.Length; i++) px[i] = bg;

        void Fill(float x, float y, float w, float h, Color c)
        {
            int x0 = Mathf.Max(0, Mathf.RoundToInt(x)), x1 = Mathf.Min(W, Mathf.RoundToInt(x + w));
            int y0 = Mathf.Max(0, Mathf.RoundToInt(y)), y1 = Mathf.Min(H, Mathf.RoundToInt(y + h));
            for (int yy = y0; yy < y1; yy++)
                for (int xx = x0; xx < x1; xx++)
                {
                    int idx = (H - 1 - yy) * W + xx; // canvas y is top-down
                    px[idx] = Color.Lerp(px[idx], c, c.a);
                }
        }

        for (int i = 0; i < 32; i++)
        {
            float x = i / 32f * W;
            Fill(x, 0, W / 32f, H, i % 2 == 0 ? GameConstants.Hex(0x1e293b, 0.35f) : GameConstants.Hex(0x0f172a, 0.35f));
            Fill(x - 0.75f, 0, 1.5f, H, GameConstants.Hex(0x38bdf8, 0.16f));
        }
        for (int j = 0; j < 16; j++)
        {
            float y = j / 16f * H;
            bool major = j % 4 == 0;
            float lw = major ? 2.5f : 1f;
            Fill(0, y - lw / 2f, W, lw, major ? GameConstants.Hex(0x38bdf8, 0.35f) : GameConstants.Hex(0x94a3b8, 0.12f));
        }
        for (int i = 0; i < 32; i++)
            for (int j = 0; j < 16; j += 2)
                Fill((i + 0.5f) * (W / 32f) - 2, j * (H / 16f) - 2, 4, 4, GameConstants.Hex(0x38bdf8, 0.45f));

        var tex = new Texture2D(W, H, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, name = "CylinderPanels" };
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }
}
