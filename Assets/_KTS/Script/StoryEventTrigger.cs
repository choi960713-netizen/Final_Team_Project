using Fusion;
using UnityEngine;

namespace KTS
{
    [DisallowMultipleComponent]
    public sealed class StoryEventTrigger : MonoBehaviour
    {
        public enum Mode
        {
            [InspectorName("구역 진입")] Enter,
            [InspectorName("바라보고 E")] Interact,
            [InspectorName("외부 호출")] External
        }

        [SerializeField, InspectorName("이벤트 관리자")] private StoryQuestManager manager;
        [SerializeField, InspectorName("발생 방식")] private Mode mode;
        [SerializeField, InspectorName("이벤트 ID")] private string eventId;
        [SerializeField, InspectorName("E키 안내")] private string prompt = "조사하기";
        [SerializeField, InspectorName("진입 구역 중심")] private Vector3 center;
        [SerializeField, InspectorName("진입 구역 크기")] private Vector3 size = new(3, 3, 3);

        internal string Prompt => "[E] " + prompt;
        internal bool IsArea => mode == Mode.Enter;
        internal bool IsMaidEntrance => IsArea && eventId == "Maid.Enter";
        internal bool Contains(Vector3 position) =>
            new Bounds(center, size).Contains(transform.InverseTransformPoint(position));

        public void Fire() => FireFor(null);
        public void FireFor(GameObject actor)
        {
            if (manager && isActiveAndEnabled) manager.TrySignal(eventId, actor);
        }

        internal bool CanUse(PlayerInteraction player)
        {
            return isActiveAndEnabled && mode == Mode.Interact && manager && manager.IsReady &&
                manager.Runner == player.Runner && manager.CanSignal(eventId);
        }

        private bool occupied;
        internal void CheckArea(StoryQuestManager owner)
        {
            if (manager != owner || !isActiveAndEnabled || !manager.CanSignal(eventId))
            {
                occupied = false;
                return;
            }
            foreach (var id in owner.Runner.ActivePlayers)
            {
                if (!owner.Runner.TryGetPlayerObject(id, out var obj) || !obj || !obj.IsValid ||
                    !obj.TryGetComponent(out PlayerInteraction player) || DeathView.Eliminated(player) ||
                    !Contains(obj.transform.position)) continue;
                if (!occupied) occupied = owner.TrySignal(eventId, obj.gameObject);
                return;
            }
            occupied = false;
        }

        private void OnDrawGizmos()
        {
            if (!IsArea) return;
            var old = Gizmos.matrix;
            var color = Gizmos.color;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.38f, 0.95f, 0.77f);
            Gizmos.DrawWireCube(center, size);
            Gizmos.matrix = old;
            Gizmos.color = color;
        }
    }
}
