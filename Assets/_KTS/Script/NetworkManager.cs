using System.Threading.Tasks;
using Fusion;
using VoiceState = Photon.Realtime.ClientState;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Photon.Voice.Fusion;

namespace KTS
{
    [RequireComponent(typeof(NetworkPlayerSpawner))]
    [RequireComponent(typeof(PlayerInputHandler))]
    public class NetworkManager : MonoBehaviour
    {
        [Header("Network Settings")]
        [SerializeField] private string roomName = "HauntedMovers_KTS_Test";
        [SerializeField] private int maxPlayers = 4;

        [Header("Photon Voice Settings")]
        [SerializeField] private string voiceAppId;

        private NetworkRunner runner;
        private bool isStarting;
        public static bool IsQuitting { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetQuitState() => IsQuitting = false;

        // Host가 방을 닫아도 Client는 연결만 정리하고 앱을 계속 실행한다.
        internal static void DisconnectVoice(NetworkRunner session)
        {
            if (session == null || !session.TryGetComponent(out FusionVoiceClient voice)) return;
            voice.AutoConnectAndJoin = false;
            if (voice.Client == null || voice.ClientState == VoiceState.PeerCreated ||
                voice.ClientState == VoiceState.Disconnected || voice.ClientState == VoiceState.Disconnecting) return;

            if (voice.Client.IsConnected) voice.Disconnect();
            else voice.Client.Disconnect();
        }

        private static async Task ShutdownSession(NetworkRunner session, bool destroyGameObject = true)
        {
            try
            {
                DisconnectVoice(session);
                // Voice와 Runner가 같은 오브젝트에 있으므로 파괴 전에 연결 종료 응답을 기다린다.
                if (session != null && session.TryGetComponent(out FusionVoiceClient voice))
                {
                    double deadline = Time.realtimeSinceStartupAsDouble + 3.0;
                    while (voice != null && voice.Client != null && voice.ClientState != VoiceState.Disconnected &&
                           voice.ClientState != VoiceState.PeerCreated)
                    {
                        if (Time.realtimeSinceStartupAsDouble >= deadline)
                        {
                            Debug.LogWarning("Voice 연결 종료 응답이 늦어 Fusion 종료를 진행합니다.");
                            break;
                        }
                        await Task.Yield();
                    }
                }
            }
            catch (System.Exception error)
            {
                Debug.LogException(error);
            }

            if (session != null && !session.IsShutdown)
            {
                Debug.Log($"[NetworkManager] Runner.Shutdown 시작 (destroyGameObject={destroyGameObject})");
                await session.Shutdown(destroyGameObject);
                Debug.Log("[NetworkManager] Runner.Shutdown 완료");
            }
        }

        // 씬 전환 전용: 기존 Voice 종료 절차를 재사용하되 앱은 종료하지 않는다.
        // Runner 게임오브젝트 제거는 Shutdown 완료 후 전환 매니저에서 처리한다.
        public static async Task ShutdownForSceneChange(NetworkRunner session)
        {
            if (IsQuitting)
                throw new System.InvalidOperationException("이미 네트워크 종료 절차가 진행 중입니다.");

            IsQuitting = true;
            try
            {
                Debug.Log("[NetworkManager] 씬 전환용 Voice / Fusion 종료 시작");
                await ShutdownSession(session, false);
                Debug.Log("[NetworkManager] 씬 전환용 네트워크 종료 완료");
            }
            finally
            {
                IsQuitting = false;
            }
        }

        // 씬이 내려가면서 옵션 UI가 파괴돼도 종료 절차는 계속된다.
        public static async void QuitGame()
        {
            if (IsQuitting) return;
            IsQuitting = true;
            try
            {
                var tasks = new System.Collections.Generic.List<Task>();
                foreach (NetworkRunner session in new System.Collections.Generic.List<NetworkRunner>(NetworkRunner.Instances))
                {
                    if (session != null && !session.IsShutdown)
                        tasks.Add(ShutdownSession(session));
                }
                await Task.WhenAll(tasks);
            }
            catch (System.Exception error)
            {
                Debug.LogException(error);
            }

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void Awake()
        {
            // 재시작 시 기존 세션은 유지하고 새 씬의 스폰 위치만 넘긴다.
            foreach (var active in NetworkRunner.Instances)
            {
                if (!active || !active.IsRunning || active.gameObject == gameObject ||
                    !active.TryGetComponent(out NetworkPlayerSpawner current)) continue;
                current.UseSpawnPoint(GetComponent<NetworkPlayerSpawner>());
                gameObject.SetActive(false);
                Destroy(gameObject);
                return;
            }
        }

        private void Update()
        {
            if (!IsQuitting && runner && runner.IsRunning && runner.IsServer)
                GetComponent<NetworkPlayerSpawner>().CheckRestart(runner);

            if (IsQuitting || GameOptionManager.IsOpen || Keyboard.current == null || isStarting || runner != null) return;

            if (Keyboard.current.f1Key.wasPressedThisFrame) StartGame(GameMode.Host);
            if (Keyboard.current.f2Key.wasPressedThisFrame) StartGame(GameMode.Client);
            if (Keyboard.current.f3Key.wasPressedThisFrame) StartGame(GameMode.Single);
        }

        // 기존 F1/F2/F3 테스트 입력을 유지한다.
        private async void StartGame(GameMode mode)
        {
            try
            {
                await StartGameAsync(mode);
            }
            catch (System.Exception error)
            {
                Debug.LogException(error);
            }
        }

        // 타이틀 전환 매니저가 새 씬을 로드한 뒤 호출한다.
        public Task<bool> StartSingleFromTitle() => StartGameAsync(GameMode.Single);

        private async Task<bool> StartGameAsync(GameMode mode)
        {
            if (IsQuitting || isStarting || runner != null) return false;
            isStarting = true;
            try
            {

                int sceneIndex = SceneManager.GetActiveScene().buildIndex;

                if (sceneIndex < 0)
                {
                    print("현재 씬을 Build Profiles에 추가해주세요.");
                    return false;
                }

                DontDestroyOnLoad(gameObject);
                runner = gameObject.AddComponent<NetworkRunner>();

                // Photon Voice 클라이언트 생성
                FusionVoiceClient voiceClient = runner.GetComponent<FusionVoiceClient>();

                if (voiceClient == null)
                    voiceClient = runner.gameObject.AddComponent<FusionVoiceClient>();

                // Voice App ID 확인
                string appId = voiceAppId?.Trim();

                if (System.Guid.TryParse(appId, out _))
                {
                    // Voice Settings 초기화
                    if (voiceClient.Settings == null)
                        voiceClient.Settings = new();

                    voiceClient.Settings.AppIdVoice = appId;
                    voiceClient.Settings.UseNameServer = true;
                    voiceClient.UseFusionAppSettings = false;

                    print("Voice App ID 직접 설정 완료");
                }
                else
                {
                    // 직접 입력한 ID가 없으면 Fusion Hub 설정 사용
                    voiceClient.UseFusionAppSettings = true;

                    print("Fusion Hub의 Voice App ID 사용");
                }

                voiceClient.UseFusionAuthValues = true;
                voiceClient.AutoConnectAndJoin = (mode != GameMode.Single);

                runner.ProvideInput = true;

                NetworkSceneManagerDefault sceneManager = GetComponent<NetworkSceneManagerDefault>();

                if (sceneManager == null)
                    sceneManager = gameObject.AddComponent<NetworkSceneManagerDefault>();

                NetworkSceneInfo sceneInfo = new NetworkSceneInfo();
                sceneInfo.AddSceneRef(SceneRef.FromIndex(sceneIndex), LoadSceneMode.Additive);

                StartGameResult result = await runner.StartGame(new StartGameArgs
                {
                    GameMode = mode,
                    ConnectionToken = mode == GameMode.Client ? ExperienceStore.LocalToken() : null,
                    SessionName = roomName,
                    PlayerCount = maxPlayers,
                    Scene = sceneInfo,
                    SceneManager = sceneManager
                });

                if (IsQuitting) return false;
                if (result.Ok)
                {
                    print($"Network Start Success : {mode}");

                    // Single 모드에서는 Voice 서버 접속하지 않음
                    if (mode != GameMode.Single && voiceClient != null)
                    {
                        print($"Voice 접속 전 상태 : {voiceClient.ClientState}");
                        print($"Voice App ID 설정 여부 : {!string.IsNullOrEmpty(voiceClient.Settings?.AppIdVoice)}");

                        // 자동 접속이 시작되지 않았다면 직접 접속
                        if (voiceClient.ClientState.ToString() == "PeerCreated")
                        {
                            bool connected = voiceClient.ConnectAndJoinRoom();

                            print($"Voice 서버 접속 요청 결과 : {connected}");
                        }
                    }
                }
                else
                {
                    print($"Network Start Failed : {result.ShutdownReason}");
                }

                return result.Ok;
            }
            finally
            {
                isStarting = false;
            }
        }

        private void OnGUI()
        {
            if (runner != null || isStarting) return;

            GUI.Box(new Rect(10, 10, 240, 110), "Haunted Movers Test");

            GUI.Label(new Rect(25, 35, 210, 25), "F1 : Start Host");
            GUI.Label(new Rect(25, 60, 210, 25), "F2 : Join Client");
            GUI.Label(new Rect(25, 85, 210, 25), "F3 : Single Player");
        }
    }
}