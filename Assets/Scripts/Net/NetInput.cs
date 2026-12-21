using UnityEngine;

namespace Assets.Scripts
{
    // 참가자가 틱마다 호스트로 보내는 입력. E는 누른 횟수(InteractCount)로 보내 잃어버려도 다음 입력에서 알 수 있다.
    public struct NetInput
    {
        public uint Seq;
        public Vector3 Position;
        public float YawDeg, PitchDeg;
        public bool Attack;     // 주 행동(마우스 왼쪽)을 누르고 있다
        public byte InteractCount;
        public bool InteractHeld;
        public bool WasDead;   // 보낼 때 참가자 화면에서 몸을 움직일 수 없었다(지금 규칙에는 없고 DP의 죽은 상태 자리). 켜져 있으면 호스트는 이 입력을 쓰지 않는다
    }
}
