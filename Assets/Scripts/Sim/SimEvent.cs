using UnityEngine;

namespace Assets.Scripts
{
    // 이번 틱에 생긴 일. 연출과 화면만 읽는다.
    public struct SimEvent
    {
        public SimEventType Type;
        public int PlayerId;
        public string Key;
        public float Amount;
        public Vector3 To;
    }
}
