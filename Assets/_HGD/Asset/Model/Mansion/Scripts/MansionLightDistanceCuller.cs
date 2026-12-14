using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lightweight runtime distance culler for room moonlight cookie spots and outer streetlamps.
/// Keeps only nearby lights enabled around the active camera so FPS stays high across the 120m mansion
/// while preserving crisp Gothic window floor patterns when the player enters any room.
/// </summary>
public class MansionLightDistanceCuller : MonoBehaviour
{
    public float roomSpotCullDistance = 32f;
    public float streetLampCullDistance = 58f;
    public float checkInterval = 0.25f;

    private struct TrackedLight
    {
        public Light light;
        public float maxDistSq;
    }

    private readonly List<TrackedLight> _tracked = new List<TrackedLight>();
    private float _nextCheck;

    void Start()
    {
        var winSys = GameObject.Find("Mansion_Window_Moonlight_System");
        if (winSys != null)
        {
            float d2 = roomSpotCullDistance * roomSpotCullDistance;
            foreach (var l in winSys.GetComponentsInChildren<Light>(true))
                _tracked.Add(new TrackedLight { light = l, maxDistSq = d2 });
        }

        var lamps = GameObject.Find("Mansion_OuterRoad_StreetLamps");
        if (lamps != null)
        {
            float d2 = streetLampCullDistance * streetLampCullDistance;
            foreach (var l in lamps.GetComponentsInChildren<Light>(true))
                _tracked.Add(new TrackedLight { light = l, maxDistSq = d2 });
        }
    }

    void Update()
    {
        if (Time.unscaledTime < _nextCheck) return;
        _nextCheck = Time.unscaledTime + checkInterval;

        var cam = Camera.main;
        if (cam == null) return;
        Vector3 camPos = cam.transform.position;

        for (int i = 0; i < _tracked.Count; i++)
        {
            var t = _tracked[i];
            if (t.light == null) continue;
            float sq = (t.light.transform.position - camPos).sqrMagnitude;
            bool shouldEnable = sq <= t.maxDistSq;
            if (t.light.enabled != shouldEnable)
                t.light.enabled = shouldEnable;
        }
    }
}
