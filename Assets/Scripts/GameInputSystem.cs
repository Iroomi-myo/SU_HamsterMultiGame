using System.Collections.Generic;

// 화면 버튼이 넣은 명령(GameInputCommand)을 모았다가 프레임마다 처리기에 넘긴다(DP와 같은 구조).
// 이동·시선·주 행동은 여기를 거치지 않고 GameSession이 PlayerController에서 직접 읽는다.
// DP에는 메뉴 키를 읽는 GameInputHelper(Source)가 있다. 메뉴 키가 생기면 같은 자리에 더한다.
public sealed class GameInputSystem : ICommandQueue
{
    public bool IsInitialized;
    private Queue<GameInputCommand> _commands = new Queue<GameInputCommand>();
    private GameInputCommandHandler _handler;

    public void Initialize()
    {
        _handler = new GameInputCommandHandler();
        _handler.Initialize();
        IsInitialized = true;
    }

    public void Tick()
    {
        if (!IsInitialized) return;
        while (_commands.Count > 0) _handler.Execute(_commands.Dequeue());
    }

    public void Enqueue(GameInputCommand command)
    {
        if (IsInitialized) _commands.Enqueue(command);
    }

    public void Clear() => _commands.Clear();

    public void Shutdown()
    {
        Clear();
        _handler = null;
        IsInitialized = false;
    }
}
