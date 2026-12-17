using System.Collections.Generic;
using Fusion;
using UnityEditor;
using UnityEngine;

namespace KTS
{
    [CustomEditor(typeof(RoomItemPool))]
    public sealed class RoomItemPoolEditor : UnityEditor.Editor
    {
        private readonly Dictionary<ItemSize, List<NetworkObject>> catalog = new();

        private void OnEnable()
        {
            Refresh();
            EditorApplication.projectChanged += Refresh;
        }

        private void OnDisable() => EditorApplication.projectChanged -= Refresh;

        private void Refresh()
        {
            catalog.Clear();
            foreach (var id in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_KTS/Prefabs/Box/Small", "Assets/_KTS/Prefabs/Box/Medium", "Assets/_KTS/Prefabs/Box/Large" }))
            {
                var obj = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(id));
                if (!obj || !obj.TryGetComponent(out CarryableItem item) ||
                    !obj.TryGetComponent(out NetworkObject net) || !obj.GetComponent<BoxCollider>()) continue;
                if (!catalog.TryGetValue(item.Size, out var list))
                    catalog[item.Size] = list = new List<NetworkObject>();
                list.Add(net);
            }
            foreach (var list in catalog.Values)
                list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            Repaint();
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.HelpBox("직접 선택을 끄면 웨이포인트 기본 목록을 사용합니다. 켠 상태에서 0개를 선택하면 해당 크기는 생성되지 않습니다.", MessageType.Info);
            DrawGroup("small", "소형", ItemSize.Small);
            DrawGroup("medium", "중형", ItemSize.Medium);
            DrawGroup("large", "대형", ItemSize.Large);
            serializedObject.ApplyModifiedProperties();
        }

        private void DrawGroup(string field, string title, ItemSize size)
        {
            var group = serializedObject.FindProperty(field);
            var custom = group.FindPropertyRelative("useCustom");
            var items = group.FindPropertyRelative("items");
            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(custom, new GUIContent(title + " 직접 선택"));
            if (!custom.boolValue) return;
            if (!catalog.TryGetValue(size, out var list))
            {
                EditorGUILayout.HelpBox("Box 폴더에서 후보를 찾지 못했습니다.", MessageType.Warning);
                return;
            }
            items.isExpanded = EditorGUILayout.Foldout(items.isExpanded, $"가구 목록 ({items.arraySize}개 선택)", true);
            if (!items.isExpanded) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("전체 선택"))
                {
                    items.arraySize = list.Count;
                    for (int i = 0; i < list.Count; i++)
                        items.GetArrayElementAtIndex(i).objectReferenceValue = list[i];
                }
                if (GUILayout.Button("전체 해제")) items.ClearArray();
            }
            foreach (var prefab in list)
            {
                int index = items.arraySize - 1;
                while (index >= 0 && items.GetArrayElementAtIndex(index).objectReferenceValue != prefab)
                    index--;
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool selected = EditorGUILayout.ToggleLeft(prefab.name, index >= 0);
                    if (GUILayout.Button("보기", GUILayout.Width(42))) EditorGUIUtility.PingObject(prefab.gameObject);
                    if (selected && index < 0)
                    {
                        items.arraySize++;
                        items.GetArrayElementAtIndex(items.arraySize - 1).objectReferenceValue = prefab;
                    }
                    else if (!selected && index >= 0)
                    {
                        items.GetArrayElementAtIndex(index).objectReferenceValue = null;
                        items.DeleteArrayElementAtIndex(index);
                    }
                }
            }
        }
    }
}
