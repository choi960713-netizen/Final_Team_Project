using System;
using UnityEngine;
using UnityEngine.Events;

namespace KTS
{
    // 1단계 = 1점. 단계가 바뀐 뒤 작은 감쇠로 즉시 되돌아가지 않도록 하강 경계에 여유를 둔다.
    internal struct AlertMeter
    {
        internal float Points { get; private set; }
        internal int Level { get; private set; }
        private float quiet;

        internal void Hear(float gain, bool hasTarget = true)
        {
            if (!(gain > 0)) return;
            quiet = 0;
            Points = Math.Min(hasTarget ? 4f : 3f, Points + gain);
            Level = Math.Max(Level, (int)Points);
        }

        internal void Tick(float dt, float delay, float decay)
        {
            if (Points <= 0 || dt <= 0) return;
            float wait = Math.Max(0, delay - quiet);
            quiet += dt;
            if (dt <= wait) return;
            Points = Math.Max(0, Points - (dt - wait) * Math.Max(0, decay));
            while (Level > 0 && Points <= Level - 0.75f) Level--;
        }
    }

    [Serializable]
    public sealed class ServantAlert
    {
        [Header("고개 숙인 하인 · 감지 설정")]
        [Tooltip("비워두면 East의 Servant 구역 중심을 사용합니다.")]
        public Transform listener;
        [Min(0)] public float hearingRange = 12f;
        [Min(0)] public float verticalRange = 3f;
        [Min(0)] public float quietSeconds = 4f;
        [Min(0)] public float decayPerSecond = 0.5f;
        [Header("소음별 경계도 증가량 (1점 = 1단계)")]
        [Min(0)] public float sprint = 1f;
        [Min(0)] public float voice = 0.75f;
        [Min(0)] public float drop = 1.5f;
        [Min(0)] public float collision = 1.5f;
        [Min(0)] public float trap = 1f;
        [Min(0)] public float rescue = 1f;
        [Min(0)] public float curse = 3f;
        public bool debugAlert;

        [Header("Host 행동 · 단계 진입 시 1회")]
        [InspectorName("0 · 고개 숙이고 대기")] public UnityEvent onIdle = new();
        [InspectorName("1 · 고개 들기")] public UnityEvent<GameObject> onNotice = new();
        [InspectorName("2 · 몸 돌리기")] public UnityEvent<GameObject> onTurn = new();
        [InspectorName("3 · 복도 탐색 시작")] public UnityEvent<GameObject> onSearch = new();
        [InspectorName("4 · 추격과 공격 시작")] public UnityEvent<GameObject> onAttack = new();
        [Tooltip("3단계에서 들린 위치와 반경을 전달합니다. AI의 ReportNoise(Vector3, float)를 연결하세요.")]
        public UnityEvent<Vector3, float> onSearchNoise = new();
        [Header("모든 화면 · 표현 전용 (비활성 -1, 대기 0, 공격 4)")]
        public UnityEvent<int> onVisualLevel = new();

        private AlertMeter meter;
        private PlayerInteraction source;
        private float lastRadius;
        private int visualLevel;
        private bool active;
        public Vector3 LastNoisePosition { get; private set; }

        internal void Reset()
        {
            meter = default;
            source = null;
            lastRadius = 0;
            LastNoisePosition = default;
            active = false;
            visualLevel = -1;
        }

        internal void Render(int level)
        {
            if (visualLevel == level) return;
            visualLevel = level;
            onVisualLevel?.Invoke(level);
        }

        private float Gain(MansionNoiseKind kind) => kind switch
        {
            MansionNoiseKind.Sprint => sprint,
            MansionNoiseKind.Voice => voice,
            MansionNoiseKind.Drop => drop,
            MansionNoiseKind.Collision => collision,
            MansionNoiseKind.Trap => trap,
            MansionNoiseKind.Rescue => rescue,
            MansionNoiseKind.Curse => curse,
            _ => 0
        };

        internal void Activate(StoryQuestManager story)
        {
            if (active || !story.HasStateAuthority || !story.ServantActive) return;
            active = true;
            story.SetServantLevel(0);
            onIdle?.Invoke();
        }

        internal void Hear(StoryQuestManager story, MansionNoise sound)
        {
            if (!story.ServantActive || !story.HasStateAuthority) return;
            Vector3 origin = listener ? listener.position : story.East.servant.center;
            Vector3 offset = sound.Position - origin;
            float radius = sound.Kind == MansionNoiseKind.Curse ? sound.Radius : Mathf.Min(hearingRange, sound.Radius);
            if (radius <= 0 || Mathf.Abs(offset.y) > verticalRange || offset.sqrMagnitude > radius * radius) return;
            float gain = Gain(sound.Kind) * sound.Strength;
            if (!(gain > 0) || !float.IsFinite(gain)) return;

            Activate(story);
            var candidate = sound.Actor ? sound.Actor.GetComponent<PlayerInteraction>() : null;
            bool targeted = ValidTarget(story, candidate);
            // 환경음만으로 추격 대상을 만들거나 기존 공격의 대상을 교체하지 않는다.
            if (!targeted && meter.Level == 4) return;
            source = targeted ? candidate : null;
            LastNoisePosition = sound.Position;
            lastRadius = radius;
            int before = meter.Level;
            meter.Hear(gain, targeted);
            if (debugAlert) MonoBehaviour.print($"[Servant] {sound.Kind} +{gain:F2} / {meter.Points:F2}점 / {meter.Level}단계");
            if (before != meter.Level) Change(story, true);
            else if (meter.Level == 3) onSearchNoise?.Invoke(sound.Position, radius);
        }

        internal void Tick(StoryQuestManager story)
        {
            if (!story.ServantActive)
            {
                if (active)
                {
                    active = false;
                    meter = default;
                    source = null;
                    story.SetServantLevel(0);
                    onIdle?.Invoke();
                }
                return;
            }
            Activate(story);
            int before = meter.Level;
            meter.Tick(story.Runner.DeltaTime, quietSeconds, decayPerSecond);
            if (before != meter.Level) Change(story);
        }

        private static bool ValidTarget(StoryQuestManager story, PlayerInteraction player) =>
            player && player.Object && player.Object.IsValid && player.Runner == story.Runner &&
            !DeathView.Eliminated(player);

        private void Change(StoryQuestManager story, bool heard = false)
        {
            story.SetServantLevel(meter.Level);
            // 함정처럼 소음을 낸 사람이 없거나 이탈했다면 임의의 팀원을 지정하지 않는다.
            GameObject actor = ValidTarget(story, source) ? source.gameObject : null;
            if (debugAlert) MonoBehaviour.print($"[Servant] 경계도 {meter.Level} / {actor?.name ?? "위치 소음"}");
            switch (meter.Level)
            {
                case 0: onIdle?.Invoke(); break;
                case 1: onNotice?.Invoke(actor); break;
                case 2: onTurn?.Invoke(actor); break;
                case 3:
                    onSearch?.Invoke(actor);
                    if (heard) onSearchNoise?.Invoke(LastNoisePosition, lastRadius);
                    break;
                case 4: onAttack?.Invoke(actor); break;
            }
        }
    }
}
