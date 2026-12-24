using System.Collections;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class CSW_SceneTransitionManager : MonoBehaviour
{
    [Header("Return to Title")]
    [SerializeField] private string titleSceneName = "Title";
    [Tooltip("비워두면 실행 중인 NetworkRunner를 자동으로 찾습니다.")]
    [SerializeField] private NetworkRunner runnerOverride;

    [Header("Start Single Player")]
    [Tooltip("Build Profiles에 등록된 메인 게임 씬의 정확한 이름")]
    [SerializeField] private string mainSceneName = "";
    [Min(0f)]
    [SerializeField] private float enterFadeTime = 0.8f;
    [Min(0f)]
    [SerializeField] private float revealFadeTime = 0.8f;

    [Header("Diagnostics")]
    [Tooltip("체크 시 Fusion 종료까지만 시험하고 타이틀 씬을 불러오지 않습니다.")]
    [SerializeField] private bool shutdownOnlyForTest = true;
    [Tooltip("체크 시 메인 씬 이동과 페이드만 실행합니다. Fusion은 F3으로 수동 시작합니다.")]
    [SerializeField] private bool sceneLoadOnlyForTest = true;

    private bool isReturning;
    public bool IsReturning => isReturning;

    private static CSW_SceneTransitionManager enteringManager;
    public static bool IsEnteringGame => enteringManager != null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetEnteringState() => enteringManager = null;

    // TitlePenController의 싱글 메뉴 이벤트에 연결
    public void StartSinglePlayer()
    {
        if (isReturning || IsEnteringGame) return;

        if (transform.parent != null)
        {
            Debug.LogError("[SceneTransition] 전환 매니저를 별도의 루트에 배치하세요.");
            return;
        }

        string destination = mainSceneName;
        if (string.IsNullOrWhiteSpace(destination) ||
            !Application.CanStreamedLevelBeLoaded(destination))
        {
            Debug.LogError($"[SceneTransition] Build Profiles의 메인 씬 이름을 확인하세요: {destination}");
            return;
        }

        if (!TryResolveRunner(out NetworkRunner existingRunner)) return;
        if (existingRunner != null)
        {
            Debug.LogError("[SceneTransition] 타이틀에서 이미 실행 중인 Runner가 있습니다.");
            return;
        }

        enteringManager = this;
        isReturning = true;
        DontDestroyOnLoad(gameObject);
        Debug.Log($"[SceneTransition] 진입 1. 싱글 시작 요청: {destination}, SceneLoadOnlyForTest={sceneLoadOnlyForTest}");
        StartCoroutine(EnterSingleRoutine(destination, sceneLoadOnlyForTest));
    }

    private IEnumerator EnterSingleRoutine(string destination, bool testOnly)
    {
        // 메뉴 이벤트가 종료된 후 전환 실행
        CanvasGroup overlay = CreateFadeOverlay();
        Debug.Log("[SceneTransition] 진입 2. 페이드 아웃 시작");
        yield return Fade(overlay, 0f, 1f, enterFadeTime);
        Debug.Log("[SceneTransition] 진입 3. 페이드 아웃 완료");

        Time.timeScale = 1f;
        Debug.Log($"[SceneTransition] 진입 4. 메인 씬 로드 시작: {destination}");

        AsyncOperation load = null;
        try
        {
            load = SceneManager.LoadSceneAsync(destination, LoadSceneMode.Single);
        }
        catch (System.Exception error)
        {
            Debug.LogException(error);
        }

        if (load == null)
        {
            yield return Fade(overlay, 1f, 0f, revealFadeTime);
            Destroy(overlay.gameObject);
            isReturning = false;
            enteringManager = null;
            yield break;
        }

        Debug.Log("[SceneTransition] 진입 5. LoadSceneAsync 호출 반환, 로드 완료 대기");
        yield return load;
        Debug.Log($"[SceneTransition] 진입 6. 메인 씬 로드 완료: {SceneManager.GetActiveScene().name}");
        yield return null;
        Debug.Log("[SceneTransition] 진입 7. 씬 로드 이후 다음 프레임 도달");

        if (testOnly)
        {
            Debug.Log("[SceneTransition] TEST: Fusion 자동 시작 생략");
            yield return Fade(overlay, 1f, 0f, revealFadeTime);
            Debug.Log("[SceneTransition] TEST 완료: 페이드 인 완료. F3으로 싱글 모드를 수동 시작하세요.");
            Destroy(gameObject);
            yield break;
        }

        // 새 씬에 배치된 팀원의 NetworkManager만 사용한다.
        Scene scene = SceneManager.GetActiveScene();
        KTS.NetworkManager manager = null;
        foreach (KTS.NetworkManager candidate in FindObjectsByType<KTS.NetworkManager>(FindObjectsSortMode.None))
        {
            if (candidate.gameObject.scene != scene || !candidate.isActiveAndEnabled) continue;
            if (manager != null)
            {
                Debug.LogError("[SceneTransition] 메인 씬에 활성 NetworkManager가 여러 개입니다.");
                manager = null;
                break;
            }
            manager = candidate;
        }

        if (manager == null)
        {
            Debug.LogError("[SceneTransition] 메인 씬에 활성 NetworkManager 하나가 필요합니다.");
        }
        else
        {
            Debug.Log("[SceneTransition] Fusion Single 자동 시작");
            Task<bool> start = manager.StartSingleFromTitle();
            // 시작 실패나 장시간 대기 시 검은 화면에 갇히지 않도록 한다.
            double deadline = Time.realtimeSinceStartupAsDouble + 30.0;
            while (!start.IsCompleted && Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;

            if (!start.IsCompleted)
                Debug.LogWarning("[SceneTransition] Fusion 시작 대기 시간 초과. 시작 작업은 계속 진행될 수 있습니다.");
            else if (start.IsFaulted)
                Debug.LogError($"[SceneTransition] Fusion 시작 예외: {start.Exception}");
            else if (start.IsCanceled || !start.Result)
                Debug.LogError("[SceneTransition] Fusion Single 시작 실패");
            else
                Debug.Log("[SceneTransition] Fusion Single 시작 완료");
        }

        yield return Fade(overlay, 1f, 0f, revealFadeTime);
        Debug.Log("[SceneTransition] 진입 완료: 페이드 인 완료");
        Destroy(gameObject);
    }

    private CanvasGroup CreateFadeOverlay()
    {
        GameObject root = new GameObject("SceneTransitionFade",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32767;

        CanvasGroup group = root.GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = true;
        group.interactable = false;

        GameObject dim = new GameObject("BlackPanel", typeof(RectTransform), typeof(Image));
        dim.transform.SetParent(root.transform, false);
        RectTransform rect = dim.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        dim.GetComponent<Image>().color = Color.black;
        return group;
    }

    private static IEnumerator Fade(CanvasGroup group, float from, float to, float duration)
    {
        group.alpha = from;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            group.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(elapsed / duration));
            yield return null;
        }
        group.alpha = to;
    }

    private void OnDestroy()
    {
        if (enteringManager == this)
            enteringManager = null;
    }

    // GameClearUI의 On Exit Fade Finished 이벤트에 연결
    public void ReturnToTitle()
    {
        if (isReturning) return;

        if (transform.parent != null)
        {
            Debug.LogError("[SceneTransition] 전환 매니저는 별도의 루트 오브젝트에 배치하세요.");
            return;
        }

        string destination = titleSceneName;
        bool testOnly = shutdownOnlyForTest;

        if (!testOnly && (string.IsNullOrWhiteSpace(destination) ||
            !Application.CanStreamedLevelBeLoaded(destination)))
        {
            Debug.LogError($"[SceneTransition] 빌드에 포함된 타이틀 씬 이름을 확인하세요: {destination}");
            return;
        }

        if (!TryResolveRunner(out NetworkRunner runner))
            return;

        if (runner != null && transform.IsChildOf(runner.transform))
        {
            Debug.LogError("[SceneTransition] 전환 매니저를 Runner와 별개의 루트에 배치하세요.");
            return;
        }

        isReturning = true;
        DontDestroyOnLoad(gameObject);

        Debug.Log("[SceneTransition] 1. 퇴장 요청 수신");
        StartCoroutine(ReturnRoutine(runner, destination, testOnly));
    }

    private IEnumerator ReturnRoutine(NetworkRunner runner, string destination, bool testOnly)
    {
        // 버튼/UnityEvent 호출 스택을 완전히 빠져나간 다음 프레임에 종료 실행
        yield return null;
        Time.timeScale = 1f;

        if (runner != null)
        {
            Debug.Log("[SceneTransition] 2. 기존 NetworkManager 종료 절차 호출");

            Task shutdown = KTS.NetworkManager.ShutdownForSceneChange(runner);
            while (!shutdown.IsCompleted)
                yield return null;

            if (shutdown.IsFaulted || shutdown.IsCanceled)
            {
                Debug.LogError($"[SceneTransition] 네트워크 종료 실패: {shutdown.Exception}");
                isReturning = false;
                yield break;
            }

            Debug.Log("[SceneTransition] 3. 네트워크 종료 Task 완료");

            // Shutdown(false) 이후, 종료된 Runner와 기존 매니저를 따로 제거한다.
            if (runner != null)
                Destroy(runner.gameObject);
            yield return null;

            Debug.Log("[SceneTransition] 4. 이전 Runner 제거 이후 프레임 도달");
        }
        else
        {
            Debug.Log("[SceneTransition] 실행 중인 Runner 없음");
        }

        if (testOnly)
        {
            Debug.Log("[SceneTransition] TEST 완료: 타이틀 씬은 로드하지 않았습니다.");
            isReturning = false;
            yield break;
        }

        Scene current = SceneManager.GetActiveScene();
        if (current.name == destination || current.path == destination)
        {
            Debug.Log("[SceneTransition] 이미 타이틀 씬입니다.");
            Destroy(gameObject);
            yield break;
        }

        Debug.Log($"[SceneTransition] 5. 타이틀 씬 로드 시작: {destination}");
        AsyncOperation load = null;
        try
        {
            load = SceneManager.LoadSceneAsync(destination, LoadSceneMode.Single);
        }
        catch (System.Exception error)
        {
            Debug.LogException(error);
        }

        if (load == null)
        {
            Debug.LogError("[SceneTransition] 타이틀 씬 로드 실패");
            isReturning = false;
            yield break;
        }

        yield return load;
        Debug.Log("[SceneTransition] 6. 타이틀 씬 로드 완료");
        Destroy(gameObject);
    }

    private bool TryResolveRunner(out NetworkRunner runner)
    {
        runner = runnerOverride;
        if (runner != null)
            return true;

        NetworkRunner[] runners = FindObjectsByType<NetworkRunner>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (NetworkRunner candidate in runners)
        {
            if (candidate == null || candidate.IsShutdown ||
                (!candidate.IsRunning && !candidate.IsStarting))
                continue;

            if (runner != null)
            {
                Debug.LogError("[SceneTransition] 실행 중인 Runner가 여러 개입니다. Runner Override를 연결하세요.");
                return false;
            }

            runner = candidate;
        }

        return true;
    }
}
