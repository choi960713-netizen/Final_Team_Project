using Fusion;
using UnityEngine;
using UnityEngine.Events;
using System.Collections.Generic;

namespace MJS
{
    /// <summary>
    /// [MJS] 서관 7번: 촛불 시스템 (개별 촛불).
    /// 촛불 오브젝트에 NetworkObject + Candle + (E 상호작용용) 비-트리거 콜라이더.
    /// - 켜짐 상태는 [Networked] (호스트가 결정, 모두에게 동기화, 중간 접속 복원)
    /// - 꺼진 촛불에 E -> 다시 켬 (PlayerInteraction 에 한 줄 훅 필요)
    /// - 집사 담당: Extinguish() 호출 (호스트)
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class Candle : NetworkBehaviour
    {
        private static readonly Dictionary<Collider, Candle> Registry = new Dictionary<Collider, Candle>();

        [Header("시작 상태")]
        [SerializeField] private bool startLit = true;

        [Header("불꽃 시각 요소")]
        [SerializeField] private Light flameLight;
        [SerializeField] private float litIntensity = 1.2f;
        [SerializeField] private GameObject flameObject;      // 불꽃 파티클/메시 (선택)
        [SerializeField] private Renderer emissiveRenderer;   // 심지 발광 (선택)
        [SerializeField] private float flickerAmount = 0.15f;
        [SerializeField] private float flickerSpeed = 8f;

        [Header("상호작용")]
        [SerializeField] private bool canRelight = true;
        [SerializeField] private float relightCooldown = 1f;
        [SerializeField] private string relightPrompt = "[E] 촛불 켜기";

        [Header("소리 (선택)")]
        [SerializeField] private AudioSource igniteSfx;
        [SerializeField] private AudioSource extinguishSfx;

        [Header("추가 연결 (선택)")]
        public UnityEvent onLit;
        public UnityEvent onExtinguished;

        [Networked] public NetworkBool Lit { get; private set; }

        public bool IsLit => Object != null && Object.IsValid ? (bool)Lit : startLit;
        public string RelightPrompt => relightPrompt;

        private int shown = -1;
        private float seed;
        private TickTimer cooldown;

        private void Awake()
        {
            seed = Random.value * 100f;
            foreach (var c in GetComponentsInChildren<Collider>())
                if (!c.isTrigger) Registry[c] = this;
            ApplyVisual(startLit, false);
        }

        private void OnDestroy()
        {
            var remove = new List<Collider>();
            foreach (var p in Registry) if (p.Value == this) remove.Add(p.Key);
            foreach (var c in remove) Registry.Remove(c);
        }

        public override void Spawned()
        {
            if (HasStateAuthority) Lit = startLit;
            shown = -1;
        }

        /// <summary>PlayerInteraction 훅: 꺼진 촛불이면 켜기 요청 후 true (이 상호작용으로 처리됨)</summary>
        public static bool TryInteract(Collider col)
        {
            if (col == null || !Registry.TryGetValue(col, out Candle c) || c == null) return false;
            if (!c.canRelight || c.Object == null || !c.Object.IsValid || c.Lit) return false;
            c.RPC_RequestRelight();
            return true;
        }

        /// <summary>조준 중인 콜라이더가 꺼진 촛불이면 프롬프트 문자열 (HUD용, 선택)</summary>
        public static string PromptFor(Collider col)
        {
            if (col != null && Registry.TryGetValue(col, out Candle c) && c != null && c.canRelight
                && c.Object != null && c.Object.IsValid && !c.Lit) return c.relightPrompt;
            return null;
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_RequestRelight()
        {
            if (Lit || !cooldown.ExpiredOrNotRunning(Runner)) return;
            cooldown = TickTimer.CreateFromSeconds(Runner, relightCooldown);
            Lit = true;
        }

        /// <summary>호스트 전용. 집사 귀신이 촛불을 끌 때 호출.</summary>
        public void Extinguish()
        {
            if (!HasStateAuthority || !Lit) return;
            cooldown = TickTimer.CreateFromSeconds(Runner, relightCooldown);
            Lit = false;
        }

        /// <summary>호스트 전용. 강제로 켜기 (초기화용)</summary>
        public void Ignite() { if (HasStateAuthority) Lit = true; }

        public override void Render()
        {
            int want = Lit ? 1 : 0;
            if (want != shown)
            {
                bool animate = shown != -1;   // 최초 적용은 소리 없이
                shown = want;
                ApplyVisual(want == 1, animate);
            }
            if (want == 1 && flameLight)
            {
                float n = Mathf.PerlinNoise(Time.time * flickerSpeed, seed) * 2f - 1f;
                flameLight.intensity = litIntensity * (1f + n * flickerAmount);
            }
        }

        private void ApplyVisual(bool lit, bool playFx)
        {
            if (flameLight) { flameLight.enabled = lit; flameLight.intensity = lit ? litIntensity : 0f; }
            if (flameObject) flameObject.SetActive(lit);
            if (emissiveRenderer)
            {
                var m = emissiveRenderer.material;
                if (lit) m.EnableKeyword("_EMISSION"); else m.DisableKeyword("_EMISSION");
            }
            if (playFx)
            {
                if (lit) { if (igniteSfx) igniteSfx.Play(); onLit?.Invoke(); }
                else { if (extinguishSfx) extinguishSfx.Play(); onExtinguished?.Invoke(); }
            }
        }

        [ContextMenu("테스트/끄기 (Host, 플레이 중)")] private void TestOff() { if (Object != null) Extinguish(); }
        [ContextMenu("테스트/켜기 (Host, 플레이 중)")] private void TestOn() { if (Object != null) Ignite(); }
    }
}
