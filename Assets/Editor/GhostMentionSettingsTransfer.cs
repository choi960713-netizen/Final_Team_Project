#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

public class GhostMentionSettingsTransfer : EditorWindow
{
    private GameObject sourceRoot;
    private GameObject targetRoot;
    private bool includeInactive = true;
    private Vector2 scroll;
    private string report = "기존 맵과 새 맵의 최상위 오브젝트를 지정한 뒤 미리보기를 실행하세요.";

    [MenuItem("Tools/Ghost Mansion/Transfer NavMesh Settings")]
    private static void Open()
    {
        GetWindow<GhostMentionSettingsTransfer>("Ghost Settings Transfer");
    }

    private void OnGUI()
    {
        EditorGUILayout.HelpBox(
            "기존 맵의 Layer와 NavMeshObstacle 설정만 이름/계층 경로가 같은 새 맵 오브젝트로 옮깁니다. " +
            "메시, 재질, Transform, 조명, 배치, 기존 Collider는 복사하거나 변경하지 않습니다.",
            MessageType.Info);

        sourceRoot = (GameObject)EditorGUILayout.ObjectField(
            "기존 맵 Root", sourceRoot, typeof(GameObject), true);
        targetRoot = (GameObject)EditorGUILayout.ObjectField(
            "새 메인씬 Root", targetRoot, typeof(GameObject), true);
        includeInactive = EditorGUILayout.Toggle("비활성 자식 포함", includeInactive);

        EditorGUILayout.Space();

        using (new EditorGUI.DisabledScope(sourceRoot == null || targetRoot == null || sourceRoot == targetRoot))
        {
            if (GUILayout.Button("1. 미리보기"))
                report = BuildPreview();

            if (GUILayout.Button("2. 설정 적용"))
            {
                if (EditorUtility.DisplayDialog(
                    "설정 적용 확인",
                    "새 맵의 대응 오브젝트에 Layer와 NavMeshObstacle 설정을 적용합니다.\n" +
                    "메시·재질·Transform·Collider는 변경하지 않습니다. 계속할까요?",
                    "적용", "취소"))
                {
                    report = ApplyTransfer();
                }
            }
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("결과", EditorStyles.boldLabel);
        scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.MinHeight(180));
        EditorGUILayout.TextArea(report, GUILayout.ExpandHeight(true));
        EditorGUILayout.EndScrollView();
    }

    private Dictionary<string, GameObject> BuildMap(GameObject root, out List<string> duplicatePaths)
    {
        var map = new Dictionary<string, GameObject>();
        duplicatePaths = new List<string>();
        AddRecursive(root.transform, root.transform, "", map, duplicatePaths);
        return map;
    }

    private void AddRecursive(
        Transform root, Transform current, string parentPath,
        Dictionary<string, GameObject> map, List<string> duplicatePaths)
    {
        if (!includeInactive && !current.gameObject.activeInHierarchy)
            return;

        string path = current == root
            ? ""
            : (string.IsNullOrEmpty(parentPath) ? current.name : parentPath + "/" + current.name);

        if (map.ContainsKey(path))
            duplicatePaths.Add(path);
        else
            map.Add(path, current.gameObject);

        foreach (Transform child in current)
            AddRecursive(root, child, path, map, duplicatePaths);
    }

    private string BuildPreview()
    {
        var sourceMap = BuildMap(sourceRoot, out var sourceDuplicates);
        var targetMap = BuildMap(targetRoot, out var targetDuplicates);

        int matched = 0, layerChanges = 0, obstacleSources = 0, missing = 0;
        var lines = new List<string>();

        foreach (var pair in sourceMap)
        {
            if (!targetMap.TryGetValue(pair.Key, out GameObject target))
            {
                missing++;
                continue;
            }

            matched++;
            GameObject source = pair.Value;

            if (source.layer != target.layer)
                layerChanges++;

            if (source.GetComponent<NavMeshObstacle>() != null)
                obstacleSources++;

            lines.Add($"{pair.Key} | Layer: {LayerMask.LayerToName(source.layer)} → " +
                      $"{LayerMask.LayerToName(target.layer)}" +
                      (source.GetComponent<NavMeshObstacle>() != null ? " | NavMeshObstacle 복사 예정" : ""));
        }

        lines.Insert(0,
            $"일치 오브젝트: {matched}\n" +
            $"Layer 변경 예정: {layerChanges}\n" +
            $"NavMeshObstacle 원본 보유: {obstacleSources}\n" +
            $"새 맵에서 대응 항목을 찾지 못함: {missing}\n" +
            $"기존 맵 중복 경로: {sourceDuplicates.Count}, 새 맵 중복 경로: {targetDuplicates.Count}\n" +
            "※ 경로가 완전히 일치하는 오브젝트만 처리합니다.\n");

        if (sourceDuplicates.Count > 0 || targetDuplicates.Count > 0)
            lines.Add("\n[주의] 같은 부모 아래 동일한 이름의 오브젝트가 있어 경로가 중복됩니다. 해당 항목은 정확히 매칭되지 않을 수 있습니다.");

        return string.Join("\n", lines);
    }

    private string ApplyTransfer()
    {
        var sourceMap = BuildMap(sourceRoot, out var sourceDuplicates);
        var targetMap = BuildMap(targetRoot, out var targetDuplicates);

        int applied = 0, layerChanges = 0, obstaclesAdded = 0, obstaclesUpdated = 0, missing = 0;
        var lines = new List<string>();

        Undo.RegisterFullObjectHierarchyUndo(targetRoot, "Transfer Ghost Mansion NavMesh Settings");

        foreach (var pair in sourceMap)
        {
            if (!targetMap.TryGetValue(pair.Key, out GameObject target))
            {
                missing++;
                continue;
            }

            GameObject source = pair.Value;
            bool changed = false;

            string sourceLayerName = LayerMask.LayerToName(source.layer);
            int targetLayer = LayerMask.NameToLayer(sourceLayerName);

            if (targetLayer >= 0 && target.layer != targetLayer)
            {
                Undo.RecordObject(target, "Copy Layer");
                target.layer = targetLayer;
                layerChanges++;
                changed = true;
            }

            NavMeshObstacle sourceObstacle = source.GetComponent<NavMeshObstacle>();
            if (sourceObstacle != null)
            {
                NavMeshObstacle targetObstacle = target.GetComponent<NavMeshObstacle>();

                if (targetObstacle == null)
                {
                    targetObstacle = Undo.AddComponent<NavMeshObstacle>(target);
                    obstaclesAdded++;
                }
                else
                {
                    Undo.RecordObject(targetObstacle, "Update NavMeshObstacle");
                    obstaclesUpdated++;
                }

                targetObstacle.shape = sourceObstacle.shape;
                targetObstacle.center = sourceObstacle.center;
                targetObstacle.size = sourceObstacle.size;
                targetObstacle.radius = sourceObstacle.radius;
                targetObstacle.height = sourceObstacle.height;
                targetObstacle.carving = sourceObstacle.carving;
                targetObstacle.carveOnlyStationary = sourceObstacle.carveOnlyStationary;
                targetObstacle.carvingMoveThreshold = sourceObstacle.carvingMoveThreshold;
                targetObstacle.carvingTimeToStationary = sourceObstacle.carvingTimeToStationary;

                EditorUtility.SetDirty(targetObstacle);
                changed = true;
            }

            if (changed)
            {
                EditorUtility.SetDirty(target);
                applied++;
            }
        }

        EditorSceneManager.MarkSceneDirty(targetRoot.scene);

        lines.Insert(0,
            $"적용 완료\n" +
            $"설정이 변경된 오브젝트: {applied}\n" +
            $"Layer 변경: {layerChanges}\n" +
            $"NavMeshObstacle 추가: {obstaclesAdded}\n" +
            $"NavMeshObstacle 설정 갱신: {obstaclesUpdated}\n" +
            $"새 맵에서 대응 항목을 찾지 못함: {missing}\n" +
            $"중복 경로: 기존 {sourceDuplicates.Count}, 새 맵 {targetDuplicates.Count}\n\n" +
            "메시, 재질, Transform, 조명, 기존 Collider는 변경하지 않았습니다.\n" +
            "새 메인씬을 저장한 뒤 NavMeshSurface를 새로 Bake하세요.");

        return string.Join("\n", lines);
    }
}
#endif
