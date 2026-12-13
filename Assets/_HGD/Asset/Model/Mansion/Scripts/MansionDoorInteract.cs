using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Attach to the Player, Main Camera, or GhostMansion root in Unity.
/// Press [E] near any of the 66 rigged doors in "Mansion Doors | Unity Rig"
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
        public Quaternion openRot;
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

        foreach (Transform child in doorRigRoot.GetComponentsInChildren<Transform>(true))
        {
            if (!child.name.StartsWith("Door_")) continue;

            string key = child.name;
            float sign = 1f;
            if (key.EndsWith("_L"))
            {
                key = key.Substring(0, key.Length - 2);
                sign = -1f;
            }
            else if (key.EndsWith("_R"))
            {
                key = key.Substring(0, key.Length - 2);
                sign = 1f;
            }

            Quaternion closed = child.localRotation;
            Quaternion open = closed * Quaternion.Euler(0f, sign * openAngle, 0f);

            _doors.Add(new DoorBoneState
            {
                bone = child,
                groupKey = key,
                sign = sign,
                closedRot = closed,
                openRot = open,
                isOpen = false,
                t = 0f
            });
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

        if (playerTransform != null && WasInteractPressed())
        {
            DoorBoneState nearest = null;
            float bestDist = interactRange;

            foreach (var d in _doors)
            {
                if (d.bone == null) continue;
                float dist = Vector3.Distance(playerTransform.position, d.bone.position);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    nearest = d;
                }
            }

            if (nearest != null)
            {
                bool nextState = !nearest.isOpen;
                foreach (var d in _doors)
                {
                    if (d.groupKey == nearest.groupKey)
                        d.isOpen = nextState;
                }
            }
        }

        foreach (var d in _doors)
        {
            if (d.bone == null) continue;
            float target = d.isOpen ? 1f : 0f;
            if (!Mathf.Approximately(d.t, target))
            {
                d.t = Mathf.MoveTowards(d.t, target, Time.deltaTime * swingSpeed);
                float eased = d.t * d.t * (3f - 2f * d.t);
                d.bone.localRotation = Quaternion.Slerp(d.closedRot, d.openRot, eased);
            }
        }
    }
}
