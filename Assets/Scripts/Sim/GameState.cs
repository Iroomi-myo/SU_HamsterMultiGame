using System.Collections.Generic;

namespace Assets.Scripts
{
    // 한 판의 상태(DP D-36). 직렬화할 수 있는 일반 값만 담는다. 바꾸는 곳은 GameSim.Step뿐이다.
    // SimStateCodec이 필드를 리플렉션으로 따라가므로 필드를 더해도 스냅샷·해시 코드는 고치지 않는다(프로토콜 버전은 올린다).
    // 같은 객체를 두 곳에서 가리키지 않는다. 클래스는 sealed로 둔다.
    public sealed class GameState
    {
        public int Seed;
        public int Tick;
        public int PlayerCount;   // 지금 판에 있는 플레이어 수(Present)
        public SimRandom Random;
        public List<SimPlayer> Players = new List<SimPlayer>();
        public List<SimEvent> Events = new List<SimEvent>();   // 이번 틱의 사건. 스냅샷·해시에 넣지 않는다(SimStateCodec)
    }
}
