using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Applies HGD/GhostMansion/ExteriorWeatheringURP (non-repeating world-space damp, rain streaks, moss & soot)
/// to exterior stone & roof materials with haunted moonlit readability.
/// Never moves GhostMansion or Mansion_GroundsAndGarden transforms!
/// </summary>
public static class GhostMansionExteriorWeatheringApply
{
    private const string RootPath = "Assets/_HGD/Asset/Model/Mansion";

    [MenuItem("Tools/Ghost Mansion/Apply Exterior Haunted Weathering")]
    public static void ApplyWeathering()
    {
        Shader extShader = Shader.Find("HGD/GhostMansion/ExteriorWeatheringURP");
        if (extShader == null)
        {
            Debug.LogWarning("[GhostMansionExteriorWeatheringApply] Shader HGD/GhostMansion/ExteriorWeatheringURP not found yet.");
            return;
        }

        string matDir = RootPath + "/Materials";
        var mWall = AssetDatabase.LoadAssetAtPath<Material>(matDir + "/GM_Wall_BathSandstone.mat");
        if (mWall != null)
        {
            mWall.shader = extShader;
            mWall.SetColor("_BaseColor", new Color(0.86f, 0.85f, 0.82f, 1f));
            mWall.SetFloat("_OcclusionStrength", 0.72f);
            mWall.SetFloat("_Smoothness", 0.16f);
            mWall.SetFloat("_Desaturate", 0.30f);
            mWall.SetFloat("_DampHeight", 3.8f);
            mWall.SetFloat("_DampStrength", 0.62f);
            mWall.SetColor("_DampColor", new Color(0.11f, 0.14f, 0.10f, 1f));
            mWall.SetFloat("_StreakStrength", 0.68f);
            mWall.SetColor("_StreakColor", new Color(0.09f, 0.09f, 0.10f, 1f));
            mWall.SetFloat("_BlotchStrength", 0.56f);
            mWall.SetFloat("_MossStrength", 0.46f);
            mWall.SetColor("_MossColor", new Color(0.13f, 0.20f, 0.10f, 1f));
            mWall.SetFloat("_MoonAmbientBoost", 0.038f);
            EditorUtility.SetDirty(mWall);
        }

        var mStone = AssetDatabase.LoadAssetAtPath<Material>(matDir + "/GM_Stone_Limestone.mat");
        if (mStone != null)
        {
            mStone.shader = extShader;
            mStone.SetColor("_BaseColor", new Color(0.84f, 0.83f, 0.80f, 1f));
            mStone.SetFloat("_OcclusionStrength", 0.68f);
            mStone.SetFloat("_Smoothness", 0.18f);
            mStone.SetFloat("_Desaturate", 0.26f);
            mStone.SetFloat("_DampHeight", 3.4f);
            mStone.SetFloat("_DampStrength", 0.56f);
            mStone.SetColor("_DampColor", new Color(0.11f, 0.14f, 0.10f, 1f));
            mStone.SetFloat("_StreakStrength", 0.58f);
            mStone.SetColor("_StreakColor", new Color(0.10f, 0.10f, 0.11f, 1f));
            mStone.SetFloat("_BlotchStrength", 0.50f);
            mStone.SetFloat("_MossStrength", 0.42f);
            mStone.SetColor("_MossColor", new Color(0.13f, 0.20f, 0.10f, 1f));
            mStone.SetFloat("_MoonAmbientBoost", 0.038f);
            EditorUtility.SetDirty(mStone);
        }

        var mRoof = AssetDatabase.LoadAssetAtPath<Material>(matDir + "/GM_Roof_BlueSlate.mat");
        if (mRoof != null)
        {
            mRoof.shader = extShader;
            mRoof.SetColor("_BaseColor", new Color(0.78f, 0.82f, 0.88f, 1f));
            mRoof.SetFloat("_OcclusionStrength", 0.65f);
            mRoof.SetFloat("_Smoothness", 0.22f);
            mRoof.SetFloat("_Desaturate", 0.22f);
            mRoof.SetFloat("_DampHeight", 0.0f);
            mRoof.SetFloat("_DampStrength", 0.0f);
            mRoof.SetFloat("_StreakStrength", 0.48f);
            mRoof.SetColor("_StreakColor", new Color(0.09f, 0.10f, 0.12f, 1f));
            mRoof.SetFloat("_BlotchStrength", 0.54f);
            mRoof.SetFloat("_MossStrength", 0.52f);
            mRoof.SetColor("_MossColor", new Color(0.13f, 0.21f, 0.10f, 1f));
            mRoof.SetFloat("_MoonAmbientBoost", 0.045f);
            EditorUtility.SetDirty(mRoof);
        }

        var oldOv = GameObject.Find("Mansion_Facade_Weathering_Overlays");
        if (oldOv != null) Object.DestroyImmediate(oldOv);

        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
            EditorSceneManager.SaveOpenScenes();
        Debug.Log("[GhostMansionExteriorWeatheringApply] Applied haunted exterior weathering cleanly.");
    }
}
