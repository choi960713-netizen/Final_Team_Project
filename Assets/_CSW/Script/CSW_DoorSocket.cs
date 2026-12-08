using UnityEngine;

public class CSW_DoorSocket : MonoBehaviour
{
    [Header("연결 위치 보정")]
    [Min(0f)]
    public float socketOffset = 0.1f;

    public Vector3 ConnectionPosition =>transform.position +transform.forward * socketOffset;

    public bool IsConnected { get; private set; }

    public void SetConnected(bool connected)
    {
        IsConnected = connected;
        gameObject.SetActive(!connected);
    }
}