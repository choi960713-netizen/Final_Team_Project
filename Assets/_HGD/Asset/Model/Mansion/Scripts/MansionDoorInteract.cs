using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Attach to the Player, Main Camera, or GhostMansion root in Unity.
/// Press [E] near any of the 66 rigged leaves in "Mansion Doors | Unity Rig"
/// to smoothly open/close it (double doors open both leaves together).
/// Supports both Unity New Input System and Legacy Input Manager.
/// </summary>
public class MansionDoorInteract : MonoBehaviour
{
    [Header("Interaction Settings")]
    public float interactRange = 4.5f;
    public float openAngle = 88f;
    public float swingSpeed = 4.5f;

    [Header("References (Auto-found if left empty)")]
    public Transform playerTransform;
    public Transform doorRigRoot;

    private class DoorBoneState
    {
        public Transform bone;
        public string groupKey;
        public float sign;
        public Quaternion closedRot;
        public Vector3 closedArm;
        public bool isOpen;
        public float t;
    }

    private readonly List<DoorBoneState> _doors = new List<DoorBoneState>();

    void Awake()
    {
        // Prevent URP shadow-atlas overflow freeze caused by too many shadow-casting point lights
        var lightRoot = GameObject.Find("GhostMansion_HauntedLighting");
        if (lightRoot != null)
        {
            foreach (var l in lightRoot.GetComponentsInChildren<Light>(true))
            {
                if (l.type == LightType.Point)
                    l.shadows = LightShadows.None;
            }
        }
    }

    void Start()
    {
        if (playerTransform == null && Camera.main != null)
            playerTransform = Camera.main.transform;

        if (doorRigRoot == null)
        {
            var rigObj = GameObject.Find("Mansion_Doors___Unity_Rig")
                      ?? GameObject.Find("Mansion Doors | Unity Rig");
            if (rigObj != null)
            {
                doorRigRoot = rigObj.transform;
            }
            else
            {
                // Fallback: locate the rig root from any Door_* bone in this hierarchy or scene
                foreach (var t in GetComponentsInChildren<Transform>(true))
                {
                    if (t.name.StartsWith("Door_") && t.parent != null)
                    {
                        doorRigRoot = t.parent;
                        break;
                    }
                }
            }
        }

        if (doorRigRoot == null) return;

        _doors.Clear();
        // FBX의 스킨에는 모든 본이 들어 있어 이름으로 해당 문짝만 연결한다.
        var centers = new Dictionary<string, Vector3>();
        foreach (var skin in GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (!skin.name.Contains("clean_swing")) continue;
            var parts = skin.name.Split(new[] { '_' }, System.StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 4 || parts[1] != "door") continue;
            var suffix = parts[3] == "left" ? "_L" : parts[3] == "right" ? "_R" : "";
            centers["Door_" + parts[0] + "_" + parts[2] + suffix] = skin.bounds.center;
        }
        foreach (Transform child in doorRigRoot.GetComponentsInChildren<Transform>(true))
        {
            if (!centers.TryGetValue(child.name, out var center)) continue;
            string key = child.name;
            if (key.EndsWith("_L") || key.EndsWith("_R")) key = key.Substring(0, key.Length - 2);
            Vector3 arm = Vector3.ProjectOnPlane(center - child.position, Vector3.up);
            // 손잡이 돌출로 생긴 바운드 중심의 작은 오차를 제거한다.
            var local = transform.InverseTransformDirection(arm);
            if (Mathf.Abs(local.x) > Mathf.Abs(local.z)) local.z = 0;
            else local.x = 0;
            _doors.Add(new DoorBoneState { bone = child, groupKey = key,
                closedRot = child.localRotation, closedArm = transform.TransformDirection(local) });
        }
    }

    // 플레이어 반대편으로 밀리는 회전 부호를 열기 시작할 때 한 번만 결정한다.
    private void InteractAt(Vector3 player)
    {
        DoorBoneState nearest = null;
        float best = interactRange;
        foreach (var d in _doors)
        {
            if (!d.bone) continue;
            var center = d.bone.position + Quaternion.AngleAxis(openAngle * Ease(d.t), Vector3.up) * d.closedArm;
            float dist = Vector3.ProjectOnPlane(player - center, Vector3.up).magnitude;
            if (Mathf.Abs(player.y - center.y) > 5f || dist >= best) continue;
            best = dist;
            nearest = d;
        }
        if (nearest == null) return;
        bool opening = !nearest.isOpen;
        foreach (var d in _doors)
        {
            if (d.groupKey != nearest.groupKey) continue;
            d.isOpen = opening;
            if (opening)
                d.sign = Vector3.Dot(Vector3.Cross(Vector3.up, d.closedArm), player - d.bone.position) > 0 ? -1f : 1f;
        }
    }

    private static float Ease(float t) => t * t * (3f - 2f * Mathf.Abs(t)) * Mathf.Sign(t);

    private void AdvanceDoors(float delta)
    {
        foreach (var d in _doors)
        {
            if (!d.bone) continue;
            float target = d.isOpen ? d.sign : 0f;
            if (d.t == target) continue;
            d.t = Mathf.MoveTowards(d.t, target, delta * swingSpeed);
            Vector3 axis = d.bone.parent.InverseTransformDirection(Vector3.up);
            d.bone.localRotation = Quaternion.AngleAxis(openAngle * Ease(d.t), axis) * d.closedRot;
        }
    }

    private bool WasInteractPressed()
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
            return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.E))
            return true;
#endif
        return false;
    }

    void Update()
    {
        if (playerTransform == null && Camera.main != null)
            playerTransform = Camera.main.transform;

        if (playerTransform != null && WasInteractPressed()) InteractAt(playerTransform.position);
        AdvanceDoors(Time.deltaTime);
    }
}
