using UnityEngine;

namespace Assets.Scripts
{
    // 호스트: 참가자가 보낸 위치·시선을 틱 묶음에 넣기 전에 검사한다(DP D-127). 이동은 클라이언트 권한이라 막지 않으면 순간이동·속도 조작·
    // NaN 좌표가 그대로 모두의 판에 들어간다. 검사를 통과하지 못한 위치는 판의 지금 위치로 바꾼다(그 틱은 움직이지 않은 것으로 본다).
    // 참가자 화면은 판 위치와 오래 멀어지면 판 위치로 돌아간다(GameSession.PullToSim).
    // - 값: 위치·시선이 유한한 수여야 한다. 아니면 시선도 판의 값으로 바꾼다.
    // - 범위: 맵을 감싼 상자(GameSim.World, 여유 WorldMargin) 안이어야 한다.
    // - 거리: 마지막으로 통과한 때부터 흐른 시간 × 최대 속도(달리기 × MoveSpeedRatio) + MoveSlack 안이어야 한다.
    //   아래로 떨어지는 것은 세지 않는다. 시간은 MoveBudgetSeconds까지만 쌓는다(오래 끊겼다 와도 먼 곳으로 뛰지 못한다).
    // - 정당한 순간이동: 내 출발 자리 근처는 거리를 보지 않는다. 텔레포트·날려 보내기 같은 규칙이 생기면 그 도착 자리를 여기에 더한다(DP는 발판·부활·넉백을 더했다).
    public sealed class NetMoveGuard
    {
        // input을 고쳐 돌려준다. 고쳤으면 true.
        public bool Check(GameSim sim, SimPlayer p, NetPeer peer, ref NetInput input, float now)
        {
            bool fixedLook = false;
            if (!Finite(input.YawDeg) || !Finite(input.PitchDeg))
            {
                input.YawDeg = p.YawDeg;
                input.PitchDeg = p.PitchDeg;
                fixedLook = true;
            }
            var world = sim.World;
            world.Expand(new Vector3(NetProtocol.WorldMargin * 2f, 0f, NetProtocol.WorldMargin * 2f));
            var to = input.Position;
            string why = null;
            if (!Finite(to.x) || !Finite(to.y) || !Finite(to.z)) why = "값";
            else if (!world.Contains(to)) why = "범위";
            else if (!Reachable(sim, p, peer, to, now)) why = "거리";
            if (why == null)
            {
                peer.MoveOkAt = now;
                return fixedLook;
            }
            input.Position = p.Position;
            peer.MoveRejects++;
            if (now >= peer.MoveLogAt)
            {
                peer.MoveLogAt = now + 5f;
                Debug.LogWarning($"참가자 {peer.Slot + 1}의 위치를 받지 않았습니다({why}, 누적 {peer.MoveRejects}번): {to} (판 위치 {p.Position})");
            }
            return true;
        }

        private bool Reachable(GameSim sim, SimPlayer p, NetPeer peer, Vector3 to, float now)
        {
            var from = p.Position;
            float dx = to.x - from.x, dz = to.z - from.z, up = Mathf.Max(0f, to.y - from.y);
            float distance = Mathf.Sqrt(dx * dx + dz * dz + up * up);
            float elapsed = Mathf.Clamp(now - peer.MoveOkAt, 0f, NetProtocol.MoveBudgetSeconds);
            float speed = sim.RunSpeed * NetProtocol.MoveSpeedRatio;
            if (distance <= speed * elapsed + NetProtocol.MoveSlack) return true;
            float near = NetProtocol.JumpArrivalRadius;
            return (to - sim.SpawnPoint(p.Id)).sqrMagnitude <= near * near;
        }

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
