using Fusion;
using UnityEngine;

namespace KTS
{
    public enum PlayerButton
    {
        Jump,
        Sprint,
        Interact,
        Crouch,
        DispatchTruck,
        Rhythm,
        ItemAction,
        PushHeld,
        VoiceNoise
    }

    public struct GameplayInput : INetworkInput
    {
        public Vector2 MoveDirection;
        public Vector2 LookRotation;
        public NetworkButtons Buttons;
        public NetworkId ThrowReleaseItem;
    }
}