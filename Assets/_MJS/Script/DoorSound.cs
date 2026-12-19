using UnityEngine;

namespace MJS
{
    public class DoorSound : MonoBehaviour
    {
        [System.Serializable]
        private struct DoorPair
        {
            public AudioClip open;
            public AudioClip close;
        }

        [Header("Clips")]
        [SerializeField] private AudioClip openClip;
        [SerializeField] private AudioClip closeClip;
        [SerializeField] private DoorPair[] variations = System.Array.Empty<DoorPair>();
        public int SetCount => 1 + variations.Length;

        [SerializeField, Range(0f, 1f)] private float volume = 1f;

        [Header("3D Sound")]
        [SerializeField] private float minDistance = 2f;
        [SerializeField] private float maxDistance = 20f;

        [Header("양쪽문 중복 방지")]
        [SerializeField, Min(0f)] private float pairIgnoreTime = 0.1f;      // 이 시간 안에
        [SerializeField, Min(0f)] private float pairIgnoreDistance = 4f;    // 이 거리 안에서 또 울리면 무시

        private float lastTime = -10f;
        private Vector3 lastPos;

        // 문이 열리거나 닫힌 위치에서 소리를 낸다. 각 피어가 자기 PC에서 호출한다.
        public void Play(bool open, Vector3 position)
        {
            AudioClip clip = open ? openClip : closeClip;
            if (clip == null) return;

            // 양쪽문처럼 거의 동시에 가까운 문이 울리면 한 번만 재생
            if (Time.time - lastTime < pairIgnoreTime &&
                (position - lastPos).sqrMagnitude < pairIgnoreDistance * pairIgnoreDistance)
                return;

            lastTime = Time.time;
            lastPos = position;

            PlayClip(clip, position);
        }

        // MansionDoorInteract already combines both leaves into a single event.
        public void PlayGroup(bool open, Vector3 position, int set)
        {
            AudioClip clip = null;
            if (set > 0 && set < SetCount)
            {
                var pair = variations[set - 1];
                clip = open ? pair.open : pair.close;
            }
            if (!clip) clip = open ? openClip : closeClip;
            if (clip) PlayClip(clip, position);
        }

        private void PlayClip(AudioClip clip, Vector3 position)
        {
            // 문 위치에 임시 오브젝트를 만들어 3D로 재생하고, 끝나면 지운다.
            GameObject go = new GameObject("DoorSound_OneShot");
            go.transform.position = position;

            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = volume;
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = minDistance;
            src.maxDistance = maxDistance;
            src.Play();

            Destroy(go, clip.length + 0.1f);
        }
    }
}