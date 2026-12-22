using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace HGD.Mansion
{
    [RequireComponent(typeof(NetworkObject))]
    [DisallowMultipleComponent]
    public sealed class MansionDoorNetwork : NetworkBehaviour
    {
        [SerializeField] private MansionDoorRig[] doors;
        [SerializeField] private int frontDoorIndex;
        [SerializeField] private int archDoorIndex = 24;
        [SerializeField] private MJS.DoorSound doorSound;  //[MJS 추가] 문 소리
        [SerializeField, Min(1f)] private float offlineReach = 2.5f;
        [Networked] private uint OpenDoors { get; set; }

        private uint offlineOpenDoors;
        private uint shownDoors;
        private bool spawned;

        public override void Spawned()
        {
            // 방에 늦게 들어온 클라이언트는 현재 문 상태에서 바로 시작합니다.
            spawned = true;
            Show(OpenDoors, true);
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            spawned = false;
            offlineOpenDoors = 0;
            Show(0, true);
        }

        public override void Render()
        {
            Show(OpenDoors, false);
        }

        public static bool TryInteract(Collider collider)
        {
            var rig = collider ? collider.GetComponentInParent<MansionDoorRig>() : null;
            if (!rig) return false;
            var coordinator = rig.Coordinator;
            return coordinator && coordinator.ToggleDoor(rig);
        }

        private bool ToggleDoor(MansionDoorRig rig)
        {
            int index = System.Array.IndexOf(doors, rig);
            if (index < 0 || index >= 32) return false;
            if (spawned)
            {
                if (!HasStateAuthority) return true;
                OpenDoors = ResolveToggle(OpenDoors, index, frontDoorIndex, archDoorIndex);
                Show(OpenDoors, false);
            }
            else
            {
                offlineOpenDoors = ResolveToggle(offlineOpenDoors, index, frontDoorIndex, archDoorIndex);
                Show(offlineOpenDoors, false);
            }
            return true;
        }

        public static uint ResolveToggle(uint mask, int index, int front, int arch)
        {
            uint bit = 1u << index;
            uint next = mask ^ bit;
            // 아치문이 열리면 현관문이 닫힙니다. 밖으로 나갈 때도 두 문이 동시에 열린 상태를 피합니다.
            if ((next & bit) != 0)
            {
                if (index == arch) next &= ~(1u << front);
                else if (index == front) next &= ~(1u << arch);
            }
            return next;
        }

        private void Show(uint mask, bool immediate)
        {
            if (!immediate && mask == shownDoors) return;
            for (int index = 0; index < doors.Length; index++)
            {
                uint bit = 1u << index;
                if (doors[index] && (immediate || ((shownDoors ^ mask) & bit) != 0))
                {
                    bool open = (mask & bit) != 0;
                    doors[index].ApplyDoorState(open, immediate);

                    // [MJS 추가] 문 소리. immediate(접속/퇴장 때 초기 상태 맞추기)일 땐 재생하지 않는다.
                    if (!immediate && doorSound != null)
                        doorSound.Play(open, doors[index].transform.position);
                }
            }
            shownDoors = mask;
        }

        private void Update()
        {
            // 호스트에 접속하지 않고 씬을 직접 재생할 때만 카메라에서 E 입력을 처리합니다.
            if (spawned || Keyboard.current == null || !Keyboard.current.eKey.wasPressedThisFrame) return;
            foreach (var runner in FindObjectsByType<NetworkRunner>(FindObjectsSortMode.None))
                if (runner.IsRunning) return;
            var camera = Camera.main;
            if (!camera) return;
            var physics = gameObject.scene.GetPhysicsScene();
            Physics.SyncTransforms();
            if (!physics.Raycast(camera.transform.position, camera.transform.forward, out var hit, offlineReach,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return;
            var rig = hit.collider.GetComponentInParent<MansionDoorRig>();
            if (rig) ToggleDoor(rig);
        }
    }
}
