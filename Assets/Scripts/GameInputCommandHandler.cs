// GameInputSystem이 한 번 생성한다. 명령은 값만 갖고 처리는 화면별 처리기가 한다(DP D-81).
// - TitleCommandHandler: 타이틀 화면(싱글·멀티 바꾸기, 새 게임, 방 참가)
// - GameCommandHandler: 인게임(타이틀로, 방 코드 복사, 끝내기)
public sealed class GameInputCommandHandler
{
    private TitleCommandHandler _title = new TitleCommandHandler();
    private GameCommandHandler _game = new GameCommandHandler();

    public void Initialize()
    {
    }

    public void Execute(GameInputCommand command)
    {
        if (_title.Execute(command)) return;
        _game.Execute(command);
    }
}
