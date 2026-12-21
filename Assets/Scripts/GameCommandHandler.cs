using Assets.Scripts;
using UnityEngine;

// 인게임 명령(DP D-81): 타이틀로 나가기, 방 코드 복사, 게임 끝내기.
public sealed class GameCommandHandler
{
    public void Execute(GameInputCommand command)
    {
        var main = Main.Instance;
        var session = main.UI.Session;
        var network = main.Network;
        switch (command.Type)
        {
            case GameInputCommandType.ReturnToTitle:
                if (session != null) session.ReturnToTitle();
                break;
            case GameInputCommandType.CopyGameRoomCode:
                if (!string.IsNullOrEmpty(network.RoomAddress))
                {
                    GUIUtility.systemCopyBuffer = network.RoomAddress;
                    network.RoomCodeCopied = true;
                }
                break;
            case GameInputCommandType.QuitFromGame:
                if (network.Online) network.Leave();
                Application.Quit();
                break;
        }
    }
}
