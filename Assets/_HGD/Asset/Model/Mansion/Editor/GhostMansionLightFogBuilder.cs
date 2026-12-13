using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Adds overall haunted Light Fog (volumetric lamp cones, warm misty light halos around
/// streetlamps/entrance lanterns/interior candles, subtle drifting ground mist, and global night fog).
/// Does NOT bake lighting and NEVER moves GhostMansion or Mansion_GroundsAndGarden transforms!
/// </summary>
public static class GhostMansionLightFogBuilder
{
    private const string RootPath = "Assets/_HGD/Asset/Model/Mansion";

    [MenuItem("Tools/Ghost Mansion/Build Haunted Light Fog & Mist")]
    public static void BuildLightFog()
    {
        string matDir = RootPath + "/Materials";
        string meshDir = RootPath + "/GeneratedMeshes";
        if (!AssetDatabase.IsValidFolder(meshDir))
            AssetDatabase.CreateFolder(RootPath, "GeneratedMeshes");

        Shader haloShader = Shader.Find("HGD/GhostMansion/LightFogHaloURP");
        Shader mistShader = Shader.Find("HGD/GhostMansion/DriftingGroundMistURP");
        if (haloShader == null || mistShader == null)
        {
            Debug.LogError("[GhostMansionLightFogBuilder] Required shaders not found.");
            return;
        }

        // 1. Create Light Fog materials
        Material matLampHalo = LoadOrCreate(matDir + "/GM_LightFog_LampHalo.mat", haloShader);
        matLampHalo.SetColor("_FogColor", new Color(1.0f, 0.66f, 0.30f, 1f));
        matLampHalo.SetFloat("_Intensity", 0.36f);
        matLampHalo.SetFloat("_Power", 2.8f);
        matLampHalo.SetFloat("_ConeMode", 0f);
        matLampHalo.SetFloat("_NoiseStrength", 0.25f);
        EditorUtility.SetDirty(matLampHalo);

        Material matLampCone = LoadOrCreate(matDir + "/GM_LightFog_LampCone.mat", haloShader);
        matLampCone.SetColor("_FogColor", new Color(1.0f, 0.68f, 0.34f, 1f));
        matLampCone.SetFloat("_Intensity", 0.16f);
        matLampCone.SetFloat("_Power", 2.0f);
        matLampCone.SetFloat("_ConeMode", 1f);
        matLampCone.SetFloat("_NoiseStrength", 0.34f);
        EditorUtility.SetDirty(matLampCone);

        Material matLanternHalo = LoadOrCreate(matDir + "/GM_LightFog_EntranceLanternHalo.mat", haloShader);
        matLanternHalo.SetColor("_FogColor", new Color(1.0f, 0.58f, 0.22f, 1f));
        matLanternHalo.SetFloat("_Intensity", 0.32f);
        matLanternHalo.SetFloat("_Power", 3.0f);
        matLanternHalo.SetFloat("_ConeMode", 0f);
        matLanternHalo.SetFloat("_NoiseStrength", 0.22f);
        EditorUtility.SetDirty(matLanternHalo);

        Material matInteriorHalo = LoadOrCreate(matDir + "/GM_LightFog_InteriorCandleHalo.mat", haloShader);
        matInteriorHalo.SetColor("_FogColor", new Color(1.0f, 0.64f, 0.30f, 1f));
        matInteriorHalo.SetFloat("_Intensity", 0.18f);
        matInteriorHalo.SetFloat("_Power", 3.2f);
        matInteriorHalo.SetFloat("_ConeMode", 0f);
        matInteriorHalo.SetFloat("_NoiseStrength", 0.25f);
        EditorUtility.SetDirty(matInteriorHalo);

        Material matGroundMist = LoadOrCreate(matDir + "/GM_Atmosphere_GroundMist.mat", mistShader);
        matGroundMist.SetColor("_MistColor", new Color(0.32f, 0.42f, 0.60f, 1f));
        matGroundMist.SetFloat("_Opacity", 0.20f);
        matGroundMist.SetFloat("_NoiseScale", 0.042f);
        matGroundMist.SetFloat("_DriftSpeed", 0.015f);
        EditorUtility.SetDirty(matGroundMist);

        // Build smooth open cone mesh for streetlamp downward light-fog cones
        Mesh coneMesh = BuildOpenConeMesh(20, 0.28f, 2.35f, 4.45f);
        string conePath = meshDir + "/StreetLampFogCone.asset";
        var oldCone = AssetDatabase.LoadAssetAtPath<Mesh>(conePath);
        if (oldCone != null) AssetDatabase.DeleteAsset(conePath);
        AssetDatabase.CreateAsset(coneMesh, conePath);

        var oldRoot = GameObject.Find("Mansion_Volumetric_LightFog");
        if (oldRoot != null) Object.DestroyImmediate(oldRoot);
        var root = new GameObject("Mansion_Volumetric_LightFog");

        int haloCount = 0;
        int coneCount = 0;

        void AddHalo(string name, Vector3 pos, float radius, Material mat)
        {
            var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            s.name = name;
            s.transform.SetParent(root.transform);
            s.transform.position = pos;
            s.transform.localScale = Vector3.one * (radius * 2f);
            var c = s.GetComponent<Collider>();
            if (c != null) Object.DestroyImmediate(c);
            var mr = s.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            haloCount++;
        }

        // 2. Attach volumetric fog halo + downward fog cone to all European Streetlamps
        var lampsRoot = GameObject.Find("Mansion_OuterRoad_StreetLamps");
        if (lampsRoot != null)
        {
            foreach (Transform lamp in lampsRoot.transform)
            {
                var lightTr = lamp.Find("GasLight");
                Vector3 lp = lightTr != null ? lightTr.position : (lamp.position + Vector3.up * 4.62f);
                AddHalo("Halo_" + lamp.name, lp, 2.6f, matLampHalo);

                var coneGo = new GameObject("FogCone_" + lamp.name);
                coneGo.transform.SetParent(root.transform);
                coneGo.transform.position = lp + Vector3.up * 0.05f;
                coneGo.transform.rotation = lamp.rotation;
                var mf = coneGo.AddComponent<MeshFilter>();
                mf.sharedMesh = coneMesh;
                var mr = coneGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = matLampCone;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                coneCount++;
            }
        }

        // 3. Attach warm misty halos to entrance lanterns & hero interior lights
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (!l.gameObject.activeInHierarchy || !l.enabled) continue;
            if (l.name.StartsWith("Lantern_FrontEntrance") || l.name.StartsWith("Lantern_RoseWindow"))
            {
                AddHalo("Halo_" + l.name, l.transform.position, 2.2f, matLanternHalo);
            }
            else if (l.name.StartsWith("Candle_MainHall") || l.name.StartsWith("Candle_Dais") || l.name == "Candle_CentralStair" || l.name == "Candle_EntryFoyer")
            {
                AddHalo("Halo_" + l.name, l.transform.position, 2.4f, matInteriorHalo);
            }
        }

        // 4. Add subtle drifting low-lying ground mist blankets across exterior estate & front garden
        var gm = GameObject.Find("GhostMansion");
        Vector3 gmPos = gm != null ? gm.transform.position : Vector3.zero;

        void AddMistLayer(string name, Vector3 pos, Vector2 size, float rotY)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = name;
            q.transform.SetParent(root.transform);
            q.transform.position = pos;
            q.transform.rotation = Quaternion.Euler(90f, rotY, 0f);
            q.transform.localScale = new Vector3(size.x, size.y, 1f);
            var c = q.GetComponent<Collider>();
            if (c != null) Object.DestroyImmediate(c);
            var mr = q.GetComponent<MeshRenderer>();
            mr.sharedMaterial = matGroundMist;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        // Layered low exterior mist hovering gently over the garden, outer road & flanks
        AddMistLayer("GroundMist_FrontGarden_Low",  gmPos + new Vector3(46f, 0.55f,   3f), new Vector2(72f, 95f), 0f);
        AddMistLayer("GroundMist_FrontGarden_High", gmPos + new Vector3(52f, 1.45f,  -4f), new Vector2(80f, 115f), 14f);
        AddMistLayer("GroundMist_NorthRoad",        gmPos + new Vector3(60f, 0.75f, -45f), new Vector2(56f, 75f), -8f);
        AddMistLayer("GroundMist_SouthRoad",        gmPos + new Vector3(60f, 0.75f,  42f), new Vector2(56f, 72f), 11f);
        AddMistLayer("GroundMist_GrandHall_Floor",  gmPos + new Vector3(-48f, 0.85f,  3f), new Vector2(54f, 44f), 0f);

        // 5. Refine global atmospheric night fog for cohesive eerie depth
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.055f, 0.075f, 0.115f, 1f);
        RenderSettings.fogDensity = 0.0155f;

        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
            EditorSceneManager.SaveOpenScenes();
        Debug.Log($"[GhostMansionLightFogBuilder] Built {haloCount} light-fog halos, {coneCount} streetlamp fog cones, 5 ground mist layers & global night fog!");
    }

    private static Material LoadOrCreate(string path, Shader shader)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        else m.shader = shader;
        return m;
    }

    // Open downward cone from Y=0 (topRadius) to Y=-height (bottomRadius), uv.y = 0..1
    private static Mesh BuildOpenConeMesh(int segs, float topR, float botR, float height)
    {
        var mesh = new Mesh { name = "StreetLampFogCone" };
        var verts = new Vector3[(segs + 1) * 2];
        var norms = new Vector3[(segs + 1) * 2];
        var uvs = new Vector2[(segs + 1) * 2];
        var tris = new int[segs * 6];

        for (int i = 0; i <= segs; i++)
        {
            float t = (float)i / segs;
            float ang = t * Mathf.PI * 2f;
            float cx = Mathf.Cos(ang);
            float cz = Mathf.Sin(ang);
            Vector3 n = new Vector3(cx, (botR - topR) / height, cz).normalized;

            verts[i * 2 + 0] = new Vector3(cx * topR, 0f, cz * topR);
            verts[i * 2 + 1] = new Vector3(cx * botR, -height, cz * botR);
            norms[i * 2 + 0] = n;
            norms[i * 2 + 1] = n;
            uvs[i * 2 + 0] = new Vector2(t, 0f);
            uvs[i * 2 + 1] = new Vector2(t, 1f);
        }
        for (int i = 0; i < segs; i++)
        {
            int v = i * 2;
            tris[i * 6 + 0] = v;
            tris[i * 6 + 1] = v + 1;
            tris[i * 6 + 2] = v + 2;
            tris[i * 6 + 3] = v + 2;
            tris[i * 6 + 4] = v + 1;
            tris[i * 6 + 5] = v + 3;
        }
        mesh.vertices = verts;
        mesh.normals = norms;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateBounds();
        return mesh;
    }
}
