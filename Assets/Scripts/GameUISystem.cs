using Assets.Scripts;

// 화면 상태와 지금 판을 들고 있는다(DP GameUISystem의 자리).
// DP는 여기서 Prefab 화면의 Presenter를 만들고 갱신을 전달한다(DP D-47). 이 프로젝트는 아직 임시 화면(TempMenuView, IMGUI)뿐이라
// 메뉴 상태(GameMenu)와 지금 판(Session)만 맡는다. Prefab 화면을 만들면 DP의 Presenter 등록·Broadcast를 이 클래스로 옮긴다.
public sealed class GameUISystem
{
    public bool IsInitialized;
    public GameMenuState GameMenu;
    public GameSession Session;          // 지금 게임 씬의 한 판. GameSession이 BindGame으로 정한다

    public void Initialize()
    {
        GameMenu = new GameMenuState();
        IsInitialized = true;
    }

    public void BindGame(GameSession session) => Session = session;

    public void UnbindGame(GameSession session)
    {
        if (Session == session) Session = null;
    }

    // 모든 화면에 갱신을 요청한다. 지금은 받는 Presenter가 없다(임시 화면은 매 프레임 상태를 읽는다).
    public void Broadcast(UpdateType type)
    {
    }

    // GameSession이 매 프레임 상태를 진행한 뒤 부른다.
    public void GameFrame() => Broadcast(UpdateType.GameStateChanged);

    public void Shutdown()
    {
        IsInitialized = false;
        Session = null;
    }
}
