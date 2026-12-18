using System;
using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;

public class CSW_SceneTransitionManager : MonoBehaviour
{
    [Header("Return to Title")]
    [SerializeField] private string titleSceneName = "Title";
    [Tooltip("비워두면 실행 중인 NetworkRunner를 자동으로 찾습니다.")]
    [SerializeField] private NetworkRunner runnerOverride;

    private bool isReturning;
    public bool IsReturning => isReturning;

    // GameClearUI의 On Exit Fade Finished 이벤트에 연결
    public async void ReturnToTitle()
    {
        if (isReturning) return;

        string destination = titleSceneName;
        if (string.IsNullOrWhiteSpace(destination) ||
            !Application.CanStreamedLevelBeLoaded(destination))
        {
            Debug.LogError($"[SceneTransition] 빌드에 포함된 타이틀 씬 이름을 확인하세요: {destination}");
            return;
        }

        if (!TryResolveRunner(out NetworkRunner runner))
            return;

        isReturning = true;
        try
        {
            // 클리어 화면에서 일시정지된 경우 정상 시간으로 복원
            Time.timeScale = 1f;

            // 싱글플레이 및 멀티플레이 모두 기존 Fusion 세션 정리
            // Shutdown의 기본 동작은 종료된 Runner 오브젝트를 파괴합니다.
            if (runner != null && !runner.IsShutdown)
                await runner.Shutdown();

            // 기존 네트워크 콜백에서 이미 타이틀을 불러온 경우 중복 로딩 방지
            Scene current = SceneManager.GetActiveScene();
            if (current.name == destination || current.path == destination)
                return;

            // 종료 후 타이틀은 각 클라이언트에서 로컬 씬으로 불러옵니다.
            SceneManager.LoadSceneAsync(destination, LoadSceneMode.Single);
        }
        catch (Exception exception)
        {
            Debug.LogError($"[SceneTransition] 타이틀 복귀 실패: {exception}");
            if (this != null)
                isReturning = false;
        }
    }

    private bool TryResolveRunner(out NetworkRunner runner)
    {
        runner = runnerOverride;
        if (runner != null)
            return true;

        // 단일 클라이언트/단일 Runner 환경을 기본으로 지원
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

        // Runner가 없는 일반 Unity 씬도 타이틀로 복귀 가능
        return true;
    }
}
