namespace Assets.Scripts
{
    // 자동 포트 포워딩의 진행.
    public enum NetPortStatus
    {
        None,      // 하지 않는다
        Working,   // 공유기를 찾거나 요청하는 중
        Open,      // 열렸다. 인터넷에서 ExternalAddress:ExternalPort로 들어올 수 있다
        Failed,    // 못 열었다(NetPortFail). 같은 네트워크에서만 들어올 수 있다
    }

    public enum NetPortFail
    {
        None,
        NoRouter,    // UPnP에 답하는 공유기가 없다(공유기에서 UPnP가 꺼져 있거나 공유기가 없다)
        Refused,     // 공유기가 요청을 거절했다
        NotPublic,   // 열기는 했지만 공유기의 바깥 주소가 공인 IP가 아니다(공유기가 두 겹이거나 통신사 공유망)
    }
}
