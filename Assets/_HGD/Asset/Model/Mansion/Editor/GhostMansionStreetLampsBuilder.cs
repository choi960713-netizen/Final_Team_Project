using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds weathered European Victorian cast-iron gas streetlamps and places 8 of them
/// sparingly and organically along the outer estate road & front gate approach.
/// Never moves GhostMansion or Mansion_GroundsAndGarden transforms!
/// </summary>
public static class GhostMansionStreetLampsBuilder
{
    private const string RootPath = "Assets/_HGD/Asset/Model/Mansion";

    [MenuItem("Tools/Ghost Mansion/Build European Street Lamps")]
    public static void BuildStreetLamps()
    {
        string matDir = RootPath + "/Materials";
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");

        // Aged weathered cast-iron material (reuse GM_Metal_WroughtIron if present, else create)
        var ironMat = AssetDatabase.LoadAssetAtPath<Material>(matDir + "/GM_Metal_WroughtIron.mat");
        if (ironMat == null)
        {
            ironMat = new Material(urpLit);
            ironMat.SetColor("_BaseColor", new Color(0.11f, 0.12f, 0.13f, 1f));
            ironMat.SetFloat("_Metallic", 0.65f);
            ironMat.SetFloat("_Smoothness", 0.30f);
            AssetDatabase.CreateAsset(ironMat, matDir + "/GM_StreetLamp_CastIron.mat");
        }

        // Warm glowing frosted gaslight glass material
        string glassMatPath = matDir + "/GM_StreetLamp_GasGlass.mat";
        var glassMat = AssetDatabase.LoadAssetAtPath<Material>(glassMatPath);
        if (glassMat == null)
        {
            glassMat = new Material(urpLit);
            AssetDatabase.CreateAsset(glassMat, glassMatPath);
        }
        else glassMat.shader = urpLit;
        glassMat.SetColor("_BaseColor", new Color(1.0f, 0.78f, 0.44f, 1f));
        glassMat.SetFloat("_Smoothness", 0.25f);
        glassMat.SetFloat("_Metallic", 0.0f);
        glassMat.EnableKeyword("_EMISSION");
        glassMat.SetColor("_EmissionColor", new Color(2.4f, 1.45f, 0.58f, 1f));
        EditorUtility.SetDirty(glassMat);

        // Dimmer dying gaslight glass for 2 eerie weathered lamps
        string dimGlassPath = matDir + "/GM_StreetLamp_GasGlassDim.mat";
        var dimGlassMat = AssetDatabase.LoadAssetAtPath<Material>(dimGlassPath);
        if (dimGlassMat == null)
        {
            dimGlassMat = new Material(urpLit);
            AssetDatabase.CreateAsset(dimGlassMat, dimGlassPath);
        }
        else dimGlassMat.shader = urpLit;
        dimGlassMat.SetColor("_BaseColor", new Color(0.75f, 0.55f, 0.30f, 1f));
        dimGlassMat.SetFloat("_Smoothness", 0.20f);
        dimGlassMat.EnableKeyword("_EMISSION");
        dimGlassMat.SetColor("_EmissionColor", new Color(1.15f, 0.62f, 0.22f, 1f));
        EditorUtility.SetDirty(dimGlassMat);

        var oldRoot = GameObject.Find("Mansion_OuterRoad_StreetLamps");
        if (oldRoot != null) Object.DestroyImmediate(oldRoot);
        var root = new GameObject("Mansion_OuterRoad_StreetLamps");

        // 8 thoughtfully spaced lamps along the outer gravel road (X ~ 59.5..71.6) & front gate apron
        var placements = new (string name, float x, float z, float yaw, float leanX, float leanZ, bool dim, bool castShadow)[]
        {
            ("StreetLamp_FrontApron_N", 58.6f,  -8.2f,  15f,  0.0f,  0.0f, false, true),
            ("StreetLamp_FrontApron_S", 58.6f,   8.2f, -12f,  0.0f,  0.8f, false, true),
            ("StreetLamp_NorthRoad_1",  71.5f, -24.5f, 180f,  1.2f, -0.5f, false, false),
            ("StreetLamp_NorthRoad_2",  59.4f, -47.0f,   5f, -2.2f,  1.4f, true,  false),
            ("StreetLamp_NorthGate",    71.4f, -69.5f, 175f,  0.0f,  0.0f, false, false),
            ("StreetLamp_SouthRoad_1",  71.5f,  24.5f, 185f, -1.6f,  0.8f, false, false),
            ("StreetLamp_SouthRoad_2",  59.4f,  41.5f,  -8f,  1.8f, -1.2f, true,  false),
            ("StreetLamp_SouthGate",    71.4f,  52.0f, 170f,  0.0f,  0.0f, false, false),
        };

        var flickerType = System.Type.GetType("HauntedLightFlicker, Assembly-CSharp");

        foreach (var p in placements)
        {
            float groundY = 0f;
            if (Physics.Raycast(new Vector3(p.x, 18f, p.z), Vector3.down, out RaycastHit hit, 35f))
                groundY = hit.point.y;

            var lamp = new GameObject(p.name);
            lamp.transform.SetParent(root.transform);
            lamp.transform.position = new Vector3(p.x, groundY - 0.02f, p.z);
            lamp.transform.rotation = Quaternion.Euler(p.leanX, p.yaw, p.leanZ);

            // Helper to add primitive part
            void Part(string pname, PrimitiveType pt, Vector3 lp, Vector3 ls, Vector3 lr, Material mat, bool shadow)
            {
                var g = GameObject.CreatePrimitive(pt);
                g.name = pname;
                g.transform.SetParent(lamp.transform, false);
                g.transform.localPosition = lp;
                g.transform.localScale = ls;
                g.transform.localRotation = Quaternion.Euler(lr);
                var col = g.GetComponent<Collider>();
                if (col != null) Object.DestroyImmediate(col);
                var mr = g.GetComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
                mr.receiveShadows = true;
            }

            // 1. Stepped Victorian cast-iron plinth & molded base
            Part("Plinth_Bottom", PrimitiveType.Cylinder, new Vector3(0f, 0.14f, 0f), new Vector3(0.46f, 0.14f, 0.46f), Vector3.zero, ironMat, true);
            Part("Plinth_Mid",    PrimitiveType.Cylinder, new Vector3(0f, 0.52f, 0f), new Vector3(0.32f, 0.28f, 0.32f), Vector3.zero, ironMat, true);
            Part("Plinth_Collar", PrimitiveType.Cylinder, new Vector3(0f, 0.84f, 0f), new Vector3(0.36f, 0.05f, 0.36f), Vector3.zero, ironMat, true);
            Part("Plinth_Taper",  PrimitiveType.Cylinder, new Vector3(0f, 1.04f, 0f), new Vector3(0.24f, 0.16f, 0.24f), Vector3.zero, ironMat, true);

            // 2. Slender fluted cast-iron column + decorative collars + ladder rest crossbar
            Part("Pole_Main",     PrimitiveType.Cylinder, new Vector3(0f, 2.72f, 0f), new Vector3(0.14f, 1.56f, 0.14f), Vector3.zero, ironMat, true);
            Part("Pole_MidRing",  PrimitiveType.Cylinder, new Vector3(0f, 2.40f, 0f), new Vector3(0.20f, 0.04f, 0.20f), Vector3.zero, ironMat, true);
            Part("Pole_TopRing",  PrimitiveType.Cylinder, new Vector3(0f, 4.18f, 0f), new Vector3(0.24f, 0.05f, 0.24f), Vector3.zero, ironMat, true);
            Part("Ladder_Bar",    PrimitiveType.Cylinder, new Vector3(0f, 3.88f, 0f), new Vector3(0.05f, 0.42f, 0.05f), new Vector3(0f, 0f, 90f), ironMat, true);
            Part("Ladder_KnobL",  PrimitiveType.Sphere,   new Vector3(-0.42f, 3.88f, 0f), new Vector3(0.09f, 0.09f, 0.09f), Vector3.zero, ironMat, true);
            Part("Ladder_KnobR",  PrimitiveType.Sphere,   new Vector3( 0.42f, 3.88f, 0f), new Vector3(0.09f, 0.09f, 0.09f), Vector3.zero, ironMat, true);

            // 3. Ornate lantern cradle & 4 diagonal iron ribs
            Part("Cradle_Base",   PrimitiveType.Cylinder, new Vector3(0f, 4.34f, 0f), new Vector3(0.34f, 0.04f, 0.34f), Vector3.zero, ironMat, true);
            for (int r = 0; r < 4; r++)
            {
                float ang = r * 90f + 45f;
                float rad = ang * Mathf.Deg2Rad;
                Vector3 ribPos = new Vector3(Mathf.Cos(rad) * 0.22f, 4.70f, Mathf.Sin(rad) * 0.22f);
                Part("Rib_" + r, PrimitiveType.Cube, ribPos, new Vector3(0.035f, 0.68f, 0.035f), new Vector3(0f, -ang, 0f), ironMat, true);
            }

            // 4. Warm glowing frosted lantern glass
            Part("Lantern_Glass", PrimitiveType.Cylinder, new Vector3(0f, 4.68f, 0f), new Vector3(0.42f, 0.31f, 0.42f), Vector3.zero, p.dim ? dimGlassMat : glassMat, false);

            // 5. Stepped Victorian iron lantern hood & spire finial
            Part("Hood_Rim",      PrimitiveType.Cylinder, new Vector3(0f, 5.04f, 0f), new Vector3(0.58f, 0.035f, 0.58f), Vector3.zero, ironMat, true);
            Part("Hood_Lower",    PrimitiveType.Cylinder, new Vector3(0f, 5.14f, 0f), new Vector3(0.42f, 0.08f, 0.42f), Vector3.zero, ironMat, true);
            Part("Hood_Upper",    PrimitiveType.Cylinder, new Vector3(0f, 5.26f, 0f), new Vector3(0.24f, 0.07f, 0.24f), Vector3.zero, ironMat, true);
            Part("Hood_Finial",   PrimitiveType.Cylinder, new Vector3(0f, 5.44f, 0f), new Vector3(0.06f, 0.14f, 0.06f), Vector3.zero, ironMat, true);
            Part("Hood_Ball",     PrimitiveType.Sphere,   new Vector3(0f, 5.34f, 0f), new Vector3(0.11f, 0.11f, 0.11f), Vector3.zero, ironMat, true);

            // 6. Slender capsule collider so players can't walk through the lamp post
            var cap = lamp.AddComponent<CapsuleCollider>();
            cap.center = new Vector3(0f, 2.5f, 0f);
            cap.radius = 0.22f;
            cap.height = 5.0f;

            // 7. Warm haunted gaslight PointLight
            var lgo = new GameObject("GasLight");
            lgo.transform.SetParent(lamp.transform, false);
            lgo.transform.localPosition = new Vector3(0f, 4.62f, 0f);
            var light = lgo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = p.dim ? new Color(1.0f, 0.60f, 0.24f, 1f) : new Color(1.0f, 0.70f, 0.36f, 1f);
            light.intensity = p.dim ? 6.5f : 12.5f;
            light.range = p.dim ? 14f : 19f;
            light.shadows = p.castShadow ? LightShadows.Soft : LightShadows.None;
            light.shadowStrength = 0.78f;

            if (flickerType != null)
                lgo.AddComponent(flickerType);
        }

        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
            EditorSceneManager.SaveOpenScenes();
        Debug.Log($"[GhostMansionStreetLampsBuilder] Placed {placements.Length} European Victorian streetlamps along the outer road!");
    }
}
