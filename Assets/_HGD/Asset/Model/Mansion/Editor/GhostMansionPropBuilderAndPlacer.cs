#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using KTS;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// Builds URP materials & normalized prefabs in Assets/_HGD/Prefabs/MansionPropPrefabs
/// for all antique MansionProps (excluding modern props) + 40 newly modeled Victorian/Gothic
/// horror interior FBXs in Assets/_HGD/Asset/Model/MansionProps/Interior, and populates
/// every 1F & 2F room, hall, and corridor according to the horror mansion floorplan.
/// Automatically respects door swing clearances and KTS.ItemSpawnPoint overlap boxes.
/// </summary>
[InitializeOnLoad]
public static class GhostMansionPropBuilderAndPlacer
{
    private const string BuildVersion = "v1_20261216_haunted_mansion";
    private const string PropsRootPath = "Assets/_HGD/Asset/Model/MansionProps";
    private const string InteriorFbxDir = PropsRootPath + "/Interior";
    private const string PropMatDir = PropsRootPath + "/Materials";
    private const string PrefabOutDir = "Assets/_HGD/Prefabs/MansionPropPrefabs";
    private const string StampFile = PrefabOutDir + "/_BuildStamp.txt";
    private const string SceneRootName = "Mansion_Interior_Props_Root";

    // Modern props explicitly excluded per horror Victorian mansion art direction
    private static readonly HashSet<string> ExcludedModernProps = new(StringComparer.OrdinalIgnoreCase)
    {
        "ScatteredBooks", "TrashBag",
        "AntiqueTelephoneClock"
    };

    // Wall-mounted props (pivot at back-center Z = minZ, facing +Z into room)
    private static readonly HashSet<string> WallMountedProps = new(StringComparer.OrdinalIgnoreCase)
    {
        "FramedPortrait",
        "FancyPictureFrame_M",
        "DressingMirror",
        "WallClock",
        "TornTapestryBanner_Gothic",
        "ButlerKeyCabinet_Antique"
    };

    // Existing wall frames whose canvas faces -Z in raw FBX and need 180Y flip to face +Z
    private static readonly HashSet<string> Flip180WallProps = new(StringComparer.OrdinalIgnoreCase)
    {
        "FramedPortrait",
        "FancyPictureFrame_M"
    };

    // Ceiling/corner hanging props (pivot at top maxY = 0)
    private static readonly HashSet<string> CeilingProps = new(StringComparer.OrdinalIgnoreCase)
    {
        "WroughtIronChandelier",
        "CobwebCluster_Corner"
    };

    // Small tabletop / floor clutter props that should NOT block player movement or NavMesh
    private static readonly HashSet<string> NonBlockingProps = new(StringComparer.OrdinalIgnoreCase)
    {
        "AntiqueBinoculars", "AntiqueBottle", "AntiqueMetalJug", "BrassGoblet",
        "CeramicJug", "CeramicUrn", "CeramicVase_Round", "OilLamp_Victorian",
        "PorcelainHorse", "SilverTeapotSet", "StoneCatStatue", "TableCandle",
        "WoodenLantern", "BookEncyclopediaSet", "FallenPillows", "OldWoodenBroom",
        "OpenLeatherJournal", "SmallWoodenBox_Scrap",
        "StoneRubble_M", "StoneRubble_S", "WoodenBucket_Old",
        "BanquetPlaceSetting_Candelabra", "CastIronCauldronPot_Set",
        "RottenFoodBasket_Wicker", "TinBucket_MopSet", "LaundryBasket_Linens",
        "OverturnedChair_Broken", "CobwebCluster_Corner", "TornTapestryBanner_Gothic",
        "FramedPortrait", "FancyPictureFrame_M", "DressingMirror", "WallClock",
        "ButlerKeyCabinet_Antique", "BrassVase_Tall", "Bust_MarbleRenaissance"
    };

    private enum WallSide { North, South, East, West }

    // Known 1F & 2F doorway centers in Blender (bx, by, halfWidth) to keep clear
    private static readonly (float bx, float by, float floorZ, float clearR)[] DoorClearances =
    {
        // 1F doors
        (-22.57f, -3.17f, 0.02f, 2.8f), (-6.20f, -3.31f, 0.02f, 2.8f),
        (9.43f, -41.20f, 0.02f, 2.5f), (9.43f, 34.98f, 0.02f, 2.5f),
        (18.66f, -18.13f, 0.02f, 2.4f), (18.66f, 10.93f, 0.02f, 2.4f),
        (23.10f, -39.93f, 0.02f, 2.5f), (23.10f, 33.04f, 0.02f, 2.5f),
        (39.99f, -36.70f, 0.02f, 2.5f), (39.99f, 29.45f, 0.02f, 2.4f),
        (46.00f, 54.40f, 0.02f, 2.1f), (46.00f, 63.90f, 0.02f, 2.1f),
        (60.00f, 60.40f, 0.02f, 2.1f),
        (33.18f, -42.38f, 0.02f, 2.5f), (46.08f, -42.38f, 0.02f, 2.5f),
        (57.25f, -42.38f, 0.02f, 2.5f), (66.17f, -42.38f, 0.02f, 2.5f),
        (32.78f, -30.82f, 0.02f, 4.2f), (0.78f, 16.93f, 0.02f, 2.5f),
        (32.78f, 23.92f, 0.02f, 4.2f), (32.74f, 35.48f, 0.02f, 2.5f),
        (53.92f, 35.48f, 0.02f, 2.5f), (66.31f, 35.48f, 0.02f, 2.5f),
        (37.90f, 48.25f, 0.02f, 2.1f), (66.70f, 48.25f, 0.02f, 2.1f),
        (40.35f, 57.25f, 0.02f, 2.1f), (50.35f, 57.25f, 0.02f, 2.1f),
        (68.35f, 57.25f, 0.02f, 2.1f), (0.75f, -23.83f, 0.02f, 2.5f),
        // 2F doors
        (-4.42f, -3.20f, 8.05f, 2.5f), (9.43f, -36.20f, 8.05f, 2.3f),
        (9.43f, -14.85f, 8.05f, 2.3f), (9.43f, 9.25f, 8.05f, 2.3f),
        (9.43f, 28.80f, 8.05f, 2.3f), (46.20f, 58.70f, 8.05f, 2.1f),
        (58.06f, 56.20f, 8.05f, 2.1f), (28.60f, -42.38f, 8.05f, 2.1f),
        (51.80f, -42.38f, 8.05f, 2.1f), (64.70f, -42.38f, 8.05f, 2.1f),
        (3.95f, -25.86f, 8.05f, 2.3f), (3.95f, 18.99f, 8.05f, 2.3f),
        (28.60f, 35.48f, 8.05f, 2.1f), (51.80f, 35.48f, 8.05f, 2.1f),
        (64.70f, 35.48f, 8.05f, 2.1f), (38.50f, 48.25f, 8.05f, 2.1f),
        (49.40f, 48.25f, 8.05f, 2.1f), (65.50f, 48.25f, 8.05f, 2.1f),
    };

    static GhostMansionPropBuilderAndPlacer()
    {
        EditorApplication.delayCall += AutoRunOnceIfNeeded;
    }

    private static void AutoRunOnceIfNeeded()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var gm = GameObject.Find("GhostMansion");
        if (gm == null) return;

        string stampFull = Path.GetFullPath(StampFile);
        bool stampMatches = File.Exists(stampFull) && File.ReadAllText(stampFull).Trim() == BuildVersion;
        bool sceneHasRoot = GameObject.Find(SceneRootName) != null;

        if (!stampMatches || !sceneHasRoot)
        {
            BuildPrefabsAndPopulateScene();
        }
    }

    [MenuItem("Tools/Ghost Mansion/Build Prefabs & Populate All Mansion Interior Props")]
    public static void BuildPrefabsAndPopulateScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[GhostMansionPropBuilderAndPlacer] Exit Play Mode first.");
            return;
        }

        EnsureFolders();
        var matDict = SetupMaterialsAndRemapNewProps();
        var prefabs = BuildAllPropPrefabs(matDict);
        int placedCount = PopulateMansionScene(prefabs);
        placedCount += FurnishRooms();

        File.WriteAllText(Path.GetFullPath(StampFile), BuildVersion);
        AssetDatabase.ImportAsset(StampFile);
        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
            EditorSceneManager.SaveOpenScenes();

        Debug.Log($"[GhostMansionPropBuilderAndPlacer] SUCCESS: Built {prefabs.Count} prefabs in {PrefabOutDir} and placed {placedCount} haunted mansion props & atmosphere items!");
    }

    private static void EnsureFolders()
    {
        if (!AssetDatabase.IsValidFolder("Assets/_HGD/Prefabs"))
            AssetDatabase.CreateFolder("Assets/_HGD", "Prefabs");
        if (!AssetDatabase.IsValidFolder(PrefabOutDir))
            AssetDatabase.CreateFolder("Assets/_HGD/Prefabs", "MansionPropPrefabs");
    }

    private static Dictionary<string, Material> SetupMaterialsAndRemapNewProps()
    {
        var dict = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { PropMatDir }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m != null && !dict.ContainsKey(m.name))
                dict[m.name] = m;
        }

        Material templateWalnut = AssetDatabase.LoadAssetAtPath<Material>(PropMatDir + "/MP_Walnut_Carved.mat");
        Material templateMarble = AssetDatabase.LoadAssetAtPath<Material>(PropMatDir + "/MP_Marble_Aged.mat");
        Material templateCloth  = AssetDatabase.LoadAssetAtPath<Material>(PropMatDir + "/MP_Cloth_Shroud.mat");
        Material templatePorc   = AssetDatabase.LoadAssetAtPath<Material>(PropMatDir + "/MP_Porcelain_Cracked.mat");
        Material templateIron   = AssetDatabase.LoadAssetAtPath<Material>(PropMatDir + "/MP_Iron_Wrought.mat");

        Material EnsureDerivedMat(string name, Material source, Color tint, float metallic, float smoothness)
        {
            string path = $"{PropMatDir}/{name}.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = source != null
                    ? new Material(source)
                    : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                m.name = name;
                AssetDatabase.CreateAsset(m, path);
            }
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
            if (m.HasProperty("_Color")) m.SetColor("_Color", tint);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(m);
            dict[name] = m;
            return m;
        }

        EnsureDerivedMat("MP_Brick_Sooty", templateMarble != null ? templateMarble : templateWalnut, new Color(0.32f, 0.16f, 0.13f, 1f), 0.02f, 0.18f);
        EnsureDerivedMat("MP_Ivory_Aged", templatePorc != null ? templatePorc : templateWalnut, new Color(0.86f, 0.80f, 0.65f, 1f), 0.0f, 0.48f);
        EnsureDerivedMat("MP_Rotten_Organic", templateMarble != null ? templateMarble : templateWalnut, new Color(0.16f, 0.13f, 0.08f, 1f), 0.0f, 0.28f);
        EnsureDerivedMat("MP_Zinc_Tarnished", templateIron != null ? templateIron : templateWalnut, new Color(0.46f, 0.49f, 0.51f, 1f), 0.62f, 0.30f);
        EnsureDerivedMat("MP_Burlap_Dirty", templateCloth != null ? templateCloth : templateWalnut, new Color(0.48f, 0.39f, 0.26f, 1f), 0.0f, 0.12f);

        // Translucent dusty cobweb material
        string cobPath = PropMatDir + "/MP_Cobweb_Dusty.mat";
        Material cobMat = AssetDatabase.LoadAssetAtPath<Material>(cobPath);
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) urpLit = Shader.Find("Standard");
        if (cobMat == null)
        {
            cobMat = new Material(urpLit) { name = "MP_Cobweb_Dusty" };
            AssetDatabase.CreateAsset(cobMat, cobPath);
        }
        cobMat.shader = urpLit;
        cobMat.SetColor("_BaseColor", new Color(0.76f, 0.75f, 0.72f, 0.30f));
        cobMat.SetFloat("_Metallic", 0f);
        cobMat.SetFloat("_Smoothness", 0.05f);
        cobMat.SetFloat("_Surface", 1f);
        cobMat.SetFloat("_Blend", 0f);
        cobMat.SetFloat("_ZWrite", 0f);
        cobMat.SetFloat("_Cull", 0f);
        cobMat.SetOverrideTag("RenderType", "Transparent");
        cobMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        cobMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        cobMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        cobMat.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(cobMat);
        dict["MP_Cobweb_Dusty"] = cobMat;

        AssetDatabase.SaveAssets();

        // Remap all custom Interior FBX models
        if (AssetDatabase.IsValidFolder(InteriorFbxDir))
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { InteriorFbxDir }))
            {
                string fbxPath = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
                if (importer == null) continue;

                bool dirty = false;
                if (importer.materialImportMode != ModelImporterMaterialImportMode.ImportStandard)
                {
                    importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                    dirty = true;
                }
                if (importer.importAnimation)
                {
                    importer.importAnimation = false;
                    dirty = true;
                }

                Object[] subs = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
                var existingMap = importer.GetExternalObjectMap();
                foreach (Object sub in subs)
                {
                    if (sub is Material subMat)
                    {
                        string cleanName = subMat.name;
                        int dot = cleanName.IndexOf('.');
                        if (dot > 0) cleanName = cleanName.Substring(0, dot);

                        if (dict.TryGetValue(cleanName, out Material targetMat))
                        {
                            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), subMat.name);
                            if (!existingMap.TryGetValue(id, out Object cur) || cur != targetMat)
                            {
                                importer.AddRemap(id, targetMat);
                                dirty = true;
                            }
                        }
                    }
                }

                if (dirty)
                    importer.SaveAndReimport();
            }
        }

        return dict;
    }

    private const string RoomPlan = "Assets/_HGD/Asset/Model/Mansion/Editor/RoomFurnishings.csv";

    // 타일과 러그는 바닥과 벽을 따라가는 장식 면이므로 이동 충돌을 만들지 않는다.
    private static void BuildFinish(string name, string model, string texture)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(PropMatDir + "/MP_Rug_Persian.mat");
        if (texture != null)
        {
            string path = PropMatDir + "/" + (name == "SillDado" ? "SillGlaze" : texture) + ".mat";
            mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(PropsRootPath + "/Textures/" + texture + ".png"));
                mat.SetFloat("_Smoothness", 0.32f);
                mat.SetFloat("_Cull", 0);
                if (name == "SillDado") mat.SetTextureScale("_BaseMap", new Vector2(.84f, 2.21f / 3.28f));
                AssetDatabase.CreateAsset(mat, path);
            }
        }
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(InteriorFbxDir + "/" + model + ".fbx");
        var root = new GameObject(name);
        try
        {
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(asset, root.transform);
            visual.GetComponentInChildren<MeshRenderer>().sharedMaterial = mat;
            PrefabUtility.SaveAsPrefabAsset(root, PrefabOutDir + "/" + name + ".prefab");
        }
        finally { Object.DestroyImmediate(root); }
    }

    // 배치표는 Blender 기준 방 이름, 프리팹, X/Y/Z, 회전각, Unity XYZ 배율 순서다.
    // 새 조각 가구의 색상은 FBX 재질 이름과 일치시킨다.
    private static void EnsureEstateMaterials()
    {
        var shader = Shader.Find("HGD/MansionProps/StylizedLowPolyURP");
        if (!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidOperationException("Prop shader unavailable.");
        var colors = new Dictionary<string, string>
        {
            { "Steel", "#536172" },
            { "Shade", "#242836" },
            { "Silver", "#9da6ac" },
            { "Gold", "#c09350" },
            { "OldGold", "#896038" },
            { "Black", "#151319" },
            { "Oak", "#583427" },
            { "Wood", "#351e1c" },
            { "Cut", "#a97b54" },
            { "Burgundy", "#622535" },
            { "Red", "#ad3a32" },
            { "Ivory", "#e6d5b4" },
            { "Jade", "#285859" },
            { "Felt", "#185546" },
            { "Blue", "#284d7b" },
            { "Honey", "#cd8731" },
            { "Bone", "#c5ac83" },
            { "Stone", "#49404a" },
            { "Green", "#385148" },
        };
        foreach (var pair in colors)
        {
            var path = PropMatDir + "/Estate_" + pair.Key + ".mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path)) continue;
            ColorUtility.TryParseHtmlString(pair.Value, out var tint);
            var material = new Material(shader);
            bool metal = pair.Key == "Steel" || pair.Key == "Silver" || pair.Key.EndsWith("Gold");
            material.SetColor("_BaseColor", tint);
            material.SetFloat("_Metallic", metal ? .67f : .04f);
            material.SetFloat("_Smoothness", metal ? .53f : .24f);
            material.SetFloat("_RimStrength", metal ? .22f : .06f);
            material.SetFloat("_Saturation", 1.06f);
            AssetDatabase.CreateAsset(material, path);
        }
        foreach (var tile in new[] { "SculleryOchre", "VerdigrisGlaze", "SillGlaze" })
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(PropMatDir + "/" + tile + ".mat");
            if (!mat || mat.shader == shader) continue;
            mat.shader = shader;
            mat.SetFloat("_Cull", 0);
            mat.SetFloat("_RimStrength", .015f);
            mat.SetFloat("_Smoothness", .19f);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssetIfDirty(mat);
        }
    }

    public static int FurnishRooms()
    {
        var scene = EditorSceneManager.GetActiveScene();
        var mansion = GameObject.Find("GhostMansion");
        var root = GameObject.Find(SceneRootName);
        if (!root || !mansion || scene.path != "Assets/MainScene.unity" || Application.isPlaying)
            throw new InvalidOperationException("Open MainScene in edit mode.");
        EnsureEstateMaterials();
        var mats = new Dictionary<string, Material>();
        foreach (string id in AssetDatabase.FindAssets("t:Material", new[] { PropMatDir }))
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(id));
            if (m) mats[m.name] = m;
        }
        BuildAllPropPrefabs(mats, true);
        BuildFinish("GlazedDado", "GlazedDado", "VerdigrisGlaze");
        BuildFinish("SillDado", "GlazedDado", "VerdigrisGlaze");
        BuildFinish("SculleryDado", "GlazedDado", "SculleryOchre");
        BuildFinish("AntiqueRug", "AntiqueRug", null);
        // 패킹된 오염 마스크는 색상 보정 없이 읽는다.
        const string dir = "Assets/_HGD/Asset/Model/MansionProps";
        const string mapPath = dir + "/Textures/EstatePatina.png";
        var importer = AssetImporter.GetAtPath(mapPath) as TextureImporter;
        if (importer && (importer.sRGBTexture || importer.wrapMode != TextureWrapMode.Repeat))
        {
            importer.sRGBTexture = false;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.SaveAndReimport();
        }
        var patina = AssetDatabase.LoadAssetAtPath<Texture2D>(mapPath);
        if (!patina) throw new InvalidOperationException(mapPath);
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[]{ dir + "/Materials" }))
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            if (!mat || mat.shader.name != "HGD/MansionProps/StylizedLowPolyURP") continue;
            bool steel = mat.name == "Estate_Steel" || mat.name == "Estate_Shade" || mat.name == "Estate_Silver";
            mat.SetTexture("_PatinaMap", patina);
            mat.SetFloat("_Ferrous", steel ? 1f : 0f);
            mat.SetFloat("_Wear", mat.name.Contains("Portrait") ? .48f : steel ? .87f : .78f);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssetIfDirty(mat);
        }
        var placements = new List<(string room, GameObject model, Vector3 pos, Quaternion rot, Vector3 scale)>();
        var rooms = new HashSet<string>();
        foreach (var line in File.ReadAllLines(RoomPlan))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var row = line.Split(',');
            float Read(int i) => float.Parse(row[i], System.Globalization.CultureInfo.InvariantCulture);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabOutDir + "/" + row[1] + ".prefab");
            if (!prefab) throw new InvalidOperationException(row[1]);
            var pos = mansion.transform.TransformPoint(-Read(2), Read(4), -Read(3));
            var rot = mansion.transform.rotation * Quaternion.Euler(0, Read(5), 0);
            placements.Add((row[0], prefab, pos, rot, new Vector3(Read(6), Read(7), Read(8))));
            if (!row[0].Contains("Corridor") && !row[0].Contains("GrandHall")) rooms.Add(row[0]);
        }
        if (rooms.Count != 24) throw new InvalidOperationException("Incomplete floor plan");
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Furnish mansion rooms");
        try
        {
            foreach (Transform room in root.transform)
            {
                for (int i = room.childCount - 1; i >= 0; i--)
                {
                    var item = room.GetChild(i).gameObject;
                    string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(item);
                    if (!ExcludedModernProps.Contains(item.name) && (string.IsNullOrEmpty(path) || !path.StartsWith(PrefabOutDir + "/"))) continue;
                    // 복도와 현관도 같은 배치표로 관리해 이전 소품이 다시 생기지 않게 한다.
                    if (rooms.Contains(room.name) || room.name.Contains("Corridor") || room.name.Contains("GrandHall"))
                        Undo.DestroyObjectImmediate(item);
                }
            }
            int artIndex = 0;
            // 같은 원본 액자도 씬에서는 한 작품씩만 사용한다. FBX별 캔버스 UV 범위를 0~1로 맞춘다.
            void HangPainting(GameObject frame)
            {
                string n = frame.name;
                if (!n.StartsWith("RE_Portrait_") && !n.StartsWith("ArtistEasel_")) return;
                string id = "Oil" + (artIndex++).ToString("D3");
                var image = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/Textures/Gallery/" + id + ".png");
                if (!image) throw new InvalidOperationException(id);
                var r = frame.GetComponentInChildren<MeshRenderer>();
                var slots = r.sharedMaterials;
                int slot = Array.FindIndex(slots, v => v.name.StartsWith("MP_Art_") || v.name == "MP_Oil_Portrait");
                if (slot < 0) throw new InvalidOperationException(n);
                var file = dir + "/Materials/" + id + ".mat";
                var painting = AssetDatabase.LoadAssetAtPath<Material>(file);
                if (!painting)
                {
                    painting = new Material(slots[slot]) { name = id };
                    AssetDatabase.CreateAsset(painting, file);
                }
                Vector2 halfUV = n.Contains("Castle") ? new Vector2(.734f,.459f) :
                    n.Contains("Simmons") ? new Vector2(.432f,.679f) :
                    n.Contains("Misty") ? new Vector2(.610f,.418f) :
                    n.Contains("Lady") ? new Vector2(.390f,.597f) :
                    n.Contains("StillLife") ? new Vector2(.501f,.377f) :
                    n.Contains("Stormy") ? new Vector2(.666f,.432f) : new Vector2(.297f,.379f);
                var scale = new Vector2(.495f / halfUV.x,.495f / halfUV.y);
                painting.SetTexture("_BaseMap", image);
                painting.SetTextureScale("_BaseMap", scale);
                painting.SetTextureOffset("_BaseMap", new Vector2(.5f,.5f - (n.StartsWith("Artist") ? 1.091f*scale.y : 0f)));
                painting.SetColor("_BaseColor", Color.white);
                painting.SetFloat("_Wear", .38f);
                painting.SetFloat("_Saturation", .87f);
                painting.SetFloat("_Smoothness", .09f);
                painting.SetFloat("_RimStrength", .015f);
                painting.SetFloat("_BumpScale",0);
                painting.SetColor("_EmissionColor", Color.black);
                EditorUtility.SetDirty(painting);
                AssetDatabase.SaveAssetIfDirty(painting);
                slots[slot] = painting;
                for(int j=0;j<slots.Length;j++)
                    if (slots[j].name == "MP_Brass_Antique" && mats.TryGetValue("Estate_Oak",out var wood)) slots[j]=wood;
                r.sharedMaterials = slots;
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);
            }
            // 방과 위치가 같으면 다시 생성해도 같은 천·유약·목재를 사용한다.
            void FinishVariant(GameObject item, string room, Vector3 at)
            {
                string name = item.name;
                if (!name.StartsWith("RE_Estate_") && !name.Contains("Bookcase") && !name.Contains("Shelf")) return;
                if (name.Contains("Mirror") || name.Contains("Buckled") || name.Contains("Scuff")) return;
                var renderer = item.GetComponentInChildren<MeshRenderer>();
                if (!renderer) return;
                var slots = renderer.sharedMaterials;
                int seed = Mathf.RoundToInt(at.x*39f + at.z*71f);
                foreach(char c in room) seed = unchecked(seed*31 + c);
                int v = (seed & 0x7fffffff)%17;
                string[] cloth = {"Burgundy","Jade","Blue","Green","Stone","Burgundy","Shade","Oak"};
                string[] woods = {"Wood","Oak","Black","Wood","Oak"};
                string[] glazes = {"Blue","Jade","Bone","Burgundy","Green","Stone","Shade"};
                bool pottery = name.Contains("Vessel") || name.Contains("Urn") || name.Contains("Faience") || name.Contains("LooseRuin");
                bool fabric = name.Contains("Seat") || name.Contains("Chair") || name.Contains("CastDown") || name.Contains("Pew") || name.Contains("Quilt") || name.Contains("Cases") || name.Contains("Codex");
                bool changed = false;
                for(int j=0;j<slots.Length;j++)
                {
                    var key=slots[j].name;
                    string next=null;
                    if (pottery && (key=="Estate_Blue" || key=="Estate_Jade" || key=="Estate_Burgundy" || key=="Estate_Cut"))
                        next="Estate_"+glazes[(v+2*j)%glazes.Length];
                    else if (fabric && (key=="Estate_Burgundy" || key=="Estate_Jade" || key=="Estate_Green" || key=="Estate_Blue" || (key=="Estate_Bone" && name.Contains("Quilt"))))
                        next="Estate_"+cloth[(v+j)%cloth.Length];
                    else if (key=="Estate_Oak" && !pottery && !name.Contains("Loose")) next="Estate_"+woods[v%5];
                    else if ((key=="Estate_Gold" || key=="Estate_OldGold") && v%3==0) next="Estate_Steel";
                    else if (key=="Estate_Burgundy" && v%2==0) next="Estate_"+cloth[v%8];
                    else if (key=="MP_Brass_Antique" && v%2==0) next="MP_Iron_Wrought";
                    else if (key=="MP_Velvet_Burgundy" && v%3==1) next="MP_Velvet_Emerald";
                    else if (key=="MP_Walnut_Carved" && v%2==0) next="MP_Oak_Aged";
                    if (next!=null && next!=key && mats.TryGetValue(next,out var variant))
                    {slots[j]=variant; changed=true;}
                }
                if(!changed) return;
                renderer.sharedMaterials=slots;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
            foreach (var p in placements)
            {
                var parent = root.transform.Find(p.room);
                if (!parent)
                {
                    parent = new GameObject(p.room).transform;
                    parent.SetParent(root.transform, false);
                    Undo.RegisterCreatedObjectUndo(parent.gameObject, "Room");
                }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(p.model, parent);
                // 장식대 위 도자기는 장식대의 충돌체를 사용한다.
                if ((p.model.name == "RE_Estate_MediciUrn" || p.model.name.StartsWith("RE_Estate_Vessel")) && mansion.transform.InverseTransformPoint(p.pos).y - (p.room.StartsWith("2F") ? 8.05f : .023f) > .3f)
                {
                    var obstacle = go.GetComponent<NavMeshObstacle>();
                    if (obstacle)
                    {
                        obstacle.enabled = false;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(obstacle);
                    }
                    var box = go.GetComponent<BoxCollider>();
                    if (box) { box.enabled = false; PrefabUtility.RecordPrefabInstancePropertyModifications(box); }
                }
                HangPainting(go);
                FinishVariant(go, p.room, p.pos);
                go.transform.SetPositionAndRotation(p.pos, p.rot);
                go.transform.localScale = p.scale;
                PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
                Undo.RegisterCreatedObjectUndo(go, "Furnishing");
            }
            // 가구 위치를 따라 화덕과 벽난로 앞에 작은 반사광을 둔다.
            void Accent(string path, float x, float y, float z, float intensity)
            {
                var target = root.transform.Find(path);
                if (!target || !target.TryGetComponent<Light>(out var light)) return;
                Undo.RecordObject(target, "Align light");
                Undo.RecordObject(light, "Balance light");
                target.position = mansion.transform.TransformPoint(-x, z, -y);
                light.intensity = intensity;
                light.range = 6.4f;
            }
            Accent("1F_Kitchen/Light_1F_KitchenHearth_A", 51.585f, -33.57f, 1.3f, 1.9f);
            Accent("1F_Kitchen/Light_1F_KitchenHearth_B", 59.6f, -36.6f, 1.5f, 1.25f);
            Accent("2F_MasterBedroom/Light_2F_MasterBedroom", 7.03f, 23.055f, 9.35f, 2.2f);
            Accent("2F_LadyBedroom/Light_2F_LadyBedroom", 7.03f, -30.195f, 9.35f, 2.2f);
            Accent("1F_BanquetHall/Light_1F_BanquetTable", 2.505f, -35.38f, 2.85f, 1.8f);
            Accent("1F_ButlerQuarters/Light_1F_ButlerDesk", 70.95f, 52.75f, 2.48f, 1.55f);
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(scene);
            return placements.Count;
        }
        catch
        {
            Undo.RevertAllDownToGroup(group);
            throw;
        }
    }


    private static Bounds MeasureRenderers(GameObject root)
    {
        var renderers = root.GetComponentsInChildren<Renderer>(true);
        Bounds b = new Bounds(Vector3.zero, Vector3.one * 0.2f);
        bool first = true;
        foreach (var r in renderers)
        {
            if (r is MeshRenderer mr)
            {
                Bounds lb = mr.localBounds;
                Matrix4x4 m = root.transform.worldToLocalMatrix * mr.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = lb.center + Vector3.Scale(lb.extents,
                        new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                    Vector3 p = m.MultiplyPoint3x4(corner);
                    if (first) { b = new Bounds(p, Vector3.zero); first = false; }
                    else b.Encapsulate(p);
                }
            }
        }
        return b;
    }

    private static Dictionary<string, GameObject> BuildAllPropPrefabs(Dictionary<string, Material> matDict, bool additionsOnly = false)
    {
        var result = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
        string[] subFolders = { "Interior", "Large", "Middle", "Small", "ETC" };

        foreach (string sub in subFolders)
        {
            string folder = $"{PropsRootPath}/{sub}";
            if (!AssetDatabase.IsValidFolder(folder)) continue;

            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { folder }))
            {
                string fbxPath = AssetDatabase.GUIDToAssetPath(guid);
                if (!fbxPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) continue;
                string propName = Path.GetFileNameWithoutExtension(fbxPath);
                if (ExcludedModernProps.Contains(propName) || propName == "GlazedDado" || propName == "AntiqueRug") continue;
                if (additionsOnly != propName.StartsWith("RE_")) continue;
                if (result.ContainsKey(propName)) continue;

                GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                if (modelAsset == null) continue;

                string prefabPath = $"{PrefabOutDir}/{propName}.prefab";
                GameObject root = new GameObject(propName);
                try
                {
                    GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, root.transform);
                    visual.name = "Visual";
                    visual.transform.localPosition = Vector3.zero;
                    // 새 Blender FBX는 임포터가 적용한 축 변환을 유지한다.
                    if (!additionsOnly)
                    {
                        visual.transform.localRotation = Quaternion.identity;
                        visual.transform.localScale = Vector3.one;
                    }

                    // Strip any raw MeshColliders imported on the FBX child so we use clean BoxColliders
                    foreach (var oldCol in visual.GetComponentsInChildren<Collider>(true))
                        Object.DestroyImmediate(oldCol);

                    // Ensure custom Interior meshes also have assigned materials if any slot was default
                    foreach (var mr in visual.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        var shared = mr.sharedMaterials;
                        bool changed = false;
                        for (int i = 0; i < shared.Length; i++)
                        {
                            if (shared[i] != null)
                            {
                                string mn = shared[i].name;
                                int dot = mn.IndexOf('.');
                                if (dot > 0) mn = mn.Substring(0, dot);
                                if (matDict.TryGetValue(mn, out Material mapped) && shared[i] != mapped)
                                {
                                    shared[i] = mapped;
                                    changed = true;
                                }
                            }
                        }
                        if (changed) mr.sharedMaterials = shared;

                        if (propName.IndexOf("Cobweb", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            mr.shadowCastingMode = ShadowCastingMode.Off;
                            mr.receiveShadows = false;
                        }
                    }

                    bool isWall = WallMountedProps.Contains(propName);
                    bool isCeil = CeilingProps.Contains(propName);

                    if (isWall)
                    {
                        Bounds b0 = MeasureRenderers(root);
                        if (b0.size.x < b0.size.z * 0.55f)
                            visual.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                        if (Flip180WallProps.Contains(propName))
                            visual.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * visual.transform.localRotation;

                        Bounds b = MeasureRenderers(root);
                        // Back at z = 0, centered on X and Y, facing +Z into room
                        visual.transform.localPosition += new Vector3(-b.center.x, -b.center.y, -b.min.z);
                    }
                    else if (isCeil)
                    {
                        Bounds b = MeasureRenderers(root);
                        visual.transform.localPosition += new Vector3(-b.center.x, -b.max.y, -b.center.z);
                    }
                    else
                    {
                        Bounds b = MeasureRenderers(root);
                        // Bottom at y = 0, centered on X and Z
                        visual.transform.localPosition += new Vector3(-b.center.x, -b.min.y, -b.center.z);
                        Bounds bf = MeasureRenderers(root);

                        if (!propName.StartsWith("RE_Estate_Loose") && propName != "RE_Estate_ShatteredUrn" && !NonBlockingProps.Contains(propName) && !propName.StartsWith("RE_Portrait_") && propName != "RE_WallTrophy_StagSkullShield")
                        {
                            var box = root.AddComponent<BoxCollider>();
                            box.center = new Vector3(0f, bf.size.y * 0.5f, 0f);
                            box.size = new Vector3(
                                Mathf.Max(0.15f, bf.size.x * 0.92f),
                                Mathf.Max(0.15f, bf.size.y),
                                Mathf.Max(0.15f, bf.size.z * 0.92f));

                            // 도자기 파편 바깥까지 막히지 않도록 몸통에만 충돌체를 둔다.
                            if (propName == "RE_Estate_ChippedFaience")
                            {
                                box.center = new Vector3(0f,1f,-.32f);
                                box.size = new Vector3(1.14f,2f,1.14f);
                            }
                            if (propName == "RE_Estate_FallenFaience")
                            {
                                box.center = new Vector3(.2f,.6f,-.18f);
                                box.size = new Vector3(1.12f,1.2f,1.52f);
                            }
                            // Add stationary carving NavMeshObstacle on substantial floor furniture so ghosts route cleanly
                            if (bf.size.x >= 0.65f || bf.size.z >= 0.65f)
                            {
                                var nav = root.AddComponent<NavMeshObstacle>();
                                nav.shape = NavMeshObstacleShape.Box;
                                nav.center = box.center;
                                nav.size = box.size;
                                nav.carving = true;
                                nav.carveOnlyStationary = true;
                            }
                        }
                    }

                    // 거울 면만 교체한다. 나무 프레임과 금속 장식은 원본 재질을 유지한다.
                    bool oval = propName == "RE_Estate_ChevalMirror";
                    bool pier = propName == "RE_Estate_PierMirror";
                    bool floorGlass = propName == "RE_Estate_LooseFrame" || propName == "RE_Estate_LooseOval";
                    bool vanity = propName.Contains("Vanity");
                    if (oval || pier || floorGlass || vanity)
                    {
                        var renderer = root.GetComponentInChildren<MeshRenderer>();
                        var slots = renderer.sharedMaterials;
                        var key = oval ? "Estate_Steel" : pier ? "Estate_Silvered" : floorGlass ? "Estate_LookingGlass" : "MP_Glass_Dusty";
                        int index = Array.FindIndex(slots, m => m && m.name == key);
                        if (index >= 0)
                        {
                            slots[index] = matDict["Estate_Silvered"];
                            renderer.sharedMaterials = slots;
                            var mirror = root.AddComponent<MansionSilverGlass>();
                            mirror.slot = index;
                            mirror.point = oval ? new Vector3(0,1.491f,.065f) :
                                pier ? new Vector3(0,1.47f,.046f) :
                                floorGlass ? new Vector3(0,.082f,0) :
                                propName.Contains("TriMirror") ? new Vector3(0,2.62f,-.37f) : new Vector3(0,2.82f,-.40f);
                            mirror.normal = oval ? new Vector3(0,.1006f,.995f) : floorGlass ? Vector3.up : Vector3.forward;
                        }
                    }
                    GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                    if (saved != null)
                        result[propName] = saved;
                }
                finally
                {
                    Object.DestroyImmediate(root);
                }
            }
        }

        return result;
    }

    // Placement Context Helper
    private sealed class MansionDresser
    {
        public readonly Transform GmTransform;
        public readonly Transform MasterRoot;
        public readonly Dictionary<string, GameObject> Prefabs;
        public readonly Dictionary<string, Vector3> PrefabSizes = new(StringComparer.OrdinalIgnoreCase);
        public readonly List<Bounds> SpawnKeepOutZones = new();
        private readonly Dictionary<string, Transform> _groupRoots = new();
        public int Count;

        public MansionDresser(Transform gmTransform, Transform masterRoot, Dictionary<string, GameObject> prefabs)
        {
            GmTransform = gmTransform;
            MasterRoot = masterRoot;
            Prefabs = prefabs;

            foreach (var kv in prefabs)
            {
                var bc = kv.Value.GetComponent<BoxCollider>();
                if (bc != null)
                {
                    PrefabSizes[kv.Key] = bc.size;
                }
                else
                {
                    Bounds b = MeasureRenderers(kv.Value);
                    PrefabSizes[kv.Key] = b.size;
                }
            }

            // Collect KTS.ItemSpawnPoint keep-out zones so static colliders NEVER block multiplayer loot spawning
            foreach (var sp in Object.FindObjectsByType<ItemSpawnPoint>(FindObjectsSortMode.None))
            {
                if (sp == null) continue;
                Vector3 p = sp.transform.position;
                SpawnKeepOutZones.Add(new Bounds(p + Vector3.up * 0.9f, new Vector3(2.2f, 2.0f, 2.2f)));
            }
        }

        private Transform GetGroup(string groupName)
        {
            if (!_groupRoots.TryGetValue(groupName, out Transform t) || t == null)
            {
                var go = new GameObject(groupName);
                go.transform.SetParent(MasterRoot, false);
                t = go.transform;
                _groupRoots[groupName] = t;
            }
            return t;
        }

        public Vector3 SizeOf(string prefabName)
        {
            return PrefabSizes.TryGetValue(prefabName, out Vector3 s) ? s : new Vector3(0.6f, 0.8f, 0.6f);
        }

        // Convert Blender (bx, by, bz) -> Unity world pos via GhostMansion local (-bx, bz, -by)
        public Vector3 ToWorld(float bx, float by, float bz)
        {
            return GmTransform.TransformPoint(new Vector3(-bx, bz, -by));
        }

        private bool IsNearDoor(float bx, float by, float bz, out float pushDx, out float pushDy)
        {
            pushDx = 0f;
            pushDy = 0f;
            // Elevated wall paintings/cobwebs above 1.85m above floor don't obstruct walking through doors
            float floorBase = bz >= 7.0f ? 8.05f : 0.02f;
            if (bz - floorBase > 1.75f) return false;

            foreach (var d in DoorClearances)
            {
                if (Mathf.Abs(d.floorZ - floorBase) > 2.0f) continue;
                float dx = bx - d.bx;
                float dy = by - d.by;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                if (dist < d.clearR)
                {
                    if (dist < 0.01f) { pushDx = d.clearR; pushDy = 0f; }
                    else
                    {
                        float need = d.clearR - dist + 0.15f;
                        pushDx = (dx / dist) * need;
                        pushDy = (dy / dist) * need;
                    }
                    return true;
                }
            }
            return false;
        }

        public GameObject Place(string group, string prefabName, float bx, float by, float bz, float unityYawDeg = 0f, float scale = 1f, bool checkDoors = true)
        {
            if (!Prefabs.TryGetValue(prefabName, out GameObject prefab) || prefab == null)
                return null;

            if (checkDoors && !WallMountedProps.Contains(prefabName) && !CeilingProps.Contains(prefabName))
            {
                if (IsNearDoor(bx, by, bz, out float pdx, out float pdy))
                {
                    bx += pdx;
                    by += pdy;
                    // If still overlapping another door after nudge, skip safely
                    if (IsNearDoor(bx, by, bz, out _, out _))
                        return null;
                }
            }

            Vector3 worldPos = ToWorld(bx, by, bz);
            Quaternion worldRot = GmTransform.rotation * Quaternion.Euler(0f, unityYawDeg, 0f);

            // Check KTS ItemSpawnPoint overlap before instantiating blocking furniture
            bool hasBlockingCol = prefab.GetComponent<Collider>() != null;
            if (hasBlockingCol)
            {
                Vector3 sz = SizeOf(prefabName) * scale;
                Bounds candidate = new Bounds(worldPos + Vector3.up * (sz.y * 0.5f), new Vector3(Mathf.Max(sz.x, sz.z), sz.y, Mathf.Max(sz.x, sz.z)));
                foreach (var keepOut in SpawnKeepOutZones)
                {
                    if (keepOut.Intersects(candidate))
                    {
                        // Skip blocking floor furniture right on top of a dynamic loot spawn point
                        return null;
                    }
                }
            }

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, GetGroup(group));
            inst.transform.SetPositionAndRotation(worldPos, worldRot);
            if (Mathf.Abs(scale - 1f) > 0.001f)
                inst.transform.localScale = Vector3.one * scale;

            Count++;
            return inst;
        }

        /// <summary>
        /// Places a prop flush against a room/corridor inner wall face, automatically facing inward into the room!
        /// wallCoord: exact Blender X (for East/West wall) or Blender Y (for North/South wall) of the inner wall face.
        /// alongCoord: Blender coordinate along the wall.
        /// </summary>
        public GameObject PlaceAgainstWall(string group, string prefabName, WallSide wall, float wallCoord, float alongCoord, float bz, float extraGap = 0.05f, float yawOffset = 0f, float scale = 1f)
        {
            if (!Prefabs.ContainsKey(prefabName)) return null;
            bool isWallMount = WallMountedProps.Contains(prefabName);
            Vector3 sz = SizeOf(prefabName) * scale;
            float push = isWallMount ? Mathf.Max(0.02f, extraGap) : (sz.z * 0.5f + extraGap);

            float bx, by, baseYaw;
            switch (wall)
            {
                case WallSide.North: // wall at Y = wallCoord, room interior is -Y -> Unity +Z (yaw 0)
                    bx = alongCoord;
                    by = wallCoord - push;
                    baseYaw = 0f;
                    break;
                case WallSide.South: // wall at Y = wallCoord, room interior is +Y -> Unity -Z (yaw 180)
                    bx = alongCoord;
                    by = wallCoord + push;
                    baseYaw = 180f;
                    break;
                case WallSide.East:  // wall at X = wallCoord, room interior is -X -> Unity +X (yaw 90)
                    bx = wallCoord - push;
                    by = alongCoord;
                    baseYaw = 90f;
                    break;
                default:             // West: wall at X = wallCoord, room interior is +X -> Unity -X (yaw 270)
                    bx = wallCoord + push;
                    by = alongCoord;
                    baseYaw = 270f;
                    break;
            }

            return Place(group, prefabName, bx, by, bz, baseYaw + yawOffset, scale, checkDoors: !isWallMount);
        }

        // Helper: Place pedestal + topper (vase / bust / urn / cat statue / candle)
        public void PlacePedestalWithTopper(string group, string pedestalName, string topperName, WallSide wall, float wallCoord, float alongCoord, float floorZ)
        {
            var ped = PlaceAgainstWall(group, pedestalName, wall, wallCoord, alongCoord, floorZ, 0.08f);
            if (ped == null) return;
            float pedH = SizeOf(pedestalName).y;
            Vector3 sz = SizeOf(pedestalName);
            float push = sz.z * 0.5f + 0.08f;
            float bx = wall == WallSide.East ? wallCoord - push : (wall == WallSide.West ? wallCoord + push : alongCoord);
            float by = wall == WallSide.North ? wallCoord - push : (wall == WallSide.South ? wallCoord + push : alongCoord);
            float yaw = wall == WallSide.North ? 0f : (wall == WallSide.South ? 180f : (wall == WallSide.East ? 90f : 270f));
            Place(group, topperName, bx, by, floorZ + pedH - 0.01f, yaw, 1f, checkDoors: false);
        }

        // Helper: Place HallwayConsole + small horror tabletop props
        public void PlaceDressedConsole(string group, WallSide wall, float wallCoord, float alongCoord, float floorZ, string leftProp, string centerProp, string rightProp)
        {
            var con = PlaceAgainstWall(group, "HallwayConsole", wall, wallCoord, alongCoord, floorZ, 0.05f);
            if (con == null) return;
            Vector3 csz = SizeOf("HallwayConsole");
            float push = csz.z * 0.5f + 0.05f;
            float topZ = floorZ + csz.y - 0.01f;
            float yaw = wall == WallSide.North ? 0f : (wall == WallSide.South ? 180f : (wall == WallSide.East ? 90f : 270f));

            void PutOnTop(string p, float lateral)
            {
                if (string.IsNullOrEmpty(p)) return;
                float bx = wall == WallSide.East ? wallCoord - push : (wall == WallSide.West ? wallCoord + push : alongCoord + lateral);
                float by = wall == WallSide.North ? wallCoord - push : (wall == WallSide.South ? wallCoord + push : alongCoord + lateral);
                Place(group, p, bx, by, topZ, yaw + lateral * 25f, 1f, checkDoors: false);
            }

            PutOnTop(leftProp, -0.36f);
            PutOnTop(centerProp, 0.0f);
            PutOnTop(rightProp, 0.36f);
        }

        // Helper: Add subtle non-shadow-casting flickering haunted candle/ember point light
        public void AddAtmosphereLight(string group, string lightName, float bx, float by, float bz, Color col, float intensity, float range)
        {
            var go = new GameObject(lightName);
            go.transform.SetParent(GetGroup(group), false);
            go.transform.position = ToWorld(bx, by, bz);
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = col;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None; // Preserves URP AdditionalLights shadow atlas budget!
            var fl = go.AddComponent<HauntedLightFlicker>();
            fl.minIntensityScale = 0.68f;
            fl.maxIntensityScale = 1.14f;
            fl.flickerSpeed = 4.8f;
            fl.eerieDipChance = 0.02f;
            Count++;
        }
    }

    private static int PopulateMansionScene(Dictionary<string, GameObject> prefabs)
    {
        GameObject gm = GameObject.Find("GhostMansion");
        if (gm == null)
        {
            Debug.LogError("[GhostMansionPropBuilderAndPlacer] GhostMansion not found in active scene!");
            return 0;
        }

        GameObject oldRoot = GameObject.Find(SceneRootName);
        if (oldRoot != null)
            Object.DestroyImmediate(oldRoot);

        GameObject masterRoot = new GameObject(SceneRootName);
        var d = new MansionDresser(gm.transform, masterRoot.transform, prefabs);

        const float F1 = 0.02f;
        const float F2 = 8.05f;
        Color candleWarm = new Color(1.0f, 0.72f, 0.36f);
        Color emberOrange = new Color(1.0f, 0.45f, 0.16f);
        Color eeriePale = new Color(0.68f, 0.80f, 0.95f);

        // =========================================================================
        // 방별 가구는 RoomFurnishings.csv에서 불러온다.
        d.AddAtmosphereLight("1F_Bathroom", "Light_1F_Bathroom", 66.2f, 62.2f, F1 + 2.2f, candleWarm, 2.2f, 9f);
        d.AddAtmosphereLight("1F_ButlerQuarters", "Light_1F_ButlerDesk", 63.6f, 55.8f, F1 + 1.65f, candleWarm, 2.8f, 8.5f);
        d.AddAtmosphereLight("1F_Kitchen", "Light_1F_KitchenHearth_A", 47.5f, -32.6f, F1 + 1.0f, emberOrange, 3.4f, 10f);
        d.AddAtmosphereLight("1F_Kitchen", "Light_1F_KitchenHearth_B", 54.5f, -32.6f, F1 + 1.0f, emberOrange, 2.8f, 9f);
        d.AddAtmosphereLight("1F_DrawingRoom", "Light_1F_DrawingRoom", 2.2f, 29.5f, F1 + 1.8f, candleWarm, 3.0f, 11f);
        d.AddAtmosphereLight("1F_BanquetHall", "Light_1F_BanquetTable", 2.2f, -35.8f, F1 + 1.9f, candleWarm, 3.5f, 12f);
        d.AddAtmosphereLight("2F_RecreationRoom", "Light_2F_Recreation", -12.5f, -3.2f, F2 + 2.4f, candleWarm, 2.8f, 11f);
        d.AddAtmosphereLight("2F_MasterBedroom", "Light_2F_MasterBedroom", 2.6f, 34.5f, F2 + 2.2f, candleWarm, 2.8f, 11f);
        d.AddAtmosphereLight("2F_LadyBedroom", "Light_2F_LadyBedroom", 2.6f, -40.5f, F2 + 2.2f, candleWarm, 2.8f, 11f);
        d.AddAtmosphereLight("2F_AtelierStudio", "Light_2F_Atelier", 65.5f, 58.5f, F2 + 2.4f, eeriePale, 2.6f, 11f);
        d.AddAtmosphereLight("2F_LibraryStudy", "Light_2F_Library", 52.2f, 59.2f, F2 + 1.9f, candleWarm, 2.8f, 10f);
        d.AddAtmosphereLight("2F_ChildRoom", "Light_2F_ChildRoom", 39.2f, 58.0f, F2 + 1.8f, candleWarm, 2.2f, 9f);

        // CORRIDORS, FOYERS & GRAND HALL (Rich Resident Evil Haunted Mansion Dressing!)
        // Common requirements: 꽃병과 꽃병 받침대, 초상화, 동상 등 + 복도 프랍 대량 배치
        // =========================================================================

        // A. 1F Entrance Hall (현관 복도) X[-22.1..-6.6], Y[-8.65..1.95]
        {
            string g = "1F_Corridor_Entrance";
            d.PlaceAgainstWall(g, "GothicArmorStand_Tarnished", WallSide.North, 1.92f, -18.0f, F1, 0.08f);
            d.PlaceAgainstWall(g, "GothicArmorStand_Tarnished", WallSide.South, -8.62f, -18.0f, F1, 0.08f);
            d.PlaceDressedConsole(g, WallSide.North, 1.92f, -14.0f, F1, "TableCandle", "CeramicVase_Round", "StoneCatStatue");
            d.PlaceDressedConsole(g, WallSide.South, -8.62f, -14.0f, F1, "OilLamp_Victorian", "BrassVase_Tall", "OpenLeatherJournal");
            d.PlacePedestalWithTopper(g, "Pedestal_FlutedColumn_Tall", "CeramicUrn", WallSide.North, 1.92f, -10.2f, F1);
            d.PlacePedestalWithTopper(g, "Pedestal_FlutedColumn_Tall", "Bust_MarbleRenaissance", WallSide.South, -8.62f, -10.2f, F1);
            d.PlaceAgainstWall(g, "FramedPortrait", WallSide.North, 1.92f, -14.0f, F1 + 2.1f, 0.02f);
            d.PlaceAgainstWall(g, "FramedPortrait", WallSide.South, -8.62f, -14.0f, F1 + 2.1f, 0.02f);
            d.PlaceAgainstWall(g, "TornTapestryBanner_Gothic", WallSide.North, 1.92f, -16.2f, F1 + 1.2f, 0.03f);
            d.PlaceAgainstWall(g, "TornTapestryBanner_Gothic", WallSide.South, -8.62f, -16.2f, F1 + 1.2f, 0.03f);
        }

        // B. 1F Main Stair Foyer & Side Vestibules (중앙 홀 및 계단 주변)
        {
            string g = "1F_Corridor_MainFoyer";
            // Lions & Veiled Statues guarding the Central Split Stair
            d.Place(g, "Statue_CarvedLion", 5.8f, 3.8f, F1, 90f);
            d.Place(g, "Statue_CarvedLion", 5.8f, -10.6f, F1, 90f);
            d.PlaceAgainstWall(g, "VeiledStoneStatue", WallSide.West, -4.12f, 8.5f, F1, 0.15f);
            d.PlaceAgainstWall(g, "VeiledStoneStatue", WallSide.West, -4.12f, -15.2f, F1, 0.15f);

            d.PlaceDressedConsole(g, WallSide.West, -4.12f, 5.2f, F1, "TableCandle", "BrassVase_Tall", "AntiqueBottle");
            d.PlaceDressedConsole(g, WallSide.West, -4.12f, -11.8f, F1, "TableCandle", "CeramicUrn", "PorcelainHorse");
            d.PlacePedestalWithTopper(g, "Pedestal_FlutedColumn_Tall", "BrassVase_Tall", WallSide.West, -4.12f, 12.2f, F1);
            d.PlacePedestalWithTopper(g, "Pedestal_FlutedColumn_Tall", "Bust_MarbleRenaissance", WallSide.West, -4.12f, -19.0f, F1);
            d.PlaceAgainstWall(g, "GrandfatherClock", WallSide.East, 18.42f, -3.3f, F1, 0.08f);
            d.Place(g, "PottedPlant_Tall", -3.4f, 15.2f, F1, 0f);
            d.Place(g, "PottedPlant_Tall", -3.4f, -21.8f, F1, 30f);
            d.Place(g, "ShroudedFurniture_Sheet", 15.8f, 20.5f, F1, -22f);
            d.Place(g, "ShroudedFurniture_Sheet", 15.8f, -27.5f, F1, 28f);

            // North & South Vestibules (X[23.3..39.7])
            d.PlacePedestalWithTopper(g, "Pedestal_GothicOctagon", "CeramicUrn", WallSide.East, 39.72f, 25.8f, F1);
            d.PlacePedestalWithTopper(g, "Pedestal_GothicOctagon", "BrassVase_Tall", WallSide.East, 39.72f, -32.8f, F1);
            d.PlaceAgainstWall(g, "GothicArmorStand_Tarnished", WallSide.North, 35.12f, 27.6f, F1, 0.08f);
            d.PlaceAgainstWall(g, "GothicArmorStand_Tarnished", WallSide.South, -42.02f, 27.6f, F1, 0.08f);
            d.PlaceAgainstWall(g, "FramedPortrait", WallSide.West, -4.12f, 5.2f, F1 + 2.2f, 0.02f);
            d.PlaceAgainstWall(g, "FramedPortrait", WallSide.West, -4.12f, -11.8f, F1 + 2.2f, 0.02f);
            d.PlaceAgainstWall(g, "FancyPictureFrame_M", WallSide.West, -4.12f, 12.2f, F1 + 2.2f, 0.02f);
            d.PlaceAgainstWall(g, "FancyPictureFrame_M", WallSide.West, -4.12f, -19.0f, F1 + 2.2f, 0.02f);
        }

        // C. 1F Grand Hall Perimeter (그랜드 홀 외곽 동상·갑옷·받침대·초상화·폐가구) X[19.2..72.8], Y[-30.4..23.6]
        {
            string g = "1F_GrandHall_Perimeter";
            float[] northXs = { 24.5f, 41.5f, 49.5f, 57.5f, 65.5f };
            for (int i = 0; i < northXs.Length; i++)
            {
                float x = northXs[i];
                if (i % 2 == 0)
                    d.PlaceAgainstWall(g, "GothicArmorStand_Tarnished", WallSide.North, 23.65f, x, F1, 0.12f);
                else
                    d.PlacePedestalWithTopper(g, "Pedestal_FlutedColumn_Tall", i == 1 ? "Bust_MarbleRenaissance" : "BrassVase_Tall", WallSide.North, 23.65f, x, F1);

                d.PlaceAgainstWall(g, i % 2 == 0 ? "TornTapestryBanner_Gothic" : "FramedPortrait", WallSide.North, 23.65f, x + 2.0f, F1 + (i % 2 == 0 ? 1.5f : 2.3f), 0.03f);
            }

            float[] southXs = { 24.5f, 41.5f, 49.5f, 57.5f, 65.5f };
            for (int i = 0; i < southXs.Length; i++)
            {
                float x = southXs[i];
                if (i % 2 == 0)
                    d.PlacePedestalWithTopper(g, "Pedestal_FlutedColumn_Tall", i == 2 ? "CeramicUrn" : "BrassVase_Tall", WallSide.South, -30.45f, x, F1);
                else
                    d.PlaceAgainstWall(g, "GothicArmorStand_Tarnished", WallSide.South, -30.45f, x, F1, 0.12f);

                d.PlaceAgainstWall(g, i % 2 == 1 ? "TornTapestryBanner_Gothic" : "FramedPortrait", WallSide.South, -30.45f, x + 2.0f, F1 + (i % 2 == 1 ? 1.5f : 2.3f), 0.03f);
            }

            d.Place(g, "VeiledStoneStatue", 63.8f, 11.5f, F1, -90f);
            d.Place(g, "VeiledStoneStatue", 63.8f, -18.2f, F1, -90f);
            d.Place(g, "Statue_BronzeHorse", 26.5f, 16.5f, F1, -35f);
            d.Place(g, "Statue_BronzeBull", 26.5f, -23.2f, F1, 35f);
            d.Place(g, "ShroudedFurniture_Sheet", 70.2f, 19.5f, F1, -40f);
            d.Place(g, "ShroudedFurniture_Sheet", 70.2f, -26.2f, F1, 40f);
            d.Place(g, "OverturnedChair_Broken", 53.5f, 19.2f, F1, 25f);
            d.Place(g, "OverturnedChair_Broken", 52.8f, -25.8f, F1, -55f);
        }

        // D. 1F North Long Corridor (1층 좌측 긴 복도 — 대량 프랍 배치!) X[23.4..72.8], Y[35.80..47.95]
        // Note: North_stair is at X[37.0..44.0], Y[35.9..45.6]; clear walking lane along Y=46.5 & Y=39..42 east of X=45
        {
            string g = "1F_Corridor_North";
            // Along South wall of North Corridor (Y = 35.82)
            d.PlaceDressedConsole(g, WallSide.South, 35.82f, 27.2f, F1, "TableCandle", "CeramicVase_Round", "OpenLeatherJournal");
            d.PlacePedestalWithTopper(g, "Pedestal_FlutedColumn_Tall", "BrassVase_Tall", WallSide.South, 35.82f, 46.8f, F1);
            d.PlaceDressedConsole(g, WallSide.South, 35.82f, 50.0f, F1, "OilLamp_Victorian", "Bust_MarbleRenaissance", "AntiqueBottle");
            d.PlaceAgainstWall(g, "GothicArmorStand_Tarnished", WallSide.South, 35.82f, 58.2f, F1, 0.08f);
            d.PlaceDressedConsole(g, WallSide.South, 35.82f, 61.8f, F1, "TableCandle", "SilverTeapotSet", "PorcelainHorse");
            d.PlacePedestalWithTopper(g, "Pedestal_GothicOctagon", "CeramicUrn", WallSide.South, 35.82f, 70.6f, F1);

            // Along North wall of North Corridor (Y = 47.92) — keeping X[37..44] narrow stair bypass clear!
            d.PlacePedestalWithTopper(g, "Pedestal_FlutedColumn_Tall", "Bust_MarbleRenaissance", WallSide.North, 47.92f, 26.5f, F1);
            d.PlaceAgainstWall(g, "GrandfatherClock", WallSide.North, 47.92f, 30.8f, F1, 0.06f);
            d.PlaceAgainstWall(g, "VeiledStoneStatue", WallSide.North, 47.92f, 34.2f, F1, 0.10f);
            d.PlaceDressedConsole(g, WallSide.North, 47.92f, 47.8f, F1, "TableCandle", "BrassVase_Tall", "StoneCatStatue");
            d.PlaceAgainstWall(g, "GothicArmorStand_Tarnished", WallSide.North, 47.92f, 51.8f, F1, 0.08f);
            d.Place(g, "ShroudedFurniture_Sheet", 55.6f, 46.8f, F1, 8f);
            d.PlacePedestalWithTopper(g, "Pedestal_FlutedColumn_Tall", "CeramicUrn", WallSide.North, 47.92f, 59.5f, F1);
            d.PlaceDressedConsole(g, WallSide.North, 47.92f, 62.8f, F1, "WoodenLantern", "CeramicVase_Round", "BrassGoblet");
            d.PlaceAgainstWall(g, "GrandfatherClock", WallSide.North, 47.92f, 70.6f, F1, 0.06f);

            // East end cap of North Corridor (X = 72.92)
            d.PlaceAgainstWall(g, "VeiledStoneStatue", WallSide.East, 72.92f, 41.8f, F1, 0.15f);
            d.Place(g, "PottedPlant_Tall", 71.8f, 38.2f, F1, 20f);
            d.Place(g, "PottedPlant_Tall", 71.8f, 45.4f, F1, -25f);
            d.Place(g, "TravelTrunk", 45.2f, 46.8f, F1, 5f);
            d.Place(g, "OverturnedChair_Broken", 64.2f, 46.6f, F1, 35f);

            // Corridor Wall Art, Mirrors, Clocks & Tapestries
            float[] portraitXs = { 27.2f, 48.8f, 55.6f, 61.8f, 69.8f };
            for (int i = 0; i < portraitXs.Length; i++)
            {
                d.PlaceAgainstWall(g, i % 2 == 0 ? "FramedPortrait" : "FancyPictureFrame_M", WallSide.North, 47.92f, portraitXs[i], F1 + 2.05f, 0.02f);
                d.PlaceAgainstWall(g, i % 2 == 1 ? "FramedPortrait" : "TornTapestryBanner_Gothic", WallSide.South, 35.82f, portraitXs[i], F1 + (i % 2 == 1 ? 2.05f : 1.25f), 0.02f);
            }
            d.Place(g, "CobwebCluster_Corner", 72.7f, 47.7f, F1 + 4.8f, 90f, 1.4f, false);
            d.AddAtmosphereLight(g, "Light_1F_NorthCorridor_Mid", 54.0f, 41.8f, F1 + 2.6f, candleWarm, 2.5f, 13f);
        }

        // E. 1F South Long Corridor (1층 우측 긴 복도 — 대량 프랍 배치!) X[23.4..72.8], Y[-54.95..-42.70]
        // Note: South_stair is at X[37.0..44.0], Y[-52.5..-42.8]; keep Y[-54.9..-52.6] clear around X[36..45]!
        {
            string g = "1F_Corridor_South";
            // North wall (Y = -42.72)
            d.PlaceDressedConsole(g, WallSide.North, -42.72f, 27.5f, F1, "OilLamp_Victorian", "BrassVase_Tall", "AntiqueMetalJug");
            d.PlacePedestalWithTopper(g, "Pedestal_GothicOctagon", "CeramicUrn", WallSide.North, -42.72f, 50.2f, F1);
            d.PlaceDressedConsole(g, WallSide.North, -42.72f, 53.5f, F1, "TableCandle", "CeramicVase_Round", "BrassGoblet");
            d.PlaceAgainstWall(g, "GothicArmorStand_Tarnished", WallSide.North, -42.72f, 61.5f, F1, 0.08f);
            d.PlacePedestalWithTopper(g, "Pedestal_FlutedColumn_Tall", "Bust_MarbleRenaissance", WallSide.North, -42.72f, 70.4f, F1);

            // South outer wall (Y = -54.92) — skip X[35..46] so stair bypass stays wide open!
            d.PlacePedestalWithTopper(g, "Pedestal_FlutedColumn_Tall", "BrassVase_Tall", WallSide.South, -54.92f, 26.2f, F1);
            d.PlaceAgainstWall(g, "GrandfatherClock", WallSide.South, -54.92f, 30.2f, F1, 0.06f);
            d.Place(g, "ShroudedFurniture_Sheet", 33.8f, -53.8f, F1, 172f);
            d.PlaceDressedConsole(g, WallSide.South, -54.92f, 48.2f, F1, "TableCandle", "PorcelainHorse", "BrassGoblet");
            d.PlaceAgainstWall(g, "GothicArmorStand_Tarnished", WallSide.South, -54.92f, 52.2f, F1, 0.08f);
            d.Place(g, "WoodBarrel", 56.0f, -53.9f, F1, 0f);
            d.Place(g, "WoodenCrate", 57.2f, -54.0f, F1, 18f);
            d.PlaceDressedConsole(g, WallSide.South, -54.92f, 61.2f, F1, "WoodenLantern", "CeramicUrn", "AntiqueBottle");
            d.PlacePedestalWithTopper(g, "Pedestal_FlutedColumn_Tall", "BrassVase_Tall", WallSide.South, -54.92f, 65.6f, F1);
            d.Place(g, "OverturnedChair_Broken", 68.5f, -53.8f, F1, -40f);

            // East end cap (X = 72.92)
            d.PlaceAgainstWall(g, "VeiledStoneStatue", WallSide.East, 72.92f, -48.8f, F1, 0.15f);
            d.Place(g, "PottedPlant_Tall", 71.8f, -45.2f, F1, 15f);
            d.Place(g, "PottedPlant_Tall", 71.8f, -52.4f, F1, -20f);

            float[] sArtXs = { 27.5f, 49.5f, 55.2f, 61.5f, 68.8f };
            for (int i = 0; i < sArtXs.Length; i++)
            {
                d.PlaceAgainstWall(g, i % 2 == 0 ? "FramedPortrait" : "TornTapestryBanner_Gothic", WallSide.South, -54.92f, sArtXs[i], F1 + (i % 2 == 0 ? 2.05f : 1.25f), 0.02f);
                d.PlaceAgainstWall(g, i % 2 == 1 ? "FancyPictureFrame_M" : "FramedPortrait", WallSide.North, -42.72f, sArtXs[i], F1 + 2.05f, 0.02f);
            }
            d.Place(g, "CobwebCluster_Corner", 72.7f, -54.7f, F1 + 4.8f, 180f, 1.4f, false);
            d.AddAtmosphereLight(g, "Light_1F_SouthCorridor_Mid", 55.0f, -48.8f, F1 + 2.6f, candleWarm, 2.5f, 13f);
        }

        // F. 2F West Upper Foyer & Central Stair Hall (2층 전면 홀 및 중앙 계단 갤러리)
        {
            string g = "2F_Corridor_WestFoyer";
            // Inner West Lounge X[-4.1..9.1], Y[-25.5..18.6]
            d.PlaceAgainstWall(g, "GothicArmorStand_Tarnished", WallSide.West, -4.12f, 3.2f, F2, 0.08f);
            d.PlaceAgainstWall(g, "GothicArmorStand_Tarnished", WallSide.West, -4.12f, -9.6f, F2, 0.08f);
            d.PlaceDressedConsole(g, WallSide.West, -4.12f, 11.5f, F2, "TableCandle", "BrassVase_Tall", "SilverTeapotSet");
            d.PlaceDressedConsole(g, WallSide.West, -4.12f, -17.8f, F2, "OilLamp_Victorian", "CeramicUrn", "PorcelainHorse");
            d.PlacePedestalWithTopper(g, "Pedestal_FlutedColumn_Tall", "Bust_MarbleRenaissance", WallSide.East, 9.12f, -3.2f, F2);
            d.PlaceAgainstWall(g, "VelvetSettee", WallSide.East, 9.12f, 2.8f, F2, 0.08f);
            d.PlaceAgainstWall(g, "VelvetSettee", WallSide.East, 9.12f, -9.2f, F2, 0.08f);
            d.PlaceAgainstWall(g, "GrandfatherClock", WallSide.West, -4.12f, 15.8f, F2, 0.06f);
            d.PlaceAgainstWall(g, "FramedPortrait", WallSide.West, -4.12f, 11.5f, F2 + 2.1f, 0.02f);
            d.PlaceAgainstWall(g, "FramedPortrait", WallSide.West, -4.12f, -17.8f, F2 + 2.1f, 0.02f);

            // Central Stair 2F Outer Gallery Wings X[9.8..22.6], Y[16..39.6] & Y[-46.6..-22]
            d.PlacePedestalWithTopper(g, "Pedestal_FlutedColumn_Tall", "BrassVase_Tall", WallSide.North, 39.62f, 16.0f, F2);
            d.PlacePedestalWithTopper(g, "Pedestal_FlutedColumn_Tall", "CeramicUrn", WallSide.South, -46.62f, 16.0f, F2);
            d.PlaceAgainstWall(g, "VeiledStoneStatue", WallSide.North, 39.62f, 20.2f, F2, 0.12f);
            d.PlaceAgainstWall(g, "VeiledStoneStatue", WallSide.South, -46.62f, 20.2f, F2, 0.12f);
            d.PlaceDressedConsole(g, WallSide.West, 9.82f, 22.0f, F2, "TableCandle", "CeramicVase_Round", "OpenLeatherJournal");
            d.PlaceDressedConsole(g, WallSide.West, 9.82f, -29.0f, F2, "TableCandle", "BrassVase_Tall", "StoneCatStatue");
            d.Place(g, "PottedPlant_Tall", 11.2f, 38.4f, F2, 0f);
            d.Place(g, "PottedPlant_Tall", 11.2f, -45.4f, F2, 25f);
        }

        // G. 2F North Grand Gallery Corridor (2층 좌측 발코니 복도) X[23.2..72.8], Y[24.4..35.15]
        {
            string g = "2F_Corridor_NorthGallery";
            // Along North room wall (Y = 35.12 — doors at 28.6, 51.8, 64.7)
            d.PlacePedestalWithTopper(g, "Pedestal_FlutedColumn_Tall", "BrassVase_Tall", WallSide.North, 35.12f, 24.6f, F2);
            d.PlaceDressedConsole(g, WallSide.North, 35.12f, 33.8f, F2, "TableCandle", "CeramicVase_Round", "AntiqueBottle");
            d.PlaceAgainstWall(g, "GothicArmorStand_Tarnished", WallSide.North, 35.12f, 38.2f, F2, 0.08f);
            d.PlaceAgainstWall(g, "VelvetSettee", WallSide.North, 35.12f, 42.5f, F2, 0.08f);
            d.PlaceAgainstWall(g, "GothicArmorStand_Tarnished", WallSide.North, 35.12f, 46.8f, F2, 0.08f);
            d.PlaceDressedConsole(g, WallSide.North, 35.12f, 56.4f, F2, "OilLamp_Victorian", "Bust_MarbleRenaissance", "SilverTeapotSet");
            d.PlaceAgainstWall(g, "GrandfatherClock", WallSide.North, 35.12f, 60.4f, F2, 0.06f);
            d.PlacePedestalWithTopper(g, "Pedestal_FlutedColumn_Tall", "CeramicUrn", WallSide.North, 35.12f, 69.8f, F2);

            // Along South balustrade railing (Y = 24.45 — facing into corridor so statues/vases frame the overlook!)
            d.PlacePedestalWithTopper(g, "Pedestal_GothicOctagon", "Bust_MarbleRenaissance", WallSide.South, 24.45f, 30.0f, F2);
            d.PlacePedestalWithTopper(g, "Pedestal_GothicOctagon", "BrassVase_Tall", WallSide.South, 24.45f, 42.5f, F2);
            d.PlacePedestalWithTopper(g, "Pedestal_GothicOctagon", "CeramicUrn", WallSide.South, 24.45f, 55.0f, F2);
            d.PlacePedestalWithTopper(g, "Pedestal_GothicOctagon", "Bust_MarbleRenaissance", WallSide.South, 24.45f, 67.5f, F2);

            // East end of North Gallery (X = 72.92)
            d.PlaceAgainstWall(g, "VeiledStoneStatue", WallSide.East, 72.92f, 29.8f, F2, 0.15f);
            d.Place(g, "ShroudedFurniture_Sheet", 70.8f, 33.4f, F2, -25f);
            d.Place(g, "OverturnedChair_Broken", 48.2f, 33.8f, F2, 32f);
            d.Place(g, "PottedPlant_Tall", 36.0f, 34.0f, F2, 0f);
            d.Place(g, "PottedPlant_Tall", 62.2f, 34.0f, F2, 40f);

            // Portraits & Tapestries along North Gallery wall
            float[] ngArt = { 33.8f, 40.4f, 44.6f, 56.4f, 60.4f, 69.8f };
            for (int i = 0; i < ngArt.Length; i++)
            {
                d.PlaceAgainstWall(g, i % 2 == 0 ? "FramedPortrait" : "TornTapestryBanner_Gothic", WallSide.North, 35.12f, ngArt[i], F2 + (i % 2 == 0 ? 2.1f : 1.25f), 0.02f);
            }
            d.AddAtmosphereLight(g, "Light_2F_NorthGallery", 46.0f, 30.0f, F2 + 2.6f, candleWarm, 2.4f, 14f);
        }

        // H. 2F South Grand Gallery Corridor (2층 우측 발코니 복도) X[23.2..72.8], Y[-42.05..-31.3]
        {
            string g = "2F_Corridor_SouthGallery";
            // Along South room wall (Y = -42.02 — doors at 28.6, 51.8, 64.7)
            d.PlacePedestalWithTopper(g, "Pedestal_FlutedColumn_Tall", "CeramicUrn", WallSide.South, -42.02f, 24.6f, F2);
            d.PlaceDressedConsole(g, WallSide.South, -42.02f, 33.8f, F2, "TableCandle", "BrassVase_Tall", "PorcelainHorse");
            d.PlaceAgainstWall(g, "GothicArmorStand_Tarnished", WallSide.South, -42.02f, 38.2f, F2, 0.08f);
            d.PlaceAgainstWall(g, "VelvetSettee", WallSide.South, -42.02f, 42.5f, F2, 0.08f);
            d.PlaceAgainstWall(g, "GothicArmorStand_Tarnished", WallSide.South, -42.02f, 46.8f, F2, 0.08f);
            d.PlaceDressedConsole(g, WallSide.South, -42.02f, 56.4f, F2, "OilLamp_Victorian", "CeramicVase_Round", "OpenLeatherJournal");
            d.PlaceAgainstWall(g, "GrandfatherClock", WallSide.South, -42.02f, 60.4f, F2, 0.06f);
            d.PlacePedestalWithTopper(g, "Pedestal_FlutedColumn_Tall", "Bust_MarbleRenaissance", WallSide.South, -42.02f, 69.8f, F2);

            // Along North balustrade railing (Y = -31.35)
            d.PlacePedestalWithTopper(g, "Pedestal_GothicOctagon", "BrassVase_Tall", WallSide.North, -31.35f, 30.0f, F2);
            d.PlacePedestalWithTopper(g, "Pedestal_GothicOctagon", "Bust_MarbleRenaissance", WallSide.North, -31.35f, 42.5f, F2);
            d.PlacePedestalWithTopper(g, "Pedestal_GothicOctagon", "CeramicUrn", WallSide.North, -31.35f, 55.0f, F2);
            d.PlacePedestalWithTopper(g, "Pedestal_GothicOctagon", "BrassVase_Tall", WallSide.North, -31.35f, 67.5f, F2);

            // East end of South Gallery (X = 72.92)
            d.PlaceAgainstWall(g, "VeiledStoneStatue", WallSide.East, 72.92f, -36.6f, F2, 0.15f);
            d.Place(g, "ShroudedFurniture_Sheet", 70.8f, -40.2f, F2, 22f);
            d.Place(g, "OverturnedChair_Broken", 48.2f, -40.5f, F2, -38f);
            d.Place(g, "TravelTrunk", 35.8f, -40.8f, F2, 180f);
            d.Place(g, "PottedPlant_Tall", 62.2f, -40.8f, F2, -20f);

            float[] sgArt = { 33.8f, 40.4f, 44.6f, 56.4f, 60.4f, 69.8f };
            for (int i = 0; i < sgArt.Length; i++)
            {
                d.PlaceAgainstWall(g, i % 2 == 1 ? "FramedPortrait" : "TornTapestryBanner_Gothic", WallSide.South, -42.02f, sgArt[i], F2 + (i % 2 == 1 ? 2.1f : 1.25f), 0.02f);
            }
            d.AddAtmosphereLight(g, "Light_2F_SouthGallery", 46.0f, -36.6f, F2 + 2.6f, candleWarm, 2.4f, 14f);
        }

        if (!Application.isPlaying)
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        return d.Count;
    }
}
#endif

