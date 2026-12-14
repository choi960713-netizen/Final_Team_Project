using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 1. Applies GM_Ground_ManorCobblestone (non-repeating grand manor flagstones & puddles) to 100%
///    of all 5 road/path/plaza meshes inside Mansion_GroundsAndGarden (including both North & South road ends!).
/// 2. Extracts the exact outer boundary edges of all road meshes, chains them into continuous polylines,
///    applies Chaikin corner-rounding so bends curve smoothly, and extrudes a beveled 3D weathered stone
///    curbstone mesh (GM_Stone_Limestone) along the road edges.
/// </summary>
public static class GhostMansionRoadCurbsBuilder
{
    private const string RootPath = "Assets/_HGD/Asset/Model/Mansion";

    private static readonly string[] RoadMeshNames = new[]
    {
        "HM_N_0726_Garden_Front_road_to_both_property_edges",
        "HM_N_0727_Garden_Level_truck_apron_outside_the_gate",
        "HM_N_0733_Garden_Widened_central_avenue_and_side_walk",
        "HM_N_0849_Grounds_Reshaped_paths_around_the_larger_fr",
        "HM_N_0851_Grounds_Service_entrance_footpaths"
    };

    [MenuItem("Tools/Ghost Mansion/Unify All Roads & Build Rounded Stone Curbs")]
    public static void BuildAllRoadsAndCurbs()
    {
        string matDir = RootPath + "/Materials/";
        var mRoad = AssetDatabase.LoadAssetAtPath<Material>(matDir + "GM_Ground_ManorCobblestone.mat");
        var mCurb = AssetDatabase.LoadAssetAtPath<Material>(matDir + "GM_Stone_Limestone.mat");
        if (mRoad == null || mCurb == null)
        {
            Debug.LogError("[GhostMansionRoadCurbsBuilder] Required road or stone material missing.");
            return;
        }

        var gd = GameObject.Find("Mansion_GroundsAndGarden");
        if (gd == null)
        {
            Debug.LogError("[GhostMansionRoadCurbsBuilder] Mansion_GroundsAndGarden not found.");
            return;
        }

        // 1. Unify ALL 5 road/path meshes to GM_Ground_ManorCobblestone & collect world-space triangles
        var roadRenderers = new List<MeshRenderer>();
        int unifiedSlots = 0;

        foreach (var r in gd.GetComponentsInChildren<MeshRenderer>(true))
        {
            bool isRoad = false;
            foreach (var rn in RoadMeshNames)
                if (r.name == rn) { isRoad = true; break; }
            if (!isRoad) continue;

            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] != null && !mats[i].name.Contains("Lichen_on_broken_masonry"))
                {
                    mats[i] = mRoad;
                    unifiedSlots++;
                }
            }
            r.sharedMaterials = mats;
            EditorUtility.SetDirty(r);
            roadRenderers.Add(r);
        }

        // 2. Collect all 2D XZ road triangles for overlap filtering + boundary edge extraction
        var allTris2D = new List<(Vector2 a, Vector2 b, Vector2 c)>();
        var edgeCounts = new Dictionary<(long, long), int>();
        var edgeVerts = new Dictionary<(long, long), (Vector3 a, Vector3 b)>();

        long PackXZ(Vector3 p)
        {
            int ix = Mathf.RoundToInt(p.x * 8f); // 12.5cm weld tolerance
            int iz = Mathf.RoundToInt(p.z * 8f);
            return ((long)(ix + 100000) << 24) | (long)(iz + 100000);
        }

        void AddEdge(Vector3 va, Vector3 vb)
        {
            long ka = PackXZ(va);
            long kb = PackXZ(vb);
            if (ka == kb) return;
            var key = ka < kb ? (ka, kb) : (kb, ka);
            if (edgeCounts.ContainsKey(key)) edgeCounts[key]++;
            else
            {
                edgeCounts[key] = 1;
                edgeVerts[key] = (va, vb);
            }
        }

        foreach (var r in roadRenderers)
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            var mesh = mf.sharedMesh;
            var verts = mesh.vertices;
            var tris = mesh.triangles;
            var m2w = r.transform.localToWorldMatrix;

            var wv = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++) wv[i] = m2w.MultiplyPoint3x4(verts[i]);

            for (int i = 0; i < tris.Length; i += 3)
            {
                Vector3 a = wv[tris[i]];
                Vector3 b = wv[tris[i + 1]];
                Vector3 c = wv[tris[i + 2]];
                // Only top-facing horizontal road triangles (ignore vertical mesh skirts so outer edges have count == 1!)
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-8f || Mathf.Abs(n.normalized.y) < 0.75f) continue;

                allTris2D.Add((new Vector2(a.x, a.z), new Vector2(b.x, b.z), new Vector2(c.x, c.z)));
                AddEdge(a, b);
                AddEdge(b, c);
                AddEdge(c, a);
            }
        }

        // Helper: check if a 2D point lies strictly inside any road triangle (filters interior seam edges where 2 roads overlap!)
        bool PointInsideAnyRoad(Vector2 p)
        {
            for (int i = 0; i < allTris2D.Count; i++)
            {
                var t = allTris2D[i];
                if (PointInTri(p, t.a, t.b, t.c)) return true;
            }
            return false;
        }

        // Filter boundary edges: count == 1 AND at least one side of the edge midpoint is OUTSIDE all road meshes!
        var adj = new Dictionary<long, List<(long to, Vector3 posA, Vector3 posB)>>();
        int boundaryEdges = 0;

        foreach (var kv in edgeCounts)
        {
            if (kv.Value != 1) continue;
            var seg = edgeVerts[kv.Key];
            Vector2 pA = new Vector2(seg.a.x, seg.a.z);
            Vector2 pB = new Vector2(seg.b.x, seg.b.z);
            Vector2 dir = (pB - pA).normalized;
            Vector2 perp = new Vector2(-dir.y, dir.x);
            Vector2 mid = (pA + pB) * 0.5f;

            // Skip edges that are completely inside another overlapping road mesh (like apron/road overlap seams!)
            bool inLeft  = PointInsideAnyRoad(mid + perp * 0.35f);
            bool inRight = PointInsideAnyRoad(mid - perp * 0.35f);
            if (inLeft && inRight) continue;

            // Skip edges right across the front entrance doorway, iron fence line & property-edge open iron gates
            if (mid.x < 23.2f && Mathf.Abs(mid.y) < 3.6f) continue;
            if (mid.y < -75.5f || mid.y > 56.5f) continue;
            if (mid.x > 50.2f && mid.x < 52.0f && Mathf.Abs(mid.y) > 2.6f && Mathf.Abs(mid.y) < 14.5f) continue;

            long ka = PackXZ(seg.a);
            long kb = PackXZ(seg.b);
            if (!adj.ContainsKey(ka)) adj[ka] = new List<(long, Vector3, Vector3)>();
            if (!adj.ContainsKey(kb)) adj[kb] = new List<(long, Vector3, Vector3)>();
            adj[ka].Add((kb, seg.a, seg.b));
            adj[kb].Add((ka, seg.b, seg.a));
            boundaryEdges++;
        }

        // 3. Chain boundary edges into clean polylines
        var usedEdges = new HashSet<(long, long)>();
        var polylines = new List<List<Vector3>>();

        (long, long) MakeKey(long a, long b) => a < b ? (a, b) : (b, a);

        foreach (var kv in adj)
        {
            foreach (var edge in kv.Value)
            {
                var ek = MakeKey(kv.Key, edge.to);
                if (usedEdges.Contains(ek)) continue;

                var chain = new List<Vector3> { edge.posA, edge.posB };
                usedEdges.Add(ek);

                // Extend forward
                long cur = edge.to;
                while (adj.ContainsKey(cur))
                {
                    bool found = false;
                    foreach (var nxt in adj[cur])
                    {
                        var nk = MakeKey(cur, nxt.to);
                        if (usedEdges.Contains(nk)) continue;
                        usedEdges.Add(nk);
                        chain.Add(nxt.posB);
                        cur = nxt.to;
                        found = true;
                        break;
                    }
                    if (!found) break;
                }

                // Extend backward from start
                cur = kv.Key;
                while (adj.ContainsKey(cur))
                {
                    bool found = false;
                    foreach (var nxt in adj[cur])
                    {
                        var nk = MakeKey(cur, nxt.to);
                        if (usedEdges.Contains(nk)) continue;
                        usedEdges.Add(nk);
                        chain.Insert(0, nxt.posB);
                        cur = nxt.to;
                        found = true;
                        break;
                    }
                    if (!found) break;
                }

                if (chain.Count >= 2)
                    polylines.Add(chain);
            }
        }

        // 4. Round corners (2 Chaikin corner-smoothing passes!) & extrude beveled 3D stone curbstones!
        var vertsOut = new List<Vector3>();
        var normsOut = new List<Vector3>();
        var uvsOut   = new List<Vector2>();
        var trisOut  = new List<int>();

        float halfW = 0.17f;   // 34cm wide dressed stone curb
        float topH  = 0.14f;   // 14cm tall above road surface
        float botH  = -0.10f;  // 10cm embedded into terrain so it never floats

        // Cross-section profile (5 points: outer bottom -> outer bevel -> top center -> inner bevel -> inner bottom)
        var prof = new Vector2[]
        {
            new Vector2(-halfW,        botH),
            new Vector2(-halfW,        topH * 0.72f),
            new Vector2(-halfW * 0.72f, topH),
            new Vector2( halfW * 0.72f, topH),
            new Vector2( halfW,        topH * 0.72f),
            new Vector2( halfW,        botH)
        };

        int builtChains = 0;
        foreach (var rawChain in polylines)
        {
            var chain = SimplifyPolyline(rawChain, 0.18f);
            if (chain.Count < 2) continue;

            // Total chain length check (skip tiny stray fragments < 1.2m)
            float totalLen = 0f;
            for (int i = 0; i < chain.Count - 1; i++)
                totalLen += Vector3.Distance(chain[i], chain[i + 1]);
            if (totalLen < 1.2f) continue;

            // Smoothly round sharp bends using 2 passes of Chaikin corner-rounding!
            var smooth = RoundCornersChaikin(chain, 2);

            int baseVert = vertsOut.Count;
            float distAccum = 0f;
            int pCount = prof.Length;

            for (int i = 0; i < smooth.Count; i++)
            {
                Vector3 pos = smooth[i];
                // Use road vertex height clamped cleanly to ground level (NEVER raycast onto gate pillars or fences!)
                pos.y = Mathf.Clamp(pos.y, 0.0f, 0.14f);

                if (i > 0) distAccum += Vector3.Distance(smooth[i - 1], pos);

                Vector3 tang;
                if (i == 0) tang = (smooth[1] - smooth[0]);
                else if (i == smooth.Count - 1) tang = (smooth[i] - smooth[i - 1]);
                else tang = (smooth[i + 1] - smooth[i - 1]);
                tang.y = 0f;
                if (tang.sqrMagnitude < 0.0001f) tang = Vector3.forward;
                tang.Normalize();

                Vector3 right = new Vector3(-tang.z, 0f, tang.x);

                for (int k = 0; k < pCount; k++)
                {
                    Vector3 vPos = pos + right * prof[k].x + Vector3.up * prof[k].y;
                    Vector3 vNorm = (k == 0 || k == 1) ? -right :
                                    (k == 4 || k == 5) ? right : Vector3.up;
                    vertsOut.Add(vPos);
                    normsOut.Add(vNorm.normalized);
                    uvsOut.Add(new Vector2(distAccum * 0.5f, (float)k / (pCount - 1)));
                }

                if (i > 0)
                {
                    int r0 = baseVert + (i - 1) * pCount;
                    int r1 = baseVert + i * pCount;
                    for (int k = 0; k < pCount - 1; k++)
                    {
                        // Outward-facing winding (Cross(Right, Forward) = +Y Up in Unity left-handed coords!)
                        trisOut.Add(r0 + k);     trisOut.Add(r0 + k + 1); trisOut.Add(r1 + k);
                        trisOut.Add(r0 + k + 1); trisOut.Add(r1 + k + 1); trisOut.Add(r1 + k);
                    }
                }
            }
            builtChains++;
        }

        string meshDir = RootPath + "/GeneratedMeshes";
        if (!AssetDatabase.IsValidFolder(meshDir))
            AssetDatabase.CreateFolder(RootPath, "GeneratedMeshes");
        string curbMeshPath = meshDir + "/MansionRoadCurbstones.asset";
        var oldAsset = AssetDatabase.LoadAssetAtPath<Mesh>(curbMeshPath);
        if (oldAsset != null) AssetDatabase.DeleteAsset(curbMeshPath);

        var curbMesh = new Mesh { name = "MansionRoadCurbstones" };
        curbMesh.indexFormat = IndexFormat.UInt32;
        curbMesh.SetVertices(vertsOut);
        curbMesh.SetNormals(normsOut);
        curbMesh.SetUVs(0, uvsOut);
        curbMesh.SetTriangles(trisOut, 0);
        curbMesh.RecalculateNormals();
        curbMesh.RecalculateBounds();
        AssetDatabase.CreateAsset(curbMesh, curbMeshPath);

        var oldGo = GameObject.Find("Mansion_Road_Curbstones");
        if (oldGo != null) Object.DestroyImmediate(oldGo);
        var curbGo = new GameObject("Mansion_Road_Curbstones");
        var mfOut = curbGo.AddComponent<MeshFilter>();
        mfOut.sharedMesh = curbMesh;
        var mrOut = curbGo.AddComponent<MeshRenderer>();
        mrOut.sharedMaterial = mCurb;
        mrOut.shadowCastingMode = ShadowCastingMode.On;
        mrOut.receiveShadows = true;

        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
            EditorSceneManager.SaveOpenScenes();

        Debug.Log($"[GhostMansionRoadCurbsBuilder] Unified {unifiedSlots} road slots across all 5 estate roads & built {builtChains} rounded 3D stone curbstone ribbons ({vertsOut.Count} verts)!");
    }

    private static bool PointInTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
        float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
        float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
        bool hasNeg = (d1 < 0f) || (d2 < 0f) || (d3 < 0f);
        bool hasPos = (d1 > 0f) || (d2 > 0f) || (d3 > 0f);
        return !(hasNeg && hasPos);
    }

    private static List<Vector3> SimplifyPolyline(List<Vector3> pts, float minDist)
    {
        var res = new List<Vector3> { pts[0] };
        for (int i = 1; i < pts.Count - 1; i++)
        {
            if (Vector3.Distance(res[res.Count - 1], pts[i]) >= minDist)
                res.Add(pts[i]);
        }
        if (Vector3.Distance(res[res.Count - 1], pts[pts.Count - 1]) > 0.05f)
            res.Add(pts[pts.Count - 1]);
        return res;
    }

    // Chaikin corner-cutting rounds sharp road bends smoothly without moving straight stretches!
    private static List<Vector3> RoundCornersChaikin(List<Vector3> pts, int iterations)
    {
        var cur = new List<Vector3>(pts);
        for (int it = 0; it < iterations; it++)
        {
            if (cur.Count < 3) break;
            var next = new List<Vector3> { cur[0] };
            for (int i = 0; i < cur.Count - 1; i++)
            {
                Vector3 a = cur[i];
                Vector3 b = cur[i + 1];
                float len = Vector3.Distance(a, b);
                // Keep long straight segments crisp while rounding corners cleanly (up to 1.4m radius)
                float cut = Mathf.Min(0.25f, 0.95f / Mathf.Max(0.1f, len));
                if (i > 0) next.Add(Vector3.Lerp(a, b, cut));
                if (i < cur.Count - 2) next.Add(Vector3.Lerp(a, b, 1f - cut));
            }
            next.Add(cur[cur.Count - 1]);
            cur = next;
        }
        return cur;
    }
}
