// 타이틀 메뉴의 상태(DP GameMenuState에서 지금 화면에 필요한 것만). 화면(TempMenuView)이 읽고 명령 처리기가 바꾼다.
public sealed class GameMenuState
{
    public SessionKind Session = SessionKind.Single;
    public string JoinAddress = "";   // 참가 칸의 방 코드 또는 "주소:포트"
    public string JoinError;          // 방 코드가 잘못됐을 때의 글 키
}
