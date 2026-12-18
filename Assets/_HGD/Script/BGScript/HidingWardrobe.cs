using Fusion;
using Fusion.Addons.SimpleKCC;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KTS
{
    // 장롱을 씬에 배치하면 호스트가 한 명만 예약하고 문과 출입 시점을 동기화한다.
    [RequireComponent(typeof(NetworkObject))]
    public sealed class HidingWardrobe : NetworkBehaviour
    {
        public Transform left, right;
        [Networked] public NetworkObject User { get; private set; }
        [Networked] private int Phase { get; set; }
        [Networked] private TickTimer Timer { get; set; }
        [Networked] private Vector3 Outside { get; set; }
        public bool Free => Object && Object.IsValid && Phase == 0;
        public bool Concealed => Phase == 2 || Phase == 3 || Phase == 4;
        public bool CanExit => Phase == 3;
        public bool InFront(Vector3 p) => transform.InverseTransformPoint(p).z > .48f;
        readonly Collider[] hits = new Collider[24];

        public static bool Hidden(Transform target)
        {
            if (!target) return false;
            var player = target.GetComponentInParent<PlayerInteraction>();
            return player && player.Object && player.Object.IsValid && player.Shelter && player.Shelter.Concealed;
        }

        void Step(int next)
        {
            Phase = next;
            Timer = TickTimer.CreateFromSeconds(Runner, .55f);
        }

        public void Enter(PlayerInteraction player)
        {
            if (!Free || !HasStateAuthority || player.IsCarrying || player.Shelter || !InFront(player.transform.position)) return;
            User = player.Object;
            Outside = player.transform.position;
            player.Shelter = this;
            Step(1);
        }

        public void Exit(PlayerInteraction player)
        {
            if (HasStateAuthority && CanExit && User == player.Object) Step(4);
        }

        // 기존 위치가 짐에 막히면 장롱 앞의 비어 있는 지점을 찾는다.
        bool SafeExit(out Vector3 point)
        {
            point = Outside;
            var scene = gameObject.scene.GetPhysicsScene();
            for (int i=0; i<6; i++)
            {
                var p = i==0 ? Outside : transform.TransformPoint(new Vector3((i%3-1)*.48f, 0, i<4?1.68f:2.05f));
                if (!scene.Raycast(p+Vector3.up*.38f, Vector3.down,out var floor,.85f,~0,QueryTriggerInteraction.Ignore)
                    || floor.normal.y < .8f || floor.collider.GetComponentInParent<CarryableItem>()) continue;
                p = floor.point + Vector3.up*.02f;
                int n=scene.OverlapCapsule(p+Vector3.up*.26f,p+Vector3.up*1.62f,.24f,hits,~0,QueryTriggerInteraction.Ignore);
                if (n!=0) continue;
                if (scene.Raycast(transform.position+Vector3.up, (p-transform.position).normalized, out var wall,
                    Vector3.Distance(p,transform.position),~0,QueryTriggerInteraction.Ignore) && !wall.transform.IsChildOf(transform) && !wall.transform.IsChildOf(User.transform)) continue;
                point=p;
                return true;
            }
            return false;
        }
        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || Phase==0) return;
            if (!User || !User.IsValid) { User=null; Phase=0; return; }
            var player=User.GetComponent<PlayerInteraction>();
            if (User.TryGetComponent<PlayerStatus>(out var status) && status.IsEliminated)
            {
                player.Shelter=null; User=null; Phase=0; return;
            }
            if (!Timer.Expired(Runner)) return;
            switch (Phase)
            {
                case 1:
                    User.GetComponent<SimpleKCC>().SetPosition(transform.TransformPoint(new Vector3(0,.26f,0)),true,true);
                    Step(2); break;
                case 2: Phase=3; break;
                case 4:
                    if (!SafeExit(out var pos)) { Step(2); break; }
                    User.GetComponent<SimpleKCC>().SetPosition(pos,true,true);
                    Step(5); break;
                case 5: player.Shelter=null; User=null; Phase=0; break;
            }
        }
        public override void Render()
        {
            float u=Mathf.Clamp01(1f-(Timer.RemainingTime(Runner)??0f)/.55f);
            float open=Phase==1||Phase==4?u:Phase==2||Phase==5?1f-u:0f;
            Swing(Mathf.SmoothStep(0,1,open));
        }
        public void Swing(float fraction)
        {
            left.localRotation=Quaternion.Euler(0,101*fraction,0);
            right.localRotation=Quaternion.Euler(0,-101*fraction,0);
        }
    }
}
