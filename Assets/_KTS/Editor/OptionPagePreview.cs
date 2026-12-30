using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace KTS.Editor
{
    [CustomEditor(typeof(GameOptionManager))]
    public sealed class OptionPagePreview : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var menu = (GameOptionManager)target;
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (!Application.isPlaying && stage != null && stage.scene == menu.gameObject.scene)
            {
                serializedObject.Update();
                var tabs = serializedObject.FindProperty("sections");
                var pages = serializedObject.FindProperty("optionPages");
                EditorGUILayout.LabelField("옵션 페이지 미리보기", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox("페이지를 선택한 뒤 Hierarchy에서 항목을 골라 Rect Transform을 조절하세요. 미리보기 상태도 프리팹에 저장됩니다.", MessageType.Info);
                int current = 0;
                for (int i = 0; i < tabs.arraySize && i < pages.arraySize; i++)
                {
                    var tab = tabs.GetArrayElementAtIndex(i).objectReferenceValue as Button;
                    var page = pages.GetArrayElementAtIndex(i).objectReferenceValue as GameObject;
                    if (!tab || !page) continue;
                    if (page.activeSelf) current = i;
                    if (GUILayout.Button(tab.GetComponentInChildren<TMP_Text>(true).text))
                        Preview(menu, i, false);
                }
                if (tabs.arraySize > 0 && GUILayout.Button("종료 확인창 보기"))
                    Preview(menu, current, true);
                EditorGUILayout.Space();
            }
            DrawDefaultInspector();
        }

        private static void Preview(GameOptionManager menu, int index, bool popup)
        {
            Undo.RegisterFullObjectHierarchyUndo(menu.gameObject, "옵션 페이지 미리보기");
            menu.PreviewOptionPage(index, popup);
            EditorSceneManager.MarkSceneDirty(menu.gameObject.scene);
        }
    }
}
