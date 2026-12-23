using System.Collections.Generic;
using Fusion;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// GhostMansion 루트에 붙입니다. (NetworkObject 필요)
/// [E]로 문을 열고 닫으면 호스트가 상태를 정하고, 모든 플레이어에게 동기화됩니다.
/// 문 소리는 각 피어가 자기 PC에서 문 위치 기준 3D로 재생합니다.
/// </summary>
[RequireComponent(typeof(NetworkObject))]
public class MansionDoorInteract : NetworkBehaviour
{
    private const int MaxLeaves = 128;

    [Header("Interaction Settings")]
    public float interactRange = 4.5f;
    public float openAngle = 88f;
    public float swingSpeed = 4.5f;

    [Header("Sound")]
    public MJS.DoorSound doorSound;

    [Header("References (Auto-found if left empty)")]
    public Transform playerTransform;
    public Transform doorRigRoot;

    // 문짝별 상태: 0 = 닫힘, +1/-1 = 열린 방향
    [Networked, Capacity(MaxLeaves)] private NetworkArray<int> LeafStates { get; }

    private class Leaf
    {
        public Transform bone;
        public int group;
        public Quaternion closedRot;
        public Vector3 closedArm;
        public float t;
    }

    private readonly List<Leaf> _leaves = new List<Leaf>();
    private readonly List<List<int>> _groups = new List<List<int>>();
    private Vector3[] _soundCenters;
    private int[] _soundSets;
    private bool[] _groupOpen = new bool[0];
    private int[] _offline = new int[0];

    private readonly Dictionary<Transform, int> _doorGroups = new Dictionary<Transform, int>();
    private TickTimer[] _toggleLocks;
    private bool _built;
    private bool _spawned;
    private bool _soundReady;

    // 플레이어 스폰 스크립트에서 내 플레이어/카메라를 직접 넘겨줄 때 사용
    public void SetLocalPlayer(Transform player) => playerTransform = player;

    private void Awake()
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

    private void Start()
    {
        Build();
        if (!_spawned) SnapToState();
    }

    public override void Spawned()
    {
        Build();
        _toggleLocks = new TickTimer[_groups.Count];
        _spawned = true;
        SnapToState();   // 늦게 들어와도 현재 문 상태에서 바로 시작 (소리 없음)
        Debug.Log($"[Door] Spawned. leaves={_leaves.Count}, authority={HasStateAuthority}");
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        _spawned = false;
        for (int i = 0; i < _offline.Length; i++) _offline[i] = 0;
        SnapToState();
    }

    // ───────────────────────── 문 찾기 ─────────────────────────
    private void Build()
    {
        if (_built) return;
        _built = true;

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

        if (doorRigRoot == null)
        {
            Debug.LogWarning("[Door] 문 리그 루트를 찾지 못했습니다.");
            return;
        }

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

        var found = new List<(Leaf leaf, string key)>();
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

            found.Add((new Leaf
            {
                bone = child,
                closedRot = child.localRotation,
                closedArm = transform.TransformDirection(local)
            }, key));
        }

        // 모든 피어에서 같은 인덱스가 되도록 이름순으로 정렬
        found.Sort((a, b) => string.CompareOrdinal(a.leaf.bone.name, b.leaf.bone.name));
        if (found.Count > MaxLeaves)
        {
            Debug.LogError($"[Door] 문짝이 {found.Count}개입니다. MaxLeaves({MaxLeaves})를 늘려주세요.");
            found.RemoveRange(MaxLeaves, found.Count - MaxLeaves);
        }

        var keyToGroup = new Dictionary<string, int>();
        foreach (var (leaf, key) in found)
        {
            if (!keyToGroup.TryGetValue(key, out int g))
            {
                g = _groups.Count;
                keyToGroup[key] = g;
                _groups.Add(new List<int>());
            }
            _doorGroups.Add(leaf.bone, g);
            leaf.group = g;
            _groups[g].Add(_leaves.Count);
            _leaves.Add(leaf);
        }

        AssignDoorSounds();
        _groupOpen = new bool[_groups.Count];
        _offline = new int[_leaves.Count];
        Debug.Log($"[Door] rigRoot={doorRigRoot.name}, leaves={_leaves.Count}, groups={_groups.Count}");
    }

    private void AssignDoorSounds()
    {
        _soundSets = new int[_groups.Count];
        _soundCenters = new Vector3[_groups.Count];
        int count = doorSound ? doorSound.SetCount : 1;
        var nearest = new float[count];

        // Groups are sorted by bone name on every peer. Prefer the sound whose
        // nearest previous use is farthest from this doorway.
        for (int group = 0; group < _groups.Count; group++)
        {
            Vector3 center = Vector3.zero;
            foreach (int index in _groups[group])
            {
                var leaf = _leaves[index];
                center += leaf.bone.position + leaf.closedArm;
            }
            center /= _groups[group].Count;
            _soundCenters[group] = transform.InverseTransformPoint(center);

            System.Array.Fill(nearest, float.PositiveInfinity);
            for (int other = 0; other < group; other++)
            {
                int set = _soundSets[other];
                float distanceSq = (center - transform.TransformPoint(_soundCenters[other])).sqrMagnitude;
                nearest[set] = Mathf.Min(nearest[set], distanceSq);
            }
            int best = 0;
            for (int set = 1; set < count; set++)
                if (nearest[set] > nearest[best]) best = set;
            _soundSets[group] = best;
        }
    }

    // ───────────────────────── 상태 읽기/쓰기 ─────────────────────────
    private int GetState(int i) => _spawned ? LeafStates.Get(i) : _offline[i];

    private void SetState(int i, int value)
    {
        if (_spawned) LeafStates.Set(i, value);
        else _offline[i] = value;
    }

    private bool IsGroupOpen(int g)
    {
        foreach (int i in _groups[g])
            if (GetState(i) != 0) return true;
        return false;
    }

    // 현재 상태로 즉시 맞춘다 (소리 없음)
    private void SnapToState()
    {
        _soundReady = false;
        for (int i = 0; i < _leaves.Count; i++)
        {
            var d = _leaves[i];
            if (!d.bone) continue;
            d.t = GetState(i);
            ApplyRotation(d);
        }
        for (int g = 0; g < _groups.Count; g++) _groupOpen[g] = IsGroupOpen(g);
        _soundReady = true;
    }

    // ───────────────────────── 입력 / 요청 ─────────────────────────
    private static float Ease(float t) => t * t * (3f - 2f * Mathf.Abs(t)) * Mathf.Sign(t);

    private void InteractAt(Vector3 player)
    {
        int nearest = -1;
        float best = interactRange;
        for (int i = 0; i < _leaves.Count; i++)
        {
            var d = _leaves[i];
            if (!d.bone) continue;
            var center = d.bone.position + Quaternion.AngleAxis(openAngle * Ease(d.t), Vector3.up) * d.closedArm;
            float dist = Vector3.ProjectOnPlane(player - center, Vector3.up).magnitude;
            if (Mathf.Abs(player.y - center.y) > 5f || dist >= best) continue;
            best = dist;
            nearest = i;
        }
        if (nearest < 0) return;

        int group = _leaves[nearest].group;
        ApplyToggle(group, player);
    }

    // PlayerInteraction supplies the first hit from the host's simulation of the E input.
    public bool TryCloseStoryDoor(string boneName)
    {
        if (!_spawned || !HasStateAuthority) return false;
        foreach (var door in _doorGroups)
        {
            if (!door.Key || door.Key.name != boneName) continue;
            foreach (int index in _groups[door.Value]) SetState(index, 0);
            return true;
        }
        return false;
    }

    public bool TryToggle(KTS.PlayerInteraction player, RaycastHit hit)
    {
        if (!_spawned || !HasStateAuthority || player.Runner != Runner ||
            !player.HasStateAuthority || player.Shelter || hit.distance > interactRange ||
            !_doorGroups.TryGetValue(hit.collider.transform, out int group))
            return false;

        // Simultaneous requests for a double door must not cancel one another.
        if (_toggleLocks[group].ExpiredOrNotRunning(Runner))
        {
            ApplyToggle(group, player.transform.position);
            _toggleLocks[group] = TickTimer.CreateFromSeconds(Runner, 1f / Mathf.Max(0.1f, swingSpeed));
        }
        return true;
    }

    // 열려 있으면 닫고, 닫혀 있으면 요청자 반대편으로 연다.
    private void ApplyToggle(int group, Vector3 player)
    {
        bool opening = !IsGroupOpen(group);
        foreach (int i in _groups[group])
        {
            var d = _leaves[i];
            if (!d.bone) continue;
            int sign = 0;
            if (opening)
                sign = Vector3.Dot(Vector3.Cross(Vector3.up, d.closedArm), player - d.bone.position) > 0 ? -1 : 1;
            SetState(i, sign);
        }
    }

    // ───────────────────────── 매 프레임 반영 ─────────────────────────
    public override void Render()
    {
        Tick(Time.deltaTime);
    }

    private void Update()
    {
        if (_spawned) return;
        if (playerTransform == null && Camera.main != null)
            playerTransform = Camera.main.transform;

        if (playerTransform != null && WasInteractPressed())
            InteractAt(playerTransform.position);

        Tick(Time.deltaTime);
    }

    private void Tick(float delta)
    {
        if (_leaves.Count == 0) return;

        // 문이 열리거나 닫힌 순간 소리 (모든 피어가 각자 재생 → 거리 비례로 들림)
        for (int g = 0; g < _groups.Count; g++)
        {
            bool open = IsGroupOpen(g);
            if (open == _groupOpen[g]) continue;
            _groupOpen[g] = open;

            if (_soundReady && doorSound != null)
            {
                doorSound.PlayGroup(open, transform.TransformPoint(_soundCenters[g]), _soundSets[g]);
            }
        }

        // 문 회전
        for (int i = 0; i < _leaves.Count; i++)
        {
            var d = _leaves[i];
            if (!d.bone) continue;
            float target = GetState(i);
            if (d.t == target) continue;
            d.t = Mathf.MoveTowards(d.t, target, delta * swingSpeed);
            ApplyRotation(d);
        }
    }

    private void ApplyRotation(Leaf d)
    {
        Vector3 axis = d.bone.parent.InverseTransformDirection(Vector3.up);
        d.bone.localRotation = Quaternion.AngleAxis(openAngle * Ease(d.t), axis) * d.closedRot;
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
}