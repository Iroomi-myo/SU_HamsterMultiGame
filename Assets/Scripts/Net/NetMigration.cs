using System.Collections.Generic;

namespace Assets.Scripts
{
    // 참가자가 호스트를 잃었을 때 새 호스트를 찾는 진행 상태(DP D-52). 후보 순서는 NetCandidates가 정하고, 차례로 붙어 보거나 내 차례면 내가 호스트가 된다.
    public sealed class NetMigration
    {
        public List<int> Candidates = new List<int>();
        public int Index;
        public int OldHostSlot;
        public bool HostLeft;            // 옛 호스트가 스스로 나갔다(자리를 비운다). 아니면 끊긴 것(자리를 맡아 둔다)
        public float Deadline;           // 이때까지 못 찾으면 끝낸다
        public float NextAttemptAt;
        public float AttemptStarted = -1f;   // 지금 붙어 보는 중이면 시작 시각
        public float RetryAt;                // 같은 후보에 다시 붙어 볼 시각(0이면 없음)
    }
}
