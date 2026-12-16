using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Animations.Rigging;
using UnityEngine.Playables;
using UnityEngine.UI;

namespace KTS
{
    // 테스트 씬의 카메라에만 연결한다. 생존자의 화면은 기존 PlayerMovement가 담당한다.
    [DefaultExecutionOrder(1000), RequireComponent(typeof(Camera))]
    public sealed class DeathView : MonoBehaviour
    {
        [SerializeField] private AnimationClip deathClip;
        [SerializeField] private TMP_FontAsset font;
        [SerializeField, Min(1f)] private float distance = 3.2f;
        [SerializeField, Min(0.5f)] private float height = 1.2f;
        private static DeathView instance;
        internal static bool Enabled => instance != null;
        internal static AnimationClip Clip => instance.deathClip;
        internal static bool LocalDead => PlayerStatus.Local != null && PlayerStatus.Local.IsEliminated;
        internal static bool Eliminated(Component player) =>
            Enabled && player.TryGetComponent(out PlayerStatus status) && status.IsEliminated;

        private Camera view;
        private int savedMask;
        private bool watching;
        private PlayerStatus target;
        private Canvas overlay;
        private Image shade;
        private TextMeshProUGUI label;
        private readonly RaycastHit[] hits = new RaycastHit[32];

        private void OnEnable()
        {
            instance = this;
            view = GetComponent<Camera>();
            if (!deathClip) Debug.LogError("Death 애니메이션 연결을 확인하세요.", this);
        }

        private void OnDisable()
        {
            ResetView();
            if (instance == this) instance = null;
            if (overlay) Destroy(overlay.gameObject);
        }

        private void ResetView()
        {
            if (!watching) return;
            if (view) view.cullingMask = savedMask;
            if (overlay) overlay.gameObject.SetActive(false);
            target = null;
            watching = false;
        }

        private void LateUpdate()
        {
            var local = PlayerStatus.Local;
            if (!LocalDead || local.Runner == null || !local.Runner.IsRunning)
            {
                ResetView();
                return;
            }

            if (!watching)
            {
                savedMask = view.cullingMask;
                int layer = LayerMask.NameToLayer("LocalPlayerBody");
                if (layer >= 0) view.cullingMask |= 1 << layer;
                watching = true;
                if (!overlay) BuildOverlay();
            }

            // 접속 중인 플레이어의 상태가 도착하기 전에는 전멸로 판정하지 않는다.
            PlayerStatus survivor = null;
            bool pending = false;
            float duration = deathClip ? deathClip.length : 0f;
            float youngest = local.DeathTime;
            foreach (PlayerRef id in local.Runner.ActivePlayers)
            {
                if (!local.Runner.TryGetPlayerObject(id, out var obj) || !obj || !obj.IsValid ||
                    !obj.TryGetComponent(out PlayerStatus player) || player.MaxHealth <= 0)
                {
                    pending = true;
                    continue;
                }
                if (player.IsEliminated) youngest = Mathf.Min(youngest, player.DeathTime);
                else if (survivor == null || player == target) survivor = player;
            }

            bool dying = local.DeathTime < duration;
            bool gameOver = !pending && !survivor && youngest >= duration;
            if (!dying && survivor) target = survivor;
            else if (dying || !target || !target.Object || !target.Object.IsValid) target = local;
            Follow(target, target.IsEliminated);
            overlay.gameObject.SetActive(!dying && !GameOptionManager.IsOpen && !DeliveryScoreboard.IsOpen);
            shade.color = new Color(0, 0, 0, gameOver ? .76f : .66f);
            var rect = shade.rectTransform;
            rect.anchorMin = gameOver ? Vector2.zero : new Vector2(.27f, .84f);
            rect.anchorMax = gameOver ? Vector2.one : new Vector2(.73f, .925f);
            label.fontSizeMax = gameOver ? 56 : 30;
            label.text = gameOver ? "게임 오버\n<size=46%>모든 플레이어가 사망했습니다.</size>\n<size=34%>ESC   옵션</size>"
                : survivor ? $"관전 중   ·   Player {survivor.Object.InputAuthority.PlayerId}" : "관전 중";
        }

        private void Follow(PlayerStatus player, bool dead)
        {
            var movement = player.GetComponent<PlayerMovement>();
            float yaw = movement ? movement.NetworkLookRotation.y : player.transform.eulerAngles.y;
            Vector3 pivot = player.transform.position + Vector3.up * (dead ? .55f : height);
            Vector3 offset = Quaternion.Euler(0, yaw, 0) * new Vector3(0, dead ? 1.8f : .85f, -distance);
            float length = offset.magnitude;
            Vector3 direction = offset.normalized;
            int count = Physics.SphereCastNonAlloc(pivot, .22f, direction, hits, length,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (hits[i].collider.GetComponentInParent<PlayerStatus>()) continue;
                length = Mathf.Min(length, Mathf.Max(.1f, hits[i].distance - .08f));
            }
            transform.SetPositionAndRotation(pivot + direction * length, Quaternion.LookRotation(-direction));
        }

        private void BuildOverlay()
        {
            var root = new GameObject("Death UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            overlay = root.GetComponent<Canvas>();
            overlay.renderMode = RenderMode.ScreenSpaceOverlay;
            overlay.sortingOrder = 190;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;
            shade = new GameObject("Panel", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            shade.rectTransform.SetParent(root.transform, false);
            shade.rectTransform.sizeDelta = Vector2.zero;
            shade.raycastTarget = false;
            label = new GameObject("Status", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            label.rectTransform.SetParent(shade.transform, false);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.sizeDelta = Vector2.zero;
            label.alignment = TextAlignmentOptions.Center;
            label.color = new Color32(239, 217, 171, 255);
            if (font) label.font = font;
            label.enableAutoSizing = true;
            label.fontSizeMin = 14;
            label.raycastTarget = false;
        }
    }

    // 활성 모델 한 개에만 클립을 적용하고 Host 틱 기준으로 마지막 자세를 유지한다.
    internal sealed class DeathPose
    {
        private PlayableGraph graph;
        private AnimationClipPlayable motion;
        private Animator animator;
        private RigBuilder rig;
        private bool restoreRig;
        private bool rootMotion;
        private AnimatorCullingMode culling;

        internal void UpdatePose(PlayerStatus player, AnimationClip clip)
        {
            if (!clip) return;
            if (!animator || !animator.isActiveAndEnabled || !graph.IsValid())
            {
                Clear();
                animator = player.GetComponentInChildren<Animator>();
                if (!animator || !animator.isActiveAndEnabled) { animator = null; return; }
                rig = animator.GetComponent<RigBuilder>();
                restoreRig = rig && rig.enabled;
                if (restoreRig) rig.enabled = false;
                rootMotion = animator.applyRootMotion;
                culling = animator.cullingMode;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                graph = PlayableGraph.Create("Player Death");
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                motion = AnimationClipPlayable.Create(graph, clip);
                motion.SetApplyFootIK(false);
                var output = AnimationPlayableOutput.Create(graph, "Death", animator);
                output.SetSourcePlayable(motion);
                graph.Play();
            }
            motion.SetTime(Mathf.Min(clip.length, player.DeathTime));
            graph.Evaluate(0);
        }

        internal void Clear()
        {
            if (graph.IsValid()) graph.Destroy();
            if (animator)
            {
                animator.applyRootMotion = rootMotion;
                animator.cullingMode = culling;
            }
            if (rig && restoreRig) rig.enabled = true;
            animator = null;
            rig = null;
        }
    }
}
