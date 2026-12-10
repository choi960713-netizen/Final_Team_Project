using UnityEngine;

public class CSW_StartRoom : MonoBehaviour
{
    [Header("스폰 포인트 4개의 부모 오브젝트")]
    [SerializeField] private Transform spawnPoints;

    public bool HasValidSpawnPoints()
    {
        return spawnPoints != null && spawnPoints.childCount == 4;
    }

    public Transform GetSpawnPoint(int index)
    {
        if (!HasValidSpawnPoints() || index < 0 || index >= 4)
            return null;
        return spawnPoints.GetChild(index);
    }
}
