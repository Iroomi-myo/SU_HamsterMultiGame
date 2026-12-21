using System.Collections.Generic;

namespace Assets.Scripts
{
    // 호스트가 보는 참가자 하나.
    public sealed class NetPeer
    {
        public ulong ClientId;            // NGO 연결 번호. 다시 접속하면 바뀐다
        public string Token;              // 참가 토큰(GameNetworkSystem.SessionToken). 참가 명령과 PlayerJoined 사건을 잇는다
        public bool HasEndpoint;          // 이 사람이 호스트가 되면 붙을 주소를 받았다(HM.Endpoint)
        public NetEndpointInfo Endpoint;
        public int Slot = -1;             // 판의 플레이어 번호. 참가 명령이 처리되면 정해진다
        public bool JoinQueued;           // 참가 명령을 넣었다
        public bool NeedsSnapshot;        // 다음 Step 뒤에 스냅샷을 보낸다(참가, 다시 맞추기)
        public bool Live;                 // 틱 묶음을 받는다(스냅샷을 보낸 뒤부터)
        public bool HasInput;
        public NetInput LastInput;
        public float LastInputTime;
        public byte ConsumedInteract;     // 마지막으로 E로 처리한 누른 수
        public List<SimCommand> Commands = new List<SimCommand>();
        public List<float> ResyncTimes = new List<float>();
        public bool SaidBye;              // 스스로 나간다고 알렸다(끊기면 자리를 비운다)

        // 위치 검사(NetMoveGuard, DP D-127)
        public float MoveOkAt;            // 마지막으로 위치가 검사를 통과한 때
        public int MoveRejects;           // 받지 않은 위치 수(로그용)
        public float MoveLogAt;

        // 보내는 양 제한(DP D-127)
        public NetRate InputRate;
        public NetRate CommandRate;
        public float LastResyncAt = -100f;
        public int Dropped;               // 제한·깨진 메시지로 버린 수(FloodWindow마다 0으로)
        public float DroppedSince;
    }
}
