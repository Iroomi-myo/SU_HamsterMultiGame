namespace Assets.Scripts
{
    // 지연 흉내(NetLagSimulator)로 늦춘 받은 메시지 하나. 셋 중 하나만 쓴다.
    public sealed class NetDelayed
    {
        public float At;               // 이때 처리한다
        public ulong Sender;
        public NetTickBundle Bundle;   // 참가자: 틱 묶음
        public bool IsInput;           // 호스트: 입력
        public NetInput Input;
        public bool IsCommand;         // 호스트: 명령
        public SimCommand Command;
    }
}
