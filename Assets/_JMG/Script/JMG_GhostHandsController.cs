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

    [Header("Animation")]
    [SerializeField]
    private AnimationCurve movementCurve =
        AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Networked]
    private NetworkBool IsAttacking { get; set; }
    public bool IsReturning { get; private set; }
    public bool IsReady => !IsAttacking && !IsReturning;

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
    public void RequestAttack()
    {
        RPC_RequestAttack();
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_RequestAttack()
    {
        if (IsAttacking)
            return;

        IsAttacking = true;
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