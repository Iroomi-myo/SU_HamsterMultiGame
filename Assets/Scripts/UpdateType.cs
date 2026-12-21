// 화면에 보내는 갱신 종류(DP와 같다). 지금은 임시 화면(TempMenuView)이 매 프레임 상태를 읽어 그리므로 받는 쪽이 없다.
public enum UpdateType
{
    All,
    GameStateChanged,
    GameMenuChanged
}
