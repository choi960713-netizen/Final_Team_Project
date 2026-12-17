using UnityEngine;
using System.Collections.Generic;

// 조명색과 깜박임은 유지하고 멀리 있는 점광원의 실시간 그림자만 끈다.
[DisallowMultipleComponent]
public sealed class ManorShadowDistance : MonoBehaviour
{
    struct Source { public Light lamp; public LightShadows original; }
    readonly List<Source> sources = new();
    float next;
    void OnEnable()
    {
        foreach (var lamp in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (lamp.gameObject.scene != gameObject.scene || lamp.type != LightType.Point ||
                lamp.shadows == LightShadows.None || !lamp.enabled) continue;
            if (!lamp.name.StartsWith("GasLight") && !lamp.name.StartsWith("Candle_") &&
                !lamp.name.StartsWith("Stair lantern") && !lamp.name.StartsWith("Great Hall")) continue;
            sources.Add(new Source {lamp=lamp, original=lamp.shadows});
        }
        next=0;
    }
    void LateUpdate()
    {
        if (Time.unscaledTime < next) return;
        next=Time.unscaledTime+.22f;
        var camera=Camera.main;
        if(!camera) return;
        Vector3 eye=camera.transform.position;
        // 정원 점광원 하나당 여섯 면을 그리므로 가까운 두 등만 실시간 그림자를 사용한다.
        Light first=null, second=null;
        float nearest=float.MaxValue, nextNearest=float.MaxValue;
        foreach(var item in sources)
        {
            var lamp=item.lamp;
            if(!lamp || !lamp.isActiveAndEnabled || !lamp.name.StartsWith("GasLight")) continue;
            float distance=(eye-lamp.transform.position).sqrMagnitude;
            if(lamp.shadows!=LightShadows.None) distance*=.8f;
            if(distance<nearest)
            {
                second=first; nextNearest=nearest;
                first=lamp; nearest=distance;
            }
            else if(distance<nextNearest) { second=lamp; nextNearest=distance; }
        }
        foreach (var item in sources)
        {
            var lightSource=item.lamp;
            if(!lightSource || !lightSource.enabled) continue;
            // 경계에서 카메라가 움직여도 그림자가 반복해서 켜지지 않도록 여유를 둔다.
            float range=lightSource.range+(lightSource.shadows==LightShadows.None?13f:17f);
            var setting=(eye-lightSource.transform.position).sqrMagnitude<range*range ? item.original : LightShadows.None;
            if(lightSource!=first && lightSource!=second && lightSource.name.StartsWith("GasLight")) setting=LightShadows.None;
            if(lightSource.shadows!=setting)lightSource.shadows=setting;
        }
    }
    void OnDisable()
    {
        foreach(var item in sources) if(item.lamp)item.lamp.shadows=item.original;
        sources.Clear();
    }
}
