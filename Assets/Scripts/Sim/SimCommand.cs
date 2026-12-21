using UnityEngine;

namespace Assets.Scripts
{
    // 시뮬레이션이 받는 명령. 입력과 UI는 이 명령만 만든다. 네트워크에서는 호스트가 틱마다 모든 명령을 모아 모두에게 보내고,
    // 모두가 같은 순서로 Step한다(DP D-51). 참가·나가기도 명령이라 모두 같은 틱에 같은 자리를 쓴다.
    public struct SimCommand
    {
        public SimCommandType Type;
        public int PlayerId;
        // Input
        public Vector3 Position;  // 클라이언트의 CharacterController 위치를 그대로 쓴다(DP D-36: 이동은 클라이언트 권한)
        public float YawDeg, PitchDeg;
        public bool Attack;       // 주 행동(마우스 왼쪽)을 누르고 있는지
        public bool Interact;     // E를 이번 틱에 눌렀는지
        public bool InteractHeld; // E를 누르고 있는지
        // Join, Action
        public string Key;

        public static SimCommand Input(int playerId, Vector3 position, float yaw, float pitch, bool attack, bool interact, bool interactHeld) =>
            new SimCommand { Type = SimCommandType.Input, PlayerId = playerId, Position = position, YawDeg = yaw, PitchDeg = pitch, Attack = attack, Interact = interact, InteractHeld = interactHeld };
        public static SimCommand Join(string token) => new SimCommand { Type = SimCommandType.Join, PlayerId = -1, Key = token };
        public static SimCommand Leave(int playerId) => new SimCommand { Type = SimCommandType.Leave, PlayerId = playerId };
        public static SimCommand Disconnect(int playerId) => new SimCommand { Type = SimCommandType.Disconnect, PlayerId = playerId };
        public static SimCommand Action(int playerId, string key) => new SimCommand { Type = SimCommandType.Action, PlayerId = playerId, Key = key };
    }
}
