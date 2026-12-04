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

            // Photon Voice 연결
            FusionVoiceClient voiceClient = runner.GetComponent<FusionVoiceClient>();

            if (voiceClient == null)
                voiceClient = runner.gameObject.AddComponent<FusionVoiceClient>();

            voiceClient.UseFusionAppSettings = true;
            voiceClient.AutoConnectAndJoin = true;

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