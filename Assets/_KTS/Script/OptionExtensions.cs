using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using TMPro;
using InputKey = UnityEngine.InputSystem.Key;

namespace KTS
{
    public partial class GameOptionManager
    {
        private enum Detail { Scale, Shadows, Texture, AA, Glow, Blur, Grain, Fringe, Flash, Comfort, Captions, Size, Backdrop }
        private readonly int[] draft = new int[13];
        private readonly int[] applied = new int[13];
        [SerializeField] private Button[] picks;
        private readonly string[][] values = {
            new[] { "기본", "70%", "85%", "100%", "120%" }, new[] { "기본", "30 m", "60 m", "90 m", "120 m" },
            new[] { "기본", "낮음", "중간", "높음" }, new[] { "기본", "끄기", "FXAA", "SMAA" },
            new[] { "기본", "끄기" }, new[] { "기본", "끄기" }, new[] { "기본", "끄기" }, new[] { "기본", "끄기" },
            new[] { "끄기", "켜기" }, new[] { "끄기", "켜기" }, new[] { "끄기", "켜기" },
            new[] { "보통", "작게", "크게" }, new[] { "70%", "40%", "90%", "없음" }
        };
        private static readonly string[] SoundIds = { "Steps", "Doors", "Horror" };
        [SerializeField] private Slider[] soundLevels;
        private readonly float[] gains = { 1, 1, 1 };
        [SerializeField] private Button[] keyButtons;
        private InputKey[] pending;
        private int waiting = -1;
        [SerializeField] private TMP_Text keyHelp;
        private const string KeyHelp = "버튼을 누른 뒤 키를 입력하세요. 중복 키는 서로 교환됩니다.  ESC 취소";
        private bool Enabled(Detail setting) => applied[(int)setting] != 0;

        [SerializeField] private TMP_Text[] soundLabels;
        [SerializeField] private TMP_Text sprintLabel, crouchLabel;

        private void BindOptionControls()
        {
            GameKeys.Load();
            for (int i = 0; i < picks.Length; i++)
            {
                int id = i;
                picks[i].onClick.AddListener(() =>
                {
                    if (!IsOpen || Confirming) return;
                    draft[id] = (draft[id] + 1) % values[id].Length;
                    RefreshChoices();
                });
            }
            for (int i = 0; i < keyButtons.Length; i++)
            {
                int id = i;
                keyButtons[i].onClick.AddListener(() =>
                {
                    if (IsOpen && !Confirming) BeginBinding(id);
                });
            }
            string[] categories = { "발소리", "문소리", "저주 비명" };
            for (int i = 0; i < soundLevels.Length; i++)
            {
                int id = i;
                soundLevels[i].onValueChanged.AddListener(v =>
                    soundLabels[id].text = $"{categories[id]}   {v*100:0}%");
            }
            BindHudOptions();
            BindArchive();
            backdrop.gameObject.SetActive(false);
        }

        private void BeginBinding(int id)
        {
            waiting=id;
            EventSystem.current?.SetSelectedGameObject(null);
            RefreshChoices();
            keyHelp.text = "영문자, 방향키, Shift, Ctrl, Alt, Space, Tab, F5, Backspace 중 선택";
        }

        private bool CaptureKey()
        {
            if (waiting < 0 || !IsOpen || Confirming) return false;
            if (!Application.isFocused) { CancelBinding(); return true; }
            foreach (var key in Keyboard.current.allKeys)
            {
                if (!key.wasPressedThisFrame) continue;
                if (key.keyCode != InputKey.Escape)
                {
                    if (!GameKeys.Allowed(key.keyCode))
                    {
                        keyHelp.text = "사용할 수 없는 키입니다. 다른 키를 누르거나 ESC로 취소하세요.";
                        return true;
                    }
                    int old = GameKeys.Index(pending,key.keyCode,pending.Length);
                    if (old >= 0) pending[old] = pending[waiting];
                    pending[waiting] = key.keyCode;
                }
                CancelBinding();
                break;
            }
            return true;
        }

        private void CancelBinding()
        {
            if (waiting < 0) return;
            waiting = -1;
            keyHelp.text = KeyHelp;
            RefreshChoices();
        }

        private void RefreshChoices()
        {
            for (int j=0; j<picks.Length; j++) Caption(picks[j],values[j][draft[j]]);
            for (int j=0; j<keyButtons.Length; j++) Caption(keyButtons[j], j==waiting ? "입력 대기" : GameKeys.Label(pending[j]));
            sprintLabel.text =
                $"달리기 ({GameKeys.Label(pending[(int)Binding.Sprint])})";
            crouchLabel.text =
                $"앉기 ({GameKeys.Label(pending[(int)Binding.Crouch])})";
            RefreshExtras();
        }

        private void LoadMore(bool reset)
        {
            waiting=-1;
            keyHelp.text=KeyHelp;
            pending=GameKeys.Draft(reset);
            LoadHud(reset);
            for (int j=0; j<draft.Length; j++)
                draft[j] = reset ? 0 : Mathf.Clamp(PlayerPrefs.GetInt(Key+"Detail."+(Detail)j,0),0,values[j].Length-1);
            for (int j=0; j<soundLevels.Length; j++)
            {
                var slider=soundLevels[j];
                slider.SetValueWithoutNotify(reset ? 1 : PlayerPrefs.GetFloat(Key+SoundIds[j],1));
                slider.onValueChanged.Invoke(slider.value);
            }
            RefreshChoices();
        }

        private void SaveMore()
        {
            CancelBinding();
            GameKeys.Save(pending);
            SaveHud();
            for (int j=0;j<draft.Length;j++) PlayerPrefs.SetInt(Key+"Detail."+(Detail)j,draft[j]);
            for (int j=0;j<soundLevels.Length;j++) PlayerPrefs.SetFloat(Key+SoundIds[j],soundLevels[j].value);
        }

        private UniversalRenderPipelineAsset original, localPipeline;
        private RenderPipelineAsset priorOverride;
        private UniversalAdditionalCameraData cameraData;
        private AntialiasingMode originalAA;
        private int originalMip;
        private bool initialized;
        private Bloom bloom;
        private MotionBlur blur;
        private ChromaticAberration fringe;
        private FilmGrain grain;

        private void ApplyMore()
        {
            if (!initialized)
            {
                originalMip=QualitySettings.globalTextureMipmapLimit;
                priorOverride=QualitySettings.renderPipeline;
                original=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                bloom=profile.Add<Bloom>();
                grain=profile.Add<FilmGrain>();
                blur=profile.Add<MotionBlur>();
                fringe=profile.Add<ChromaticAberration>();
                initialized=true;
            }
            Array.Copy(draft,applied,draft.Length);
            if (original && (localPipeline || Enabled(Detail.Scale) || Enabled(Detail.Shadows)))
            {
                // 에셋 원본을 보존한다. 렌더러 변경은 로컬 설정 확정 시에만 수행한다.
                if (!localPipeline) localPipeline=Instantiate(original);
                localPipeline.renderScale=new[] { original.renderScale,.7f,.85f,1f,1.2f }[applied[(int)Detail.Scale]];
                localPipeline.shadowDistance=new[] { original.shadowDistance,30,60,90,120 }[applied[(int)Detail.Shadows]];
                if (QualitySettings.renderPipeline != localPipeline) QualitySettings.renderPipeline=localPipeline;
            }
            int limit=Enabled(Detail.Texture) ? 3-applied[(int)Detail.Texture] : originalMip;
            if (QualitySettings.globalTextureMipmapLimit != limit) QualitySettings.globalTextureMipmapLimit=limit;
            ApplyAA();
            bool comfort=Enabled(Detail.Comfort);
            if (comfort) CameraShake=0;
            bloom.intensity.Override(0);
            bloom.intensity.overrideState=Enabled(Detail.Glow) || Enabled(Detail.Flash);
            blur.intensity.Override(0);
            blur.intensity.overrideState=Enabled(Detail.Blur) || comfort;
            fringe.intensity.Override(0);
            fringe.intensity.overrideState=Enabled(Detail.Fringe) || comfort;
            grain.intensity.Override(0);
            grain.intensity.overrideState=Enabled(Detail.Grain);
            grading.enabled |= bloom.intensity.overrideState || blur.intensity.overrideState ||
                               fringe.intensity.overrideState || grain.intensity.overrideState;

            for (int j=0;j<gains.Length;j++) gains[j]=soundLevels[j].value*sfxSlider.value;
            activeOptions=this;
            ApplyHud();
            foreach (var step in FindObjectsByType<MJS.FootstepSound>(FindObjectsSortMode.None))
                if (step.gameObject.scene==gameObject.scene) Track(step.GetComponent<AudioSource>(),0);
            UpdateSources();
            RefreshLights();
            subtitle.fontSize=new[] { 32,26,40 }[applied[(int)Detail.Size]];
            backdrop.color=new Color(0,0,0,new[] { .7f,.4f,.9f,0f }[applied[(int)Detail.Backdrop]]);
        }

        private void ApplyAA()
        {
            if (!cameraData)
            {
                var cam=Camera.main;
                if (!cam || !cam.TryGetComponent(out cameraData)) return;
                originalAA=cameraData.antialiasing;
            }
            cameraData.antialiasing=new[] { originalAA,AntialiasingMode.None,AntialiasingMode.FastApproximateAntialiasing,
                AntialiasingMode.SubpixelMorphologicalAntiAliasing }[applied[(int)Detail.AA]];
        }

        private sealed class Lamp
        {
            public Light light;
            public float raw, filtered;
            public bool rendered;
        }
        private readonly List<Lamp> lamps=new();
        private void RefreshLights()
        {
            RenderPipelineManager.beginCameraRendering -= FilterLights;
            RenderPipelineManager.endCameraRendering -= RestoreLights;
            RestoreLights(default,null);
            lamps.Clear();
            if (!Enabled(Detail.Flash)) return;
            foreach (var light in FindObjectsByType<Light>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            {
                if (light.gameObject.scene!=gameObject.scene || (!light.TryGetComponent<HauntedLightFlicker>(out _) &&
                    light.name!="West - Dining light" && light.name!="Light_1F_SouthCorridor_Mid" &&
                    light.name!="Wick")) continue;
                lamps.Add(new Lamp { light=light, filtered=light.intensity });
            }
            RenderPipelineManager.beginCameraRendering += FilterLights;
            RenderPipelineManager.endCameraRendering += RestoreLights;
        }

        // 카메라에만 완만한 밝기를 보여주고 연출 스크립트가 읽는 원래 값은 돌려놓는다.
        private void FilterLights(ScriptableRenderContext context, Camera cam)
        {
            if (cam!=Camera.main) return;
            float blend=1-Mathf.Exp(-Mathf.Min(Time.unscaledDeltaTime,.05f)*2f);
            foreach (var lamp in lamps)
            {
                if (!lamp.light || lamp.rendered || !lamp.light.isActiveAndEnabled) continue;
                lamp.raw=lamp.light.intensity;
                lamp.filtered=Mathf.Lerp(lamp.filtered,lamp.raw,blend);
                lamp.light.intensity=lamp.filtered;
                lamp.rendered=true;
            }
        }

        private void RestoreLights(ScriptableRenderContext context, Camera cam)
        {
            foreach (var lamp in lamps)
            {
                if (!lamp.rendered) continue;
                if (lamp.light) lamp.light.intensity=lamp.raw;
                lamp.rendered=false;
            }
        }

        private static GameOptionManager activeOptions;
        [SerializeField] private TMP_Text subtitle;
        [SerializeField] private Image backdrop;
        private float hideTime;
        private int priority, roots=-1;
        private readonly List<GameObject> sceneRoots=new();
        private readonly List<Sound> sounds=new();
        private sealed class Sound
        {
            public AudioSource source;
            public float volume;
            public int category;
            public bool playing;
        }

        internal static void RegisterSteps(PlayerMovement player)
        {
            if (!activeOptions || player.gameObject.scene != activeOptions.gameObject.scene) return;
            foreach (var step in player.GetComponentsInChildren<MJS.FootstepSound>(true))
                activeOptions.Track(step.GetComponent<AudioSource>(),0);
        }

        internal static void RegisterScream(AudioSource source)
        {
            if (activeOptions) activeOptions.Track(source,2);
        }

        private void Track(AudioSource source,int category)
        {
            if (!source) return;
            foreach (var sound in sounds) if (sound.source==source) return;
            var entry=new Sound { source=source, category=category, volume=source.volume };
            sounds.Add(entry);
            source.volume=entry.volume*gains[category];
        }

        private void UpdateSources()
        {
            foreach (var sound in sounds)
                if (sound.source) sound.source.volume=sound.volume*gains[sound.category];
        }

        private void LateUpdate()
        {
            if (!initialized) return;
            if (Time.unscaledTime>=nextRoster)
            {
                nextRoster=Time.unscaledTime+.25f;
                RefreshRoster();
            }
            if (!cameraData) ApplyAA();
            var scene=gameObject.scene;
            // 문 효과음은 매번 루트 오브젝트로 생성된다. 루트 수가 바뀔 때만 확인한다.
            if (scene.isLoaded && roots!=scene.rootCount)
            {
                roots=scene.rootCount;
                scene.GetRootGameObjects(sceneRoots);
                foreach (var go in sceneRoots)
                    if (go.TryGetComponent<AudioSource>(out var src) && go.name=="DoorSound_OneShot") Track(src,1);
                sceneRoots.Clear();
            }

            bool show=Enabled(Detail.Captions) && !IsOpen && !DocumentInventory.IsOpen;
            var listener=show ? Camera.main : null;
            if (!show || Time.unscaledTime>=hideTime)
            {
                priority=-1;
                backdrop.gameObject.SetActive(false);
            }
            for (int i=sounds.Count-1;i>=0;i--)
            {
                var item=sounds[i];
                var source=item.source;
                if (!source) { sounds.RemoveAt(i); continue; }
                bool started=source.isPlaying && !item.playing;
                item.playing=source.isPlaying;
                if (!started || !listener || item.category<priority ||
                    (source.transform.position-listener.transform.position).sqrMagnitude>source.maxDistance*source.maxDistance)
                    continue;
                priority=item.category;
                subtitle.text=priority==2 ? "[ 저주받은 포대에서 비명 ]" :
                    priority==1 ? "[ 문이 움직이는 소리 ]" : "[ 발소리 ]";
                hideTime=Time.unscaledTime+(priority==0 ? .65f : 1.8f);
                backdrop.gameObject.SetActive(true);
            }
        }

        private void ReleaseMore()
        {
            ReleaseHud();
            if (activeOptions==this) activeOptions=null;
            RenderPipelineManager.beginCameraRendering -= FilterLights;
            RenderPipelineManager.endCameraRendering -= RestoreLights;
            RestoreLights(default,null);
            foreach (var sound in sounds) if (sound.source) sound.source.volume=sound.volume;
            sounds.Clear();
            if (!initialized) return;
            if (cameraData) cameraData.antialiasing=originalAA;
            if (QualitySettings.globalTextureMipmapLimit!=originalMip) QualitySettings.globalTextureMipmapLimit=originalMip;
            if (localPipeline && QualitySettings.renderPipeline==localPipeline) QualitySettings.renderPipeline=priorOverride;
            if (localPipeline) Destroy(localPipeline);
        }
    }
}
