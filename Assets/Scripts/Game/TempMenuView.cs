using UnityEngine;

namespace Assets.Scripts
{
    // 임시 메뉴와 상태 글(IMGUI). 네트워크를 확인하려고 만든 화면이고 정식 UI가 생기면 지운다(DP는 Prefab 화면 + Presenter, DP D-47).
    // 버튼은 DP와 같이 명령(GameInputCommand)을 큐에 넣기만 하고 처리는 명령 처리기가 한다.
    // 타이틀: 싱글·멀티 고르기, 게임 만들기, 방 코드나 주소로 참가. 플레이 중: 네트워크 상태, 방 코드, 자동 포트 포워딩, 사람 목록, 타이틀로.
    // 글은 번역 표가 없어 한국어로 적었고, 네트워크의 끝난 이유는 키(KEY_UI_Net_*)를 그대로 보인다.
    public sealed class TempMenuView : MonoBehaviour
    {
        public const float Width = 460f, Height = 340f;

        public GameSession Session;

        private void OnGUI()
        {
            var main = Main.Instance;
            if (Session == null || main == null || !main.IsInitialized) return;
            var net = main.Network;
            var menu = main.UI.GameMenu;
            GUILayout.BeginArea(new Rect(10f, 10f, Width, Height), GUI.skin.box);
            if (Session.Mode == SessionMode.Title) DrawTitle(main, net, menu);
            else DrawGame(main, net);
            GUILayout.EndArea();
        }

        private void DrawTitle(Main main, GameNetworkSystem net, GameMenuState menu)
        {
            GUILayout.Label("햄스터 (임시 타이틀)");
            if (net.IsClient)
            {
                GUILayout.Label(net.State == NetState.Loading ? $"판을 받는 중 {Mathf.RoundToInt(net.LoadProgress * 100f)}%" : "접속하는 중...");
                if (GUILayout.Button("취소")) Send(main, GameInputCommandType.CancelJoin);
                return;
            }
            if (net.State == NetState.Closing)
            {
                GUILayout.Label("연결을 끝내는 중...");
                return;
            }
            if (GUILayout.Button(menu.Session == SessionKind.Single ? "판 종류: 싱글 (눌러서 멀티로)" : "판 종류: 멀티 - 방을 연다 (눌러서 싱글로)")) Send(main, GameInputCommandType.ToggleSessionType);
            if (GUILayout.Button("게임 만들기")) Send(main, GameInputCommandType.CreateGame);
            GUILayout.Space(8f);
            GUILayout.Label("참가: 방 코드 또는 주소:포트 (같은 PC는 127.0.0.1:7777)");
            menu.JoinAddress = GUILayout.TextField(menu.JoinAddress ?? "", 40);
            if (GUILayout.Button("참가")) Send(main, new GameInputCommand(GameInputCommandType.JoinGame) { Text = menu.JoinAddress });
            if (!string.IsNullOrEmpty(menu.JoinError)) GUILayout.Label("참가하지 못했습니다: " + menu.JoinError);
            if (!string.IsNullOrEmpty(net.EndReasonKey)) GUILayout.Label("끝난 이유: " + net.EndReasonKey);
        }

        private void DrawGame(Main main, GameNetworkSystem net)
        {
            var sim = Session.Sim;
            GUILayout.Label($"네트워크: {net.State} / 세대 {net.Epoch} / 틱 {(sim != null ? sim.State.Tick : 0)}" + (net.IsClient ? $" / 밀린 틱 {net.QueuedTicks}" : "") + (net.Resyncing ? " / 다시 맞추는 중" : ""));
            if (net.Online && !string.IsNullOrEmpty(net.RoomAddress))
            {
                GUILayout.Label("방 코드: " + net.RoomAddress + (net.RoomCodeCopied ? " (복사됨)" : "") + "  /  " + net.RoomEndpoint);
                if (net.IsHost && GUILayout.Button("방 코드 복사")) Send(main, GameInputCommandType.CopyGameRoomCode);
            }
            if (net.Online) GUILayout.Label(PortText(net));
            if (sim != null)
                foreach (var p in sim.State.Players)
                {
                    string who = p.Id == Session.LocalPlayerId ? " (나)" : "";
                    string status = p.Present ? "" : p.ReserveTimer > 0f ? $" - 끊김, 자리 맡아 둠 {Mathf.CeilToInt(p.ReserveTimer)}초" : " - 빈 자리";
                    GUILayout.Label($"플레이어 {p.Id + 1}{who}{status}");
                }
            if (net.HostChangedSlot >= 0) GUILayout.Label($"호스트가 플레이어 {net.HostChangedSlot + 1}로 바뀌었습니다.");
            GUILayout.Label("화면 클릭: 조작 / Esc: 마우스 풀기 / 왼쪽 Shift: 1인칭·3인칭");
            if (GUILayout.Button("타이틀로")) Send(main, GameInputCommandType.ReturnToTitle);
        }

        // 자동 포트 포워딩의 진행을 글로.
        private string PortText(GameNetworkSystem net)
        {
            string role = net.IsHost ? "" : " (내가 호스트를 이어받을 때 쓴다)";
            switch (net.PortStatus)
            {
                case NetPortStatus.Working: return "자동 포트 포워딩: 공유기에 요청하는 중..." + (net.IsHost ? " 지금 방 코드는 같은 네트워크용이다" : "");
                case NetPortStatus.Open: return "자동 포트 포워딩: 열림. 인터넷에서 들어올 수 있다" + role;
                case NetPortStatus.Failed:
                    string why = net.PortFail == NetPortFail.NoRouter ? "공유기가 답하지 않음(UPnP 꺼짐?)" : net.PortFail == NetPortFail.NotPublic ? "바깥 주소가 공인 IP가 아님(공유기 두 겹·통신사 공유망)" : "공유기가 거절";
                    return $"자동 포트 포워딩: 실패 - {why}. 같은 네트워크에서만 들어올 수 있다. 인터넷으로 하려면 공유기에서 UDP 포트 {net.ListenPort}를 이 PC로 연다" + role;
                default: return "자동 포트 포워딩: 하지 않음";
            }
        }

        private void Send(Main main, GameInputCommandType type) => main.Input.Enqueue(new GameInputCommand(type));
        private void Send(Main main, GameInputCommand command) => main.Input.Enqueue(command);
    }
}
