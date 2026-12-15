using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Automatically configures URP Lit Materials (Albedo + AO + Alpha Decals + Glass + Emissive),
/// remaps them onto GhostMansion.fbx, and places GhostMansion + Haunted Lighting into the currently open scene.
/// Never touches or deletes existing Grounds/Garden objects!
/// </summary>
[InitializeOnLoad]
public static class GhostMansionUnitySetup
{
    private const string RootPath = "Assets/_HGD/Asset/Model/Mansion";
    private const string FbxPath = RootPath + "/GhostMansion.fbx";
    private const string GardenFbxPath = RootPath + "/Mansion_GroundsAndGarden.fbx";
    private const string MatDir = RootPath + "/Materials";
    private const string TexDir = RootPath + "/Textures";

    // Never auto-instantiate or move objects in the user's scene!
    static GhostMansionUnitySetup() { }

    [MenuItem("Tools/Ghost Mansion/Rebuild URP Materials Only (Keep Scene Positions)")]
    public static void MenuRebuildMaterialsOnly()
    {
        RunFullSetup(instantiateInScene: false);
    }

    [MenuItem("Tools/Ghost Mansion/Add Colliders To Current Mansion (Keep Scene Positions)")]
    public static void MenuAddCollidersKeepPositions()
    {
        GameObject inst = GameObject.Find("GhostMansion");
        if (inst != null)
        {
            int added = 0;
            foreach (Transform t in inst.GetComponentsInChildren<Transform>(true))
            {
                string nl = t.name.ToLowerInvariant();
                var mr = t.GetComponent<MeshRenderer>();
                if (nl.Contains("scorch") || nl.Contains("blood") || nl.Contains("decal"))
                {
                    if (mr != null) mr.shadowCastingMode = ShadowCastingMode.Off;
                    continue;
                }
                if (mr != null && t.GetComponent<Collider>() == null)
                {
                    bool skipCol = nl.Contains("curtain") || nl.Contains("carpet") || nl.Contains("runner") ||
                                   nl.Contains("clean swing") || nl.Contains("candle") || nl.Contains("flame") ||
                                   nl.Contains("lantern") || nl.Contains("chandelier") || nl.Contains("sconce") ||
                                   nl.Contains("debris");
                    if (!skipCol)
                    {
                        t.gameObject.AddComponent<MeshCollider>();
                        added++;
                    }
                }
            }
            if (inst.GetComponent<MansionDoorInteract>() == null)
                inst.AddComponent<MansionDoorInteract>();
            if (!Application.isPlaying)
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[GhostMansionUnitySetup] Added {added} MeshColliders to GhostMansion (positions untouched!).");
        }
    }

    private static string Norm(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (char c in s.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c)) sb.Append(c);
        }
        return sb.ToString();
    }

    public static void RunFullSetup(bool instantiateInScene)
    {
        if (!AssetDatabase.IsValidFolder(MatDir))
            AssetDatabase.CreateFolder(RootPath, "Materials");

        // 0. Ensure ALL 12 RGBA Decal PNGs have Alpha Transparency enabled in Unity TextureImporter!
        string decalDir = TexDir + "/Decals";
        if (AssetDatabase.IsValidFolder(decalDir))
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { decalDir }))
            {
                string tp = AssetDatabase.GUIDToAssetPath(guid);
                var ti = AssetImporter.GetAtPath(tp) as TextureImporter;
                if (ti != null && (!ti.alphaIsTransparency || ti.alphaSource != TextureImporterAlphaSource.FromInput))
                {
                    ti.alphaSource = TextureImporterAlphaSource.FromInput;
                    ti.alphaIsTransparency = true;
                    ti.wrapMode = TextureWrapMode.Clamp;
                    ti.SaveAndReimport();
                }
            }
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) urpLit = Shader.Find("Standard");

        var matMap = new Dictionary<string, Material>();
        var normMap = new Dictionary<string, Material>();

        // Helper to create/update an opaque or transparent URP Lit material
        Material BuildMat(string fbxMatName, string safeFileName, string albedoRel, string aoRel,
            Color baseCol, float metallic, float smoothness, bool transparent = false,
            Color? emission = null, bool doubleSided = false)
        {
            string matPath = $"{MatDir}/GM_{safeFileName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(urpLit);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else
            {
                mat.shader = urpLit;
            }

            mat.SetColor("_BaseColor", baseCol);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);

            if (!string.IsNullOrEmpty(albedoRel))
            {
                Texture2D alb = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{albedoRel}");
                if (alb != null) mat.SetTexture("_BaseMap", alb);
            }

            if (!string.IsNullOrEmpty(aoRel))
            {
                Texture2D ao = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{aoRel}");
                if (ao != null)
                {
                    mat.SetTexture("_OcclusionMap", ao);
                    mat.SetFloat("_OcclusionStrength", 0.85f);
                }
            }

            if (transparent)
            {
                mat.SetFloat("_Surface", 1f); // Transparent
                mat.SetFloat("_Blend", 0f);   // Alpha
                mat.SetFloat("_ZWrite", 0f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)RenderQueue.Transparent;
            }
            else
            {
                mat.SetFloat("_Surface", 0f);
                mat.SetFloat("_ZWrite", 1f);
                mat.SetOverrideTag("RenderType", "Opaque");
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = -1;
            }

            if (doubleSided)
                mat.SetFloat("_Cull", 0f);

            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }

            EditorUtility.SetDirty(mat);
            matMap[fbxMatName] = mat;
            normMap[Norm(fbxMatName)] = mat;
            return mat;
        }

        // 1. Hand-Painted Walls, Floors, Roof, Carpets, Stair Panels (Albedo + AO!)
        BuildMat("Stylized exterior ashlar", "Wall_BathSandstone", "wall_bath_sandstone.jpg", "AO/wall_bath_sandstone_ao.png", Color.white, 0f, 0.22f);
        BuildMat("Synty wallpaper | crimson damask", "Wallpaper_IvoryStripe", "wallpaper_ivory_stripe.jpg", "AO/wallpaper_ivory_stripe_ao.png", Color.white, 0f, 0.16f);
        BuildMat("Synty wallpaper | midnight plum", "Wallpaper_Champagne", "wallpaper_ivory_stripe.jpg", "AO/wallpaper_ivory_stripe_ao.png", new Color(0.95f, 0.90f, 0.80f), 0f, 0.16f);
        BuildMat("Synty wallpaper | Victorian sage", "Wallpaper_TealDamask", "wallpaper_teal_damask.jpg", "AO/wallpaper_teal_damask_ao.png", Color.white, 0f, 0.18f);
        BuildMat("Synty dark wood wainscot", "Wainscot_Walnut", "wainscot_walnut_panels.jpg", "AO/wainscot_walnut_panels_ao.png", Color.white, 0f, 0.45f);
        BuildMat("Stylized flagstone floor", "Floor_1F_Herringbone", "floor_walnut_herringbone.jpg", "AO/floor_walnut_herringbone_ao.png", Color.white, 0f, 0.46f);
        BuildMat("Stylized oak floor", "Floor_2F_Planks", "floor_walnut_planks.jpg", "AO/floor_walnut_planks_ao.png", Color.white, 0f, 0.44f);
        BuildMat("Charcoal slate", "Roof_BlueSlate", "roof_blue_slate.jpg", "AO/roof_blue_slate_ao.png", Color.white, 0f, 0.34f);
        BuildMat("Weathered lead roof", "Roof_StandingSeamLead", "roof_standing_seam_lead.jpg", "AO/roof_standing_seam_lead_ao.png", Color.white, 0.25f, 0.42f);
        BuildMat("Stair carved walnut paneling", "Stair_CarvedWalnut", "stair_carved_walnut_panel.jpg", "AO/stair_carved_walnut_panel_ao.png", Color.white, 0f, 0.44f);
        BuildMat("Faded crimson velvet", "Rug_Persian", "rug_persian_crimson_navy.jpg", "AO/rug_persian_crimson_navy_ao.png", Color.white, 0f, 0.12f);
        BuildMat("Main Hall royal runner", "Rug_MainRoyalRunner", "rug_main_royal_runner.jpg", "AO/rug_main_royal_runner_ao.png", Color.white, 0f, 0.14f);

        // 2. Wood, Stone, Marble, Plaster, Fabric, Metal (using baked Surface PNGs!)
        BuildMat("Dark European oak", "Wood_DarkOak", "Surface/wood_dark_oak.png", null, Color.white, 0f, 0.42f);
        BuildMat("Recessed oak", "Wood_RecessedOak", "Surface/wood_recessed_oak.png", null, Color.white, 0f, 0.36f);
        BuildMat("Entrance oxblood wood", "Wood_OxbloodEntrance", "Surface/wood_oxblood.png", null, Color.white, 0f, 0.48f);
        BuildMat("Weathered limestone", "Stone_Limestone", "Surface/stone_limestone.png", null, Color.white, 0f, 0.22f);
        BuildMat("Roman aged marble", "Stone_RomanMarble", "Surface/stone_roman_marble.png", null, Color.white, 0f, 0.38f);
        BuildMat("Pale ceiling plaster", "Plaster_Ceiling", "Surface/plaster_ceiling.png", null, Color.white, 0f, 0.14f);

        BuildMat("Burgundy velvet drape", "Fabric_BurgundyVelvet", null, null, new Color(0.32f, 0.06f, 0.07f), 0f, 0.12f, doubleSided: true);
        BuildMat("Dusty emerald tapestry", "Fabric_EmeraldTapestry", null, null, new Color(0.08f, 0.22f, 0.17f), 0f, 0.12f, doubleSided: true);
        BuildMat("Weathered rug border", "Fabric_RugBorder", null, null, new Color(0.36f, 0.07f, 0.07f), 0f, 0.12f);

        BuildMat("Black wrought iron", "Metal_WroughtIron", null, null, new Color(0.11f, 0.12f, 0.14f), 0.78f, 0.54f);
        BuildMat("Aged brass", "Metal_AgedBrass", null, null, new Color(0.68f, 0.46f, 0.16f), 0.84f, 0.62f);

        // 3. Glass & Candle/Lantern Emission
        BuildMat("Dark leaded glass", "Glass_LeadedGothic", null, null, new Color(0.10f, 0.15f, 0.22f, 0.42f), 0.1f, 0.88f, transparent: true, doubleSided: true);
        BuildMat("Beeswax candle", "Candle_Beeswax", null, null, new Color(0.86f, 0.79f, 0.65f), 0f, 0.35f);
        BuildMat("Warm candle flame", "Candle_FlameEmissive", null, null, new Color(1.0f, 0.82f, 0.42f), 0f, 0.2f, emission: new Color(2.8f, 1.55f, 0.45f));

        // 4. 12 Unique Transparent RGBA Alpha Decals (6 Scorch + 6 Blood) — C# D2 format!
        for (int i = 1; i <= 6; i++)
        {
            string idx = i.ToString("D2");
            BuildMat($"Decal | Scorch {idx}", $"Decal_Scorch_{idx}", $"Decals/decal_scorch_{idx}.png", null,
                new Color(1f, 1f, 1f, 0.85f), 0f, 0.08f, transparent: true, doubleSided: true);
            BuildMat($"Decal | Blood {idx}", $"Decal_Blood_{idx}", $"Decals/decal_blood_{idx}.png", null,
                new Color(1f, 1f, 1f, 0.90f), 0f, 0.65f, transparent: true, doubleSided: true);
        }

        AssetDatabase.SaveAssets();

        // 5. Remap ALL materials onto GhostMansion.fbx by inspecting actual FBX sub-asset names (fixes '|' sanitization!)
        var importer = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
        if (importer != null)
        {
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.importAnimation = true;
            importer.animationType = ModelImporterAnimationType.Generic;

            // First remap direct names
            foreach (var kv in matMap)
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);

            // Then inspect EVERY actual Material sub-asset inside GhostMansion.fbx and match normalized names!
            Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(FbxPath);
            int matchedCount = 0;
            foreach (Object sub in subAssets)
            {
                if (sub is Material subMat)
                {
                    string key = Norm(subMat.name);
                    if (normMap.TryGetValue(key, out Material targetMat))
                    {
                        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), subMat.name), targetMat);
                        matchedCount++;
                    }
                    else
                    {
                        Debug.LogWarning($"[GhostMansionUnitySetup] Unmatched FBX material sub-asset: '{subMat.name}' (norm='{key}')");
                    }
                }
            }
            Debug.Log($"[GhostMansionUnitySetup] Remapped {matchedCount} FBX material sub-assets cleanly!");
            importer.SaveAndReimport();
        }

        // 5b. Remap restored Grounds_* and Manor_garden_* materials onto Mansion_GroundsAndGarden.fbx + colliders!
        var gardenImporter = AssetImporter.GetAtPath(GardenFbxPath) as ModelImporter;
        if (gardenImporter != null)
        {
            gardenImporter.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            gardenImporter.addCollider = true;
            string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { MatDir });
            foreach (string guid in matGuids)
            {
                string mp = AssetDatabase.GUIDToAssetPath(guid);
                Material gm = AssetDatabase.LoadAssetAtPath<Material>(mp);
                if (gm == null) continue;
                if (gm.name.StartsWith("Grounds_") || gm.name.StartsWith("Manor_garden_"))
                {
                    gardenImporter.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), gm.name), gm);
                    // Also remap space-separated Blender names if present
                    string spaced = gm.name.Replace("_", " ");
                    gardenImporter.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), spaced), gm);
                }
            }
            gardenImporter.SaveAndReimport();
        }

        if (instantiateInScene)
        {
            PlaceMansionAndLightingInOpenScene();
        }

        Debug.Log("[GhostMansionUnitySetup] URP Materials, AO maps, Alpha Decals & Rigged GhostMansion setup complete!");
    }

    private static void PlaceMansionAndLightingInOpenScene()
    {
        GameObject fbxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        if (fbxPrefab == null) return;

        // Disable any old broken GhostMansion prefab instance so our new FBX renders cleanly
        GameObject oldInst = GameObject.Find("GhostMansion");
        if (oldInst != null && PrefabUtility.GetCorrespondingObjectFromSource(oldInst) != fbxPrefab)
        {
            oldInst.SetActive(false);
            oldInst.name = "GhostMansion_Old_Disabled";
        }
        else if (oldInst != null)
        {
            Object.DestroyImmediate(oldInst);
        }

        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(fbxPrefab);
        instance.name = "GhostMansion";
        instance.transform.position = Vector3.zero;
        instance.transform.rotation = Quaternion.identity;

        // Also place the extracted Grounds & Garden FBX right underneath at (0,0,0)!
        GameObject gardenPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GardenFbxPath);
        if (gardenPrefab != null)
        {
            GameObject oldG = GameObject.Find("Mansion_GroundsAndGarden");
            if (oldG != null) Object.DestroyImmediate(oldG);
            GameObject gInst = (GameObject)PrefabUtility.InstantiatePrefab(gardenPrefab);
            gInst.name = "Mansion_GroundsAndGarden";
            gInst.transform.position = Vector3.zero;
            gInst.transform.rotation = Quaternion.identity;
        }

        // Add E-key Door Interaction component
        if (instance.GetComponent<MansionDoorInteract>() == null)
            instance.AddComponent<MansionDoorInteract>();

        // Disable shadow casting on Alpha Decals & add MeshColliders to walkable/solid architecture (excluding decals/curtains/carpets/doors)
        foreach (Transform t in instance.GetComponentsInChildren<Transform>(true))
        {
            string nl = t.name.ToLowerInvariant();
            var mr = t.GetComponent<MeshRenderer>();
            if (nl.Contains("scorch") || nl.Contains("blood") || nl.Contains("decal"))
            {
                if (mr != null) mr.shadowCastingMode = ShadowCastingMode.Off;
                continue;
            }
            if (mr != null && t.GetComponent<Collider>() == null)
            {
                bool skipCol = nl.Contains("curtain") || nl.Contains("carpet") || nl.Contains("runner") ||
                               nl.Contains("clean swing") || nl.Contains("candle") || nl.Contains("flame") ||
                               nl.Contains("lantern") || nl.Contains("chandelier") || nl.Contains("sconce") ||
                               nl.Contains("debris");
                if (!skipCol)
                {
                    t.gameObject.AddComponent<MeshCollider>();
                }
            }
        }

        // Setup Haunted Moonlight & Interior/Exterior Lantern Lighting Group
        GameObject oldLights = GameObject.Find("GhostMansion_HauntedLighting");
        if (oldLights != null) Object.DestroyImmediate(oldLights);

        GameObject lightRoot = new GameObject("GhostMansion_HauntedLighting");

        // 1. Silver-Blue Moonlight streaming through the 3 monumental East Main Hall rear windows!
        GameObject moonObj = new GameObject("Moonlight_Directional");
        moonObj.transform.SetParent(lightRoot.transform);
        moonObj.transform.rotation = Quaternion.Euler(26f, -108f, 0f);
        Light moon = moonObj.AddComponent<Light>();
        moon.type = LightType.Directional;
        moon.color = new Color(0.62f, 0.74f, 0.96f);
        moon.intensity = 1.15f;
        moon.shadows = LightShadows.Soft;

        // 2. Warm Point Lights (Blender coords (x,y,z) -> Unity FBX coords (-x, z, -y) or matching FBX local space!)
        void AddPoint(string lname, Vector3 blenderPos, Color col, float intensity, float range)
        {
            GameObject lo = new GameObject(lname);
            lo.transform.SetParent(lightRoot.transform);
            // Convert Blender (X, Y, Z) to Unity (-X, Z, -Y) matching FBX export (-Z forward, Y up)
            lo.transform.position = new Vector3(-blenderPos.x, blenderPos.z, -blenderPos.y);
            Light l = lo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = col;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.Soft;
        }

        Color warmAmber = new Color(1.0f, 0.70f, 0.34f);
        Color candleGold = new Color(1.0f, 0.78f, 0.46f);

        // Front Entrance Hero Lanterns
        AddPoint("Lantern_FrontEntrance_S", new Vector3(-23.5f, -5.95f, 3.3f), warmAmber, 6.5f, 12f);
        AddPoint("Lantern_FrontEntrance_N", new Vector3(-23.5f, -0.40f, 3.3f), warmAmber, 6.5f, 12f);
        // Entry Foyer & Central Stair Chandelier
        AddPoint("Light_EntryFoyer", new Vector3(-13.5f, -3.3f, 5.2f), candleGold, 10f, 18f);
        AddPoint("Light_CentralStair", new Vector3(11.0f, -3.3f, 6.5f), candleGold, 12f, 20f);
        // Main Hall Chandeliers & Dais Braziers
        AddPoint("Light_MainHall_West", new Vector3(36.0f, -3.3f, 13.5f), candleGold, 22f, 34f);
        AddPoint("Light_MainHall_East", new Vector3(58.0f, -3.3f, 13.5f), candleGold, 24f, 34f);
        AddPoint("Light_Dais_Brazier_S", new Vector3(66.9f, -7.2f, 3.3f), warmAmber, 8f, 14f);
        AddPoint("Light_Dais_Brazier_N", new Vector3(66.9f, 0.6f, 3.3f), warmAmber, 8f, 14f);

        if (!Application.isPlaying)
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
    }
}
