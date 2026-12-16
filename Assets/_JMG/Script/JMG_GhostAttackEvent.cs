using UnityEngine;

public class JMG_GhostAttackEvent : MonoBehaviour
{
    private JMG_GhostPatrol ghostPatrol;

    private void Awake()
    {
        ghostPatrol = GetComponent<JMG_GhostPatrol>();
    }

    //공격 애니메이션의 Animation Event에서 호출
    public void AttackHit()
    {
        if (ghostPatrol != null)
        {
            ghostPatrol.OnAttackAnimationHit();
        }
    }
}
