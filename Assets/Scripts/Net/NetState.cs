namespace Assets.Scripts
{
    // 네트워크 세션의 단계.
    public enum NetState
    {
        Offline,     // 혼자 하거나 아무 데도 연결하지 않았다
        Hosting,     // 호스트로 방을 열었다
        Connecting,  // 참가: 호스트에 접속하는 중
        Loading,     // 참가: 접속했고 스냅샷을 받는 중
        Playing,     // 참가: 받은 틱으로 진행 중
        Migrating,   // 참가: 호스트를 잃어 새 호스트를 찾는 중(내가 새 호스트가 될 수도 있다)
        Closing,     // 끝내는 중(NGO 종료를 기다린다)
    }
}
