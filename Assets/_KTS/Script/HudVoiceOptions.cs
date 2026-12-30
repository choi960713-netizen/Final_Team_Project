using System;
using System.Collections.Generic;
using Fusion;
using Photon.Voice.Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace KTS
{
    public partial class GameOptionManager
    {
        private enum Hud { Scale, Opacity, AimSize, AimColor, Hint, Info, Outline, LineColor, Tracking, Tutorial, Vision, Strength }
        private static readonly string[][] HudChoices =
        {
            new[] { "100%", "110%", "120%", "80%", "90%" },
            new[] { "100%", "85%", "70%", "55%" },
            new[] { "기본", "크게", "작게", "숨김" },
            new[] { "자동", "흰색", "노랑", "하늘색", "연두", "빨강" },
            new[] { "표시", "숨김" }, new[] { "표시", "숨김" }, new[] { "표시", "숨김" },
            new[] { "자동", "흰색", "노랑", "하늘색", "연두", "빨강" },
            new[] { "키를 누를 때", "항상 표시" }, new[] { "표시", "숨김" },
            new[] { "기본", "적색 약화 보정", "녹색 약화 보정", "청색 약화 보정" },
            new[] { "100%", "75%", "50%", "25%" }
        };
        private readonly int[] hudDraft = new int[HudChoices.Length];
        private readonly int[] hudApplied = new int[HudChoices.Length];
        [SerializeField] private Button[] hudButtons;
        [SerializeField] private TMP_Text[] sample;
        private ChannelMixer channels;

        private static int Setting(Hud key) => activeOptions ? activeOptions.hudApplied[(int)key] : 0;
        internal static bool ShowHints => Setting(Hud.Hint)==0;
        internal static bool ShowInfo => Setting(Hud.Info)==0;
        internal static bool ShowLines => Setting(Hud.Outline)==0;
        internal static bool ShowTutorial => Setting(Hud.Tutorial)==0;
        internal static bool TrackAlways => Setting(Hud.Tracking)!=0;
        internal static bool ShowAim => Setting(Hud.AimSize)!=3;
        internal static float AimScale => Setting(Hud.AimSize) switch { 1 => 1.4f, 2 => .75f, _ => 1f };
        private static Color Accent(int choice, Color original) => choice switch
        {
            1 => Color.white, 2 => new Color32(255,225,55,255), 3 => new Color32(74,219,255,255),
            4 => new Color32(176,255,71,255), 5 => Color.red, _ => original
        };
        internal static Color AimColor(Color original) => Accent(Setting(Hud.AimColor),
            Setting(Hud.Vision)==0 ? original : Color.white);
        internal static Color LineColor => Accent(Setting(Hud.LineColor),
            Setting(Hud.Vision)==0 ? Color.white : Signal(0));
        internal static bool TintLines => Setting(Hud.LineColor)!=0 || Setting(Hud.Vision)!=0;

        // 0 정상/성공, 1 주의, 2 위험. 수치와 상태 문구도 그대로 표시한다.
        private static Color Palette(int mode,int signal)
        {
            if (mode==3) return signal switch
            {
                0 => new Color32(67,241,204,255), 1 => Color.white, _ => new Color32(255,120,159,255)
            };
            return signal switch
            {
                0 => new Color32(86,203,255,255), 1 => Color.white, _ => new Color32(255,184,60,255)
            };
        }
        private static Color Adjust(int mode,int strength,int signal,Color original) =>
            mode==0 ? original : Color.Lerp(original,Palette(mode,signal),1f-.25f*strength);
        internal static Color SuccessColor(Color original) => Adjust(Setting(Hud.Vision),Setting(Hud.Strength),0,original);
        internal static Color Signal(int signal) => Adjust(Setting(Hud.Vision),Setting(Hud.Strength),signal,
            signal==0 ? new Color32(126,236,155,255) : new Color32(255,128,128,255));
        internal static string HudColors(string value)
        {
            if (Setting(Hud.Vision)==0 || string.IsNullOrEmpty(value) || !value.Contains("<color=")) return value;
            var colors = activeOptions.colorCodes;
            return value.Replace("#66FF99",colors[0]).Replace("#FFD966",colors[1])
                .Replace("#FF6666",colors[2]).Replace("#FF8877",colors[2]);
        }
        private readonly string[] colorCodes = new string[3];

        private void BindHudOptions()
        {
            for (int i = 0; i < hudButtons.Length; i++)
            {
                int id = i;
                hudButtons[i].onClick.AddListener(() =>
                {
                    if (!IsOpen || Confirming) return;
                    hudDraft[id] = (hudDraft[id] + 1) % HudChoices[id].Length;
                    PaintHudChoices();
                });
            }
            BindVoiceRows();
        }

        private void PaintHudChoices()
        {
            for (int i=0;i<hudButtons.Length;i++) Caption(hudButtons[i],HudChoices[i][hudDraft[i]]);
            for (int i=0;i<3;i++)
                sample[i].color=Adjust(hudDraft[(int)Hud.Vision],hudDraft[(int)Hud.Strength],i,
                    i==0 ? new Color32(102,255,153,255) : i==1 ? new Color32(255,217,102,255) : new Color32(255,102,102,255));
        }

        private void LoadHud(bool reset)
        {
            for (int i=0;i<hudDraft.Length;i++)
                hudDraft[i]=reset ? 0 : Mathf.Clamp(PlayerPrefs.GetInt(Key+"Hud."+(Hud)i,0),0,HudChoices[i].Length-1);
            PaintHudChoices();
            RefreshRoster();
            foreach (var row in peers) row.Load(reset);
        }

        private void SaveHud()
        {
            for (int i=0;i<hudDraft.Length;i++) PlayerPrefs.SetInt(Key+"Hud."+(Hud)i,hudDraft[i]);
            RefreshRoster();
            foreach (var row in peers) row.Save();
        }

        private sealed class HudCanvas
        {
            public CanvasScaler scaler;
            public Vector2 original;
            public CanvasGroup group;
            public float alpha;
        }
        private readonly List<HudCanvas> hudCanvases=new();
        private void ApplyHud()
        {
            Array.Copy(hudDraft,hudApplied,hudDraft.Length);
            for (int i=0;i<3;i++) colorCodes[i]="#"+ColorUtility.ToHtmlStringRGB(Adjust(
                Setting(Hud.Vision),Setting(Hud.Strength),i,i==0 ? new Color32(102,255,153,255) : i==1 ? new Color32(255,217,102,255) : new Color32(255,102,102,255)));
            if (hudCanvases.Count==0)
            {
                foreach (var scaler in FindObjectsByType<CanvasScaler>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                {
                    if (scaler.gameObject.scene!=gameObject.scene || scaler.uiScaleMode!=CanvasScaler.ScaleMode.ScaleWithScreenSize)
                        continue;
                    switch (scaler.name)
                    {
                        case "InteractionCanvas": case "UICanvas": case "VoiceCanvas":
                        case "TruckCanvas": case "RhythmCanvas": break;
                        default: continue;
                    }
                    if (!scaler.TryGetComponent(out CanvasGroup group)) group=scaler.gameObject.AddComponent<CanvasGroup>();
                    hudCanvases.Add(new HudCanvas { scaler=scaler, original=scaler.referenceResolution,
                        group=group,alpha=group.alpha });
                }
            }
            float size=new[] {1f,1.1f,1.2f,.8f,.9f}[Setting(Hud.Scale)];
            foreach (var item in hudCanvases)
            {
                if (item.scaler) item.scaler.referenceResolution=item.original/size;
                if (item.group) item.group.alpha=item.alpha*(1f-.15f*Setting(Hud.Opacity));
            }
            ApplyColorMix();
        }

        // 구분하기 어려운 채널의 차이를 다른 채널로 분산한다. 각 행의 합은 100으로 무채색을 보존한다.
        private void ApplyColorMix()
        {
            if (!channels) channels=profile.Add<ChannelMixer>();
            int mode=Setting(Hud.Vision);
            channels.active=mode!=0;
            if (!channels.active) return;
            float k=1f-.25f*Setting(Hud.Strength);
            float r=mode==1 ? 1f : 0f, g=mode==2 ? 1f : 0f, b=mode==3 ? 1f : 0f;
            channels.redOutRedIn.Override(100-30*k*g);
            channels.redOutGreenIn.Override(k*(30*g-20*b));
            channels.redOutBlueIn.Override(20*k*b);
            channels.greenOutRedIn.Override(30*k*r);
            channels.greenOutGreenIn.Override(100-k*(30*r+20*b));
            channels.greenOutBlueIn.Override(20*k*b);
            channels.blueOutRedIn.Override(35*k*(r-g));
            channels.blueOutGreenIn.Override(35*k*(g-r));
            channels.blueOutBlueIn.Override(100);
            grading.enabled=true;
        }

        // PlayerRef는 재사용될 수 있어 음량은 현재 연결된 플레이어 오브젝트에만 보관한다.
        private sealed class Peer
        {
            internal NetworkObject player;
            internal NetworkId id;
            internal PlayerRef owner;
            internal TMP_Text label;
            internal Slider level;
            internal Button mute;
            private AudioSource speaker;
            private float original, confirmed=1f;
            private bool muted, draftMute;

            internal void Load(bool reset)
            {
                level.SetValueWithoutNotify(reset ? 1 : confirmed);
                draftMute=!reset && muted;
                Draw();
            }

            internal void Draw()
            {
                if (!player) return;
                label.text=$"Player {owner.PlayerId}     {level.value*100:0}%" + (speaker ? "" : "   연결 대기");
                Caption(mute,draftMute ? "음소거 해제" : "음소거");
            }

            internal void Toggle() { draftMute=!draftMute; Draw(); }

            internal void Save()
            {
                if (!player) return;
                confirmed=level.value;
                muted=draftMute;
                Apply();
            }

            private void Apply()
            {
                if (speaker) speaker.volume=muted ? 0f : original*confirmed;
            }

            internal void BindSpeaker()
            {
                var voice=player.GetComponent<VoiceNetworkObject>();
                var next=voice && voice.SpeakerInUse ? voice.SpeakerInUse.GetComponent<AudioSource>() : null;
                if (ReferenceEquals(next,speaker)) return;
                if (speaker) speaker.volume=original;
                speaker=next;
                if (speaker) original=speaker.volume;
                Apply();
                Draw();
            }

            internal void Clear()
            {
                if (speaker) speaker.volume=original;
                speaker=null;
                player=null;
                confirmed=1;
                muted=false;
                label.gameObject.SetActive(false);
                level.gameObject.SetActive(false);
                mute.gameObject.SetActive(false);
            }
        }

        private readonly List<Peer> peers=new();
        [SerializeField] private TMP_Text emptyRoster;
        private float nextRoster;
        [SerializeField] private TMP_Text[] peerLabels;
        [SerializeField] private Slider[] peerLevels;
        [SerializeField] private Button[] peerMutes;

        private void BindVoiceRows()
        {
            for (int i = 0; i < peerLabels.Length; i++)
            {
                var row = new Peer { label = peerLabels[i], level = peerLevels[i], mute = peerMutes[i] };
                row.level.onValueChanged.AddListener(_ => row.Draw());
                row.mute.onClick.AddListener(() =>
                {
                    if (IsOpen && !Confirming) row.Toggle();
                });
                row.Clear();
                peers.Add(row);
            }
        }

        private void RefreshRoster()
        {
            var local=PlayerStatus.Local;
            var runner=local && local.Object && local.Object.IsValid ? local.Runner : null;
            bool online=runner && runner.IsRunning;
            foreach (var row in peers)
            {
                if (ReferenceEquals(row.player,null)) continue;
                if (!online || !row.player || !row.player.IsValid || row.player.Runner!=runner ||
                    row.player.Id!=row.id || row.player.InputAuthority!=row.owner ||
                    !runner.TryGetPlayerObject(row.owner,out var mapped) || mapped!=row.player) row.Clear();
            }
            int count=0;
            if (online)
            {
                foreach (var member in runner.ActivePlayers)
                {
                    if (member==runner.LocalPlayer || !runner.TryGetPlayerObject(member,out var player) ||
                        !player || !player.IsValid || player.HasInputAuthority) continue;
                    Peer found=null,free=null;
                    foreach (var row in peers)
                    {
                        if (row.player==player) found=row;
                        if (!row.player && free==null) free=row;
                    }
                    if (found==null)
                    {
                        if (free==null) continue;
                        found=free;
                        found.player=player;
                        found.id=player.Id;
                        found.owner=member;
                        found.Load(false);
                        found.label.gameObject.SetActive(true);
                        found.level.gameObject.SetActive(true);
                        found.mute.gameObject.SetActive(true);
                    }
                    found.BindSpeaker();
                    count++;
                }
            }
            emptyRoster.gameObject.SetActive(count==0);
        }

        private void ReleaseHud()
        {
            foreach (var item in hudCanvases)
            {
                if (item.scaler) item.scaler.referenceResolution=item.original;
                if (item.group) item.group.alpha=item.alpha;
            }
            foreach (var row in peers) if (row.level && row.label && row.mute) row.Clear();
        }
    }
}
