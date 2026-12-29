using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace KTS
{
    [Serializable]
    public sealed class KitchenEncounter
    {
        [Header("공포의 요리장")]
        public string objective = "조리대 뒤에 앉아 주방장의 시야를 피하세요. 유리와 식기를 피해 긴 복도로 이동하세요.";
        [Tooltip("청각 기준. 비어 있으면 주방 구역 중앙을 사용합니다.")]
        public Transform chef;
        [Tooltip("직접 시야 판정을 사용할 때만 연결합니다. 파란색 +Z가 정면입니다.")]
        public Transform eyes;
        public LayerMask coverMask = Physics.DefaultRaycastLayers;
        [Range(1, 180)] public float viewAngle = 100;
        [Min(0)] public float viewDistance = 12;
        [Min(0)] public float hearingRange = 15;
        [Min(0)] public float quietSeconds = 4;
        [Min(0)] public float decayPerSecond = 0.5f;
        [Min(0.1f)] public float loudThreshold = 2f;
        [Min(0)] public float sprintGain = 1;
        [Min(0)] public float voiceGain = 0.75f;
        [Min(0)] public float impactGain = 1.5f;
        [Header("주방 소음 함정")]
        [Tooltip("Active로 전환할 때 한 번 감지합니다. 같은 함정을 직접 호출 방식과 중복 연결하지 마세요.")]
        public MJS.Trap[] traps = Array.Empty<MJS.Trap>();
        [Min(0)] public float trapRadius = 14;
        [Min(0)] public float trapStrength = 1.5f;
        [Min(0)] public float trapCooldown = 0.6f;
        public bool debugKitchen;
        [Header("Host AI · 단계 변경 및 목표 전달")]
        public UnityEvent<int> onChefLevel = new();
        public UnityEvent<Vector3, float> onInvestigate = new();
        public UnityEvent<GameObject> onAttack = new();
        [Header("모든 화면 · 동작과 칼질 연출 전용")]
        public UnityEvent<int> onVisualLevel = new();

        internal const int Off = -1;
        private AlertMeter meter;
        private bool active;
        private int rendered;
        private float nextSight;
        private PlayerInteraction target;
        private Vector3 lastPoint;
        private float lastRadius;
        private readonly HashSet<MJS.Trap> triggered = new();
        private readonly Dictionary<Transform, Fusion.TickTimer> cooldowns = new();
        private readonly RaycastHit[] hits = new RaycastHit[32];

        internal void Reset()
        {
            meter = default;
            active = false;
            target = null;
            nextSight = 0;
            lastRadius = 0;
            rendered = Off;
            triggered.Clear();
            cooldowns.Clear();
        }

        internal void Render(int level)
        {
            if (rendered == level) return;
            rendered = level;
            onVisualLevel?.Invoke(level);
        }

        internal void Start(StoryQuestManager story)
        {
            if (active || !story.KitchenActive || !story.HasStateAuthority) return;
            active = true;
            story.SetChefLevel(0);
            onChefLevel?.Invoke(0);
        }

        private static bool Valid(StoryQuestManager story, PlayerInteraction player) =>
            player && player.Object && player.Object.IsValid && player.Runner == story.Runner &&
            !player.Shelter && !DeathView.Eliminated(player) && story.East.kitchen.Contains(player.transform.position);

        internal void Trap(StoryQuestManager story, Transform source, GameObject actor)
        {
            if (!source || !story.KitchenActive || !story.HasStateAuthority ||
                source.gameObject.scene != story.gameObject.scene || trapRadius <= 0 || trapStrength <= 0) return;
            if (cooldowns.TryGetValue(source, out var timer) && !timer.ExpiredOrNotRunning(story.Runner)) return;
            Vector3 position = source.TryGetComponent(out Collider area) ? area.bounds.center : source.position;
            if (!story.East.kitchen.Contains(position)) return;
            cooldowns[source] = Fusion.TickTimer.CreateFromSeconds(story.Runner, Mathf.Max(0, trapCooldown));
            story.ReportNoise(MansionNoiseKind.Trap, position, trapStrength, trapRadius, actor);
        }

        internal void Hear(StoryQuestManager story, MansionNoise sound)
        {
            if (!story.KitchenActive || !story.HasStateAuthority ||
                (sound.Kind != MansionNoiseKind.Curse && !story.East.kitchen.Contains(sound.Position))) return;
            Vector3 origin = chef ? chef.position : eyes ? eyes.position : story.East.kitchen.center;
            float radius = sound.Kind == MansionNoiseKind.Curse ? sound.Radius : Mathf.Min(hearingRange, sound.Radius);
            if (radius <= 0 || (origin - sound.Position).sqrMagnitude > radius * radius) return;
            float gain = sound.Kind switch
            {
                MansionNoiseKind.Curse => 3f,
                MansionNoiseKind.Sprint => sprintGain,
                MansionNoiseKind.Voice => voiceGain,
                MansionNoiseKind.Drop or MansionNoiseKind.Collision => impactGain,
                _ => 1f
            };
            if (gain <= 0) return;
            Start(story);
            var player = sound.Actor ? sound.Actor.GetComponentInParent<PlayerInteraction>() : null;
            bool identified = Valid(story, player);
            if (meter.Level == 4 && (!identified || player != target)) return;
            lastPoint = sound.Position;
            lastRadius = radius;
            int before = meter.Level;
            // 주인이 없는 함정은 소음 위치를 조사한다. 임의의 팀원을 공격하지 않는다.
            meter.Hear(sound.Strength >= loudThreshold ? 4f : gain * sound.Strength, identified);
            if (debugKitchen) MonoBehaviour.print($"[Kitchen] {sound.Kind} {sound.Position} / {meter.Points:F2}점");
            if (meter.Level != before) Change(story, player);
            else if (meter.Level == 3) onInvestigate?.Invoke(lastPoint, lastRadius);
        }

        internal void Spotted(StoryQuestManager story, GameObject actor)
        {
            if (!story.KitchenActive || !story.HasStateAuthority || !actor) return;
            var player = actor.GetComponentInParent<PlayerInteraction>();
            if (!Valid(story, player) || (meter.Level == 4 && player != target && Valid(story, target))) return;
            Start(story);
            lastPoint = player.transform.position;
            lastRadius = viewDistance;
            meter.Hear(4);
            if (target != player) Change(story, player);
        }

        private void Change(StoryQuestManager story, PlayerInteraction player)
        {
            int level = meter.Level;
            target = level == 4 ? player : null;
            story.SetChefLevel(level);
            if (debugKitchen) MonoBehaviour.print($"[Kitchen] 주방장 {level}단계");
            onChefLevel?.Invoke(level);
            if (level == 3) onInvestigate?.Invoke(lastPoint, lastRadius);
            if (level == 4 && target) onAttack?.Invoke(target.gameObject);
        }

        internal void Tick(StoryQuestManager story)
        {
            if (!story.KitchenActive)
            {
                if (active)
                {
                    active = false;
                    target = null;
                    story.SetChefLevel(0);
                    onChefLevel?.Invoke(Off);
                }
                return;
            }
            Start(story);
            foreach (var trap in traps)
            {
                if (!trap || !trap.isActiveAndEnabled || !trap.Object || !trap.Object.IsValid ||
                    trap.Runner != story.Runner || trap.State != MJS.Trap.TrapState.Active)
                {
                    triggered.Remove(trap);
                    continue;
                }
                if (triggered.Add(trap)) Trap(story, trap.transform, null);
            }

            int before = meter.Level;
            if (before == 4 && !Valid(story, target))
            {
                meter = default;
                meter.Hear(3, false);
            }
            else meter.Tick(story.Runner.DeltaTime, quietSeconds, decayPerSecond);
            if (meter.Level != before) Change(story, null);

            if (!eyes || !eyes.gameObject.activeInHierarchy) return;
            nextSight -= story.Runner.DeltaTime;
            if (nextSight > 0) return;
            nextSight = 0.1f;
            foreach (var id in story.Runner.ActivePlayers)
            {
                if (!story.Runner.TryGetPlayerObject(id, out var obj) || !obj ||
                    !obj.TryGetComponent(out PlayerInteraction player) || !Valid(story, player) ||
                    (target && target != player)) continue;
                bool crouched = obj.TryGetComponent(out PlayerMovement movement) && movement.IsCrouching;
                Vector3 delta = obj.transform.position + Vector3.up * (crouched ? 0.55f : 1f) - eyes.position;
                if (delta.sqrMagnitude > viewDistance * viewDistance ||
                    Vector3.Angle(eyes.forward, delta) > viewAngle * 0.5f || Blocked(story, delta, obj.transform)) continue;
                Spotted(story, obj.gameObject);
                break;
            }
        }

        private bool Blocked(StoryQuestManager story, Vector3 delta, Transform player)
        {
            int count = story.gameObject.scene.GetPhysicsScene().Raycast(eyes.position, delta.normalized, hits,
                delta.magnitude, coverMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var t = hits[i].collider.transform;
                if (t.IsChildOf(player) || (chef && t.IsChildOf(chef)) || t.IsChildOf(eyes)) continue;
                return true;
            }
            return count == hits.Length;
        }
    }
}
