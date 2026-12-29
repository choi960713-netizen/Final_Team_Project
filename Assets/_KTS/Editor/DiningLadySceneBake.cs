using System.Collections.Generic;
using KTS;
using Unity.Collections;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

// 원본 FBX의 Read/Write와 씬 에셋을 건드리지 않고 플레이용 또는 빌드용 복사본만 만든다.
[InitializeOnLoad]
public sealed class DiningLadySceneBake : IProcessSceneWithReport
{
    static DiningLadySceneBake() => StoryQuestManager.PrepareBanquet = Bake;
    public int callbackOrder => 0;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (report == null) return;
        foreach (var root in scene.GetRootGameObjects())
            foreach (var story in root.GetComponentsInChildren<StoryQuestManager>(true))
                Bake(story);
    }

    private static void Bake(StoryQuestManager story)
    {
        var table = story.FindBanquetTable();
        if (!table || story.banquetTop) return;
        var filter = table.GetComponentInChildren<MeshFilter>(true);
        if (!filter || !filter.sharedMesh) return;
        var source = filter.sharedMesh;
        using var data = MeshUtility.AcquireReadOnlyMeshData(source);
        var input = data[0];
        int count = input.vertexCount;
        using var positions = new NativeArray<Vector3>(count, Allocator.Temp);
        using var normals = new NativeArray<Vector3>(count, Allocator.Temp);
        using var uv = new NativeArray<Vector2>(count, Allocator.Temp);
        input.GetVertices(positions);
        input.GetNormals(normals);
        input.GetUVs(0, uv);
        var matrix = table.worldToLocalMatrix * filter.transform.localToWorldMatrix;
        var points = new Vector3[count];
        var directions = new Vector3[count];
        var group = new int[count];
        int Root(int v)
        {
            while (group[v] != v) v = group[v] = group[group[v]];
            return v;
        }

        // UV 경계로 분리된 동일 좌표를 합쳐 등받이, 좌판, 다리를 각각 온전하게 분리한다.
        var welded = new Dictionary<Vector3, int>();
        for (int i = 0; i < count; i++)
        {
            points[i] = matrix.MultiplyPoint3x4(positions[i]);
            directions[i] = matrix.MultiplyVector(normals[i]).normalized;
            if (!welded.TryGetValue(positions[i], out int first)) welded.Add(positions[i], first = i);
            group[i] = first;
        }
        var triangles = new int[input.subMeshCount][];
        for (int sub = 0; sub < triangles.Length; sub++)
        {
            using var indices = new NativeArray<int>(input.GetSubMesh(sub).indexCount, Allocator.Temp);
            input.GetIndices(indices, sub);
            triangles[sub] = indices.ToArray();
            for (int i = 0; i < indices.Length; i += 3)
            {
                int root = Root(indices[i]);
                group[Root(indices[i + 1])] = root;
                group[Root(indices[i + 2])] = root;
            }
        }
        var bounds = new Dictionary<int, Bounds>();
        for (int i = 0; i < count; i++)
        {
            int id = Root(i);
            if (!bounds.TryGetValue(id, out var b)) b = new Bounds(points[i], Vector3.zero);
            b.Encapsulate(points[i]);
            bounds[id] = b;
        }
        var seats = new bool[count];
        int pieces = 0;
        for (int i = 0; i < count; i++)
        {
            var b = bounds[Root(i)];
            var c = b.center;
            seats[i] = Mathf.Abs(c.z) > 4.85f || Mathf.Abs(c.x) > 1.2f;
            if (c.z <= 4.85f) continue;
            pieces++;
            bool leg = b.max.y < .86f;
            bool back = b.max.y > 1.5f;
            float side = Mathf.Sign(c.x);
            bool rear = c.z > 5.4f;
            Quaternion rotation;
            Vector3 pivot, landing;
            if (leg)
            {
                pivot = c;
                rotation = Quaternion.Euler(0, side * (rear ? 28 : -40), 90);
                landing = new Vector3(side * (rear ? .98f : .8f), .068f, rear ? 6.26f : 5.04f);
            }
            else if (back)
            {
                pivot = new Vector3(0, 1.75f, 5.74f);
                rotation = Quaternion.Euler(89, -57, 0);
                landing = new Vector3(-.66f, .135f, 5.92f);
            }
            else
            {
                pivot = new Vector3(0, .8f, 5.35f);
                rotation = Quaternion.Euler(6, 23, -9);
                landing = new Vector3(.44f, .146f, 5.53f);
            }
            points[i] = landing + rotation * (points[i] - pivot);
            directions[i] = rotation * directions[i];
        }
        if (pieces == 0)
        {
            Debug.LogWarning("[East] 상석 의자를 분리할 수 없습니다.", story);
            return;
        }

        var coords = uv.ToArray();
        Mesh Part(bool chairs, string label)
        {
            var mesh = new Mesh { name = label, indexFormat = source.indexFormat };
            mesh.vertices = points;
            mesh.normals = directions;
            mesh.uv = coords;
            mesh.subMeshCount = triangles.Length;
            for (int sub = 0; sub < triangles.Length; sub++)
            {
                var list = new List<int>();
                var indices = triangles[sub];
                for (int i = 0; i < indices.Length; i += 3)
                {
                    if (seats[indices[i]] != chairs) continue;
                    list.Add(indices[i]);
                    list.Add(indices[i + 1]);
                    list.Add(indices[i + 2]);
                }
                mesh.SetTriangles(list, sub, false);
            }
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }
        story.banquetSeats = Part(true, "Banquet - broken seat");
        story.banquetTop = Part(false, "Banquet - shaking table");
    }
}
