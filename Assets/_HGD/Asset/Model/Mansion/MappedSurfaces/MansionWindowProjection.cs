using UnityEngine;

// These two fixed window projectors share their aperture and baked occlusion with the dust volumes.
[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class MansionWindowProjection : MonoBehaviour
{
    [SerializeField] MeshRenderer[] windows = new MeshRenderer[2];

    public void SetWindows(MeshRenderer[] sources)
    {
        windows = sources;
        Publish();
    }

    void OnEnable() => Publish();

    void OnDisable() => Shader.SetGlobalFloat("_MansionWindowProjectionEnabled",0);

    public void Publish()
    {
        if (!isActiveAndEnabled || windows == null || windows.Length != 2 || !windows[0] || !windows[1])
        {
            Shader.SetGlobalFloat("_MansionWindowProjectionEnabled",0);
            return;
        }
        Shader.SetGlobalTexture("_MansionWindowAperture",windows[0].sharedMaterial.GetTexture("_Aperture"));
        for (int i=0;i<2;i++)
        {
            var window=windows[i];
            var material=window.sharedMaterial;
            string suffix=i.ToString();
            Shader.SetGlobalMatrix("_MansionWindowWorldToLocal"+suffix,window.transform.worldToLocalMatrix);
            Shader.SetGlobalTexture("_MansionWindowBlockers"+suffix,material.GetTexture("_Blockers"));
            var shear=material.GetVector("_Shear");
            var direction=window.transform.TransformVector(new Vector3(1,shear.x,shear.y)).normalized;
            Shader.SetGlobalVector("_MansionWindowShear"+suffix,shear);
            Shader.SetGlobalVector("_MansionWindowDirection"+suffix,new Vector4(direction.x,direction.y,direction.z,i==0?1.12f:.83f));
        }
        Shader.SetGlobalFloat("_MansionWindowProjectionEnabled",1);
    }
}
