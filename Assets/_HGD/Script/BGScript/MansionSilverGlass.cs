using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// 반사면은 가구 원점 기준이다. 이동하거나 회전해도 반사 카메라가 따라간다.
[DefaultExecutionOrder(10000)]
public sealed class MansionSilverGlass : MonoBehaviour
{
    public Vector3 point, normal;
    public int slot;
    Camera reflection;
    RenderTexture target;
    Renderer surface;
    MaterialPropertyBlock props;
    static readonly Plane[] planes = new Plane[6];
    static bool busy;
    float next;
    bool activeMap;
    void LateUpdate()
    {
        if (Time.unscaledTime < next) return;
        RenderFor(Camera.main);
    }
    public void RenderFor(Camera source)
    {
        if (busy || !source || source == reflection) return;
        if (!surface) surface=GetComponentInChildren<MeshRenderer>();
        if (!surface || !surface.enabled) return;
        Vector3 p=transform.TransformPoint(point), n=transform.TransformDirection(normal).normalized;
        Vector3 view=source.transform.position-p;
        float distance=view.magnitude;
        GeometryUtility.CalculateFrustumPlanes(source, planes);
        if (surface.forceRenderingOff || distance>12 || Vector3.Dot(n,view)<.045f || !GeometryUtility.TestPlanesAABB(planes,surface.bounds))
        {
            if(activeMap) Release();
            next=Time.unscaledTime+.12f;
            return;
        }
        next=Time.unscaledTime+(distance<5?.033f:distance<8?.10f:.16f);
        if(!reflection)
        {
            var go=new GameObject("Silvered glass capture",typeof(Camera));
            go.hideFlags=HideFlags.HideAndDontSave;
            reflection=go.GetComponent<Camera>();
            reflection.enabled=false;
            var data=reflection.GetUniversalAdditionalCameraData();
            data.renderShadows=false;
            data.renderPostProcessing=false;
            props=new MaterialPropertyBlock();
        }
        // 가까이에서만 고해상도 반사를 사용하고 거리 경계에서는 버퍼를 유지한다.
        bool low=distance>(target && target.width==320 ? 5.6f : 6.6f);
        if(target && target.width!=(low?320:640)) Release();
        if(!target)
        {
            target=new RenderTexture(low?320:640,low?192:384,24,RenderTextureFormat.DefaultHDR);
            target.hideFlags=HideFlags.HideAndDontSave;
            target.wrapMode=TextureWrapMode.Clamp;
            target.Create();
        }
        // 반사 시 좌우를 한 번 더 뒤집어 일반 카메라와 같은 면 방향을 유지한다.
        reflection.CopyFrom(source);
        // 자기 몸을 숨기는 1인칭 설정은 거울에 적용하지 않는다.
        int bodyLayer=LayerMask.NameToLayer("LocalPlayerBody");
        if(bodyLayer>=0) reflection.cullingMask |= 1 << bodyLayer;
        reflection.enabled=false;
        reflection.stereoTargetEye=StereoTargetEyeMask.None;
        reflection.useOcclusionCulling=false;
        reflection.targetTexture=target;
        reflection.transform.SetPositionAndRotation(p+Vector3.Reflect(view,n),
            Quaternion.LookRotation(Vector3.Reflect(source.transform.forward,n),Vector3.Reflect(source.transform.up,n)));
        reflection.ResetWorldToCameraMatrix();
        reflection.ResetCullingMatrix();
        var v=reflection.worldToCameraMatrix;
        var projection=source.projectionMatrix;
        projection.m02=-projection.m02;
        reflection.projectionMatrix=projection;
        // 유리 뒤에 있는 벽과 거울 자체가 반사에 끼어들지 않도록 자른다.
        var q=v.MultiplyPoint(p+n*.018f);
        var a=v.MultiplyVector(n);
        reflection.projectionMatrix=reflection.CalculateObliqueMatrix(new Vector4(a.x,a.y,a.z,-Vector3.Dot(a,q)));
        busy=true;
        bool old=surface.forceRenderingOff;
        try
        {
            surface.forceRenderingOff=true;
            RenderPipeline.SubmitRenderRequest(reflection,new UniversalRenderPipeline.SingleCameraRequest { destination=target });
        }
        finally {surface.forceRenderingOff=old; busy=false;}
        surface.GetPropertyBlock(props,slot);
        props.SetTexture("_SilverView",target);
        props.SetMatrix("_SilverVP",reflection.projectionMatrix*v);
        props.SetFloat("_Ready",1);
        surface.SetPropertyBlock(props,slot);
        activeMap=true;
    }
    void Release()
    {
        if(surface && activeMap) surface.SetPropertyBlock(null,slot);
        activeMap=false;
        if(reflection) reflection.targetTexture=null;
        if(target){target.Release();if(Application.isPlaying) Destroy(target);else DestroyImmediate(target);target=null;}
    }
    void OnDisable()
    {
        Release();
        if(reflection){if(Application.isPlaying) Destroy(reflection.gameObject);else DestroyImmediate(reflection.gameObject);}
    }
}

