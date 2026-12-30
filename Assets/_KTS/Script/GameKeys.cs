using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KTS
{
    internal enum Binding
    {
        Forward, Back, Left, Right, Jump, Sprint, Crouch, Interact, Action, Rhythm,
        View, Look, Inventory, Quest, Cabinet, Emote, Talk
    }

    internal static class GameKeys
    {
        internal static readonly string[] Titles = {
            "앞으로", "뒤로", "왼쪽", "오른쪽", "점프", "달리기",
            "앉기", "상호작용", "손전등 / 배송", "리듬", "시점 전환", "자유 시점",
            "기록함", "퀘스트", "캐비닛", "이모트", "음성 채팅"
        };
        private static readonly Key[] Defaults = {
            Key.W, Key.S, Key.A, Key.D, Key.Space, Key.LeftShift, Key.LeftCtrl,
            Key.E, Key.F, Key.R, Key.F5, Key.LeftAlt, Key.I, Key.Tab, Key.G, Key.T, Key.V
        };
        private static Key[] active = (Key[])Defaults.Clone();
        internal static Key[] Draft(bool reset) => (Key[])(reset ? Defaults : active).Clone();
        private static string Pref(int i) => "HauntedMovers.Key." + (Binding)i;

        internal static void Load()
        {
            var keys = (Key[])Defaults.Clone();
            for (int i = 0; i < keys.Length; i++)
            {
                var key = (Key)PlayerPrefs.GetInt(Pref(i), (int)keys[i]);
                if (!Allowed(key) || Index(keys, key, i) >= 0) { active = (Key[])Defaults.Clone(); return; }
                keys[i] = key;
            }
            active = keys;
        }

        internal static void Save(Key[] keys)
        {
            active = (Key[])keys.Clone();
            for (int i = 0; i < keys.Length; i++) PlayerPrefs.SetInt(Pref(i), (int)keys[i]);
        }

        internal static bool Allowed(Key key) =>
            (key >= Key.A && key <= Key.Z) || (key >= Key.LeftArrow && key <= Key.DownArrow) ||
            key == Key.Tab || key == Key.Space || key == Key.F5 || key == Key.Backspace ||
            key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftShift ||
            key == Key.RightShift || key == Key.LeftAlt || key == Key.RightAlt;

        private static Key Pair(Key key) => key switch
        {
            Key.RightCtrl => Key.LeftCtrl, Key.RightAlt => Key.LeftAlt, _ => key
        };
        internal static int Index(Key[] keys, Key key, int count)
        {
            for (int i = 0; i < count; i++) if (Pair(keys[i]) == Pair(key)) return i;
            return -1;
        }

        internal static string Label(Key key) => Pair(key) switch
        {
            Key.LeftCtrl => "Ctrl", Key.LeftAlt => "Alt", Key.LeftShift => "L Shift",
            Key.RightShift => "R Shift", Key.Backspace => "Back", Key.RightArrow => "Right",
            Key.LeftArrow => "Left", Key.UpArrow => "Up", Key.DownArrow => "Down", _ => key.ToString()
        };
        internal static string Name(Binding action) => Label(active[(int)action]);

        private static UnityEngine.InputSystem.Controls.ButtonControl Control(Binding action)
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return null;
            var key = Pair(active[(int)action]);
            if (key == Key.LeftCtrl) return keyboard.ctrlKey;
            if (key == Key.LeftAlt) return keyboard.altKey;
            return keyboard[key];
        }

        internal static bool Held(Binding action) => Control(action)?.isPressed == true;
        internal static bool Down(Binding action) => Control(action)?.wasPressedThisFrame == true;
        internal static string Prompt(string text)
        {
            if (string.IsNullOrEmpty(text) || (active[(int)Binding.Interact] == Key.E &&
                active[(int)Binding.Forward] == Key.W && active[(int)Binding.Back] == Key.S &&
                active[(int)Binding.Action] == Key.F)) return text;
            // 한 번만 치환해 서로 교환한 키가 다시 치환되지 않게 한다.
            return text.Replace("[E]", "[#use]").Replace("[W]", "[#forward]").Replace("[S]", "[#back]")
                .Replace("[F]", "[#action]").Replace("[#use]", "[" + Name(Binding.Interact) + "]")
                .Replace("[#forward]", "[" + Name(Binding.Forward) + "]")
                .Replace("[#back]", "[" + Name(Binding.Back) + "]")
                .Replace("[#action]", "[" + Name(Binding.Action) + "]")
                .Replace("유지 + W]", "유지 + " + Name(Binding.Forward) + "]");
        }
    }
}
