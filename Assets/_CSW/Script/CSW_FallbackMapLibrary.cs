using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "BasementFallbackMaps", menuName = "CSW/Basement Fallback Maps")]
public class CSW_FallbackMapLibrary : ScriptableObject
{
    [Serializable]
    public struct SavedPart
    {
        public int prefabId;
        public Vector3 offset;
        public Quaternion rotation;
        public int openMask;
        public int themeId;
    }

    [Serializable]
    public class Entry
    {
        public string label;
        [Range(1, 5)] public int difficulty;
        public SavedPart[] parts;

        public CSW_MapPartData[] ToWorldData(Vector3 origin)
        {
            if (parts == null) return null;
            var result = new CSW_MapPartData[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                var part = parts[i];
                result[i] = new CSW_MapPartData
                {
                    PrefabId = part.prefabId, Position = origin + part.offset,
                    Rotation = part.rotation, OpenMask = unchecked((uint)part.openMask), ThemeId = part.themeId
                };
            }
            return result;
        }
    }

    public List<Entry> maps = new List<Entry>();

    public int Count(int difficulty)
    {
        int count = 0;
        foreach (var entry in maps) if (entry != null && entry.difficulty == difficulty) count++;
        return count;
    }

    public bool Add(int difficulty, CSW_MapPartData[] data, Vector3 origin)
    {
        if (data == null || data.Length == 0) return false;
        var parts = new SavedPart[data.Length];
        for (int i = 0; i < data.Length; i++)
        {
            parts[i] = new SavedPart { prefabId = data[i].PrefabId, offset = data[i].Position - origin,
                rotation = data[i].Rotation, openMask = unchecked((int)data[i].OpenMask), themeId = data[i].ThemeId };
        }
        foreach (var entry in maps)
        {
            if (entry == null || entry.difficulty != difficulty || entry.parts == null || entry.parts.Length != parts.Length) continue;
            // 배치 순서와 무관하게 같은 구조는 중복 저장하지 않음.
            var used = new bool[parts.Length];
            bool same = true;
            foreach (var a in parts)
            {
                int match = -1;
                for (int j = 0; j < entry.parts.Length; j++)
                {
                    var b = entry.parts[j];
                    if (!used[j] && a.prefabId == b.prefabId && a.openMask == b.openMask &&
                        (a.offset - b.offset).sqrMagnitude < 0.000001f && Quaternion.Angle(a.rotation, b.rotation) < 0.1f)
                    { match = j; break; }
                }
                if (match < 0) { same = false; break; }
                used[match] = true;
            }
            if (same) return false;
        }
        maps.Add(new Entry { difficulty = difficulty, label = $"Lv{difficulty}_{Guid.NewGuid().ToString("N").Substring(0, 8)}", parts = parts });
        return true;
    }
}
