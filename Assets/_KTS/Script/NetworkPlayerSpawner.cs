using System;
using System.Collections.Generic;
using Fusion;
using Fusion.Sockets;
using UnityEngine;

namespace KTS
{
    public class NetworkPlayerSpawner : MonoBehaviour, INetworkRunnerCallbacks
    {
        [Header("Spawn Settings")]
        [SerializeField] private NetworkPrefabRef playerPrefab;
        [SerializeField] private Transform spawnPoint;

        private readonly Dictionary<PlayerRef, NetworkObject> spawnedPlayers = new();
        private readonly Dictionary<PlayerRef, int> occupiedSlots = new();

        public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
        {
            if (!runner.IsServer) return;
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

            if (handler != null) input.Set(handler.CollectInput());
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
        public void OnUserSimulationMessage(NetworkRunner runner, SimulationMessagePtr message) { }
        public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList) { }
        public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
        public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }
        public void OnSceneLoadDone(NetworkRunner runner)
        {
            if (!runner.IsServer) return;
            foreach (var point in FindObjectsByType<ItemSpawnPoint>(FindObjectsSortMode.None))
                point.Roll(runner);
        }
        public void OnSceneLoadStart(NetworkRunner runner) { }
        public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data) { }
        public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
    }
}

