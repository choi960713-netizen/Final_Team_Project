using UnityEngine;

/// <summary>
/// Subtle organic candlelight & lantern flicker for haunted horror atmosphere.
/// </summary>
[RequireComponent(typeof(Light))]
public class HauntedLightFlicker : MonoBehaviour
{
    public float minIntensityScale = 0.72f;
    public float maxIntensityScale = 1.12f;
    public float flickerSpeed = 5.5f;
    [Range(0f, 1f)] public float eerieDipChance = 0.015f;

    private Light _light;
    private float _baseIntensity;
    private float _seed;
    private float _dipTimer;

    void Awake()
    {
        _light = GetComponent<Light>();
        _baseIntensity = _light.intensity;
        _seed = Random.Range(0f, 100f);
    }

    void Update()
    {
        if (_light == null) return;
        float n = Mathf.PerlinNoise(_seed, Time.time * flickerSpeed);
        float scale = Mathf.Lerp(minIntensityScale, maxIntensityScale, n);

        if (_dipTimer > 0f)
        {
            _dipTimer -= Time.deltaTime;
            scale *= 0.35f;
        }
        else if (Random.value < eerieDipChance * Time.deltaTime * 10f)
        {
            _dipTimer = Random.Range(0.06f, 0.16f);
        }

        _light.intensity = _baseIntensity * scale;
    }
}
