using UnityEngine;
using Fusion;

namespace KTS
{
    public class PlayerCharacterSelection : NetworkBehaviour
    {
        [Header("Character Models")]
        [SerializeField] private GameObject[] characterModels;

        [Header("Components")]
        [SerializeField] private PlayerAnimation playerAnimation;
        [SerializeField] private PlayerEmote playerEmote;

        [Networked] public int CharacterIndex { get; set; }

        private int appliedIndex = -1;

        // 초기 캐릭터 설정
        public override void Spawned()
        {
            ApplyCharacter();
        }

        // 캐릭터 변경 확인
        public override void Render()
        {
            if (appliedIndex != CharacterIndex)
                ApplyCharacter();
        }

        // Host에게 캐릭터 변경 요청
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_SelectCharacter(int index, NetworkObject cabinetObject)
        {
            if (!HasStateAuthority) return;
            if (index < 0 || index >= characterModels.Length) return;
            if (characterModels[index] == null) return;

            // 캐비닛 사용 가능 여부 확인
            if (cabinetObject == null || !cabinetObject.IsValid) return;

            CharacterCabinet cabinet = cabinetObject.GetComponent<CharacterCabinet>();

            if (cabinet == null || cabinet.Runner != Runner || !cabinet.CanUse(Object)) return;

            CharacterIndex = index;

            print($"캐릭터 변경 성공 : Player0{index + 1}");
        }

        // 캐릭터 외형 변경
        private void ApplyCharacter()
        {
            int index = CharacterIndex;

            if (index < 0 || index >= characterModels.Length) return;

            GameObject selectedModel = characterModels[index];

            if (selectedModel == null) return;

            Animator newAnimator = selectedModel.GetComponentInChildren<Animator>(true);

            if (newAnimator == null)
            {
                print("캐릭터에 Animator가 없습니다.");
                return;
            }

            // 선택된 캐릭터만 활성화
            for (int i = 0; i < characterModels.Length; i++)
            {
                if (characterModels[i] != null)
                    characterModels[i].SetActive(i == index);
            }

            // Animator 교체
            if (playerAnimation != null)
                playerAnimation.SetCharacterAnimator(newAnimator);

            if (playerEmote != null)
                playerEmote.SetCharacterAnimator(newAnimator);

            // 자신의 캐릭터는 1인칭 카메라에서 숨기기
            if (HasInputAuthority)
                HideLocalBody(selectedModel);

            appliedIndex = index;
        }

        // 자신의 캐릭터 외형 숨기기
        private void HideLocalBody(GameObject model)
        {
            int layer = LayerMask.NameToLayer("LocalPlayerBody");

            if (layer == -1) return;

            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
                renderer.gameObject.layer = layer;

            if (Camera.main != null)
                Camera.main.cullingMask &= ~(1 << layer);
        }
    }
}