using System.Collections;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;

public class CSW_SceneTransitionManager : MonoBehaviour
{
    [Header("Return to Title")]
    [SerializeField] private string titleSceneName = "Title";
    [Tooltip("비워두면 실행 중인 NetworkRunner를 자동으로 찾습니다.")]
    [SerializeField] private NetworkRunner runnerOverride;

    [Header("Diagnostics")]
    [Tooltip("체크 시 Fusion 종료까지만 시험하고 타이틀 씬을 불러오지 않습니다.")]
    [SerializeField] private bool shutdownOnlyForTest = true;

    private bool isReturning;
    public bool IsReturning => isReturning;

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
