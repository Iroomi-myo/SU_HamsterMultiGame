namespace Assets.Scripts
{
    public enum SimEventType
    {
        PlayerJoined,       // PlayerId = 들어온 플레이어, Key = 참가 토큰, To = 출발 자리, Amount = 바라보는 각도
        PlayerLeft,         // PlayerId = 나간 플레이어, To = 나간 자리
        PlayerDisconnected, // PlayerId = 연결이 끊긴 플레이어, Amount = 자리를 맡아 두는 초
        PlayerReturned,     // PlayerId = 같은 자리로 돌아온 플레이어, Key = 참가 토큰
        PlayerAction,       // PlayerId = 명령을 보낸 플레이어, Key = 할 일(SimCommandType.Action)
    }
}
