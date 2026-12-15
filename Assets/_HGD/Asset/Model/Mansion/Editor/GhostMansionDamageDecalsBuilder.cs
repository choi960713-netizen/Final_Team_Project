using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Generates matte, non-vinyl RGBA damage decal textures and places them organically (maps only, zero heavy modeling):
/// - Scratched/chipped paint & splintered/broken door overlays (parented directly to Door_* hinge bones so they swing with doors!)
/// - Peeling/worn/water-damaged wood floor patches on 1F & 2F
/// - Cracked & chipped stone/marble overlays on the Grand Hall Roman columns & key pilasters
/// </summary>
public static class GhostMansionDamageDecalsBuilder
{
    private const string RootPath = "Assets/_HGD/Asset/Model/Mansion";

    [MenuItem("Tools/Ghost Mansion/Build Map-Based Damage Decals (Doors, Floors, Columns)")]
    public static void BuildAllDamageDecals()
    {
        string decalTexDir = RootPath + "/Textures/Decals";
        string matDir = RootPath + "/Materials";
        Directory.CreateDirectory(Path.GetFullPath(decalTexDir));

        // 1. Generate 4 bespoke 512x512 RGBA damage decal maps
        string pDoorScratch = decalTexDir + "/decal_door_scratched_chipped.png";
        string pDoorBroken  = decalTexDir + "/decal_door_broken_splinter.png";
        string pFloorPeeled = decalTexDir + "/decal_floor_peeled_worn.png";
        string pColCracked  = decalTexDir + "/decal_column_cracked_chipped.png";

        GenerateDoorScratchPNG(Path.GetFullPath(pDoorScratch), 512);
        GenerateDoorBrokenPNG(Path.GetFullPath(pDoorBroken), 512);
        GenerateFloorPeeledPNG(Path.GetFullPath(pFloorPeeled), 512);
        GenerateColumnCrackPNG(Path.GetFullPath(pColCracked), 512);

        AssetDatabase.Refresh();

        foreach (var tp in new[] { pDoorScratch, pDoorBroken, pFloorPeeled, pColCracked })
        {
            var ti = AssetImporter.GetAtPath(tp) as TextureImporter;
            if (ti != null)
            {
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.SaveAndReimport();
            }
        }

        // 2. Create matte, zero-vinyl URP Lit transparent decal materials
        Material matDoorScratch = MakeMatteDecalMat(matDir + "/GM_Decal_DoorScratched.mat", pDoorScratch, 0.92f);
        Material matDoorBroken  = MakeMatteDecalMat(matDir + "/GM_Decal_DoorBroken.mat",  pDoorBroken,  0.96f);
        Material matFloorPeeled = MakeMatteDecalMat(matDir + "/GM_Decal_FloorPeeled.mat", pFloorPeeled, 0.88f);
        Material matColCracked  = MakeMatteDecalMat(matDir + "/GM_Decal_ColumnCracked.mat", pColCracked, 0.92f);

        // Clean previous damage decals
        var oldStatic = GameObject.Find("Mansion_Damage_Decals");
        if (oldStatic != null) Object.DestroyImmediate(oldStatic);
        var staticRoot = new GameObject("Mansion_Damage_Decals");

        var gm = GameObject.Find("GhostMansion");
        Vector3 gmPos = gm != null ? gm.transform.position : Vector3.zero;

        // Clean any previous door-bone damage decals
        int doorDecalCount = 0;
        if (gm != null)
        {
            var rig = GameObject.Find("Mansion Doors | Unity Rig");
            if (rig != null)
            {
                var oldList = new System.Collections.Generic.List<GameObject>();
                foreach (Transform t in rig.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name.StartsWith("DoorDamageDecal_")) oldList.Add(t.gameObject);
                }
                foreach (var g in oldList) Object.DestroyImmediate(g);

                // Attach scratched/chipped & broken-splinter decals directly to ~22 varied Door_* bones!
                var rng = new System.Random(20261212);
                int idx = 0;
                foreach (Transform bone in rig.GetComponentsInChildren<Transform>(true))
                {
                    if (!bone.name.StartsWith("Door_")) continue;
                    var bc = bone.GetComponent<BoxCollider>();
                    if (bc == null) continue;
                    idx++;

                    // Put subtle scratches on front entrance (Door_1F_01_L/R) & varied damage on ~38% of interior doors
                    bool isFront = bone.name.StartsWith("Door_1F_01");
                    double roll = rng.NextDouble();
                    if (!isFront && roll > 0.42) continue;

                    bool useBroken = !isFront && (roll < 0.14);
                    Material dMat = useBroken ? matDoorBroken : matDoorScratch;

                    // Front and back face of the door leaf (thin axis is Z in bone local space)
                    float halfThick = bc.size.z * 0.5f + 0.015f;
                    float w = bc.size.x * (useBroken ? 0.72f : (0.55f + (float)rng.NextDouble() * 0.25f));
                    float h = bc.size.y * (useBroken ? 0.44f : (0.38f + (float)rng.NextDouble() * 0.28f));
                    float offsetY = ((float)rng.NextDouble() - 0.5f) * (bc.size.y * 0.24f);
                    float offsetX = ((float)rng.NextDouble() - 0.5f) * (bc.size.x * 0.16f);

                    for (int side = -1; side <= 1; side += 2)
                    {
                        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                        q.name = "DoorDamageDecal_" + bone.name + (side > 0 ? "_A" : "_B");
                        q.transform.SetParent(bone, false);
                        q.transform.localPosition = bc.center + new Vector3(offsetX, offsetY, side * halfThick);
                        q.transform.localRotation = Quaternion.Euler(0f, side > 0 ? 180f : 0f, ((float)rng.NextDouble() - 0.5f) * 8f);
                        q.transform.localScale = new Vector3(w * (rng.Next(2) == 0 ? 1f : -1f), h, 1f);
                        DestroyColliderAndSetup(q, dMat);
                        doorDecalCount++;
                    }
                }
            }
        }

        // 3. Place 16 varied peeling/worn wood floor patches across 1F & 2F (foyer, Grand Hall, corridors)
        var floorSpots = new (Vector3 pos, Vector2 size, float rotY)[]
        {
            // 1F Foyer & Entrance (Y = 0.035)
            (gmPos + new Vector3(16.5f, 0.035f,  2.8f), new Vector2(3.6f, 2.8f),  14f),
            (gmPos + new Vector3( 9.2f, 0.035f,  5.5f), new Vector2(4.2f, 3.1f), -22f),
            (gmPos + new Vector3( 2.4f, 0.035f, -4.2f), new Vector2(3.4f, 2.9f),  38f),
            // 1F Grand Hall aisles & near dais
            (gmPos + new Vector3(-36.0f, 0.035f,  11.5f), new Vector2(5.2f, 3.8f),  19f),
            (gmPos + new Vector3(-48.5f, 0.035f, -12.0f), new Vector2(4.8f, 3.6f), -31f),
            (gmPos + new Vector3(-58.0f, 0.035f,   9.2f), new Vector2(4.0f, 3.2f),  64f),
            (gmPos + new Vector3(-42.0f, 0.035f,   0.8f), new Vector2(3.8f, 3.4f), -12f),
            // 1F Side Wings
            (gmPos + new Vector3(-18.0f, 0.035f,  28.0f), new Vector2(4.4f, 3.2f),  27f),
            (gmPos + new Vector3(-24.0f, 0.035f, -26.5f), new Vector2(4.6f, 3.5f), -44f),
            (gmPos + new Vector3(-52.0f, 0.035f, -38.0f), new Vector2(4.2f, 3.0f),  11f),
            // 2F Landing & Corridors (Y = 8.075)
            (gmPos + new Vector3(14.5f, 8.075f,   3.0f), new Vector2(3.5f, 2.6f), -18f),
            (gmPos + new Vector3(-14.0f, 8.075f,  16.0f), new Vector2(4.0f, 2.8f),  33f),
            (gmPos + new Vector3(-14.0f, 8.075f, -16.0f), new Vector2(3.8f, 2.9f), -25f),
            (gmPos + new Vector3(-38.0f, 8.075f,  22.0f), new Vector2(4.4f, 3.0f),  52f),
            (gmPos + new Vector3(-38.0f, 8.075f, -22.0f), new Vector2(4.2f, 2.8f), -14f),
            (gmPos + new Vector3(-56.0f, 8.075f, -34.0f), new Vector2(3.6f, 2.8f),  77f),
        };

        for (int i = 0; i < floorSpots.Length; i++)
        {
            var fs = floorSpots[i];
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = "FloorPeeledDecal_" + i;
            q.transform.SetParent(staticRoot.transform);
            q.transform.position = fs.pos;
            q.transform.rotation = Quaternion.Euler(90f, fs.rotY, 0f);
            q.transform.localScale = new Vector3(fs.size.x, fs.size.y, 1f);
            DestroyColliderAndSetup(q, matFloorPeeled);
        }

        // 4. Place cracked & chipped stone overlays on the Grand Hall Roman Corinthian columns!
        int colDecalCount = 0;
        var colCenters = new System.Collections.Generic.List<Vector3>();
        if (gm != null)
        {
            foreach (var r in gm.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.IndexOf("Roman", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    r.name.IndexOf("Corinthian", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Bounds b = r.bounds;
                    // If combined mesh of 4 columns, place around the 4 known Grand Hall Roman column coordinates
                    if (b.size.x > 10f || b.size.z > 10f)
                    {
                        colCenters.Add(gmPos + new Vector3(-43.2f, 0f, -7.8f));
                        colCenters.Add(gmPos + new Vector3(-43.2f, 0f,  8.1f));
                        colCenters.Add(gmPos + new Vector3(-59.2f, 0f, -7.8f));
                        colCenters.Add(gmPos + new Vector3(-59.2f, 0f,  8.1f));
                    }
                    else
                    {
                        colCenters.Add(new Vector3(b.center.x, 0f, b.center.z));
                    }
                }
            }
        }
        // Fallback if named differently
        if (colCenters.Count == 0)
        {
            colCenters.Add(gmPos + new Vector3(-43.2f, 0f, -7.8f));
            colCenters.Add(gmPos + new Vector3(-43.2f, 0f,  8.1f));
            colCenters.Add(gmPos + new Vector3(-59.2f, 0f, -7.8f));
            colCenters.Add(gmPos + new Vector3(-59.2f, 0f,  8.1f));
        }

        var crng = new System.Random(99881);
        for (int c = 0; c < colCenters.Count; c++)
        {
            Vector3 cc = colCenters[c];
            // Wrap 3 varied crack decals around different heights & faces of each column shaft (radius ~0.64m)
            for (int k = 0; k < 3; k++)
            {
                float ang = (c * 55f + k * 118f + (float)crng.NextDouble() * 30f);
                float rad = ang * Mathf.Deg2Rad;
                float y = 2.4f + k * 2.5f + (float)crng.NextDouble() * 0.9f;
                float rOff = 0.76f;
                Vector3 outward = new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad));

                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                q.name = $"ColumnCrackDecal_{c}_{k}";
                q.transform.SetParent(staticRoot.transform);
                q.transform.position = new Vector3(cc.x, y, cc.z) + outward * rOff;
                q.transform.rotation = Quaternion.LookRotation(-outward, Vector3.up) * Quaternion.Euler(0f, 0f, ((float)crng.NextDouble() - 0.5f) * 14f);
                q.transform.localScale = new Vector3(0.95f + (float)crng.NextDouble() * 0.35f, 1.85f + (float)crng.NextDouble() * 0.85f, 1f);
                DestroyColliderAndSetup(q, matColCracked);
                colDecalCount++;
            }
        }

        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
            EditorSceneManager.SaveOpenScenes();
        Debug.Log($"[GhostMansionDamageDecalsBuilder] Placed {doorDecalCount} door damage decals, {floorSpots.Length} peeled floor decals, {colDecalCount} cracked column decals!");
    }

    private static Material MakeMatteDecalMat(string matPath, string texPath, float alpha)
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (m == null) { m = new Material(urpLit); AssetDatabase.CreateAsset(m, matPath); }
        else m.shader = urpLit;

        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        if (tex != null) m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", new Color(1f, 1f, 1f, alpha));
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Smoothness", 0f);
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_SpecularHighlights", 0f);
        m.SetFloat("_EnvironmentReflections", 0f);
        m.SetFloat("_Cull", 2f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.renderQueue = (int)RenderQueue.Transparent + 5;
        EditorUtility.SetDirty(m);
        return m;
    }

    private static void DestroyColliderAndSetup(GameObject q, Material mat)
    {
        var col = q.GetComponent<Collider>();
        if (col != null) Object.DestroyImmediate(col);
        var mr = q.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = true;
    }

    private static float Hash(float x, float y)
    {
        float v = Mathf.Sin(x * 127.1f + y * 311.7f) * 43758.5453f;
        return v - Mathf.Floor(v);
    }

    private static float Noise(float x, float y)
    {
        float ix = Mathf.Floor(x), iy = Mathf.Floor(y);
        float fx = x - ix, fy = y - iy;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        float a = Hash(ix, iy), b = Hash(ix + 1, iy);
        float c = Hash(ix, iy + 1), d = Hash(ix + 1, iy + 1);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    private static float Fbm(float x, float y)
    {
        float v = 0f, a = 0.5f;
        for (int i = 0; i < 4; i++) { v += a * Noise(x, y); x *= 2.04f; y *= 2.04f; a *= 0.5f; }
        return v;
    }

    // 1. Scratched/chipped paint & deep claw gouges on dark wood doors
    private static void GenerateDoorScratchPNG(string path, int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = (float)y / (size - 1);
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / (size - 1);
                float edge = Mathf.Clamp01(1f - Mathf.Max(Mathf.Abs(u - 0.5f), Mathf.Abs(v - 0.5f)) * 2.15f);
                edge = Mathf.SmoothStep(0f, 1f, edge);

                // 4 razor-sharp diagonal claw/scrape gouges + crisp hard-edged chipped paint flakes (zero blurry smudge)
                float claw = 0f;
                float clawRim = 0f;
                for (int k = 0; k < 4; k++)
                {
                    float cx = 0.33f + k * 0.095f + (v - 0.5f) * 0.34f + (Noise(v * 11f + k, k * 3f) - 0.5f) * 0.028f;
                    float dist = Mathf.Abs(u - cx);
                    float lenMask = Mathf.SmoothStep(0f, 0.25f, Mathf.Clamp01(1f - Mathf.Abs(v - (0.50f + (k - 1.5f) * 0.04f)) * 2.8f));
                    float w = 0.008f + 0.005f * lenMask;
                    claw = Mathf.Max(claw, Mathf.SmoothStep(w, w * 0.35f, dist) * lenMask);
                    clawRim = Mathf.Max(clawRim, Mathf.SmoothStep(w * 2.1f, w * 0.9f, dist) * lenMask);
                }

                float chipN = Fbm(u * 12f + 2.1f, v * 18f + 4.3f);
                // Crisp hard-edged paint chip step
                float chipMask = Mathf.SmoothStep(0.65f, 0.70f, chipN) * edge;

                float grain = Noise(u * 55f, v * 8f);
                Color rawWood = Color.Lerp(new Color(0.38f, 0.27f, 0.17f), new Color(0.55f, 0.42f, 0.28f), grain);
                Color deepGouge = new Color(0.06f, 0.04f, 0.03f);
                Color col = Color.Lerp(rawWood, deepGouge, Mathf.Clamp01(claw * 0.85f));

                float alpha = Mathf.Clamp01((claw * 0.96f + clawRim * 0.75f + chipMask * 0.88f) * edge);
                px[y * size + x] = new Color(col.r, col.g, col.b, alpha);
            }
        }
        tex.SetPixels(px); tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
    }

    // 2. Smashed / splintered broken door panel hole with jagged raw wood splinters
    private static void GenerateDoorBrokenPNG(string path, int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = (float)y / (size - 1);
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / (size - 1);
                float dx = (u - 0.5f) * 2.2f;
                float dy = (v - 0.5f) * 2.0f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);

                // Jagged wood-grain horizontal splintering
                float splinter = (Noise(v * 38f, u * 4f) - 0.5f) * 0.32f + (Noise(ang * 5f, 3.1f) - 0.5f) * 0.22f;
                float holeR = 0.52f + splinter;
                float rimR  = 0.72f + splinter * 1.15f;

                float inHole = Mathf.Clamp01((holeR - r) / 0.05f);
                float inRim  = Mathf.Clamp01((rimR - r) / 0.08f) * (1f - inHole);

                float grain = Noise(u * 40f, v * 12f);
                Color darkInterior = new Color(0.03f, 0.025f, 0.025f);
                Color rawSplinter  = Color.Lerp(new Color(0.42f, 0.30f, 0.19f), new Color(0.64f, 0.50f, 0.34f), grain);

                Color col = Color.Lerp(rawSplinter, darkInterior, inHole);
                float alpha = Mathf.Clamp01(inHole * 0.98f + inRim * 0.90f);
                px[y * size + x] = new Color(col.r, col.g, col.b, alpha);
            }
        }
        tex.SetPixels(px); tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
    }

    // 3. Peeling varnish, worn-through wood & water-rot floor patch
    private static void GenerateFloorPeeledPNG(string path, int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = (float)y / (size - 1);
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / (size - 1);
                float r = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) * 2f;
                float radial = Mathf.Clamp01(1f - Mathf.SmoothStep(0.35f, 0.96f, r));

                float n = Fbm(u * 6.5f + 1.2f, v * 6.5f + 5.7f);
                float peel = Mathf.SmoothStep(0.42f, 0.64f, n) * radial;
                float deepPeel = Mathf.SmoothStep(0.58f, 0.76f, n) * radial;
                float grain = Noise(u * 55f, v * 10f);

                // Dark damp rot rim -> pale raw dry wood subfloor in peeled center
                Color dampRim = new Color(0.11f, 0.09f, 0.07f);
                Color rawPlank = Color.Lerp(new Color(0.36f, 0.28f, 0.19f), new Color(0.52f, 0.42f, 0.30f), grain);
                Color col = Color.Lerp(dampRim, rawPlank, deepPeel);

                float alpha = Mathf.Clamp01((peel * 0.82f + deepPeel * 0.25f) * radial);
                px[y * size + x] = new Color(col.r, col.g, col.b, alpha);
            }
        }
        tex.SetPixels(px); tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
    }

    // 4. Jagged stone/marble column structural crack + chipped missing chunk
    private static void GenerateColumnCrackPNG(string path, int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = (float)y / (size - 1);
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / (size - 1);
                float edge = Mathf.Clamp01(1f - Mathf.Max(Mathf.Abs(u - 0.5f), Mathf.Abs(v - 0.5f)) * 2.08f);
                edge = Mathf.SmoothStep(0f, 1f, edge);

                // Main vertical jagged lightning crack + 2 side branches
                float mainX = 0.50f + (Fbm(v * 7f + 2.3f, 1.1f) - 0.5f) * 0.26f;
                float dMain = Mathf.Abs(u - mainX);
                float mainCrack = Mathf.Clamp01(1f - dMain / 0.022f);

                float br1X = mainX + (v - 0.35f) * 0.55f + (Noise(v * 14f, 5.2f) - 0.5f) * 0.05f;
                float br1Mask = (v > 0.32f && v < 0.72f) ? Mathf.Clamp01(1f - Mathf.Abs(u - br1X) / 0.014f) : 0f;

                float br2X = mainX - (v - 0.55f) * 0.48f + (Noise(v * 12f, 9.1f) - 0.5f) * 0.05f;
                float br2Mask = (v > 0.48f && v < 0.84f) ? Mathf.Clamp01(1f - Mathf.Abs(u - br2X) / 0.014f) : 0f;

                // Chipped missing stone pocket near middle of crack
                float chipR = Mathf.Sqrt((u - mainX) * (u - mainX) * 2.4f + (v - 0.52f) * (v - 0.52f));
                float chipNoise = (Fbm(u * 14f, v * 14f) - 0.5f) * 0.08f;
                float chipPocket = Mathf.Clamp01((0.12f + chipNoise - chipR) / 0.025f);
                float chipDust = Mathf.Clamp01((0.20f + chipNoise - chipR) / 0.08f) * (1f - chipPocket);

                float crack = Mathf.Max(mainCrack, Mathf.Max(br1Mask, br2Mask));
                Color deepFracture = new Color(0.06f, 0.06f, 0.07f);
                Color chippedStone = new Color(0.32f, 0.31f, 0.30f);
                Color col = Color.Lerp(chippedStone, deepFracture, Mathf.Clamp01(crack * 0.95f + chipPocket * 0.65f));

                float alpha = Mathf.Clamp01((crack * 0.95f + chipPocket * 0.88f + chipDust * 0.45f) * edge);
                px[y * size + x] = new Color(col.r, col.g, col.b, alpha);
            }
        }
        tex.SetPixels(px); tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
    }
}
