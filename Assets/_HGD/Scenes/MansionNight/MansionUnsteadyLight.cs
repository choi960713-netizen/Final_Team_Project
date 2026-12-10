using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Light))]
public sealed class MansionUnsteadyLight : MonoBehaviour
{
    [SerializeField, Range(0f,.28f)] private float variation=.18f;
    [SerializeField, Min(.1f)] private float speed=.82f;
    [SerializeField] private float seed=17f;
    private Light source;
    private float steadyIntensity;

    private void OnEnable()
    {
        source=GetComponent<Light>();
        steadyIntensity=source.intensity;
    }

    private void LateUpdate()
    {
        float time=Time.time;
        float flow=Mathf.PerlinNoise(seed,time*speed);
        float flutter=Mathf.PerlinNoise(seed+31.7f,time*speed*1.65f);
        float envelope=Mathf.SmoothStep(0f,1f,flow*.77f+flutter*.23f);
        source.intensity=steadyIntensity*(1f-Mathf.Lerp(variation,.025f,envelope));
    }

    private void OnDisable()
    {
        if (source) source.intensity=steadyIntensity;
    }
}
