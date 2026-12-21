namespace Assets.Scripts
{
    public enum SimCommandType
    {
        Input,
        Join,       // Key = 참가 토큰. 비어 있는 자리에 플레이어를 넣는다
        Leave,      // PlayerId = 나가는 플레이어
        Disconnect, // PlayerId = 연결이 끊긴 플레이어. 자리를 GameSim.ReconnectSeconds 동안 맡아 둔다
        Action,     // Key = 할 일. 입력(Input)으로 못 싣는 판 명령의 자리다. 상하차·미니게임 규칙이 정해지면 종류를 나눈다
    }
}
