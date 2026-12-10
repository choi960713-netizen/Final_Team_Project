using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace KTS.EditorTools
{
    // Assets/_KTS/Editor에 넣고 사용. 기존 Carry 상태와 Transition은 유지.
    public class LargeCarryAnimatorSetup : EditorWindow
    {
        private AnimatorController controller;
        private AnimationClip soloIdle, soloWalk, coopIdle, coopWalk;
        private const string ParameterName = "CarryMode";
        private const string TreeName = "KTS_CarryMode";

        [MenuItem("Tools/KTS/Large Carry Animator Setup")]
        private static void Open()
        {
            var window = GetWindow<LargeCarryAnimatorSetup>("Large Carry Setup");
            if (Selection.activeObject is AnimatorController selected) window.controller = selected;
            window.Show();
        }

        private void OnGUI()
        {
            EditorGUILayout.HelpBox("Back up the controller first. Existing Carry transitions and motion are preserved. Assign four looping clips; the same pair can be reused temporarily.", MessageType.Info);
            controller = (AnimatorController)EditorGUILayout.ObjectField("Controller", controller, typeof(AnimatorController), false);
            soloIdle = ClipField("Solo Idle", soloIdle);
            soloWalk = ClipField("Solo Walk", soloWalk);
            coopIdle = ClipField("Coop Idle", coopIdle);
            coopWalk = ClipField("Coop Walk", coopWalk);

            using (new EditorGUI.DisabledScope(controller == null || soloIdle == null || soloWalk == null || coopIdle == null || coopWalk == null))
            {
                if (GUILayout.Button("Apply to Carry State")) Apply();
            }
        }

        private static AnimationClip ClipField(string label, AnimationClip clip)
        {
            return (AnimationClip)EditorGUILayout.ObjectField(label, clip, typeof(AnimationClip), false);
        }

        private void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Notify("Exit Play mode first."); return; }
            var layer = controller.layers.FirstOrDefault(l => l.name == "Base Layer");
            if (layer == null) { Notify("Base Layer not found."); return; }
            var carry = layer.stateMachine.states.Select(s => s.state).FirstOrDefault(s => s.name == "Carry");
            if (carry == null || carry.motion == null) { Notify("Carry state or existing motion not found."); return; }
            if (!controller.parameters.Any(p => p.name == "MoveSpeed" && p.type == AnimatorControllerParameterType.Float)) { Notify("Float MoveSpeed parameter not found."); return; }
            var existingParam = controller.parameters.FirstOrDefault(p => p.name == ParameterName);
            if (existingParam != null && existingParam.type != AnimatorControllerParameterType.Float) { Notify("CarryMode exists but is not Float."); return; }
            if (carry.motion is BlendTree existing && existing.name == TreeName) { Notify("Already configured. Edit the two child Blend Trees in Animator."); return; }
            string path = AssetDatabase.GetAssetPath(controller);
            if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/")) { Notify("Select a writable controller under Assets."); return; }
            if (!EditorUtility.DisplayDialog("Modify Animator Controller", "Update " + path + "? Existing Carry motion will become the first child. Keep a backup in version control.", "Apply", "Cancel")) return;

            Motion original = carry.motion;
            Undo.RecordObject(controller, "Add CarryMode");
            Undo.RecordObject(carry, "Wrap Carry Motion");
            if (existingParam == null) controller.AddParameter(ParameterName, AnimatorControllerParameterType.Float);

            BlendTree solo = NewTree("KTS_LargeSolo", "MoveSpeed");
            solo.AddChild(soloIdle, 0f);
            solo.AddChild(soloWalk, 1f);
            BlendTree coop = NewTree("KTS_LargeCoop", "MoveSpeed");
            coop.AddChild(coopIdle, 0f);
            coop.AddChild(coopWalk, 1f);
            BlendTree root = NewTree(TreeName, ParameterName);
            root.AddChild(original, 0f);
            root.AddChild(solo, 1f);
            root.AddChild(coop, 2f);
            carry.motion = root;

            EditorUtility.SetDirty(solo);
            EditorUtility.SetDirty(coop);
            EditorUtility.SetDirty(root);
            EditorUtility.SetDirty(carry);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            Selection.activeObject = controller;
            Notify("CarryMode Blend Tree created. Existing transitions were not changed.");
        }

        private BlendTree NewTree(string treeName, string parameter)
        {
            var tree = new BlendTree { name = treeName, blendType = BlendTreeType.Simple1D, blendParameter = parameter, useAutomaticThresholds = false };
            AssetDatabase.AddObjectToAsset(tree, controller);
            Undo.RegisterCreatedObjectUndo(tree, "Create Carry Blend Tree");
            return tree;
        }

        private static void Notify(string message)
        {
            EditorUtility.DisplayDialog("Large Carry Setup", message, "OK");
        }
    }
}
