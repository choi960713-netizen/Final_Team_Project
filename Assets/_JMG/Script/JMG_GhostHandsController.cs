
using Fusion;
using System.Collections;
using UnityEngine;

public class JMG_GhostHandsController : NetworkBehaviour
{
    [Header("Hand References")]
    [SerializeField] private Transform[] hands = new Transform[4];

    [Header("Player Attachment Positions")]
    [SerializeField]
    private Vector3[] handOffsets =
    {
        new Vector3(-0.30f, 1.35f, 0.15f),
        new Vector3( 0.30f, 1.35f, 0.15f),
        new Vector3(-0.30f, 0.85f, 0.15f),
        new Vector3( 0.30f, 0.85f, 0.15f)
    };

    [Header("Attack")]
    [SerializeField] private float attackDuration = 0.8f;

    [Header("Follow")]
    [SerializeField] private float holdFollowSpeed = 20f;

    [Header("Return")]
    [SerializeField] private float returnDuration = 1.2f;
    [SerializeField] private float attackCooldown = 5f;

    [Header("Animation")]
    [SerializeField]
    private AnimationCurve movementCurve =
        AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Header("Mirror Surface Clipping")]
    [SerializeField] private Transform mirrorClipPlane;

    [Tooltip("절단면 방향이 반대라면 체크하세요.")]
    [SerializeField] private bool invertClipNormal = false;

    [SerializeField] private float clipOffset = 0f;

    private static readonly int MirrorPlanePointID =
        Shader.PropertyToID("_MirrorPlanePoint");

    private static readonly int MirrorPlaneNormalID =
        Shader.PropertyToID("_MirrorPlaneNormal");

    private static readonly int ClipOffsetID =
        Shader.PropertyToID("_ClipOffset");

    [Networked]
    private NetworkBool IsAttacking { get; set; }

    [Networked]
    private NetworkId TargetPlayerId { get; set; }

    public bool IsReturning { get; private set; }

    public bool IsReady =>
        isSpawned &&
        !IsAttacking &&
        !IsReturning &&
        Time.time >= nextReadyTime;

    private Vector3[] startLocalPositions;
    private Quaternion[] startLocalRotations;

    private Transform targetPlayer;

    private Coroutine movementCoroutine;

    private Renderer[] handRenderers;

    private MaterialPropertyBlock propertyBlock;

    private bool isSpawned;
    private bool isHolding;
    private bool previousAttackState;
    private bool returnStarted;

    private float nextReadyTime;

    // ==========================================
    // 초기화
    // ==========================================

    private void Awake()
    {
        startLocalPositions = new Vector3[hands.Length];
        startLocalRotations = new Quaternion[hands.Length];

        handRenderers =
            GetComponentsInChildren<Renderer>(true);

        propertyBlock = new MaterialPropertyBlock();

        for (int i = 0; i < hands.Length; i++)
        {
            if (hands[i] == null)
                continue;

            startLocalPositions[i] =
                hands[i].localPosition;

            startLocalRotations[i] =
                hands[i].localRotation;
        }

        SetHandsVisible(false);

        UpdateMirrorClipping();
    }

    public override void Spawned()
    {
        isSpawned = true;

        previousAttackState = IsAttacking;

        UpdateMirrorClipping();

        if (IsAttacking)
            PlayAttackLocal();
        else
            SetHandsVisible(false);
    }

    // ==========================================
    // 셰이더 절단면 업데이트
    // ==========================================

    private void LateUpdate()
    {
        UpdateMirrorClipping();

        if (!isSpawned)
            return;

        if (IsReturning || returnStarted)
            return;

        if (!isHolding || targetPlayer == null)
            return;

        for (int i = 0; i < hands.Length; i++)
        {
            if (hands[i] == null ||
                i >= handOffsets.Length)
                continue;

            hands[i].localPosition = Vector3.Lerp(
                hands[i].localPosition,
                GetHandTargetLocal(i),
                1f - Mathf.Exp(
                    -holdFollowSpeed * Time.deltaTime
                )
            );
        }
    }

    private void UpdateMirrorClipping()
    {
        if (mirrorClipPlane == null ||
            handRenderers == null ||
            propertyBlock == null)
            return;

        Vector3 planePoint = mirrorClipPlane.position;

        Vector3 planeNormal = mirrorClipPlane.forward.normalized;

        if (invertClipNormal)
            planeNormal = -planeNormal;

        foreach (Renderer handRenderer in handRenderers)
        {
            if (handRenderer == null)
                continue;

            handRenderer.GetPropertyBlock(propertyBlock);

            propertyBlock.SetVector(
                MirrorPlanePointID,
                new Vector4(
                    planePoint.x,
                    planePoint.y,
                    planePoint.z,
                    1f
                )
            );

            propertyBlock.SetVector(
                MirrorPlaneNormalID,
                new Vector4(
                    planeNormal.x,
                    planeNormal.y,
                    planeNormal.z,
                    0f
                )
            );

            propertyBlock.SetFloat(
                ClipOffsetID,
                clipOffset
            );

            handRenderer.SetPropertyBlock(propertyBlock);
        }
    }

    // ==========================================
    // 공격 요청
    // ==========================================

    public void RequestAttack(NetworkId playerId)
    {
        if (!isSpawned || !HasInputAuthority && !HasStateAuthority)
            return;

        RPC_RequestAttack(playerId);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_RequestAttack(NetworkId playerId)
    {
        if (IsAttacking || IsReturning)
            return;

        if (Time.time < nextReadyTime)
            return;

        TargetPlayerId = playerId;
        IsAttacking = true;

        returnStarted = false;
    }

    // ==========================================
    // 네트워크 상태 감지
    // ==========================================

    public override void Render()
    {
        if (!isSpawned)
            return;

        if (previousAttackState == IsAttacking)
            return;

        previousAttackState = IsAttacking;

        if (IsAttacking)
        {
            returnStarted = false;
            PlayAttackLocal();
        }
    }

    // ==========================================
    // 공격 시작
    // ==========================================

    private void PlayAttackLocal()
    {
        if (movementCoroutine != null)
        {
            StopCoroutine(movementCoroutine);
            movementCoroutine = null;
        }

        isHolding = false;
        IsReturning = false;
        returnStarted = false;

        targetPlayer = null;

        SetHandsVisible(true);

        movementCoroutine =
            StartCoroutine(AttackToPlayer());
    }

    private IEnumerator AttackToPlayer()
    {
        float findTimer = 0f;

        while (targetPlayer == null && findTimer < 3f)
        {
            if (!isSpawned || !IsAttacking)
                yield break;

            FindTargetPlayer();

            findTimer += Time.deltaTime;

            yield return null;
        }

        if (targetPlayer == null)
        {
            Debug.LogWarning(
                "[GhostHands] 플레이어를 찾지 못했습니다."
            );

            movementCoroutine = null;
            yield break;
        }

        Vector3[] initialPositions =
            new Vector3[hands.Length];

        for (int i = 0; i < hands.Length; i++)
        {
            if (hands[i] != null)
                initialPositions[i] =
                    hands[i].localPosition;
        }

        float elapsed = 0f;

        while (elapsed < attackDuration)
        {
            if (!isSpawned || !IsAttacking)
                yield break;

            if (targetPlayer == null)
                yield break;

            elapsed += Time.deltaTime;

            float t = Mathf.Clamp01(
                elapsed / attackDuration
            );

            float curve =
                movementCurve.Evaluate(t);

            for (int i = 0; i < hands.Length; i++)
            {
                if (hands[i] == null ||
                    i >= handOffsets.Length)
                    continue;

                Vector3 target =
                    GetHandTargetLocal(i);

                hands[i].localPosition =
                    Vector3.Lerp(
                        initialPositions[i],
                        target,
                        curve
                    );
            }

            yield return null;
        }

        if (targetPlayer != null && IsAttacking)
            isHolding = true;

        movementCoroutine = null;
    }

    // ==========================================
    // 플레이어 추적
    // ==========================================

    private Vector3 GetHandTargetLocal(int index)
    {
        Vector3 worldPosition =
            targetPlayer.TransformPoint(
                handOffsets[index]
            );

        if (hands[index].parent != null)
        {
            return hands[index].parent.InverseTransformPoint(
                worldPosition
            );
        }

        return worldPosition;
    }

    private void FindTargetPlayer()
    {
        if (Runner == null)
            return;

        if (Runner.TryFindObject(
            TargetPlayerId,
            out NetworkObject playerObject))
        {
            targetPlayer = playerObject.transform;
        }
    }

    // ==========================================
    // 손 복귀 요청
    // ==========================================

    public void RequestReturn()
    {
        if (!isSpawned)
            return;

        RPC_RequestReturn();
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_RequestReturn()
    {
        if (returnStarted)
            return;

        returnStarted = true;
        IsAttacking = false;

        RPC_PlayReturn();
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_PlayReturn()
    {
        ReturnHandsLocal();
    }

    // ==========================================
    // 손 복귀 애니메이션
    // ==========================================

    private void ReturnHandsLocal()
    {
        if (!isSpawned || IsReturning)
            return;

        if (movementCoroutine != null)
        {
            StopCoroutine(movementCoroutine);
            movementCoroutine = null;
        }

        isHolding = false;
        targetPlayer = null;

        IsReturning = true;

        movementCoroutine =
            StartCoroutine(ReturnAndHide());
    }

    private IEnumerator ReturnAndHide()
    {
        Vector3[] initialPositions =
            new Vector3[hands.Length];

        Quaternion[] initialRotations =
            new Quaternion[hands.Length];

        for (int i = 0; i < hands.Length; i++)
        {
            if (hands[i] == null)
                continue;

            initialPositions[i] =
                hands[i].localPosition;

            initialRotations[i] =
                hands[i].localRotation;
        }

        float elapsed = 0f;

        while (elapsed < returnDuration)
        {
            elapsed += Time.deltaTime;

            float t = Mathf.Clamp01(
                elapsed / returnDuration
            );

            float curve =
                movementCurve.Evaluate(t);

            for (int i = 0; i < hands.Length; i++)
            {
                if (hands[i] == null)
                    continue;

                hands[i].localPosition =
                    Vector3.Lerp(
                        initialPositions[i],
                        startLocalPositions[i],
                        curve
                    );

                hands[i].localRotation =
                    Quaternion.Slerp(
                        initialRotations[i],
                        startLocalRotations[i],
                        curve
                    );
            }

            yield return null;
        }

        for (int i = 0; i < hands.Length; i++)
        {
            if (hands[i] == null)
                continue;

            hands[i].localPosition =
                startLocalPositions[i];

            hands[i].localRotation =
                startLocalRotations[i];
        }

        isHolding = false;
        targetPlayer = null;

        SetHandsVisible(false);

        IsReturning = false;
        returnStarted = false;

        nextReadyTime =
            Time.time + attackCooldown;

        movementCoroutine = null;

        Debug.Log(
            "[GhostHands] 손 네 개 복귀 완료"
        );
    }

    // ==========================================
    // 손 표시
    // ==========================================

    private void SetHandsVisible(bool visible)
    {
        foreach (Renderer r in handRenderers)
        {
            if (r != null)
                r.enabled = visible;
        }
    }

    // ==========================================
    // 제거
    // ==========================================

    public override void Despawned(
        NetworkRunner runner,
        bool hasState)
    {
        isSpawned = false;

        isHolding = false;
        targetPlayer = null;

        if (movementCoroutine != null)
        {
            StopCoroutine(movementCoroutine);
            movementCoroutine = null;
        }

        SetHandsVisible(false);
    }
}
