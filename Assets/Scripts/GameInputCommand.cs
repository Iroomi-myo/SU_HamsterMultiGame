// 화면 버튼과 메뉴 키가 넣는 명령 하나. 값만 갖고 처리는 GameInputCommandHandler가 한다.
public struct GameInputCommand
{
    public GameInputCommandType Type;
    public string Text;
    public int Index;
    public bool Flag;

    public GameInputCommand(GameInputCommandType type)
    {
        Type = type;
        Text = null;
        Index = 0;
        Flag = false;
    }
}
