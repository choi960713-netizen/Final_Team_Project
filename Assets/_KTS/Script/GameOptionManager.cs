using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.Audio;
using UnityEngine.InputSystem;
using TMPro;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Photon.Voice;
using Photon.Voice.Unity;
using Photon.Voice.Fusion;

namespace KTS
{
    public partial class GameOptionManager : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }
        public static float MouseSensitivity { get; private set; } = 0.15f;

        public static float FieldOfView { get; private set; } = 60f;
        public static float CameraShake { get; private set; }
        public static bool ToggleSprint { get; private set; }
        public static bool HoldCrouch { get; private set; }

        [Header("조작 및 화면")]
        [SerializeField] private Slider fov, shake, brightness, gamma;
        [SerializeField] private TMP_Text fovLabel, shakeLabel, brightnessLabel, gammaLabel;
        [SerializeField] private Button sprintMode, crouchMode, fpsMode, voiceMode, micTest;
        [SerializeField] private TMP_Text micLevel;

        private static readonly int[] FrameRates = { -1, 30, 60, 120, 144 };
        private int frameIndex;
        private bool sprintToggle, holdCtrl, pushToTalk, appliedPTT, micEnabled;
        private Volume grading;
        private VolumeProfile profile;
        private ColorAdjustments exposure;
        private LiftGammaGain midtones;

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
            InitializeExtraControls();
            BindOptionControls();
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
            UpdateTransmission();
            if (testing) ReadTestLevel();

            if (Keyboard.current == null || DocumentInventory.IsOpen) return;
            if (CaptureKey()) return;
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
            StopTest();
            CancelBinding();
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
            StopTest();
            CancelBinding();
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

            StopTest();
            CancelBinding();
            for (int i = 0; i < optionPages.Length; i++)
                optionPages[i].SetActive(i == index);
            SelectSection(index);
        }

        // 저장된 설정 불러오기
        private void LoadUI()
        {
            LoadExtras(false);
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
                sensitivityText.text = $"마우스 감도   {value:F2}";
        }

        // 기본값 복원
        public void ResetDefaults()
        {
            if (Confirming || NetworkManager.IsQuitting) return;
            StopTest();
            LoadExtras(true);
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
            StopTest();
            SaveMore();
            PlayerPrefs.SetInt(Key + "SprintToggle", sprintToggle ? 1 : 0);
            PlayerPrefs.SetInt(Key + "HoldCtrl", holdCtrl ? 1 : 0);
            PlayerPrefs.SetInt(Key + "PTT", pushToTalk ? 1 : 0);
            PlayerPrefs.SetInt(Key + "FPS", FrameRates[frameIndex]);
            PlayerPrefs.SetFloat(Key + "FOV", fov.value);
            PlayerPrefs.SetFloat(Key + "CameraShake", shake.value);
            PlayerPrefs.SetFloat(Key + "Brightness", brightness.value);
            PlayerPrefs.SetFloat(Key + "Gamma", gamma.value);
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
            FieldOfView = fov.value;
            CameraShake = shake.value / 100f;
            ToggleSprint = sprintToggle;
            HoldCrouch = holdCtrl;
            appliedPTT = pushToTalk;
            micEnabled = microphoneToggle.isOn;
            Application.targetFrameRate = FrameRates[frameIndex];
            ApplyGrading();
            ApplyMore();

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
            if (testing) StopTest();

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

            localRecorder.VoiceDetection = !appliedPTT;
            localRecorder.VoiceDetectionThreshold = threshold;
            UpdateTransmission();

            print($"저장된 Threshold : {threshold:F3}");
            print($"실제 Threshold : {localRecorder.VoiceDetectionThreshold:F3}");
        }

        private void InitializeExtraControls()
        {
            sprintMode.onClick.AddListener(() => { sprintToggle = !sprintToggle; RefreshExtras(); });
            crouchMode.onClick.AddListener(() => { holdCtrl = !holdCtrl; RefreshExtras(); });
            voiceMode.onClick.AddListener(() => { pushToTalk = !pushToTalk; RefreshExtras(); });
            fpsMode.onClick.AddListener(() => { frameIndex = (frameIndex + 1) % FrameRates.Length; RefreshExtras(); });
            foreach (var slider in new[] { fov, shake, brightness, gamma })
                slider.onValueChanged.AddListener(_ => RefreshExtras());
            micTest.onClick.AddListener(ToggleTest);
            microphoneDropdown.onValueChanged.AddListener(_ => StopTest());
        }

        private void LoadExtras(bool defaults)
        {
            sprintToggle = !defaults && PlayerPrefs.GetInt(Key + "SprintToggle", 0) == 1;
            holdCtrl = !defaults && PlayerPrefs.GetInt(Key + "HoldCtrl", 0) == 1;
            pushToTalk = !defaults && PlayerPrefs.GetInt(Key + "PTT", 0) == 1;
            frameIndex = defaults ? 0 : Mathf.Max(0, Array.IndexOf(FrameRates, PlayerPrefs.GetInt(Key + "FPS", -1)));
            fov.SetValueWithoutNotify(defaults ? 60 : PlayerPrefs.GetFloat(Key + "FOV", 60));
            shake.SetValueWithoutNotify(defaults ? 0 : PlayerPrefs.GetFloat(Key + "CameraShake", 0));
            brightness.SetValueWithoutNotify(defaults ? 0 : PlayerPrefs.GetFloat(Key + "Brightness", 0));
            gamma.SetValueWithoutNotify(defaults ? 100 : PlayerPrefs.GetFloat(Key + "Gamma", 100));
            LoadMore(defaults);
        }

        private static void Caption(Button button, string value) =>
            button.GetComponentInChildren<TMP_Text>(true).text = value;

        private void RefreshExtras()
        {
            fovLabel.text = $"시야각   {fov.value:0}°";
            shakeLabel.text = $"카메라 흔들림   {shake.value:0}%";
            brightnessLabel.text = $"화면 밝기   {brightness.value:+0;-0;0}";
            gammaLabel.text = $"감마   {gamma.value / 100f:F2}";
            Caption(sprintMode, sprintToggle ? "토글" : "누르고 있기");
            Caption(crouchMode, holdCtrl ? "누르고 있기" : "토글");
            Caption(voiceMode, pushToTalk ? GameKeys.Label(pending[(int)Binding.Talk]) + " 키로 말하기" : "자동 음성 감지");
            Caption(fpsMode, frameIndex == 0 ? "무제한" : FrameRates[frameIndex] + " FPS");
        }

        // 씬의 공유 VolumeProfile을 변경하지 않고 로컬 색 보정만 추가한다.
        private void ApplyGrading()
        {
            if (!grading)
            {
                var go = new GameObject("Local Display Options");
                go.transform.SetParent(transform, false);
                go.layer = 0;
                grading = go.AddComponent<Volume>();
                grading.isGlobal = true;
                grading.priority = 1000;
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                grading.sharedProfile = profile;
                exposure = profile.Add<ColorAdjustments>();
                midtones = profile.Add<LiftGammaGain>();
            }
            exposure.postExposure.overrideState = brightness.value != 0;
            exposure.postExposure.value = brightness.value / 100f;
            midtones.gamma.overrideState = gamma.value != 100;
            midtones.gamma.value = new Vector4(1, 1, 1, gamma.value / 100f - 1f);
            grading.enabled = exposure.postExposure.overrideState || midtones.gamma.overrideState;
        }

        private void OnDestroy()
        {
            ReleaseMore();
            if (!profile) return;
            foreach (var component in profile.components) if (component) Destroy(component);
            Destroy(profile);
        }

        private void UpdateTransmission()
        {
            if (!localRecorder || !localRecorder.isActiveAndEnabled) return;
            bool transmit = micEnabled && !testing && (!appliedPTT ||
                (Application.isFocused && !IsOpen && Keyboard.current != null && GameKeys.Held(Binding.Talk)));
            if (localRecorder.TransmitEnabled != transmit) localRecorder.TransmitEnabled = transmit;
        }

        private bool testing, resumeRecording;
        private Recorder testRecorder;
        private AudioClip testClip;
        private string testDevice;
        private float[] samples;
        private float testStarted, nextMeter;
        private bool receivedAudio;

        private void ToggleTest()
        {
            if (testing) { StopTest(); return; }
            int index = microphoneDropdown.value - 1;
            string[] devices = Microphone.devices;
            testDevice = index < 0 ? null : microphones[index];
            if (devices.Length == 0 || (testDevice != null && Array.IndexOf(devices, testDevice) < 0))
            {
                micLevel.text = "장치 없음";
                return;
            }

            // 테스트 중 Photon 송신과 캡처를 멈춰 같은 마이크를 동시에 열지 않는다.
            testing = true;
            testRecorder = localRecorder;
            resumeRecording = testRecorder && testRecorder.isActiveAndEnabled && testRecorder.RecordingEnabled;
            UpdateTransmission();
            try
            {
                if (resumeRecording) testRecorder.RecordingEnabled = false;
                Microphone.GetDeviceCaps(testDevice, out int min, out int max);
                int rate = max > 0 ? Mathf.Clamp(44100, min, max) : 44100;
                testClip = Microphone.Start(testDevice, true, 1, rate);
                if (!testClip) { StopTest("입력 확인 필요"); return; }
                samples = new float[1024 * testClip.channels];
                receivedAudio = false;
                nextMeter = testStarted = Time.unscaledTime;
                Caption(micTest, "테스트 중지");
                micLevel.text = "입력 대기";
            }
            catch (Exception e)
            {
                StopTest("입력 확인 필요");
                Debug.LogWarning(e.Message, this);
            }
        }

        private void ReadTestLevel()
        {
            if (Time.unscaledTime < nextMeter) return;
            nextMeter = Time.unscaledTime + .08f;
            if (!Application.isFocused) { StopTest(); return; }
            if (Time.unscaledTime - testStarted >= 15f) { StopTest(); return; }
            try
            {
                if (receivedAudio && !Microphone.IsRecording(testDevice)) { StopTest("장치 확인"); return; }
                SampleTestClip();
            }
            catch (Exception e)
            {
                StopTest("장치 확인");
                Debug.LogWarning(e.Message, this);
            }
        }

        private void SampleTestClip()
        {
            int end = Microphone.GetPosition(testDevice);
            if (!testClip || end < 0 || (!receivedAudio && end == 0 && Time.unscaledTime - testStarted > 2f))
            {
                StopTest("입력 확인 필요");
                return;
            }
            if (end < 1024) return;
            receivedAudio = true;
            if (!testClip.GetData(samples, end - 1024)) { StopTest("입력 확인 필요"); return; }
            float peak = 0;
            foreach (float sample in samples) peak = Mathf.Max(peak, Mathf.Abs(sample));
            micLevel.text = $"입력 {Mathf.Clamp01(peak) * 100f:0}%";
        }

        private void StopTest(string message = "")
        {
            if (micLevel) micLevel.text = message;
            if (!testing) return;
            testing = false;
            if (testClip)
            {
                try { Microphone.End(testDevice); }
                catch (Exception e) { Debug.LogWarning(e.Message, this); }
                Destroy(testClip);
                testClip = null;
            }
            samples = null;
            if (resumeRecording && testRecorder && !NetworkManager.IsQuitting) testRecorder.RecordingEnabled = true;
            testRecorder = null;
            if (micTest) Caption(micTest, "테스트 시작");
            UpdateTransmission();
        }

        // 비활성화 시 커서 복구
        private void OnDisable()
        {
            StopTest();
            if (IsOpen && optionPanel != null && optionPanel.activeSelf)
                HideOptions();
        }
    }
}