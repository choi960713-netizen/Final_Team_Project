using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// 반사면은 가구 원점 기준이다. 이동하거나 회전해도 반사 카메라가 따라간다.
[DefaultExecutionOrder(10000)]
public sealed class MansionSilverGlass : MonoBehaviour
{
    public Vector3 point, normal;
    public int slot;
    // Captures run serially. Only the rendered images need to be unique per mirror.
    static Camera reflection;
    static RenderTexture spareNear, spareFar;
    static int warmupStep;
    RenderTexture target;
    Renderer surface;
    MaterialPropertyBlock props;
    static readonly Plane[] planes = new Plane[6];
    static bool busy;
    // 모든 거울이 동시에 보일 때도 프레임당 한 번씩 순환하며 갱신한다.
    static readonly System.Collections.Generic.List<MansionSilverGlass> mirrors = new();
    static int frame=-1, cursor;
    static readonly Unity.Profiling.ProfilerMarker capture = new("Mansion.MirrorCapture");
    static readonly UniversalRenderPipeline.SingleCameraRequest request = new();
    float next, lastSeen;
    void OnEnable()
    {
        mirrors.Add(this);
        next=0;
    }
    bool activeMap;
    void LateUpdate()
    {
        if (frame==Time.frameCount || busy) return;
        frame=Time.frameCount;
        var source=Camera.main;
        if (!source) return;
        GeometryUtility.CalculateFrustumPlanes(source, planes);
        int remaining=mirrors.Count;
        while (remaining-- > 0 && mirrors.Count>0)
        {
            if (cursor>=mirrors.Count) cursor=0;
            var mirror=mirrors[cursor++];
            if (!mirror || Time.unscaledTime<mirror.next) continue;
            if (mirror.TryCapture(source)) return;
        }
        // Use idle capture slots during scene startup, one resolution per frame.
        if (warmupStep < 2 && Application.isPlaying)
        {
            bool low = warmupStep++ == 0;
            var buffer = Acquire(low);
            try
            {
                PrepareCamera(source, buffer);
                reflection.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
                reflection.ResetWorldToCameraMatrix();
                reflection.ResetCullingMatrix();
                reflection.ResetProjectionMatrix();
                Submit(buffer);
            }
            finally { Recycle(buffer); }
        }
    }

    static RenderTexture Acquire(bool low)
    {
        ref RenderTexture spare = ref (low ? ref spareFar : ref spareNear);
        var buffer = spare;
        spare = null;
        if (!buffer)
        {
            buffer = new RenderTexture(low ? 320 : 640, low ? 192 : 384, 24, RenderTextureFormat.DefaultHDR)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp
            };
        }
        if (!buffer.IsCreated()) buffer.Create();
        return buffer;
    }

    static void DisposeBuffer(RenderTexture buffer)
    {
        if (!buffer) return;
        buffer.Release();
        if (Application.isPlaying) Destroy(buffer);
        else DestroyImmediate(buffer);
    }

    static void Recycle(RenderTexture buffer)
    {
        if (!buffer) return;
        ref RenderTexture spare = ref (buffer.width == 320 ? ref spareFar : ref spareNear);
        if (spare || mirrors.Count == 0) DisposeBuffer(buffer);
        else spare = buffer;
    }

    static void Submit(RenderTexture buffer)
    {
        busy = true;
        try
        {
            request.destination = buffer;
            using (capture.Auto()) RenderPipeline.SubmitRenderRequest(reflection, request);
        }
        finally
        {
            request.destination = null;
            reflection.targetTexture = null;
            busy = false;
        }
    }

    public void RenderFor(Camera source)
    {
        if (busy || !source || source == reflection) return;
        GeometryUtility.CalculateFrustumPlanes(source, planes);
        TryCapture(source);
    }
    static void PrepareCamera(Camera source, RenderTexture buffer)
    {
        if(!reflection)
        {
            var go=new GameObject("Silvered glass capture",typeof(Camera));
            go.hideFlags=HideFlags.HideAndDontSave;
            reflection=go.GetComponent<Camera>();
            reflection.enabled=false;
            var data=reflection.GetUniversalAdditionalCameraData();
            // URP 카메라의 XR 렌더링과 부가 패스를 끈다.
            data.allowXRRendering=false;
            data.requiresDepthTexture=false;
            data.requiresColorTexture=false;
            data.renderShadows=false;
            data.renderPostProcessing=false;
        }
        // 반사 시 좌우를 한 번 더 뒤집어 일반 카메라와 같은 면 방향을 유지한다.
        reflection.CopyFrom(source);
        // 자기 몸을 숨기는 1인칭 설정은 거울에 적용하지 않는다.
        int bodyLayer=LayerMask.NameToLayer("LocalPlayerBody");
        if(bodyLayer>=0) reflection.cullingMask |= 1 << bodyLayer;
        reflection.enabled=false;
        reflection.allowMSAA=false;
        reflection.useOcclusionCulling=false;
        reflection.targetTexture=buffer;
    }

    bool TryCapture(Camera source)
    {
        if (!surface) surface=GetComponentInChildren<MeshRenderer>();
        Vector3 p=transform.TransformPoint(point), n=transform.TransformDirection(normal).normalized;
        Vector3 view=source.transform.position-p;
        float distance=view.magnitude;
        if (!surface || !surface.enabled || surface.forceRenderingOff || distance>12 || Vector3.Dot(n,view)<.045f || !GeometryUtility.TestPlanesAABB(planes,surface.bounds))
        {
            // 문턱이나 시야 경계에서 버퍼를 매번 생성하지 않도록 잠시 유지한다.
            if(target && Time.unscaledTime-lastSeen>1.5f) Release();
            next=Time.unscaledTime+.12f;
            return false;
        }
        lastSeen=Time.unscaledTime;
        next=lastSeen+(distance<4?.041f:distance<7?.10f:.2f);
        // 가까이에서만 고해상도 반사를 사용하고 거리 경계에서는 버퍼를 유지한다.
        bool low=distance>(target && target.width==320 ? 5.6f : 6.6f);
        if(target && target.width!=(low?320:640)) Release();
        if (!target) target = Acquire(low);
        if (props == null) props = new MaterialPropertyBlock();
        PrepareCamera(source, target);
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
        bool old=surface.forceRenderingOff;
        try
        {
            surface.forceRenderingOff=true;
            Submit(target);
        }
        finally {surface.forceRenderingOff=old;}
        surface.GetPropertyBlock(props,slot);
        props.SetTexture("_SilverView",target);
        props.SetMatrix("_SilverVP",reflection.projectionMatrix*v);
        props.SetFloat("_Ready",1);
        surface.SetPropertyBlock(props,slot);
        activeMap=true;
        return true;
    }
    void Release()
    {
        if(surface && activeMap) surface.SetPropertyBlock(null,slot);
        activeMap=false;
        Recycle(target);
        target = null;
    }

    void OnDisable()
    {
        mirrors.Remove(this);
        Release();
        if (mirrors.Count != 0) return;

        DisposeBuffer(spareNear);
        DisposeBuffer(spareFar);
        spareNear = spareFar = null;
        warmupStep = cursor = 0;
        frame = -1;
        if (reflection)
        {
            if (Application.isPlaying) Destroy(reflection.gameObject);
            else DestroyImmediate(reflection.gameObject);
            reflection = null;
        }
    }
}
