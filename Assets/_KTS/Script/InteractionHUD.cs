using Fusion;
using TMPro;
using UnityEngine;

namespace KTS
{
    [DefaultExecutionOrder(100)]
    public class InteractionHUD : MonoBehaviour
    {
        [Header("UI References")]
        [SerializeField] private TMP_Text crosshair;
        [SerializeField] private TMP_Text itemInfoText;
        [SerializeField] private TMP_Text interactionText;

        [Header("Interaction Settings")]
        [SerializeField] private float interactionDistance = 2.5f;
        [SerializeField] private LayerMask interactionMask = ~0;

        private NetworkRunner runner;
        private PlayerInteraction playerInteraction;
        private Camera mainCamera;
        private ItemOutline currentOutline;

        private void Start()
        {
            ClearUI();
        }

        private void LateUpdate()
        {
            if (DeathView.LocalDead || !FindLocalPlayer())
            {
                ClearUI();
                return;
            }

            if (Cursor.lockState != CursorLockMode.Locked)
            {
                ClearUI();
                return;
            }

            if (crosshair != null) crosshair.enabled = true;

            // 물건을 잡고 있거나 운반 중인 상태
            if (playerInteraction.IsCarrying)
            {
                SetOutline(null);

                CarryableItem heldItem = playerInteraction.HeldCarryable;

                if (heldItem != null)
                {
                    ShowItemInfo(heldItem);

                    if (heldItem.Size == ItemSize.Large)
                    {
                        if (heldItem.IsWaitingForPartner)
                        {
                            interactionText.text = "<color=#FFD966>동료 대기 중 (1/2)</color>\n[E] 잡기 취소";
                        }
                        else if (heldItem.IsCooperativeCarrying)
                        {
                            interactionText.text = "<color=#66FF99>협동 운반 중 (2/2)</color>\n[E] 내려놓기";
                        }
                        else
                        {
                            interactionText.text = "";
                        }
                    }
                    else
                    {
                        interactionText.text = "[E] 내려놓기";
                    }
                }

                return;
            }

            // 바라보고 있는 물건 감지
            Ray ray = mainCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));

            if (Physics.Raycast(ray, out RaycastHit hit, interactionDistance, interactionMask, QueryTriggerInteraction.Ignore))
            {
                CarryableItem item = hit.collider.GetComponentInParent<CarryableItem>();

                if (item != null && item.Object != null && item.Object.IsValid && !item.IsCarried && !item.IsFalling)
                {
                    SetOutline(item.GetComponent<ItemOutline>());
                    ShowItemInfo(item);

                    if (item.Size == ItemSize.Large)
                    {
                        if (item.IsWaitingForPartner)
                        {
                            interactionText.text = "<color=#66FF99>동료가 기다리는 중 (1/2)</color>\n[E] 운반 합류";
                        }
                        else
                        {
                            interactionText.text = "2인 운반 필요\n[E] 잡기";
                        }
                    }
                    else
                    {
                        interactionText.text = "[E] 들기";
                    }
                    return;
                }
            }

            // 상호작용할 물건이 없는 상태
            SetOutline(null);

            itemInfoText.text = "";
            interactionText.text = "";
        }

        private bool FindLocalPlayer()
        {
            if (runner == null) runner = FindFirstObjectByType<NetworkRunner>();
            if (runner == null || !runner.IsRunning) return false;

            if (mainCamera == null) mainCamera = Camera.main;
            if (mainCamera == null) return false;

            if (playerInteraction != null && playerInteraction.Object != null && playerInteraction.Object.IsValid)
                return true;

            if (!runner.TryGetPlayerObject(runner.LocalPlayer, out NetworkObject player))
                return false;

            if (player == null || !player.IsValid) return false;

            playerInteraction = player.GetComponent<PlayerInteraction>();

            return playerInteraction != null;
        }

        private void ShowItemInfo(CarryableItem item)
        {
            string sizeName = item.Size switch
            {
                ItemSize.Small => "소형",
                ItemSize.Medium => "중형",
                ItemSize.Large => "대형",
                _ => ""
            };

            int durabilityPercent = Mathf.RoundToInt(item.DurabilityRatio * 100f);

            string durabilityColor = durabilityPercent > 60 ? "#66FF99" :
                                     durabilityPercent > 30 ? "#FFD966" : "#FF6666";

            string status = item.IsBroken ? " (파손)" : "";

            itemInfoText.text = $"{item.ItemName} ({sizeName}){status}\n" +
                                $"무게 : {item.Weight:0.#}kg | 가치 : {item.Value} G\n" +
                                $"<color={durabilityColor}>내구도 : {durabilityPercent}%</color>";
        }

        private void SetOutline(ItemOutline nextOutline)
        {
            if (currentOutline == nextOutline) return;

            if (currentOutline != null)
                currentOutline.SetOutline(false);

            currentOutline = nextOutline;

            if (currentOutline != null)
                currentOutline.SetOutline(true);
        }

        private void ClearUI()
        {
            SetOutline(null);

            if (crosshair != null) crosshair.enabled = false;
            if (itemInfoText != null) itemInfoText.text = "";
            if (interactionText != null) interactionText.text = "";
        }

        private void OnDisable()
        {
            ClearUI();
        }
    }
}