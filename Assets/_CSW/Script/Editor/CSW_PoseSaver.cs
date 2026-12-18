
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;

public static class CSW_PoseSaver
{
    [MenuItem("CSW/Save Current Pose")]
    private static void SavePose()
    {
        GameObject root = Selection.activeGameObject;

        if (root == null)
        {
            Debug.LogWarning("캐릭터를 선택하세요.");
            return;
        }

        Animator animator = root.GetComponent<Animator>();

        if (animator == null)
        {
            Debug.LogWarning("Animator가 없습니다.");
            return;
        }

        string path = EditorUtility.SaveFilePanelInProject(
            "자세 저장",
            "TitleIdle",
            "anim",
            "저장 위치를 선택하세요."
        );

        if (string.IsNullOrEmpty(path))
            return;

        AnimationClip clip = new AnimationClip();
        clip.frameRate = 30f;

        Transform[] bones =
            root.GetComponentsInChildren<Transform>(true);

        foreach (Transform bone in bones)
        {
            if (!bone.name.StartsWith("mixamorig:"))
                continue;

            string bonePath =
                AnimationUtility.CalculateTransformPath(
                    bone, root.transform);

            Vector3 pos = bone.localPosition;
            Quaternion rot = bone.localRotation;
            Vector3 scale = bone.localScale;

            SetCurve(clip, bonePath, "m_LocalPosition.x", pos.x);
            SetCurve(clip, bonePath, "m_LocalPosition.y", pos.y);
            SetCurve(clip, bonePath, "m_LocalPosition.z", pos.z);

            SetCurve(clip, bonePath, "m_LocalRotation.x", rot.x);
            SetCurve(clip, bonePath, "m_LocalRotation.y", rot.y);
            SetCurve(clip, bonePath, "m_LocalRotation.z", rot.z);
            SetCurve(clip, bonePath, "m_LocalRotation.w", rot.w);

            SetCurve(clip, bonePath, "m_LocalScale.x", scale.x);
            SetCurve(clip, bonePath, "m_LocalScale.y", scale.y);
            SetCurve(clip, bonePath, "m_LocalScale.z", scale.z);
        }

        clip.EnsureQuaternionContinuity();

        path = AssetDatabase.GenerateUniqueAssetPath(path);
        AssetDatabase.CreateAsset(clip, path);

        string controllerPath =
            AssetDatabase.GenerateUniqueAssetPath(
                path.Replace(".anim", ".controller"));

        AnimatorController controller =
            AnimatorController.CreateAnimatorControllerAtPath(
                controllerPath);

        controller.AddMotion(clip);

        Undo.RecordObject(animator, "Assign Pose Controller");

        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;

        EditorUtility.SetDirty(animator);
        AssetDatabase.SaveAssets();

        Debug.Log("현재 자세 저장 완료: " + path);
    }

    private static void SetCurve(
        AnimationClip clip,
        string path,
        string property,
        float value)
    {
        EditorCurveBinding binding =
            EditorCurveBinding.FloatCurve(
                path, typeof(Transform), property);

        AnimationCurve curve = AnimationCurve.Constant(
            0f, 1f, value);

        AnimationUtility.SetEditorCurve(
            clip, binding, curve);
    }
}
