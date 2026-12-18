using UnityEngine;

public class NPCInteraction_HGD : MonoBehaviour
{
    [Header("참조")]
    public Animator animator;

    [Header("액션 설정")]
    // 액션 실행 간격
    public float actionInterval = 5f;

    // 경과 시간
    private float timer;

    private void Awake() { if (animator == null) animator = GetComponentInChildren<Animator>(); }
    private void Update()
    {// 기본 Idle 상태에서만 시간 계산
        if (!animator.GetCurrentAnimatorStateInfo(0).IsName("female_Idle")) return;

        timer += Time.deltaTime;

        if (timer >= actionInterval)
        {
            timer = 0f;

            // 0과 1 중 랜덤으로 선택
            int randomAction = Random.Range(0, 2);

            // 선택된 애니메이션 실행
            if (randomAction == 0) animator.SetTrigger("Action");
            else animator.SetTrigger("Stretch");
        }
    }
}