using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.Audio;
using UnityEngine.InputSystem;
using TMPro;
using Photon.Voice;
using Photon.Voice.Unity;
using Photon.Voice.Fusion;

namespace KTS
{
    public class GameOptionManager : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }
        public static float MouseSensitivity { get; private set; } = 0.15f;

        private const string Key = "HauntedMovers.";

        [Header("Option UI")]
        [SerializeField] private GameObject optionPanel;
        [SerializeField] private GameObject[] optionPages;

        [Header("Quit Confirmation")]
        [SerializeField] private CanvasGroup optionControls;
        [SerializeField] private GameObject quitPopup;
        [SerializeField] private Button quitButton;
        [SerializeField] private Button confirmQuitButton;
        [SerializeField] private Button cancelQuitButton;

        private bool Confirming => quitPopup != null && quitPopup.activeSelf;
        private bool hadLocalPlayer;

        [Header("Control")]
        [SerializeField] private Slider sensitivitySlider;
        [SerializeField] private TMP_Text sensitivityText;

        [Header("Sound")]
        [SerializeField] private AudioMixer audioMixer;
        [SerializeField] private Slider masterSlider;
        [SerializeField] private Slider bgmSlider;
        [SerializeField] private Slider sfxSlider;
        [SerializeField] private Slider voiceSlider;

        [Header("Display")]
        [SerializeField] private TMP_Dropdown screenModeDropdown;
        [SerializeField] private TMP_Dropdown resolutionDropdown;

        [Header("Voice")]
        [SerializeField] private Toggle microphoneToggle;
        [SerializeField] private TMP_Dropdown microphoneDropdown;
        [SerializeField] private Slider micSensitivitySlider;

        private readonly List<Vector2Int> resolutions = new();
        private string[] microphones;

        private readonly FullScreenMode[] screenModes =
        {
            FullScreenMode.ExclusiveFullScreen,
            FullScreenMode.FullScreenWindow,
            FullScreenMode.Windowed
        };

        private Recorder localRecorder;
        private CursorLockMode previousCursorLock;
        private bool previousCursorVisible;

        // 초기 설정
        private void Start()
        {
            IsOpen = false;

            quitPopup.SetActive(false);

            // 마이크 감도 슬라이더 범위 보장
            micSensitivitySlider.minValue = 0.001f;
            micSensitivitySlider.maxValue = 1f;
            micSensitivitySlider.wholeNumbers = false;

            InitializeDropdowns();
            LoadUI();
            ApplyRuntimeSettings();

            if (PlayerPrefs.HasKey(Key + "Width"))
                ApplyDisplay();

            sensitivitySlider.onValueChanged.AddListener(UpdateSensitivityText);

            optionPanel.SetActive(false);
        }

        // ESC 입력 및 로컬 마이크 연결
        private void Update()
        {
            if (NetworkManager.IsQuitting) return;
            if (IsOpen && hadLocalPlayer && PlayerStatus.Local == null)
            {
                // Host 접속 종료 시 남아 있는 옵션 및 확인창을 닫는다.
                HideOptions();
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return;
            }

            BindLocalRecorder();

            if (Keyboard.current == null || DocumentInventory.IsOpen) return;
            if (!Keyboard.current.escapeKey.wasPressedThisFrame) return;

            if (IsOpen)
            {
                if (Confirming) CancelQuit();
                else CloseOption();
                return;
            }

            if (DeliveryScoreboard.IsOpen || EmoteMenu.IsOpen || CharacterCabinet.IsOpen) return;

            PlayerStatus player = PlayerStatus.Local;

            if (player == null || player.Object == null || !player.Object.IsValid) return;

            OpenOption();
        }

        // Dropdown 목록 초기화
        private void InitializeDropdowns()
        {
            screenModeDropdown.ClearOptions();
            screenModeDropdown.AddOptions(new List<string>
            {
                "전체 화면",
                "테두리 없는 창",
                "창 모드"
            });

            resolutions.Clear();

            foreach (Resolution resolution in Screen.resolutions)
            {
                Vector2Int size = new Vector2Int(resolution.width, resolution.height);

                if (!resolutions.Contains(size))
                    resolutions.Add(size);
            }

            if (resolutions.Count == 0)
                resolutions.Add(new Vector2Int(Screen.width, Screen.height));

            List<string> resolutionOptions = new();

            foreach (Vector2Int size in resolutions)
                resolutionOptions.Add($"{size.x} x {size.y}");

            resolutionDropdown.ClearOptions();
            resolutionDropdown.AddOptions(resolutionOptions);

            RefreshMicrophones();
        }

        // 마이크 장치 목록 갱신
        private void RefreshMicrophones()
        {
            microphones = Microphone.devices;

            List<string> options = new() { "시스템 기본 장치" };
            options.AddRange(microphones);

            microphoneDropdown.ClearOptions();
            microphoneDropdown.AddOptions(options);
        }

        // 옵션창 열기
        public void OpenOption()
        {
            if (IsOpen || DocumentInventory.IsOpen || DeliveryScoreboard.IsOpen || EmoteMenu.IsOpen || CharacterCabinet.IsOpen) return;

            previousCursorLock = Cursor.lockState;
            previousCursorVisible = Cursor.visible;

            RefreshMicrophones();
            LoadUI();

            hadLocalPlayer = PlayerStatus.Local != null;
            IsOpen = true;
            optionPanel.SetActive(true);

            ShowPage(0);

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        // 옵션창 닫기
        public void CloseOption()
        {
            if (!IsOpen || Confirming || NetworkManager.IsQuitting) return;
            HideOptions();
        }

        public void OpenQuitPopup()
        {
            if (!IsOpen || Confirming || NetworkManager.IsQuitting) return;
            optionControls.interactable = false;
            optionControls.blocksRaycasts = false;
            quitPopup.SetActive(true);
            cancelQuitButton.Select();
        }

        public void CancelQuit()
        {
            if (!Confirming || NetworkManager.IsQuitting) return;
            HideQuitPopup();
            quitButton.Select();
        }

        public void ConfirmQuit()
        {
            if (!IsOpen || !Confirming || NetworkManager.IsQuitting) return;
            confirmQuitButton.interactable = false;
            cancelQuitButton.interactable = false;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            NetworkManager.QuitGame();
        }

        private void HideQuitPopup()
        {
            quitPopup.SetActive(false);
            optionControls.interactable = true;
            optionControls.blocksRaycasts = true;
        }

        private void HideOptions()
        {
            HideQuitPopup();
            IsOpen = false;
            optionPanel.SetActive(false);

            Cursor.lockState = previousCursorLock;
            Cursor.visible = previousCursorVisible;
        }

        // 설정 페이지 변경
        public void ShowPage(int index)
        {
            if (Confirming || NetworkManager.IsQuitting) return;
            if (index < 0 || index >= optionPages.Length) return;

            for (int i = 0; i < optionPages.Length; i++)
                optionPages[i].SetActive(i == index);
        }

        // 저장된 설정 불러오기
        private void LoadUI()
        {
            sensitivitySlider.value = PlayerPrefs.GetFloat(Key + "Sensitivity", 0.15f);
            masterSlider.value = PlayerPrefs.GetFloat(Key + "Master", 1f);
            bgmSlider.value = PlayerPrefs.GetFloat(Key + "BGM", 0.7f);
            sfxSlider.value = PlayerPrefs.GetFloat(Key + "SFX", 1f);
            voiceSlider.value = PlayerPrefs.GetFloat(Key + "Voice", 1f);

            screenModeDropdown.value = Mathf.Clamp(PlayerPrefs.GetInt(Key + "ScreenMode", 1), 0, 2);

            int width = PlayerPrefs.GetInt(Key + "Width", Screen.currentResolution.width);
            int height = PlayerPrefs.GetInt(Key + "Height", Screen.currentResolution.height);

            resolutionDropdown.value = FindResolution(width, height);

            microphoneToggle.isOn = PlayerPrefs.GetInt(Key + "MicEnabled", 1) == 1;
            micSensitivitySlider.SetValueWithoutNotify(Mathf.Clamp(PlayerPrefs.GetFloat(Key + "MicThreshold", 0.15f), 0.001f, 1f));

            string savedDevice = PlayerPrefs.GetString(Key + "Microphone", "");

            int deviceIndex = Array.IndexOf(microphones, savedDevice);
            microphoneDropdown.value = deviceIndex + 1;

            UpdateSensitivityText(sensitivitySlider.value);
        }

        // 해상도 찾기
        private int FindResolution(int width, int height)
        {
            int index = resolutions.IndexOf(new Vector2Int(width, height));

            if (index >= 0) return index;

            return resolutions.Count - 1;
        }

        // 마우스 감도 텍스트
        private void UpdateSensitivityText(float value)
        {
            if (sensitivityText != null)
                sensitivityText.text = value.ToString("F2");
        }

        // 기본값 복원
        public void ResetDefaults()
        {
            if (Confirming || NetworkManager.IsQuitting) return;
            sensitivitySlider.value = 0.15f;
            masterSlider.value = 1f;
            bgmSlider.value = 0.7f;
            sfxSlider.value = 1f;
            voiceSlider.value = 1f;

            screenModeDropdown.value = 1;
            resolutionDropdown.value = FindResolution(Screen.currentResolution.width, Screen.currentResolution.height);

            microphoneToggle.isOn = true;
            microphoneDropdown.value = 0;
            micSensitivitySlider.value = 0.15f;
        }

        // 설정 저장 및 적용
        public void ApplySettings()
        {
            if (Confirming || NetworkManager.IsQuitting) return;
            PlayerPrefs.SetFloat(Key + "Sensitivity", sensitivitySlider.value);
            PlayerPrefs.SetFloat(Key + "Master", masterSlider.value);
            PlayerPrefs.SetFloat(Key + "BGM", bgmSlider.value);
            PlayerPrefs.SetFloat(Key + "SFX", sfxSlider.value);
            PlayerPrefs.SetFloat(Key + "Voice", voiceSlider.value);

            Vector2Int size = resolutions[resolutionDropdown.value];

            PlayerPrefs.SetInt(Key + "ScreenMode", screenModeDropdown.value);
            PlayerPrefs.SetInt(Key + "Width", size.x);
            PlayerPrefs.SetInt(Key + "Height", size.y);

            PlayerPrefs.SetInt(Key + "MicEnabled", microphoneToggle.isOn ? 1 : 0);
            float threshold = Mathf.Clamp(micSensitivitySlider.value, 0.001f, 1f);
            print($"마이크 슬라이더 : {threshold:F3} / 최대값 : {micSensitivitySlider.maxValue:F3}");
            PlayerPrefs.SetFloat(Key + "MicThreshold", threshold);

            int index = microphoneDropdown.value - 1;

            string device = index >= 0 && index < microphones.Length ? microphones[index] : "";

            PlayerPrefs.SetString(Key + "Microphone", device);
            PlayerPrefs.Save();

            ApplyRuntimeSettings();
            ApplyDisplay();

            print("게임 설정 저장 완료");
        }

        // 마우스 및 사운드 설정 적용
        private void ApplyRuntimeSettings()
        {
            MouseSensitivity = sensitivitySlider.value;

            AudioListener.volume = masterSlider.value;

            SetMixerVolume("BGMVolume", bgmSlider.value);
            SetMixerVolume("SFXVolume", sfxSlider.value);
            SetMixerVolume("VoiceVolume", voiceSlider.value);

            ApplyMicrophone();
        }

        // 음량을 데시벨로 변환
        private void SetMixerVolume(string parameter, float value)
        {
            if (audioMixer == null) return;

            float decibel = value <= 0.0001f ? -80f : 20f * Mathf.Log10(value);

            audioMixer.SetFloat(parameter, decibel);
        }

        // 화면 설정 적용
        private void ApplyDisplay()
        {
            Vector2Int size = resolutions[resolutionDropdown.value];
            FullScreenMode mode = screenModes[screenModeDropdown.value];

            Screen.SetResolution(size.x, size.y, mode);
        }

        // 내 플레이어의 마이크 가져오기
        private void BindLocalRecorder()
        {
            PlayerStatus player = PlayerStatus.Local;

            if (player == null || player.Object == null || !player.Object.IsValid)
            {
                localRecorder = null;
                return;
            }

            VoiceNetworkObject voice = player.GetComponent<VoiceNetworkObject>();

            Recorder recorder = voice != null ? voice.RecorderInUse : null;

            if (localRecorder == recorder) return;

            localRecorder = recorder;

            ApplyMicrophone();
        }

        // 저장된 마이크 설정 적용
        private void ApplyMicrophone()
        {
            if (localRecorder == null) return;

            string device = PlayerPrefs.GetString(Key + "Microphone", "");
            DeviceInfo selectedDevice = string.IsNullOrEmpty(device) || !Array.Exists(Microphone.devices, name => name == device)
                ? DeviceInfo.Default
                : new DeviceInfo(device);

            // 장치가 변경된 경우에만 마이크 재설정
            if (!localRecorder.MicrophoneDevice.Equals(selectedDevice))
                localRecorder.MicrophoneDevice = selectedDevice;

            // 저장된 마이크 설정 적용
            float threshold = Mathf.Clamp(PlayerPrefs.GetFloat(Key + "MicThreshold", 0.15f), 0.001f, 1f);

            localRecorder.VoiceDetection = true;
            localRecorder.VoiceDetectionThreshold = threshold;
            localRecorder.TransmitEnabled = PlayerPrefs.GetInt(Key + "MicEnabled", 1) == 1;

            print($"저장된 Threshold : {threshold:F3}");
            print($"실제 Threshold : {localRecorder.VoiceDetectionThreshold:F3}");
        }

        // 비활성화 시 커서 복구
        private void OnDisable()
        {
            if (IsOpen && optionPanel != null && optionPanel.activeSelf)
                HideOptions();
        }
    }
}