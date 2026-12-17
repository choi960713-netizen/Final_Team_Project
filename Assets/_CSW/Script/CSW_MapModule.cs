using UnityEngine;

public class CSW_MapModule : MonoBehaviour
{
    [Header("출입구")]
    public CSW_DoorSocket[] sockets;

    [Header("출입구 연결 조건")]
    [Min(1)]
    public int minConnections = 1;
    public bool requireAllConnections = false;

    [System.Serializable]
    public class ModuleBounds
    {
        public Vector3 center;
        public Vector3 size = Vector3.one;
    }

    [Header("파츠 점유 영역")]
    public ModuleBounds[] boundsList =
        new ModuleBounds[1]
        {
            new ModuleBounds()
        };

    private void OnDrawGizmosSelected()
    {
        if (boundsList == null)
            return;

        Gizmos.matrix = transform.localToWorldMatrix;

        foreach (ModuleBounds bounds in boundsList)
        {
            if (bounds == null)
                continue;

            Gizmos.color = Color.green;
            Gizmos.DrawWireCube(
                bounds.center,
                bounds.size
            );

            Gizmos.color = new Color(0, 1, 0, 0.08f);
            Gizmos.DrawCube(
                bounds.center,
                bounds.size
            );
        }

        Gizmos.matrix = Matrix4x4.identity;
    }

    [ContextMenu("출입구 자동 등록")]
    public void FindSockets()
    {
        sockets =
            GetComponentsInChildren<CSW_DoorSocket>(true);
    }
}