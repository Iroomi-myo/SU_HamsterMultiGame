using System.Collections.Generic;

namespace Assets.Scripts
{
    // 호스트가 한 틱에 모은 명령. 모두가 이 명령으로 같은 Step을 한다(DP D-51).
    public sealed class NetTickBundle
    {
        public int Tick;                 // Step 전 State.Tick
        public List<SimCommand> Commands = new List<SimCommand>();
        public bool HasHash;
        public ulong Hash;               // Step 전 상태의 해시(HasHash일 때)
    }
}
