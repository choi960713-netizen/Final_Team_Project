using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds:
/// 1. One-way Gothic arched haunted window glass panes for all 51 mansion windows
///    (clear from inside looking out, frosted/moonlit semi-opaque from outside looking in).
/// 2. Volumetric moonlight god-ray shafts streaming into the Grand Hall from the 3 tall rear windows
///    + softer shaft from the 2F front Gothic rose window.
/// 3. Hazy full moon peeking through drifting clouds in the night sky.
/// Never modifies GhostMansion or Mansion_GroundsAndGarden root transforms!
/// </summary>
public static class GhostMansionAtmospherePolish
{
    private const string RootPath = "Assets/_HGD/Asset/Model/Mansion";

    [MenuItem("Tools/Ghost Mansion/Apply Window Glass, Moon Shafts & Hazy Moon")]
    public static void ApplyAll()
    {
        var gm = GameObject.Find("GhostMansion");
        if (gm == null)
        {
            Debug.LogError("[GhostMansionAtmospherePolish] GhostMansion not found in scene.");
            return;
        }

        string matDir = RootPath + "/Materials";

        // 1. One-way haunted glass material
        Shader glassShader = Shader.Find("HGD/GhostMansion/HauntedWindowGlassURP");
        if (glassShader == null)
        {
            Debug.LogError("[GhostMansionAtmospherePolish] HauntedWindowGlassURP shader not found.");
            return;
        }

        Material glassMat = LoadOrCreateMat(matDir + "/GM_Glass_OneWayHaunted.mat", glassShader);
        glassMat.SetColor("_OutsideColor", new Color(0.11f, 0.16f, 0.24f, 1f));
        glassMat.SetColor("_OutsideRimColor", new Color(0.36f, 0.50f, 0.72f, 1f));
        glassMat.SetFloat("_OutsideAlpha", 0.74f);
        glassMat.SetFloat("_OutsideFresnelAlpha", 0.90f);
        glassMat.SetColor("_InsideColor", new Color(0.18f, 0.24f, 0.34f, 1f));
        glassMat.SetFloat("_InsideAlpha", 0.08f);
        glassMat.SetFloat("_InsideFresnelAlpha", 0.20f);
        glassMat.SetFloat("_GrimeStrength", 0.36f);
        glassMat.SetFloat("_LeadGrid", 0.20f);
        EditorUtility.SetDirty(glassMat);

        // Also update GM_Glass_LeadedGothic so roof dormers match
        var dormerGlass = AssetDatabase.LoadAssetAtPath<Material>(matDir + "/GM_Glass_LeadedGothic.mat");
        if (dormerGlass != null)
        {
            dormerGlass.shader = glassShader;
            dormerGlass.CopyPropertiesFromMaterial(glassMat);
            EditorUtility.SetDirty(dormerGlass);
        }

        // Build reusable pointed Gothic arch mesh (width 1, height 1, centered at 0, normal = -Z like Unity Quad)
        Mesh archMesh = BuildGothicArchMesh();
        string meshDir = RootPath + "/GeneratedMeshes";
        if (!AssetDatabase.IsValidFolder(meshDir))
            AssetDatabase.CreateFolder(RootPath, "GeneratedMeshes");
        string archMeshPath = meshDir + "/GothicArchGlass.asset";
        var existingArch = AssetDatabase.LoadAssetAtPath<Mesh>(archMeshPath);
        if (existingArch != null) AssetDatabase.DeleteAsset(archMeshPath);
        AssetDatabase.CreateAsset(archMesh, archMeshPath);

        // Create all 51 fitted window glass panes
        var oldGlassRoot = GameObject.Find("Mansion_Window_Glass_Panes");
        if (oldGlassRoot != null) Object.DestroyImmediate(oldGlassRoot);
        var glassRoot = new GameObject("Mansion_Window_Glass_Panes");

        int glassCount = 0;
        foreach (var r in gm.GetComponentsInChildren<Renderer>(true))
        {
            string n = r.name;
            bool isWindow = (n.Contains("window") || n.Contains("Window")) &&
                            !n.Contains("curtain") && !n.Contains("Curtain");
            if (!isWindow) continue;

            Bounds b = r.bounds;
            bool isXWall = b.size.x < b.size.z;
            Vector3 outward;
            float width, height;

            if (isXWall)
            {
                // Front (+X) vs Rear (-X) walls
                outward = (b.center.x > -25f) ? Vector3.right : Vector3.left;
                width = b.size.z * 0.88f;
                height = b.size.y * 0.90f;
            }
            else
            {
                // South (+Z) vs North (-Z) walls
                outward = (b.center.z > 0f) ? Vector3.forward : Vector3.back;
                width = b.size.x * 0.88f;
                height = b.size.y * 0.90f;
            }

            // Slightly inset from exterior stone mullion face so mullions frame the glass cleanly
            Vector3 pos = b.center - outward * 0.04f;
            var pane = new GameObject("Glass_" + n);
            pane.transform.SetParent(glassRoot.transform);
            pane.transform.position = pos;
            // Mesh normal is -Z, so LookRotation(-outward) aligns -Z with +outward!
            pane.transform.rotation = Quaternion.LookRotation(-outward, Vector3.up);
            pane.transform.localScale = new Vector3(width, height, 1f);

            var mf = pane.AddComponent<MeshFilter>();
            mf.sharedMesh = archMesh;
            var mr = pane.AddComponent<MeshRenderer>();
            mr.sharedMaterial = glassMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            glassCount++;
        }

        // 2. Volumetric Moonlight God-Ray Shafts in Grand Hall (+ soft Rose Window shaft)
        Shader shaftShader = Shader.Find("HGD/GhostMansion/VolumetricMoonShaftURP");
        if (shaftShader == null)
        {
            Debug.LogError("[GhostMansionAtmospherePolish] VolumetricMoonShaftURP shader not found.");
            return;
        }

        Material shaftMat = LoadOrCreateMat(matDir + "/GM_MoonShaft_Volumetric.mat", shaftShader);
        shaftMat.SetColor("_BeamColor", new Color(0.45f, 0.68f, 1.0f, 1f));
        shaftMat.SetFloat("_Intensity", 0.42f);
        shaftMat.SetFloat("_EdgeSoftness", 1.75f);
        shaftMat.SetFloat("_RayDensity", 0.62f);
        shaftMat.SetFloat("_DustStrength", 0.34f);
        EditorUtility.SetDirty(shaftMat);

        Material shaftSoftMat = LoadOrCreateMat(matDir + "/GM_MoonShaft_VolumetricSoft.mat", shaftShader);
        shaftSoftMat.CopyPropertiesFromMaterial(shaftMat);
        shaftSoftMat.SetFloat("_Intensity", 0.24f);
        EditorUtility.SetDirty(shaftSoftMat);

        Mesh beamMesh = BuildBeamRibbonMesh();
        string beamMeshPath = meshDir + "/MoonShaftRibbon.asset";
        var existingBeam = AssetDatabase.LoadAssetAtPath<Mesh>(beamMeshPath);
        if (existingBeam != null) AssetDatabase.DeleteAsset(beamMeshPath);
        AssetDatabase.CreateAsset(beamMesh, beamMeshPath);

        var oldShafts = GameObject.Find("Mansion_GrandHall_MoonShafts");
        if (oldShafts != null) Object.DestroyImmediate(oldShafts);
        var shaftsRoot = new GameObject("Mansion_GrandHall_MoonShafts");

        // Helper to spawn a multi-sheet volumetric moon shaft streaming along dir
        void SpawnMoonShaft(string name, Vector3 origin, Vector3 dir, float widthStart, float widthEnd, float length, Material mat, int sheets)
        {
            var group = new GameObject(name);
            group.transform.SetParent(shaftsRoot.transform);
            group.transform.position = origin;
            group.transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);

            for (int i = 0; i < sheets; i++)
            {
                float roll = (sheets == 1) ? 0f : Mathf.Lerp(-55f, 55f, (float)i / (sheets - 1));
                var sheet = new GameObject("Sheet_" + i);
                sheet.transform.SetParent(group.transform, false);
                sheet.transform.localRotation = Quaternion.Euler(0f, 0f, roll);
                sheet.transform.localScale = new Vector3(widthStart, widthEnd / Mathf.Max(0.1f, widthStart), length);
                var mf = sheet.AddComponent<MeshFilter>();
                mf.sharedMesh = beamMesh;
                var mr = sheet.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
        }

        // Grand Hall 3 big rear windows (streaming +X and downward ~32 deg into Grand Hall)
        Vector3 hallDir = new Vector3(0.86f, -0.50f, 0.0f).normalized;
        SpawnMoonShaft("MoonShaft_GrandHall_Center", new Vector3(-72.6f, 12.2f,  0.13f), hallDir, 5.2f, 8.6f, 26f, shaftMat, 3);
        SpawnMoonShaft("MoonShaft_GrandHall_North",  new Vector3(-72.6f, 10.6f, -6.67f), new Vector3(0.86f, -0.50f,  0.06f), 4.4f, 7.2f, 22f, shaftMat, 3);
        SpawnMoonShaft("MoonShaft_GrandHall_South",  new Vector3(-72.6f, 10.6f,  6.93f), new Vector3(0.86f, -0.50f, -0.06f), 4.4f, 7.2f, 22f, shaftMat, 3);

        // Softer moonlight shaft from 2F Entry Tower Gothic Rose Window streaming inward (-X, slightly down)
        SpawnMoonShaft("MoonShaft_EntryRoseWindow",  new Vector3(22.1f, 13.4f,  0.08f), new Vector3(-0.88f, -0.46f, 0.0f), 4.6f, 7.4f, 18f, shaftSoftMat, 3);

        // Boost existing Grand Hall moonlight SpotLights slightly so pools match the shafts cleanly
        TuneMoonSpot("MoonShaft_CenterWindow", 210f, 46f, 52f);
        TuneMoonSpot("MoonShaft_NorthWindow",  150f, 44f, 48f);
        TuneMoonSpot("MoonShaft_SouthWindow",  150f, 44f, 48f);

        // 3. Hazy Full Moon in the night sky
        Shader moonShader = Shader.Find("HGD/GhostMansion/HazyMoonURP");
        if (moonShader != null)
        {
            Material moonMat = LoadOrCreateMat(matDir + "/GM_Sky_HazyMoon.mat", moonShader);
            moonMat.SetColor("_MoonColor", new Color(0.88f, 0.92f, 1.0f, 1f));
            moonMat.SetColor("_HaloColor", new Color(0.30f, 0.44f, 0.68f, 1f));
            moonMat.SetFloat("_MoonRadius", 0.145f);
            moonMat.SetFloat("_HazeAmount", 0.52f);
            moonMat.SetFloat("_CloudSpeed", 0.014f);
            moonMat.SetFloat("_Brightness", 1.25f);
            EditorUtility.SetDirty(moonMat);

            var oldMoon = GameObject.Find("Mansion_Hazy_Moon");
            if (oldMoon != null) Object.DestroyImmediate(oldMoon);
            var moonGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            moonGo.name = "Mansion_Hazy_Moon";
            var col = moonGo.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);

            // Place high in the upper-right-back sky behind the mansion so it frames the mansion silhouette dramatically
            Vector3 gmPos = gm.transform.position;
            moonGo.transform.position = gmPos + new Vector3(-125f, 66f, 44f);
            moonGo.transform.LookAt(gmPos + new Vector3(45f, 6f, 0f));
            moonGo.transform.Rotate(0f, 180f, 0f); // Quad front is -Z
            moonGo.transform.localScale = new Vector3(58f, 58f, 1f);

            var mr = moonGo.GetComponent<MeshRenderer>();
            mr.sharedMaterial = moonMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
            EditorSceneManager.SaveOpenScenes();
        Debug.Log($"[GhostMansionAtmospherePolish] Created {glassCount} one-way Gothic glass panes, 4 Grand Hall/Entry moon shafts, and Hazy Moon!");
    }

    private static Material LoadOrCreateMat(string path, Shader shader)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(shader);
            AssetDatabase.CreateAsset(m, path);
        }
        else
        {
            m.shader = shader;
        }
        return m;
    }

    private static void TuneMoonSpot(string name, float intensity, float range, float spotAngle)
    {
        var go = GameObject.Find(name);
        if (go == null) return;
        var l = go.GetComponent<Light>();
        if (l == null) return;
        l.intensity = intensity;
        l.range = range;
        l.spotAngle = spotAngle;
        l.innerSpotAngle = spotAngle * 0.45f;
        l.color = new Color(0.54f, 0.74f, 1.0f, 1f);
        EditorUtility.SetDirty(l);
    }

    // Gothic pointed-arch pane mesh in XY plane (width=1, height=1, centered at 0, normal = -Z)
    private static Mesh BuildGothicArchMesh()
    {
        var mesh = new Mesh { name = "GothicArchGlass" };
        // Bottom rectangle (-0.5..0.5, -0.5..0.16) + pointed arch top (0.16..0.50)
        int archSteps = 6;
        var verts = new System.Collections.Generic.List<Vector3>();
        var uvs = new System.Collections.Generic.List<Vector2>();
        var norms = new System.Collections.Generic.List<Vector3>();
        var tris = new System.Collections.Generic.List<int>();

        // Center fan vertex at (0, 0)
        verts.Add(new Vector3(0f, 0f, 0f));
        uvs.Add(new Vector2(0.5f, 0.5f));
        norms.Add(Vector3.back);

        // Perimeter clockwise (looking from -Z)
        var ring = new System.Collections.Generic.List<Vector2>
        {
            new Vector2(-0.5f, -0.5f),
            new Vector2( 0.5f, -0.5f),
            new Vector2( 0.5f,  0.16f)
        };
        // Right side of pointed arch up to apex (0, 0.5)
        for (int i = 1; i <= archSteps; i++)
        {
            float t = (float)i / archSteps;
            float x = 0.5f * Mathf.Cos(t * Mathf.PI * 0.5f);
            float y = 0.16f + 0.34f * Mathf.Sin(t * Mathf.PI * 0.5f);
            ring.Add(new Vector2(x, y));
        }
        // Left side of pointed arch down to (-0.5, 0.16)
        for (int i = 1; i <= archSteps; i++)
        {
            float t = (float)i / archSteps;
            float x = -0.5f * Mathf.Sin(t * Mathf.PI * 0.5f);
            float y = 0.16f + 0.34f * Mathf.Cos(t * Mathf.PI * 0.5f);
            ring.Add(new Vector2(x, y));
        }

        for (int i = 0; i < ring.Count; i++)
        {
            verts.Add(new Vector3(ring[i].x, ring[i].y, 0f));
            uvs.Add(new Vector2(ring[i].x + 0.5f, ring[i].y + 0.5f));
            norms.Add(Vector3.back);
        }

        for (int i = 0; i < ring.Count; i++)
        {
            int cur = 1 + i;
            int next = 1 + ((i + 1) % ring.Count);
            tris.Add(0);
            tris.Add(next);
            tris.Add(cur);
        }

        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetNormals(norms);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    // Tapered volumetric beam ribbon along +Z (0..1), width along X (-0.5..0.5 at start, -0.82..0.82 at end)
    private static Mesh BuildBeamRibbonMesh()
    {
        var mesh = new Mesh { name = "MoonShaftRibbon" };
        // Subdivided quad along Z for smooth lighting/interpolation
        int segs = 4;
        var verts = new Vector3[(segs + 1) * 2];
        var uvs = new Vector2[(segs + 1) * 2];
        var norms = new Vector3[(segs + 1) * 2];
        var tris = new int[segs * 6];

        for (int i = 0; i <= segs; i++)
        {
            float t = (float)i / segs;
            float halfW = Mathf.Lerp(0.5f, 0.85f, t);
            verts[i * 2 + 0] = new Vector3(-halfW, 0f, t);
            verts[i * 2 + 1] = new Vector3( halfW, 0f, t);
            uvs[i * 2 + 0] = new Vector2(0f, t);
            uvs[i * 2 + 1] = new Vector2(1f, t);
            norms[i * 2 + 0] = Vector3.up;
            norms[i * 2 + 1] = Vector3.up;
        }
        for (int i = 0; i < segs; i++)
        {
            int v = i * 2;
            tris[i * 6 + 0] = v;
            tris[i * 6 + 1] = v + 2;
            tris[i * 6 + 2] = v + 1;
            tris[i * 6 + 3] = v + 1;
            tris[i * 6 + 4] = v + 2;
            tris[i * 6 + 5] = v + 3;
        }

        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.normals = norms;
        mesh.triangles = tris;
        mesh.RecalculateBounds();
        return mesh;
    }
}
