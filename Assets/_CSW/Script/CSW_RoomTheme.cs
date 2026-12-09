using UnityEngine;

public class CSW_RoomTheme : MonoBehaviour
{
    [SerializeField] private GameObject[] themes;

    public int SelectRandomTheme()
    {
        if (themes == null || themes.Length == 0) return -1;
        int count = 0;
        int selected = -1;
        for (int i = 0; i < themes.Length; i++)
        {
            if (themes[i] == null) continue;
            count++;
            if (Random.Range(0, count) == 0) selected = i;
        }
        return selected;
    }

    public void ApplyTheme(int themeId)
    {
        if (themes == null) return;
        for (int i = 0; i < themes.Length; i++)
        {
            if (themes[i] != null)
                themes[i].SetActive(i == themeId);
        }
    }
}
