using System;
using System.Collections.Generic;
using Fusion;
using Fusion.Sockets;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KTS
{
    public class NetworkPlayerSpawner : MonoBehaviour, INetworkRunnerCallbacks
    {
        [Header("Spawn Settings")]
        [SerializeField] private NetworkPrefabRef playerPrefab;
        [SerializeField] private Transform spawnPoint;

        private readonly Dictionary<PlayerRef, NetworkObject> spawnedPlayers = new();
        private readonly Dictionary<PlayerRef, int> occupiedSlots = new();

        private bool restarting;
        private float unanimousSince = -1f;

        internal void UseSpawnPoint(NetworkPlayerSpawner sceneSpawner)
        {
            spawnPoint = sceneSpawner.spawnPoint;
        }

        internal void CheckRestart(NetworkRunner runner)
        {
            if (restarting || !runner.IsSceneAuthority || runner.IsSceneManagerBusy) return;
            if (!PlayerStatus.Local || !PlayerStatus.Local.IsEliminated ||
                !PlayerStatus.AllDead(runner, out int votes, out int total) || votes != total)
            {
                unanimousSince = -1f;
                return;
            }

            // Let everyone see the final count and recheck membership before reloading.
            if (unanimousSince < 0f) unanimousSince = Time.unscaledTime;
            if (Time.unscaledTime - unanimousSince < 0.6f) return;
            int buildIndex = SceneManager.GetActiveScene().buildIndex;
            if (buildIndex < 0) return;
            restarting = true;
            unanimousSince = -1f;
            foreach (var obj in spawnedPlayers.Values)
                if (obj && obj.IsValid) runner.Despawn(obj);
            spawnedPlayers.Clear();
            occupiedSlots.Clear();
            runner.LoadScene(SceneRef.FromIndex(buildIndex), LoadSceneMode.Single, LocalPhysicsMode.None, true);
        }

        public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
        {
            if (!runner.IsServer || restarting) return;
            SpawnPlayer(runner, player);
        }

        private void SpawnPlayer(NetworkRunner runner, PlayerRef player)
        {
            if (spawnedPlayers.ContainsKey(player)) return;

            int slot = 0;

            while (occupiedSlots.ContainsValue(slot)) slot++;

            Vector3 origin = spawnPoint != null ? spawnPoint.position : Vector3.zero;
            Vector3 offset = new Vector3((slot % 2) * 2f, 0.1f, (slot / 2) * 2f);

            bool disableVoice = (runner.GameMode == GameMode.Single || Microphone.devices == null || Microphone.devices.Length == 0);
            NetworkObject playerObject = runner.Spawn(playerPrefab, origin + offset, Quaternion.identity, player, (r, obj) =>
            {
                if (!disableVoice) return;
                foreach (var rec in obj.GetComponentsInChildren<Photon.Voice.Unity.Recorder>(true))
                {
                    rec.RecordingEnabled = false;
                    rec.TransmitEnabled = false;
                    rec.enabled = false;
                }
            });

            spawnedPlayers.Add(player, playerObject);
            occupiedSlots.Add(player, slot);

            runner.SetPlayerObject(player, playerObject);

            print($"Player Joined : {player}");
        }

        public void OnPlayerLeft(NetworkRunner runner, PlayerRef player)
        {
            if (!runner.IsServer) return;

            if (spawnedPlayers.TryGetValue(player, out NetworkObject playerObject))
            {
                // 운반 중인 물건 처리
                PlayerInteraction interaction = playerObject.GetComponent<PlayerInteraction>();

                if (interaction != null)
                    interaction.ReleaseOnDisconnect();

                runner.Despawn(playerObject);
                spawnedPlayers.Remove(player);
                occupiedSlots.Remove(player);
            }

            print($"Player Left : {player}");
        }

        public void OnInput(NetworkRunner runner, NetworkInput input)
        {
            PlayerInputHandler handler = GetComponent<PlayerInputHandler>();

            if (handler == null) return;
            var data = handler.CollectInput();
            // 음성 자체를 복제하지 않고 송신 중 임계값을 넘었는지만 입력으로 보낸다.
            var story = StoryQuestManager.For(runner);
            if (story && runner.TryGetPlayerObject(runner.LocalPlayer, out var local) && local &&
                local.TryGetComponent(out Photon.Voice.Fusion.VoiceNetworkObject voice) &&
                voice.RecorderInUse is Photon.Voice.Unity.Recorder recorder && recorder.IsCurrentlyTransmitting &&
                recorder.LevelMeter != null && recorder.LevelMeter.CurrentPeakAmp >= story.Noise.voiceThreshold)
                data.Buttons.Set(PlayerButton.VoiceNoise, true);
            input.Set(data);
        }

        public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason)
        {
            NetworkManager.DisconnectVoice(runner);
            spawnedPlayers.Clear();
            occupiedSlots.Clear();

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
        public void OnConnectedToServer(NetworkRunner runner) { }
        public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason) { }
        public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
        public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason) { }
        public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList) { }
        public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
        public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }
        public void OnSceneLoadDone(NetworkRunner runner)
        {
            if (!runner.IsServer) return;
            if (restarting)
            {
                restarting = false;
                foreach (var id in runner.ActivePlayers)
                    SpawnPlayer(runner, id);
            }
            ItemSpawnPoint.RollScene(runner);
        }
        public void OnSceneLoadStart(NetworkRunner runner)
        {
            GetComponent<PlayerInputHandler>().ResetForScene();
        }
        public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data) { }
        public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
    }
}
