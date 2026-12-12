using Fusion;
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

        private void Update()
        {
            if (Keyboard.current == null || isStarting || runner != null) return;

            if (Keyboard.current.f1Key.wasPressedThisFrame) StartGame(GameMode.Host);
            if (Keyboard.current.f2Key.wasPressedThisFrame) StartGame(GameMode.Client);
            if (Keyboard.current.f3Key.wasPressedThisFrame) StartGame(GameMode.Single);
        }

        private async void StartGame(GameMode mode)
        {
            isStarting = true;

            int sceneIndex = SceneManager.GetActiveScene().buildIndex;

            if (sceneIndex < 0)
            {
                print("현재 씬을 Build Profiles에 추가해주세요.");
                isStarting = false;
                return;
            }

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
                SessionName = roomName,
                PlayerCount = maxPlayers,
                Scene = sceneInfo,
                SceneManager = sceneManager
            });

            isStarting = false;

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