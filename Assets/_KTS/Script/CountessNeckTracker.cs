using UnityEngine;

namespace KTS
{
    // 백작부인(Countess)이 식사 중 플레이어를 감지하면:
    // 1단계(lookRange 이내): 먹던 동작을 딱 멈추고(animator.speed=0) 고개를 들어 최대 180도까지 꺾어 플레이어를 응시·추적
    // 2단계(stretchRange 이내): 앉은 상태에서 목(Neck0~Neck4)이 길게 늘어나며 플레이어를 추적
    public class CountessNeckTracker : MonoBehaviour
    {
        public enum TestMode { Auto, ForceEat, ForceLook, ForceStretch }
        public enum TestPosture { Current, Dine, Prone, Walk, Run }

        [Header("간편 테스트 (Inspector에서 바로 확인)")]
        [SerializeField] private TestMode testMode = TestMode.Auto;
        [Tooltip("Play 모드에서 자세를 1클릭으로 전환 (Current면 Animator 파라미터 그대로 유지)")]
        [SerializeField] private TestPosture testPosture = TestPosture.Current;
        [Tooltip("켜면 플레이어 없이도 가상 타깃이 백작부인 주변 360도를 돌며 고개/목 추적을 자동 테스트")]
        [SerializeField] private bool testOrbitTarget = false;
        [SerializeField] private float testOrbitRadius = 3.5f;
        [SerializeField] private float testOrbitSpeed = 40.0f;
        [SerializeField] private float testOrbitHeight = 1.55f;

        [Header("자세별 동작 옵션")]
        [Tooltip("켜면 식사(Countess_Dine) 중일 때만 먹기를 딱 멈춤. 엎드림/걷기/뛰기는 멈추지 않고 목만 늘어남")]
        [SerializeField] private bool freezeOnlyWhenDining = true;
        [SerializeField] private string dineStateName = "Countess_Dine";
        [Tooltip("걷기/뛰기/엎드리기 자세일 때 의자(BigChair)를 자동으로 숨김")]
        [SerializeField] private bool hideChairWhenMovingOrProne = true;

        [Header("추적 대상")]
        [SerializeField] private Transform target;
        [SerializeField] private float targetHeightOffset = 1.55f;

        [Header("1단계: 먹기 멈춤 & 고개 180도 응시")]
        [Tooltip("이 거리 안에 플레이어가 들어오면 먹기를 멈추고 고개를 들어 플레이어를 응시")]
        [SerializeField] private float lookRange = 10.0f;
        [Tooltip("먹기를 멈추고 고개를 들 때 목을 세우는 각도 (도)")]
        [SerializeField] private float headLiftDegrees = 28.0f;
        [Tooltip("고개가 좌우로 돌아갈 수 있는 최대 각도 (180 = 완전히 뒤까지 돌아감)")]
        [SerializeField, Range(0f, 180f)] private float maxHeadTurnAngle = 180.0f;
        [Tooltip("먹던 애니메이션이 멈추고 재개되는 속도")]
        [SerializeField] private float freezeBlendSpeed = 5.0f;

        [Header("2단계: 목 늘어남 추적")]
        [Tooltip("이 거리 안으로 더 다가오면 목이 늘어나며 따라감 (0이면 응시만)")]
        [SerializeField] private float stretchRange = 5.0f;
        [SerializeField] private bool autoTriggerStretch = true;
        [SerializeField] private string stretchTriggerName = "Stretch";
        [SerializeField] private float maxStretchDistance = 5.0f;
        [SerializeField] private float stopDistanceFromTarget = 0.45f;
        [Tooltip("목이 늘어나는 속도 (m/s)")]
        [SerializeField] private float stretchSpeed = 3.5f;
        [Tooltip("목이 다시 줄어드는 속도 (m/s)")]
        [SerializeField] private float retractSpeed = 2.5f;
        [Tooltip("고개/목이 플레이어를 향해 회전하는 속도")]
        [SerializeField] private float rotationSpeed = 4.5f;
        [SerializeField] private float snakeSwayAmplitude = 0.06f;
        [SerializeField] private float snakeSwaySpeed = 2.6f;

        [Header("본 참조 (비워두면 자동 탐색)")]
        [SerializeField] private Animator animator;
        [SerializeField] private Transform[] neckBones;
        [SerializeField] private Transform headBone;

        private Vector3[] neckAxisLocal;
        private Transform neckSocket;
        private Vector3[] curvePoints;
        private Quaternion[] curveRotations;
        private Vector3 headForwardLocal = Vector3.forward;
        private Vector3 headUpLocal = Vector3.up;
        private float currentLookWeight;
        private float currentStretchWeight;
        private float currentExtraStretch;
        private float currentAnimSpeed = 1f;
        private bool wasInStretchRange;
        private float searchTimer;
        private float testOrbitAngle;
        private Vector3 lastTestTargetPos;
        private Transform chairTransform;
        private TestPosture lastAppliedPosture = TestPosture.Current;

        private void Awake()
        {
            if (animator == null) animator = GetComponent<Animator>();
            chairTransform = transform.Find("BigChair");
            AutoBindBones();
            CacheBoneAxes();
        }

        // Countess_Rig의 Neck0~Neck4, Head 본 자동 연결
        public void AutoBindBones()
        {
            if (neckBones == null || neckBones.Length == 0)
            {
                string[] names = { "Neck0", "Neck1", "Neck2", "Neck3", "Neck4" };
                var list = new System.Collections.Generic.List<Transform>();
                foreach (var n in names)
                {
                    var found = FindChildByName(transform, n);
                    if (found != null) list.Add(found);
                }
                neckBones = list.ToArray();
            }

            if (headBone == null)
                headBone = FindChildByName(transform, "Head");
            neckSocket = headBone != null ? headBone.Find("NeckSocket") : null;
        }

        private void CacheBoneAxes()
        {
            if (neckBones == null || neckBones.Length == 0) return;

            neckAxisLocal = new Vector3[neckBones.Length];
            curvePoints = new Vector3[neckBones.Length + 1];
            curveRotations = new Quaternion[neckBones.Length + 1];
            for (int i = 0; i < neckBones.Length; i++)
            {
                if (neckBones[i] == null) continue;
                Transform next = (i + 1 < neckBones.Length) ? neckBones[i + 1] : headBone;
                if (next != null && next.localPosition.sqrMagnitude > 1e-6f)
                    neckAxisLocal[i] = next.localPosition.normalized;
                else
                    neckAxisLocal[i] = Vector3.up;
            }

            if (headBone != null)
            {
                Vector3 fwdLocal = headBone.InverseTransformDirection(transform.forward);
                Vector3 upLocal = headBone.InverseTransformDirection(transform.up);
                headForwardLocal = fwdLocal.sqrMagnitude > 1e-6f ? fwdLocal.normalized : Vector3.forward;
                headUpLocal = upLocal.sqrMagnitude > 1e-6f ? upLocal.normalized : Vector3.up;
            }
        }

        private void LateUpdate()
        {
            if (neckBones == null || neckBones.Length == 0 || headBone == null) return;

            ApplyTestPostureIfNeeded();
            UpdateTarget();

            bool isDiningState = animator != null && animator.GetCurrentAnimatorStateInfo(0).IsName(dineStateName);
            bool isStretchState = animator != null && animator.GetCurrentAnimatorStateInfo(0).IsName("Countess_Stretch");

            if (hideChairWhenMovingOrProne && chairTransform != null && animator != null)
            {
                bool showChair = isDiningState || isStretchState;
                if (chairTransform.gameObject.activeSelf != showChair)
                    chairTransform.gameObject.SetActive(showChair);
            }

            bool inLookRange = false;
            bool inStretchRange = false;
            Vector3 targetWorldPos = Vector3.zero;

            if (testOrbitTarget)
            {
                testOrbitAngle = (testOrbitAngle + testOrbitSpeed * Time.deltaTime) % 360f;
                float rad = testOrbitAngle * Mathf.Deg2Rad;
                Vector3 localOff = new Vector3(Mathf.Sin(rad) * testOrbitRadius, testOrbitHeight, Mathf.Cos(rad) * testOrbitRadius);
                targetWorldPos = transform.TransformPoint(localOff);
                lastTestTargetPos = targetWorldPos;

                float dist = Vector3.Distance(neckBones[0].position, targetWorldPos);
                inLookRange = (testMode == TestMode.ForceLook || testMode == TestMode.ForceStretch) || (testMode == TestMode.Auto && dist <= lookRange);
                inStretchRange = (testMode == TestMode.ForceStretch) || (testMode == TestMode.Auto && stretchRange > 0.01f && dist <= stretchRange);
            }
            else if (target != null)
            {
                targetWorldPos = GetTargetLookPoint(target);
                lastTestTargetPos = targetWorldPos;
                float dist = Vector3.Distance(neckBones[0].position, targetWorldPos);
                inLookRange = dist <= lookRange;
                inStretchRange = stretchRange > 0.01f && dist <= stretchRange;
            }

            if (testMode == TestMode.ForceEat)
            {
                inLookRange = false;
                inStretchRange = false;
            }
            else if (testMode == TestMode.ForceLook)
            {
                inLookRange = true;
                inStretchRange = false;
                if (!testOrbitTarget && target == null)
                    targetWorldPos = transform.TransformPoint(new Vector3(0f, testOrbitHeight, 3.0f));
            }
            else if (testMode == TestMode.ForceStretch)
            {
                inLookRange = true;
                inStretchRange = true;
                if (!testOrbitTarget && target == null)
                    targetWorldPos = transform.TransformPoint(new Vector3(0f, testOrbitHeight, 3.0f));
            }

            // 앉아서 식사 중일 때만 Stretch 트리거 발동 (엎드림/걷기/뛰기 중에는 자세를 유지한 채 절차적으로 목만 늘림!)
            if (inStretchRange && !wasInStretchRange && isDiningState && autoTriggerStretch && animator != null && !string.IsNullOrEmpty(stretchTriggerName))
                animator.SetTrigger(stretchTriggerName);
            wasInStretchRange = inStretchRange;

            // 1단계: 식사 중일 때만 애니메이션 정지 (엎드림/걷기/뛰기는 멈추지 않고 목만 늘어남)
            if (animator != null)
            {
                bool shouldFreeze = inLookRange && (!freezeOnlyWhenDining || isDiningState);
                float wantAnimSpeed = shouldFreeze ? 0f : 1f;
                currentAnimSpeed = Mathf.MoveTowards(currentAnimSpeed, wantAnimSpeed, Time.deltaTime * freezeBlendSpeed);
                animator.speed = currentAnimSpeed;
            }

            float lookRate = inLookRange ? rotationSpeed : retractSpeed;
            currentLookWeight = Mathf.MoveTowards(currentLookWeight, inLookRange ? 1f : 0f, Time.deltaTime * lookRate);

            float stretchRate = inStretchRange ? rotationSpeed : retractSpeed;
            currentStretchWeight = Mathf.MoveTowards(currentStretchWeight, inStretchRange ? 1f : 0f, Time.deltaTime * stretchRate);

            if (currentLookWeight <= 0.001f && currentStretchWeight <= 0.001f)
            {
                currentExtraStretch = 0f;
                AlignNeckSocket();
                return;
            }

            ApplyHeadLookAndNeckStretch(targetWorldPos, inStretchRange);
            AlignNeckSocket();
        }

        // 머리 회전과 목 끝 단면을 분리해 고개를 젖혀도 목 두께를 유지한다.
        private void AlignNeckSocket()
        {
            if (neckSocket == null) return;
            int last = neckBones.Length - 1;
            Transform tip = neckBones[last];
            if (tip == null) return;
            Vector3 tangent = headBone.position - tip.position;
            if (tangent.sqrMagnitude < 1e-8f) return;
            Vector3 axis = tip.TransformDirection(neckAxisLocal[last]);
            neckSocket.rotation = Quaternion.FromToRotation(axis, tangent) * tip.rotation;
        }

        // 고개 들기 + 최대 180도 플레이어 응시 + 근접 시 목 신장
        private void ApplyHeadLookAndNeckStretch(Vector3 targetPos, bool extending)
        {
            Vector3 basePos = neckBones[0].position;
            Vector3 toTarget = targetPos - basePos;
            float dist = toTarget.magnitude;
            if (dist < 0.05f) return;

            int count = neckBones.Length;
            if (curvePoints == null || curvePoints.Length != count + 1) CacheBoneAxes();
            for (int i = 0; i < count; i++)
                if (neckBones[i] == null) return;

            // 1. 숙이고 먹던 목을 들어올림 (headLiftDegrees를 5마디에 분산)
            if (currentLookWeight > 0.001f && headLiftDegrees > 0.01f)
            {
                float perBoneLift = -(headLiftDegrees * currentLookWeight) / count;
                Quaternion liftRot = Quaternion.AngleAxis(perBoneLift, transform.right);
                for (int i = 0; i < count; i++)
                    if (neckBones[i] != null) neckBones[i].rotation = liftRot * neckBones[i].rotation;
            }

            // 2. 2단계(근접): 목 길이 신장 + 뱀처럼 굽히며 타깃 향해 뻗기
            float baseNeckLen = Vector3.Distance(basePos, headBone.position);
            float desiredTotalLen = extending
                ? Mathf.Clamp(dist - stopDistanceFromTarget, baseNeckLen, maxStretchDistance)
                : baseNeckLen;
            float desiredExtra = Mathf.Max(0f, desiredTotalLen - baseNeckLen);
            float rate = (desiredExtra >= currentExtraStretch) ? stretchSpeed : retractSpeed;
            currentExtraStretch = Mathf.MoveTowards(currentExtraStretch, desiredExtra, Time.deltaTime * rate);

            if (currentStretchWeight > 0.001f)
            {
                // 애니메이션의 월드 포즈를 먼저 읽어 부모 회전이 다음 마디에 중복 적용되지 않게 한다.
                float length = baseNeckLen + currentExtraStretch;
                Vector3 axis = toTarget / dist;
                Vector3 rise = Vector3.ProjectOnPlane(transform.up, axis);
                Vector3 side = Vector3.Cross(transform.up, axis);
                float arch = Mathf.Min(length * 0.24f, 0.85f);
                float sway = Mathf.Min(length * 0.09f, snakeSwayAmplitude);
                float time = Time.time * snakeSwaySpeed;
                float blend = Mathf.SmoothStep(0f, 1f, currentStretchWeight);
                for (int i = 0; i <= count; i++)
                {
                    Transform joint = i == count ? headBone : neckBones[i];
                    float t = (float)i / count;
                    float envelope = 4f * t * (1f - t);
                    // 목 아래는 솟고 턱 쪽은 살짝 내려갔다가 머리 밑으로 이어진다.
                    float profile = 1f - 1.7f * Mathf.SmoothStep(0f, 1f, t);
                    Vector3 bend = rise * (arch * profile) + side * (sway * Mathf.Sin(time - t * Mathf.PI * 2f));
                    Vector3 point = basePos + axis * (length * t) + bend * envelope;
                    // 턱 밑은 거의 수직으로 내려오고 그 다음 마디에서 몸 쪽으로 돌아간다.
                    if (count >= 4 && (i == count - 1 || i == count - 2))
                    {
                        Vector3 end = basePos + axis * length;
                        Vector3 forward = Vector3.ProjectOnPlane(axis, transform.up).normalized;
                        float depth = Mathf.Min(length * 0.16f, 0.48f);
                        float clearance = Mathf.Max(0f, Vector3.Dot(end - transform.position, transform.up));
                        depth = Mathf.Min(depth, clearance * 0.50f);
                        Vector3 underJaw = end - transform.up * depth - forward * (0.14f * depth);
                        Vector3 turn = end - transform.up * (1.38f * depth)
                            - forward * Mathf.Min(length * 0.235f, depth * 1.8f);
                        float hook = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.04f, 0.24f, depth))
                            * Mathf.SmoothStep(0f, 1f, rise.magnitude * 2f);
                        point = Vector3.Lerp(point, i == count - 1 ? underJaw : turn, hook);
                    }
                    curvePoints[i] = Vector3.Lerp(joint.position, point, blend);
                    curveRotations[i] = joint.rotation;
                }

                // 단면의 중심은 곡선에 고정하고 회전은 인접한 두 마디의 평균 방향을 따른다.
                for (int i = 0; i < count; i++)
                {
                    Vector3 tangent = curvePoints[i + 1] - curvePoints[Mathf.Max(0, i - 1)];
                    Quaternion rotation = curveRotations[i];
                    if (tangent.sqrMagnitude > 1e-8f)
                    {
                        Quaternion align = Quaternion.FromToRotation(rotation * neckAxisLocal[i], tangent);
                        rotation = Quaternion.Slerp(Quaternion.identity, align, blend) * rotation;
                    }
                    neckBones[i].SetPositionAndRotation(curvePoints[i], rotation);
                }
                headBone.SetPositionAndRotation(curvePoints[count], curveRotations[count]);
            }

            // 3. 1단계+2단계 공통: 고개(Head)가 최대 180도까지 돌아가며 플레이어 얼굴을 정확히 응시!
            Vector3 headToTarget = (targetPos - headBone.position).normalized;
            if (headToTarget.sqrMagnitude > 1e-6f)
            {
                // 캐릭터 정면 기준 좌우 회전 각도를 maxHeadTurnAngle(기본 180도) 이내로 클램핑
                Vector3 localDir = transform.InverseTransformDirection(headToTarget);
                float yaw = Mathf.Atan2(localDir.x, localDir.z) * Mathf.Rad2Deg;
                float clampedYaw = Mathf.Clamp(yaw, -maxHeadTurnAngle, maxHeadTurnAngle);
                float horizLen = Mathf.Sqrt(localDir.x * localDir.x + localDir.z * localDir.z);
                float pitch = Mathf.Atan2(localDir.y, Mathf.Max(0.001f, horizLen)) * Mathf.Rad2Deg;
                pitch = Mathf.Clamp(pitch, -65f, 65f);
                // 길게 뻗었을 때는 좌우 추적을 유지하면서 아래를 내려다본다.
                float nod = Mathf.SmoothStep(0f, 1f, currentStretchWeight);
                pitch = Mathf.Lerp(pitch, Mathf.Min(pitch, -26f), nod);

                Vector3 clampedLocalDir = Quaternion.Euler(-pitch, clampedYaw, 0f) * Vector3.forward;
                Vector3 clampedWorldDir = transform.TransformDirection(clampedLocalDir).normalized;

                // 머리 정면(headForwardLocal)과 위쪽(headUpLocal)을 모두 맞춰 180도 돌아갈 때도 고개가 뒤집히지 않게 보정
                Quaternion curBasis = Quaternion.LookRotation(
                    headBone.TransformDirection(headForwardLocal),
                    headBone.TransformDirection(headUpLocal));
                Quaternion wantBasis = Quaternion.LookRotation(clampedWorldDir, transform.up);
                Quaternion headDelta = wantBasis * Quaternion.Inverse(curBasis);

                // 목 윗마디(Neck3, Neck4)도 일부 함께 돌아가게 해서 180도 회전이 더 자연스럽고 기괴하게 연결
                if (count >= 2)
                {
                    Quaternion neckShare = Quaternion.Slerp(Quaternion.identity, headDelta,
                        0.25f * currentLookWeight * (1f - currentStretchWeight));
                    neckBones[count - 2].rotation = neckShare * neckBones[count - 2].rotation;
                    neckBones[count - 1].rotation = neckShare * neckBones[count - 1].rotation;

                    // 남은 각도를 Head에 적용
                    curBasis = Quaternion.LookRotation(
                        headBone.TransformDirection(headForwardLocal),
                        headBone.TransformDirection(headUpLocal));
                    headDelta = wantBasis * Quaternion.Inverse(curBasis);
                }

                headBone.rotation = Quaternion.Slerp(Quaternion.identity, headDelta, currentLookWeight) * headBone.rotation;
            }
        }

        private void ApplyTestPostureIfNeeded()
        {
            if (animator == null || testPosture == TestPosture.Current || testPosture == lastAppliedPosture) return;
            lastAppliedPosture = testPosture;
            animator.SetBool("IsProne", testPosture == TestPosture.Prone);
            animator.SetBool("IsWalking", testPosture == TestPosture.Walk);
            animator.SetBool("IsRunning", testPosture == TestPosture.Run);
        }

        private void UpdateTarget()
        {
            if (target != null && target.gameObject.activeInHierarchy) return;

            searchTimer -= Time.deltaTime;
            if (searchTimer > 0f) return;
            searchTimer = 0.5f;

            var players = FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None);
            Transform best = null;
            float bestSqr = float.MaxValue;
            Vector3 myPos = transform.position;

            foreach (var p in players)
            {
                if (p == null || !p.gameObject.activeInHierarchy) continue;
                float sqr = (p.transform.position - myPos).sqrMagnitude;
                if (sqr < bestSqr) { bestSqr = sqr; best = p.transform; }
            }

            if (best == null)
            {
                var tagged = GameObject.FindGameObjectWithTag("Player");
                if (tagged != null) best = tagged.transform;
            }

            if (best == null && Camera.main != null)
                best = Camera.main.transform;

            target = best;
        }

        private Vector3 GetTargetLookPoint(Transform t)
        {
            if (t.GetComponent<Camera>() != null)
                return t.position;
            return t.position + Vector3.up * targetHeightOffset;
        }

        private static Transform FindChildByName(Transform root, string name)
        {
            foreach (var tr in root.GetComponentsInChildren<Transform>(true))
                if (tr.name == name) return tr;
            return null;
        }

        private void OnDrawGizmosSelected()
        {
            if (testOrbitTarget && Application.isPlaying)
            {
                Gizmos.color = Color.yellow;
                Gizmos.DrawSphere(lastTestTargetPos, 0.15f);
                if (headBone != null)
                {
                    Gizmos.color = Color.red;
                    Gizmos.DrawLine(headBone.position, lastTestTargetPos);
                }
            }
        }
    }
}
