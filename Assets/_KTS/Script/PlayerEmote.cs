using UnityEngine;
using Fusion;
using Fusion.Addons.SimpleKCC;

namespace KTS
{
    public class PlayerEmote : NetworkBehaviour
    {
        public static PlayerEmote Local { get; private set; }

        [Header("Components")]
        [SerializeField] private Animator animator;
        [SerializeField] private SimpleKCC kcc;
        [SerializeField] private PlayerInteraction interaction;

        [Header("Emote Settings")]
        [SerializeField] private AnimationClip[] emoteClips;
        [SerializeField] private float blendSpeed = 12f;
        [SerializeField] private PlayerMovement movement;
        [Networked] public int ActiveEmote { get; set; }
        [Networked] private TickTimer EmoteTimer { get; set; }
        [Networked] private int EmoteVersion { get; set; }

        private int emoteLayer;
        private int lastEmote;
        private int lastVersion;

        // 이모트 사용 가능 여부
        public bool CanEmote => !DeathView.Eliminated(this) && kcc.IsGrounded && !interaction.IsCarrying && !movement.IsCrouching;

        // 플레이어 생성
        public override void Spawned()
        {
            emoteLayer = animator.GetLayerIndex("Emote");

            if (emoteLayer < 0)
            {
                print("Emote Layer를 찾을 수 없습니다.");
                return;
            }

            animator.SetLayerWeight(emoteLayer, 0f);

            if (HasInputAuthority)
                Local = this;
        }

        // 플레이어 제거
        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (Local == this)
                Local = null;
        }

        // UI에서 이모트 실행 요청
        public void RequestEmote(int emoteID)
        {
            print($"이모트 요청 : {emoteID}");

            if (!HasInputAuthority)
            {
                print("실패 : InputAuthority 없음");
                return;
            }

            if (!CanEmote)
            {
                print($"실패 : Grounded={kcc.IsGrounded}, Carrying={interaction.IsCarrying}");
                return;
            }

            if (emoteClips == null || emoteID < 1 || emoteID > emoteClips.Length)
            {
                print("실패 : Emote Clips 배열 확인 필요");
                return;
            }

            if (emoteClips[emoteID - 1] == null)
            {
                print("실패 : Animation Clip 미할당");
                return;
            }

            print("이모트 RPC 요청 성공");
            RPC_RequestEmote(emoteID);
        }

        // Host에서 이모트 실행
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_RequestEmote(int emoteID)
        {
            print($"Host 이모트 요청 수신 : {emoteID}");

            if (!CanEmote)
            {
                print("Host : 이모트 사용 불가능");
                return;
            }

            if (emoteClips == null || emoteID < 1 || emoteID > emoteClips.Length) return;

            AnimationClip clip = emoteClips[emoteID - 1];

            if (clip == null) return;

            ActiveEmote = emoteID;
            EmoteVersion++;
            // 반복 애니메이션은 자동 종료하지 않음
            EmoteTimer = clip.isLooping ? TickTimer.None : TickTimer.CreateFromSeconds(Runner, clip.length);

            print($"이모트 실행 성공 : {clip.name}, 재생시간 : {clip.length}");
        }

        // 이모트 종료 및 취소 처리
        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || ActiveEmote == 0) return;

            // 애니메이션 재생 완료
            if ((EmoteTimer.IsRunning && EmoteTimer.Expired(Runner)) || !CanEmote)
            {
                StopEmote();
                return;
            }

            // 이동, 점프, 상호작용 시 취소
            if (GetInput(out GameplayInput input))
            {
                bool isMoving = input.MoveDirection.sqrMagnitude > 0.01f;
                bool isJumping = input.Buttons.IsSet(PlayerButton.Jump);
                bool isInteracting = input.Buttons.IsSet(PlayerButton.Interact);

                if (isMoving || isJumping || isInteracting)
                    StopEmote();
            }
        }

        // 이모트 중지
        private void StopEmote()
        {
            ActiveEmote = 0;
            EmoteTimer = TickTimer.None;
        }

        // 모든 플레이어에게 애니메이션 표시
        public override void Render()
        {
            if (emoteLayer < 0) return;

            if (lastEmote != ActiveEmote || lastVersion != EmoteVersion)
            {
                lastEmote = ActiveEmote;
                lastVersion = EmoteVersion;

                if (ActiveEmote > 0)
                {
                    string stateName = $"Emote.Emote{ActiveEmote:00}";
                    int stateHash = Animator.StringToHash(stateName);

                    if (!animator.HasState(emoteLayer, stateHash))
                    {
                        print($"Animator 상태를 찾을 수 없음 : {stateName}");
                        return;
                    }

                    animator.SetLayerWeight(emoteLayer, 1f);
                    animator.Play(stateHash, emoteLayer, 0f);

                    print($"애니메이션 재생 : {stateName}");
                }
                else
                {
                    print("이모트 종료");
                }
            }

            float targetWeight = ActiveEmote > 0 ? 1f : 0f;
            float currentWeight = animator.GetLayerWeight(emoteLayer);
            float weight = Mathf.MoveTowards(currentWeight, targetWeight, Time.deltaTime * blendSpeed);

            animator.SetLayerWeight(emoteLayer, weight);
        }
        // 캐릭터 변경 시 이모트 Animator 교체
        public void SetCharacterAnimator(Animator newAnimator)
        {
            animator = newAnimator;
        }
    }
}