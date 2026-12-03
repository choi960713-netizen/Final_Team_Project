using UnityEngine;
using UnityEngine.InputSystem;
using Photon.Voice.Fusion;
using Photon.Voice.Unity;

namespace KTS
{
    public class VoiceTest : MonoBehaviour
    {
        private void Update()
        {
            if (Keyboard.current == null) return;

            if (Keyboard.current.f8Key.wasPressedThisFrame)
                CheckVoice();
        }

        private void CheckVoice()
        {
            PlayerStatus player = PlayerStatus.Local;

            if (player == null || player.Object == null || !player.Object.IsValid)
            {
                print("로컬 플레이어 없음");
                return;
            }

            // 음성 서버 확인
            FusionVoiceClient client = player.Runner.GetComponent<FusionVoiceClient>();

            if (client == null)
            {
                print("FusionVoiceClient 없음");
                return;
            }
            print($"현재 게임 모드 : {player.Runner.GameMode}");
            print($"게임 세션 유효 : {player.Runner.SessionInfo.IsValid}");
            print($"Voice 서버 상태 : {client.ClientState}");
            print($"수신 프레임 : {client.FramesReceivedPerSecond}");

            // 플레이어 음성 컴포넌트 확인
            VoiceNetworkObject voice = player.GetComponent<VoiceNetworkObject>();

            if (voice == null)
            {
                print("VoiceNetworkObject 없음");
                return;
            }

            Recorder recorder = voice.RecorderInUse;

            if (recorder == null)
            {
                print("Recorder 연결 실패");
                return;
            }

            // 마이크 상태
            print($"녹음 활성화 : {recorder.RecordingEnabled}");
            print($"송신 활성화 : {recorder.TransmitEnabled}");
            print($"송신 중 : {recorder.IsCurrentlyTransmitting}");
            print($"에코 모드 : {recorder.DebugEchoMode}");
            print($"음성 감지 : {recorder.VoiceDetection}");
            print($"마이크 장치 : {recorder.MicrophoneDevice}");

            // 실제 마이크 입력 크기
            if (recorder.LevelMeter != null)
                print($"마이크 입력 크기 : {recorder.LevelMeter.CurrentPeakAmp:F5}");
            else
                print("마이크 입력 측정 불가");

            // 스피커 상태
            print($"Speaker 연결 : {voice.SpeakerInUse != null}");
            print($"음성 재생 중 : {voice.IsSpeaking}");

            // 전체 음량 확인
            print($"전체 음량 : {AudioListener.volume}");
            print($"오디오 일시정지 : {AudioListener.pause}");

            // 연결된 마이크 목록
            foreach (string device in Microphone.devices)
                print($"사용 가능 마이크 : {device}");
        }
    }
}