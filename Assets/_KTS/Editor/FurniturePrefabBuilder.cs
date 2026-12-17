using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Fusion;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace KTS.Editor
{
    public static class FurniturePrefabBuilder
    {
        private const string Source = "Assets/_HGD/Asset/Model/MansionProps";
        private const string OutlineMaterial = "Assets/_KTS/Materials/M_FurnitureOutline.mat";
        private const string Box = "Assets/_KTS/Prefabs/Box";

        [MenuItem("KTS/Furniture/Generate Missing and Register")]
        public static void Generate() => Process(true, false);

        [MenuItem("KTS/Furniture/Validate")]
        public static void Validate() => Process(false, false);

        [MenuItem("KTS/Furniture/Rebuild from Box Templates")]
        private static void Rebuild()
        {
            if (EditorUtility.DisplayDialog("이삿짐 재생성", "가구 설정을 상자 기본값에서 다시 계산합니다. 같은 모델의 기존 잡는 위치와 회전은 유지합니다. 웨이포인트 후보도 교체합니다.", "재생성", "취소"))
                Process(true, true);
        }

        private static void Process(bool write, bool rebuild)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Play Mode를 종료하세요.");
            foreach (ItemSize size in new[] { ItemSize.Small, ItemSize.Medium, ItemSize.Large })
            {
                string input = Source + "/" + (size == ItemSize.Medium ? "Middle" : size.ToString());
                string output = $"{Box}/{size}";
                string[] files = Directory.GetFiles(input).Where(f => f.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                    .Select(f => f.Replace((char)92, '/')).OrderBy(f => f, StringComparer.Ordinal).ToArray();
                if (files.Length == 0) throw new InvalidDataException(input);
                if (write && !AssetDatabase.IsValidFolder(output)) AssetDatabase.CreateFolder(Box, size.ToString());
                var list = new List<NetworkObject>();
                foreach (var file in files)
                {
                    var model = AssetDatabase.LoadAssetAtPath<GameObject>(file);
                    string path = $"{output}/{Path.GetFileNameWithoutExtension(file)}.prefab";
                    if (write && (rebuild || !File.Exists(path))) Build(model, size, path);
                    var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (!asset || !asset.TryGetComponent(out NetworkObject net) || !asset.GetComponent<NetworkTransform>() ||
                        !asset.TryGetComponent(out CarryableItem item) || item.Size != size ||
                        !asset.TryGetComponent(out BoxCollider box) || !asset.GetComponent<ItemOutline>() ||
                        !AssetDatabase.GetDependencies(path).Contains(file))
                        throw new InvalidDataException(path);
                    var visual = asset.transform.Find(model.name);
                    if (!visual || !visual.GetComponentInChildren<MeshRenderer>()) throw new InvalidDataException(path);
                    var outline = asset.transform.Find("Outline");
                    var binding = new SerializedObject(asset.GetComponent<ItemOutline>());
                    var material = AssetDatabase.LoadAssetAtPath<Material>(OutlineMaterial);
                    if (!outline || outline.gameObject.activeSelf || !material ||
                        binding.FindProperty("outlineModel").objectReferenceValue != visual ||
                        outline.GetComponent<MeshRenderer>().sharedMaterial != material ||
                        outline.GetComponent<MeshFilter>().sharedMesh != null ||
                        visual.GetComponentsInChildren<MeshFilter>().Length != 1)
                        throw new InvalidDataException($"가구 외곽선 확인 필요: {path}");
                    var bounds = Measure(visual, asset.transform);
                    if ((bounds.size - box.size).magnitude > 0.005f || (bounds.center - box.center).magnitude > 0.005f)
                        throw new InvalidDataException($"모델과 Collider 불일치: {path}");
                    if (size == ItemSize.Large)
                        foreach (string end in new[] { "GrabA", "GrabB" })
                            if (!asset.GetComponent<LargeCarryGrip>() || !asset.transform.Find(end + "/LeftHandTarget") ||
                                !asset.transform.Find(end + "/RightHandTarget")) throw new InvalidDataException(path);
                    var labels = AssetDatabase.GetLabels(asset);
                    if (!labels.Contains("FusionPrefab"))
                    {
                        if (!write) throw new InvalidDataException("FusionPrefab: " + path);
                        AssetDatabase.SetLabels(asset, labels.Append("FusionPrefab").ToArray());
                    }
                    list.Add(net);
                }
                string point = $"{Box}/Item Spawn - {size}.prefab";
                var pointAsset = AssetDatabase.LoadAssetAtPath<GameObject>(point);
                var data = new SerializedObject(pointAsset.GetComponent<ItemSpawnPoint>());
                var candidates = data.FindProperty("prefabs");
                if (data.FindProperty("size").enumValueIndex != (int)size) throw new InvalidDataException(point);
                if (write)
                {
                    candidates.arraySize = list.Count;
                    for (int i = 0; i < list.Count; i++) candidates.GetArrayElementAtIndex(i).objectReferenceValue = list[i];
                    data.ApplyModifiedPropertiesWithoutUndo();
                    PrefabUtility.SavePrefabAsset(pointAsset);
                }
                if (candidates.arraySize != list.Count || !list.ToHashSet().SetEquals(Enumerable.Range(0,candidates.arraySize)
                    .Select(i => candidates.GetArrayElementAtIndex(i).objectReferenceValue as NetworkObject)))
                    throw new InvalidDataException(point);
                Debug.Log($"[Furniture] {size} {list.Count}개 확인");
            }
        }

        private static Bounds Measure(Transform model, Transform root)
        {
            var bounds = new Bounds();
            bool first = true;
            foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                var local = renderer.localBounds;
                var matrix = root.worldToLocalMatrix * renderer.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var p = matrix.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents,
                        new Vector3((i&1)==0?-1:1, (i&2)==0?-1:1, (i&4)==0?-1:1)));
                    if (first) bounds = new Bounds(p, Vector3.zero);
                    else bounds.Encapsulate(p);
                    first = false;
                }
            }
            if (first || bounds.size.x <= 0 || bounds.size.y <= 0 || bounds.size.z <= 0)
                throw new InvalidDataException(model.name);
            return bounds;
        }

        private static void Build(GameObject model, ItemSize size, string path)
        {
            var obj = PrefabUtility.LoadPrefabContents($"{Box}/{size}Box.prefab");
            try
            {
                var root = obj.transform;
                obj.name = model.name;
                root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                root.localScale = Vector3.one;
                Object.DestroyImmediate(obj.GetComponent<MeshRenderer>());
                Object.DestroyImmediate(obj.GetComponent<MeshFilter>());
                var visual = ((GameObject)PrefabUtility.InstantiatePrefab(model, root)).transform;
                visual.localPosition = Vector3.zero;
                var bounds = Measure(visual, root);
                if (size == ItemSize.Large && bounds.size.z > bounds.size.x)
                {
                    visual.localRotation = Quaternion.Euler(0, 90, 0) * visual.localRotation;
                    bounds = Measure(visual, root);
                }
                visual.localPosition = -bounds.center;
                var box = obj.GetComponent<BoxCollider>();
                box.center = Vector3.zero;
                box.size = bounds.size;
                var outline = root.Find("Outline");
                outline.localScale = Vector3.one;
                outline.gameObject.SetActive(false);
                outline.GetComponent<MeshFilter>().sharedMesh = null;
                outline.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(OutlineMaterial);
                var outlineData = new SerializedObject(obj.GetComponent<ItemOutline>());
                outlineData.FindProperty("outlineModel").objectReferenceValue = visual;
                outlineData.ApplyModifiedPropertiesWithoutUndo();
                var data = new SerializedObject(obj.GetComponent<CarryableItem>());
                data.FindProperty("itemName").stringValue = model.name;
                CargoAppraisal.Apply(data);
                data.ApplyModifiedPropertiesWithoutUndo();
                if (size == ItemSize.Large)
                {
                    // 동일한 모델을 다시 만들 때 가구별 접촉점과 방향을 유지한다.
                    var previous = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    bool keepGrip = previous && AssetDatabase.GetDependencies(path).Contains(AssetDatabase.GetAssetPath(model));
                    foreach (var end in new[] { root.Find("GrabA"), root.Find("GrabB") })
                    {
                        var saved = keepGrip ? previous.transform.Find(end.name) : null;
                        if (saved && saved.Find("LeftHandTarget") && saved.Find("RightHandTarget"))
                        {
                            end.SetLocalPositionAndRotation(saved.localPosition, saved.localRotation);
                            foreach (string handName in new[] { "LeftHandTarget", "RightHandTarget" })
                            {
                                var contact = saved.Find(handName);
                                end.Find(handName).SetLocalPositionAndRotation(contact.localPosition, contact.localRotation);
                            }
                            continue;
                        }
                        end.localPosition = Vector3.right * Mathf.Sign(end.localPosition.x) * bounds.extents.x;
                        foreach (var hand in new[] { end.Find("LeftHandTarget"), end.Find("RightHandTarget") })
                            hand.localPosition = new Vector3(Mathf.Sign(hand.localPosition.x) * Mathf.Min(.445f, bounds.size.z * .445f),
                                Mathf.Min(.828f, bounds.size.y * .85f) - bounds.extents.y, 0);
                    }
                }
                PrefabUtility.SaveAsPrefabAsset(obj, path, out bool ok);
                if (!ok) throw new IOException(path);
            }
            finally { PrefabUtility.UnloadPrefabContents(obj); }
        }
    }
}
