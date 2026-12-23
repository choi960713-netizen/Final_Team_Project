using Fusion;
using KTS;
using System.Collections;
using UnityEngine;

public class JMG_GhostHandsController : NetworkBehaviour
{
    [Header("Movement Settings")]
    [SerializeField] private Vector3 attackOffset = new Vector3(0f, 0f, 1.4f);
    [SerializeField] private float attackDuration = 0.8f;
    [SerializeField] private float returnDuration = 1.2f;

    // [MJS 추가] 플레이어를 잡고 거울 쪽으로 끌어올 때, 팔이 멈춰 있을 위치(시작 위치 기준)
    [Header("Grab Pull [MJS]")]
    [SerializeField] private Vector3 holdOffset = new Vector3(0f, 0f, 0.5f);
    [Header("Cooldown [MJS]")]
    [SerializeField] private float attackCooldown = 5f;   // 팔이 숨은 뒤 다음 공격까지 대기(초)
    private float nextReadyTime;                           // 이 시간이 지나야 다시 공격 가능

    [Header("Animation")]
    [SerializeField]
    private AnimationCurve movementCurve =
        AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Networked]
    private NetworkBool IsAttacking { get; set; }
    public bool IsReturning { get; private set; }
    public bool IsReady => !IsAttacking && !IsReturning && Time.time >= nextReadyTime;

    private Vector3 startPosition;
    private Coroutine movementCoroutine;
    private Renderer[] handRenderers;
    private bool previousAttackState;

    private void Awake()
    {
        startPosition = transform.localPosition;

        handRenderers = GetComponentsInChildren<Renderer>(true);

        SetHandsVisible(false);
    }

    public override void Spawned()
    {
        previousAttackState = IsAttacking;

        if (IsAttacking)
            PlayAttackLocal();
        else
            SetHandsVisible(false);
    }

    // 모든 클라이언트에서 호출 가능한 등장 요청
    // 공격 요청
    public void RequestAttack(NetworkId playerId)
    {
        RPC_RequestAttack(playerId);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_RequestAttack(NetworkId playerId)
    {
        if (IsAttacking)
            return;

        IsAttacking = true;

        // 공격 시작과 동시에 플레이어 붙잡기 요청
        if (Runner.TryFindObject(playerId, out NetworkObject playerObject))
        {
            JMG_MirrorGrabController grab =
                playerObject.GetComponent<JMG_MirrorGrabController>();

            if (grab != null)
                grab.RequestStartGrab();
        }
    }

    // 모든 클라이언트에서 호출 가능한 복귀 요청
    public void RequestReturn()
    {
        RPC_RequestReturn();
    }
    public void ReturnFromStateAuthority()
    {
        if (!HasStateAuthority)
            return;

        if (!IsAttacking)
            return;

        IsAttacking = false;

        JMG_GhostHandGrab grab =
            GetComponent<JMG_GhostHandGrab>();

        if (grab != null)
            grab.ResetGrab();
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_RequestReturn()
    {
        if (!IsAttacking)
            return;

        IsAttacking = false;

        JMG_GhostHandGrab grab =
            GetComponent<JMG_GhostHandGrab>();

        if (grab != null)
            grab.ResetGrab();
    }

    // [MJS 추가] 잡힌 플레이어를 끌어올 때 팔도 같이 거울 쪽으로 당긴다.
    // - IsAttacking(네트워크 상태)은 바꾸지 않는다. (복귀/해제 로직과 섞이지 않게)
    // - 연출용이라 각 피어가 자기 화면에서 재생한다. (JMG_MirrorGrabController.Render에서 호출)
    public void PullBackLocal(float duration)
    {
        if (movementCoroutine != null)
            StopCoroutine(movementCoroutine);

        SetHandsVisible(true);

        movementCoroutine = StartCoroutine(
            MoveHands(startPosition + holdOffset, duration)
        );
    }

    // 네트워크 상태 변경을 각 클라이언트에서 반영
    public override void Render()
    {
        if (previousAttackState == IsAttacking)
            return;

        previousAttackState = IsAttacking;

        if (IsAttacking)
            PlayAttackLocal();
        else
            ReturnHandsLocal();
    }

    private void PlayAttackLocal()
    {
        IsReturning = false;

        if (movementCoroutine != null)
            StopCoroutine(movementCoroutine);

        SetHandsVisible(true);

        movementCoroutine = StartCoroutine(
            MoveHands(startPosition + attackOffset, attackDuration)
        );
    }

    private void ReturnHandsLocal()
    {
        if (movementCoroutine != null)
            StopCoroutine(movementCoroutine);

        IsReturning = true;

        movementCoroutine = StartCoroutine(ReturnAndHide());
    }

    private void SetHandsVisible(bool visible)
    {
        foreach (Renderer handRenderer in handRenderers)
        {
            if (handRenderer != null)
                handRenderer.enabled = visible;
        }
    }

    private IEnumerator ReturnAndHide()
    {
        yield return MoveHands(startPosition, returnDuration);

        SetHandsVisible(false);

        IsReturning = false;

        nextReadyTime = Time.time + attackCooldown;   // [MJS 추가] 숨은 뒤부터 쿨타임 시작
    }

    private IEnumerator MoveHands(Vector3 target, float duration)
    {
        Vector3 currentPosition = transform.localPosition;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;

            float t = Mathf.Clamp01(elapsed / duration);
            float curveValue = movementCurve.Evaluate(t);

            transform.localPosition = Vector3.Lerp(
                currentPosition,
                target,
                curveValue
            );

            yield return null;
        }

        transform.localPosition = target;
        movementCoroutine = null;
    }
}