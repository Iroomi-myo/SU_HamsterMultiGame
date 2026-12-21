// View에는 Command 등록 기능만 노출한다.
public interface ICommandQueue
{
    void Enqueue(GameInputCommand command);
}
