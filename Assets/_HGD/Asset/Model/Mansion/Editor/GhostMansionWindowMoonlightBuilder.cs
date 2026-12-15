using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds rich blue Gothic window-shaped moonlight (Cookie SpotLights + layered Gothic-arch
/// volumetric light beams + subtle window glow) for:
/// - All 3 Grand Hall tall rear windows
/// - Left-side (-Z, moon-facing) 1F & 2F room windows
/// - Keeps Right-side (+Z) rooms mostly dark with minimal/no moonlight as requested!
/// </summary>
public static class GhostMansionWindowMoonlightBuilder
{
    private const string RootPath = "Assets/_HGD/Asset/Model/Mansion";

    [MenuItem("Tools/Ghost Mansion/Build Gothic Window-Shaped Moonlight")]
    public static void BuildWindowMoonlight()
    {
        string texDir = RootPath + "/Textures";
        string matDir = RootPath + "/Materials";
        string meshDir = RootPath + "/GeneratedMeshes";
        if (!AssetDatabase.IsValidFolder(meshDir))
            AssetDatabase.CreateFolder(RootPath, "GeneratedMeshes");

        // 1. Generate 512x512 ornate Gothic Tracery Window Light Cookie PNG
        string cookieAssetPath = texDir + "/gothic_window_moon_cookie.png";
        string cookieFullPath = Path.GetFullPath(cookieAssetPath);
        GenerateGothicCookiePNG(cookieFullPath, 512);
        AssetDatabase.ImportAsset(cookieAssetPath, ImportAssetOptions.ForceUpdate);

        var ti = AssetImporter.GetAtPath(cookieAssetPath) as TextureImporter;
        if (ti != null)
        {
            ti.textureType = TextureImporterType.Cookie;
            ti.alphaSource = TextureImporterAlphaSource.FromGrayScale;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Bilinear;
            ti.mipmapEnabled = false;
            ti.SaveAndReimport();
        }
        var cookieTex = AssetDatabase.LoadAssetAtPath<Texture2D>(cookieAssetPath);

        // 2. Beam materials (Grand Hall strong + Left-wing rooms lush + inner core)
        Shader beamShader = Shader.Find("HGD/GhostMansion/GothicWindowBeamURP");
        if (beamShader == null)
        {
            Debug.LogError("[GhostMansionWindowMoonlightBuilder] GothicWindowBeamURP shader not found.");
            return;
        }

        var matHallOuter = LoadOrCreate(matDir + "/GM_MoonBeam_HallOuter.mat", beamShader);
        matHallOuter.SetColor("_BeamColor", new Color(0.24f, 0.60f, 1.0f, 1f));
        matHallOuter.SetFloat("_Intensity", 0.42f);
        matHallOuter.SetFloat("_EdgePower", 1.35f);
        matHallOuter.SetFloat("_MullionRays", 0.45f);
        matHallOuter.SetFloat("_DustStrength", 0.25f);
        EditorUtility.SetDirty(matHallOuter);

        var matHallInner = LoadOrCreate(matDir + "/GM_MoonBeam_HallInner.mat", beamShader);
        matHallInner.SetColor("_BeamColor", new Color(0.38f, 0.74f, 1.0f, 1f));
        matHallInner.SetFloat("_Intensity", 0.30f);
        matHallInner.SetFloat("_EdgePower", 1.75f);
        matHallInner.SetFloat("_MullionRays", 0.65f);
        matHallInner.SetFloat("_DustStrength", 0.20f);
        EditorUtility.SetDirty(matHallInner);

        var matRoomOuter = LoadOrCreate(matDir + "/GM_MoonBeam_RoomOuter.mat", beamShader);
        matRoomOuter.SetColor("_BeamColor", new Color(0.22f, 0.58f, 1.0f, 1f));
        matRoomOuter.SetFloat("_Intensity", 0.34f);
        matRoomOuter.SetFloat("_EdgePower", 1.40f);
        matRoomOuter.SetFloat("_MullionRays", 0.45f);
        matRoomOuter.SetFloat("_DustStrength", 0.22f);
        EditorUtility.SetDirty(matRoomOuter);

        var matRoomInner = LoadOrCreate(matDir + "/GM_MoonBeam_RoomInner.mat", beamShader);
        matRoomInner.SetColor("_BeamColor", new Color(0.36f, 0.72f, 1.0f, 1f));
        matRoomInner.SetFloat("_Intensity", 0.24f);
        matRoomInner.SetFloat("_EdgePower", 1.80f);
        matRoomInner.SetFloat("_MullionRays", 0.60f);
        matRoomInner.SetFloat("_DustStrength", 0.18f);
        EditorUtility.SetDirty(matRoomInner);

        // Soft front-side beam materials ("앞쪽도 약하게 저런 불빛이 들어오게")
        var matFrontOuter = LoadOrCreate(matDir + "/GM_MoonBeam_FrontOuter.mat", beamShader);
        matFrontOuter.SetColor("_BeamColor", new Color(0.24f, 0.56f, 0.96f, 1f));
        matFrontOuter.SetFloat("_Intensity", 0.16f);
        matFrontOuter.SetFloat("_EdgePower", 1.55f);
        matFrontOuter.SetFloat("_MullionRays", 0.45f);
        matFrontOuter.SetFloat("_DustStrength", 0.20f);
        EditorUtility.SetDirty(matFrontOuter);

        var matFrontInner = LoadOrCreate(matDir + "/GM_MoonBeam_FrontInner.mat", beamShader);
        matFrontInner.SetColor("_BeamColor", new Color(0.36f, 0.68f, 1.0f, 1f));
        matFrontInner.SetFloat("_Intensity", 0.11f);
        matFrontInner.SetFloat("_EdgePower", 1.90f);
        matFrontInner.SetFloat("_MullionRays", 0.55f);
        matFrontInner.SetFloat("_DustStrength", 0.16f);
        EditorUtility.SetDirty(matFrontInner);

        Mesh archBeamMesh = BuildGothicArchPrismMesh();
        string beamMeshPath = meshDir + "/GothicArchBeamPrism.asset";
        var oldMesh = AssetDatabase.LoadAssetAtPath<Mesh>(beamMeshPath);
        if (oldMesh != null) AssetDatabase.DeleteAsset(beamMeshPath);
        AssetDatabase.CreateAsset(archBeamMesh, beamMeshPath);

        // Clean up previous beam/room-moonlight groups
        foreach (var oldName in new[] { "Mansion_GrandHall_MoonShafts", "Mansion_GrandHall_WindowMoonBeams", "Mansion_Window_Moonlight_System" })
        {
            var oldGo = GameObject.Find(oldName);
            if (oldGo != null) Object.DestroyImmediate(oldGo);
        }

        var sysRoot = new GameObject("Mansion_Window_Moonlight_System");

        // Configure the 3 Grand Hall rear SpotLights with rich blue Gothic cookie
        ConfigureMoonSpot("MoonShaft_CenterWindow", new Vector3(-76.8f, 13.8f,  0.13f), new Vector3(28f, 90f, 0f), 420f, 52f, 52f, cookieTex, true);
        ConfigureMoonSpot("MoonShaft_NorthWindow",  new Vector3(-76.8f, 11.4f, -6.67f), new Vector3(28f, 88f, 0f), 310f, 48f, 46f, cookieTex, true);
        ConfigureMoonSpot("MoonShaft_SouthWindow",  new Vector3(-76.8f, 11.4f,  6.93f), new Vector3(28f, 92f, 0f), 310f, 48f, 46f, cookieTex, true);

        // Helper to spawn a 2-layer (outer misty sheath + inner bright core) Gothic arch volumetric beam
        void SpawnLayeredArchBeam(string name, Vector3 origin, Quaternion rot, float width, float height, float length, Material outerMat, Material innerMat)
        {
            var group = new GameObject(name);
            group.transform.SetParent(sysRoot.transform);
            group.transform.position = origin;
            group.transform.rotation = rot;

            void MakeLayer(string lname, float wMul, float hMul, float lMul, Material mat)
            {
                var go = new GameObject(lname);
                go.transform.SetParent(group.transform, false);
                go.transform.localScale = new Vector3(width * wMul, height * hMul, length * lMul);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = archBeamMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            MakeLayer("OuterSheath", 0.94f, 0.94f, 1.00f, outerMat);
            MakeLayer("InnerCore",   0.64f, 0.68f, 0.88f, innerMat);
        }

        // 3. Spawn Grand Hall 3 big rear window volumetric beams
        void SpawnGrandHallWindow(string name, string winObjName, float length)
        {
            var winGo = GameObject.Find(winObjName);
            if (winGo == null) return;
            var r = winGo.GetComponent<Renderer>();
            if (r == null) return;
            Bounds b = r.bounds;
            Vector3 origin = new Vector3(b.max.x + 0.04f, b.center.y, b.center.z);
            SpawnLayeredArchBeam(name, origin, Quaternion.Euler(28f, 90f, 0f), b.size.z, b.size.y, length, matHallOuter, matHallInner);
        }

        SpawnGrandHallWindow("HallBeam_Center", "Main Hall | Central tracery window", 24f);
        SpawnGrandHallWindow("HallBeam_North",  "Main Hall | North tracery window",   20f);
        SpawnGrandHallWindow("HallBeam_South",  "Main Hall | South tracery window",   20f);

        // Soft front 2F Grand Gothic Rose Window beam + cookie spotlight
        var roseGo = GameObject.Find("Entry Tower | Grand Gothic rose window");
        if (roseGo != null && roseGo.GetComponent<Renderer>() != null)
        {
            Bounds rb = roseGo.GetComponent<Renderer>().bounds;
            Vector3 rDir = new Vector3(-0.84f, -0.54f, 0f).normalized;
            Quaternion rRot = Quaternion.LookRotation(rDir, Vector3.up);
            SpawnLayeredArchBeam("FrontBeam_EntryRoseWindow", new Vector3(rb.min.x - 0.04f, rb.center.y, rb.center.z), rRot, rb.size.z, rb.size.y, 13f, matFrontOuter, matFrontInner);

            var rSpot = new GameObject("FrontMoonSpot_EntryRoseWindow");
            rSpot.transform.SetParent(sysRoot.transform);
            rSpot.transform.position = rb.center + new Vector3(2.8f, 1.4f, 0f);
            rSpot.transform.rotation = rRot;
            var rl = rSpot.AddComponent<Light>();
            rl.type = LightType.Spot;
            rl.color = new Color(0.28f, 0.60f, 1.0f, 1f);
            rl.intensity = 95f;
            rl.range = 20f;
            rl.spotAngle = 48f;
            rl.innerSpotAngle = 26f;
            rl.cookie = cookieTex;
            rl.shadows = LightShadows.None;
        }

        // 4. Spawn window-shaped moonlight on:
        //    - LEFT-SIDE (-Z, moon-facing) 1F & 2F rooms (strong!)
        //    - FRONT-SIDE (+X) 1F & 2F windows (soft/gentle!)
        //    - RIGHT-SIDE (+Z outer/rear) rooms kept dark ("오른쪽방은 거의 안들어오지만")
        var gm = GameObject.Find("GhostMansion");
        int leftRoomWindows = 0;
        int frontRoomWindows = 0;

        if (gm != null)
        {
            foreach (var r in gm.GetComponentsInChildren<Renderer>(true))
            {
                string n = r.name;
                if (!n.Contains("window") || n.Contains("curtain") || n.Contains("Main Hall") || n.Contains("Entry Tower"))
                    continue;

                Bounds b = r.bounds;
                bool isXWall = b.size.x < b.size.z;
                bool isFrontWall = isXWall && b.center.x > -25f;
                bool isLeftSide = b.center.z < -10f;

                // Skip right-side (+Z) non-front windows
                if (!isLeftSide && !isFrontWall)
                    continue;

                Vector3 inwardDir;
                float winW, winH;
                Vector3 beamOrigin;
                Vector3 spotPos;
                bool softFront = isFrontWall;

                if (isXWall)
                {
                    inwardDir = isFrontWall ? new Vector3(-0.84f, -0.54f, 0.0f).normalized : new Vector3(0.84f, -0.54f, 0.0f).normalized;
                    winW = b.size.z;
                    winH = b.size.y;
                    beamOrigin = new Vector3(isFrontWall ? (b.min.x - 0.04f) : (b.max.x + 0.04f), b.center.y, b.center.z);
                    spotPos = b.center - new Vector3(inwardDir.x, 0f, 0f).normalized * 2.4f + Vector3.up * 1.15f;
                }
                else
                {
                    // Outer left (-Z) wall directly facing the Moon -> shines +Z inward & downward
                    inwardDir = new Vector3(0.14f, -0.54f, 0.83f).normalized;
                    winW = b.size.x;
                    winH = b.size.y;
                    beamOrigin = new Vector3(b.center.x, b.center.y, b.max.z + 0.04f);
                    spotPos = b.center - new Vector3(0f, 0f, 1f) * 2.4f + Vector3.up * 1.15f;
                }

                Quaternion beamRot = Quaternion.LookRotation(inwardDir, Vector3.up);
                float beamLen = softFront ? 7.8f : 9.5f;

                SpawnLayeredArchBeam(
                    (softFront ? "FrontRoomBeam_" : "LeftRoomBeam_") + n,
                    beamOrigin, beamRot, winW, winH, beamLen,
                    softFront ? matFrontOuter : matRoomOuter,
                    softFront ? matFrontInner : matRoomInner
                );

                var spotGo = new GameObject((softFront ? "FrontRoomMoonSpot_" : "LeftRoomMoonSpot_") + n);
                spotGo.transform.SetParent(sysRoot.transform);
                spotGo.transform.position = spotPos;
                spotGo.transform.rotation = beamRot;
                var sl = spotGo.AddComponent<Light>();
                sl.type = LightType.Spot;
                sl.color = new Color(0.28f, 0.64f, 1.0f, 1f);
                sl.intensity = softFront ? (isLeftSide ? 62f : 42f) : 115f;
                sl.range = softFront ? 13f : 16f;
                sl.spotAngle = 46f;
                sl.innerSpotAngle = 26f;
                sl.cookie = cookieTex;
                sl.shadows = LightShadows.None;

                if (softFront) frontRoomWindows++; else leftRoomWindows++;
            }
        }

        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
            EditorSceneManager.SaveOpenScenes();
        Debug.Log($"[GhostMansionWindowMoonlightBuilder] Built Gothic window moonlight for 3 Grand Hall + {leftRoomWindows} left-side + {frontRoomWindows} front-side (+ Rose Window)!");
    }

    private static Material LoadOrCreate(string path, Shader shader)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        else m.shader = shader;
        return m;
    }

    private static void ConfigureMoonSpot(string name, Vector3 pos, Vector3 rot, float intensity, float range, float spotAngle, Texture2D cookie, bool shadows)
    {
        var go = GameObject.Find(name);
        if (go == null) return;
        go.transform.position = pos;
        go.transform.eulerAngles = rot;
        var l = go.GetComponent<Light>();
        if (l == null) return;
        l.type = LightType.Spot;
        l.color = new Color(0.32f, 0.66f, 1.0f, 1f);
        l.intensity = intensity;
        l.range = range;
        l.spotAngle = spotAngle;
        l.innerSpotAngle = spotAngle * 0.52f;
        l.cookie = cookie;
        l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
        l.shadowStrength = 0.94f;
        l.shadowBias = 0.03f;
        l.shadowNormalBias = 0.18f;
        EditorUtility.SetDirty(l);
    }

    // Ornate Gothic pointed-arch window cookie (lancets, diamond lattice, upper rose wheel)
    private static void GenerateGothicCookiePNG(string path, int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var pixels = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            float v = (float)y / (size - 1);
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / (size - 1);

                float halfW = 0.34f;
                float archStartV = 0.54f;
                float topV = 0.94f;
                float botV = 0.08f;

                float inside = 0f;
                if (v >= botV && v <= topV)
                {
                    float allowedHalfW = halfW;
                    if (v > archStartV)
                    {
                        float t = (v - archStartV) / (topV - archStartV);
                        allowedHalfW = halfW * Mathf.Pow(Mathf.Max(0f, 1f - t * t), 0.72f);
                    }
                    float distFromEdge = allowedHalfW - Mathf.Abs(u - 0.5f);
                    float botEdge = v - botV;
                    float topEdge = topV - v;
                    float minEdge = Mathf.Min(distFromEdge, Mathf.Min(botEdge, topEdge));
                    inside = Mathf.Clamp01(minEdge / 0.020f);
                }

                // Vertical Gothic mullions (3 lancets)
                float m1 = Mathf.Abs((u - 0.5f) - 0.115f);
                float m2 = Mathf.Abs((u - 0.5f) + 0.115f);
                if (v < 0.74f)
                    inside *= Mathf.Clamp01((Mathf.Min(m1, m2) - 0.011f) / 0.010f);

                // Horizontal transom bars
                float h1 = Mathf.Abs(v - 0.28f);
                float h2 = Mathf.Abs(v - 0.46f);
                float h3 = Mathf.Abs(v - 0.62f);
                inside *= Mathf.Clamp01((Mathf.Min(h1, Mathf.Min(h2, h3)) - 0.008f) / 0.010f);

                // Delicate diamond leaded lattice inside panes
                float d1 = Mathf.Abs(Mathf.Repeat((u * 9f + v * 9f), 1f) - 0.5f);
                float d2 = Mathf.Abs(Mathf.Repeat((u * 9f - v * 9f + 10f), 1f) - 0.5f);
                float lattice = Mathf.Clamp01((Mathf.Min(d1, d2) - 0.022f) / 0.030f);
                inside *= Mathf.Lerp(0.45f, 1.0f, lattice);

                // Upper rose wheel medallion centered at (0.5, 0.74)
                Vector2 rp = new Vector2(u - 0.5f, v - 0.74f);
                float rr = rp.magnitude;
                inside *= Mathf.Clamp01((Mathf.Abs(rr - 0.115f) - 0.009f) / 0.009f);
                inside *= Mathf.Clamp01((Mathf.Abs(rr - 0.032f) - 0.007f) / 0.008f);
                if (rr > 0.032f && rr < 0.115f)
                {
                    float ang = Mathf.Atan2(rp.y, rp.x);
                    float spoke = Mathf.Abs(Mathf.Sin(ang * 4f)) * rr;
                    inside *= Mathf.Clamp01((spoke - 0.006f) / 0.008f);
                }

                float lum = inside * (0.86f + 0.14f * v);
                pixels[y * size + x] = new Color(lum, lum, lum, lum);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
    }

    private static Mesh BuildGothicArchPrismMesh()
    {
        var mesh = new Mesh { name = "GothicArchBeamPrism" };
        var ring = new System.Collections.Generic.List<Vector2>();
        int archSteps = 8;

        ring.Add(new Vector2(-0.5f, -0.5f));
        ring.Add(new Vector2( 0.0f, -0.5f));
        ring.Add(new Vector2( 0.5f, -0.5f));
        ring.Add(new Vector2( 0.5f, -0.15f));
        ring.Add(new Vector2( 0.5f,  0.16f));

        for (int i = 1; i <= archSteps; i++)
        {
            float t = (float)i / archSteps;
            ring.Add(new Vector2(0.5f * Mathf.Cos(t * Mathf.PI * 0.5f), 0.16f + 0.34f * Mathf.Sin(t * Mathf.PI * 0.5f)));
        }
        for (int i = 1; i <= archSteps; i++)
        {
            float t = (float)i / archSteps;
            ring.Add(new Vector2(-0.5f * Mathf.Sin(t * Mathf.PI * 0.5f), 0.16f + 0.34f * Mathf.Cos(t * Mathf.PI * 0.5f)));
        }
        ring.Add(new Vector2(-0.5f, -0.15f));
        ring.Add(ring[0]);

        int ringCount = ring.Count;
        int zSegs = 6;
        var verts = new Vector3[ringCount * (zSegs + 1)];
        var norms = new Vector3[ringCount * (zSegs + 1)];
        var uvs = new Vector2[ringCount * (zSegs + 1)];
        var tris = new System.Collections.Generic.List<int>();

        for (int z = 0; z <= zSegs; z++)
        {
            float tz = (float)z / zSegs;
            float scale = Mathf.Lerp(1.0f, 1.42f, tz);
            for (int i = 0; i < ringCount; i++)
            {
                int idx = z * ringCount + i;
                Vector2 p = ring[i];
                verts[idx] = new Vector3(p.x * scale, p.y * scale, tz);
                norms[idx] = new Vector3(p.x, p.y, 0f).normalized;
                uvs[idx] = new Vector2((float)i / (ringCount - 1), tz);
            }
        }

        for (int z = 0; z < zSegs; z++)
        {
            for (int i = 0; i < ringCount - 1; i++)
            {
                int a = z * ringCount + i;
                int b = a + 1;
                int c = (z + 1) * ringCount + i;
                int d = c + 1;
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }
        }

        mesh.vertices = verts;
        mesh.normals = norms;
        mesh.uv = uvs;
        mesh.triangles = tris.ToArray();
        mesh.RecalculateBounds();
        return mesh;
    }
}
