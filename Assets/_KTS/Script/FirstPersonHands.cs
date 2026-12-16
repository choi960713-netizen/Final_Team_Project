using UnityEngine;

namespace KTS
{
    // FBX 원본은 읽기 불가이므로 에디터에서 손 삼각형만 추출해 원본 메시와 연결한다.
    public sealed class FirstPersonHands : ScriptableObject
    {
        public Mesh[] sources;
        public Mesh[] hands;
        public string version;

        public Mesh Find(Mesh source)
        {
            int index = System.Array.IndexOf(sources, source);
            return index < 0 ? null : hands[index];
        }
    }
}
