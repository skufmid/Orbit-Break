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

    // Built from the primitive's mesh, not GameObject.CreatePrimitive: that also adds a collider, and the web build strips
    // unused engine classes, so SphereCollider (never used: gameplay uses cylinder maths, not physics) is missing there and
    // every sphere logged "Can't add component because class 'SphereCollider' doesn't exist!".
    static readonly System.Collections.Generic.Dictionary<PrimitiveType, Mesh> primMeshes = new System.Collections.Generic.Dictionary<PrimitiveType, Mesh>();

    static Mesh PrimMesh(PrimitiveType type)
    {
        if (primMeshes.TryGetValue(type, out var m) && m != null) return m;
        m = Resources.GetBuiltinResource<Mesh>(type + ".fbx"); // Sphere.fbx, Cube.fbx, Cylinder.fbx, Capsule.fbx, Plane.fbx, Quad.fbx
        primMeshes[type] = m;
        return m;
    }

    public static GameObject Prim(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Material mat, string name = null)
    {
        var go = new GameObject(name ?? type.ToString(), typeof(MeshFilter), typeof(MeshRenderer));
        go.GetComponent<MeshFilter>().sharedMesh = PrimMesh(type);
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

    // Flat ring in the XZ plane at height 0, facing up.
    public static Mesh Annulus(float innerR, float outerR, int segments)
    {
        var v = new Vector3[(segments + 1) * 2];
        var tris = new int[segments * 6];
        for (int i = 0; i <= segments; i++)
        {
            float a = i * Mathf.PI * 2f / segments;
            var d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            v[i * 2] = d * innerR; v[i * 2 + 1] = d * outerR;
            if (i == segments) break;
            int k = i * 6, j = i * 2;
            tris[k] = j; tris[k + 1] = j + 1; tris[k + 2] = j + 2;
            tris[k + 3] = j + 1; tris[k + 4] = j + 3; tris[k + 5] = j + 2;
        }
        var m = new Mesh { vertices = v, triangles = tris };
        m.RecalculateNormals(); m.RecalculateBounds();
        return m;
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
}
