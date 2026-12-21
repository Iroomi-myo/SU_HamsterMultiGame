using UnityEngine;

namespace Assets.Scripts
{
    public sealed class SimPlayer
    {
        public int Id;
        public Vector3 Position;          // 발 위치
        public float YawDeg, PitchDeg;    // Unity 기준. pitch는 아래가 +
        public bool Attack;               // 주 행동을 누르고 있다(마지막 입력)
        public bool Present = true;       // 판에 있다. 나간 플레이어의 자리는 false다(다음에 들어오는 사람이 쓴다)
        public string Token;              // 이 자리의 참가 토큰(GameNetworkSystem.SessionToken). 다시 접속하면 같은 자리를 돌려준다
        public float ReserveTimer;        // 연결이 끊겨 자리를 맡아 두는 남은 초. 0보다 크면 같은 토큰만 이 자리에 들어온다
    }
}
