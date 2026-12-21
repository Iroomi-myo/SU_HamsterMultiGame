using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts
{
    // 한 판의 시뮬레이션(DP D-36, D-41). 순수 C#이고 고정 틱(30Hz)으로 Step한다. 모두가 같은 명령을 같은 순서로 Step해 같은 상태가 된다(DP D-51).
    // 지금은 네트워크가 쓰는 뼈대만 있다: 참가·나가기·끊김(자리 맡아 두기)·돌아오기, 입력(위치·시선·주 행동).
    // 상하차와 미니게임 규칙은 정해지면 DP처럼 시스템 클래스로 나눠 Step에서 차례로 부른다.
    // 지킬 것(판이 어긋나지 않게): 난수는 State.Random만, 시간은 TickDt만, 사전을 돌 때는 키 순서로, 화면·Unity 시간(Time.*)은 읽지 않는다.
    public sealed class GameSim
    {
        public const int DefaultMaxPlayers = 3;       // 1~3인(햄스터 허브 P-02)

        public GameState State;
        public float TickDt = 1f / 30f;               // DP와 같은 30Hz
        public int MaxPlayers = DefaultMaxPlayers;
        public float ReconnectSeconds = 120f;         // 끊긴 자리를 맡아 두는 초. AI가 정한 임시값이다(DP는 시트 Config Net.ReconnectSeconds)
        public float RunSpeed = 6f;                   // 위치 검사(NetMoveGuard)의 기준 속도(m/s). PlayerController.RunSpeed와 맞춘다. AI가 정한 임시값
        public Bounds World = new Bounds(Vector3.zero, new Vector3(200f, 120f, 200f));   // 맵을 감싼 상자. 맵이 생기면 맵에서 정한다. 임시값

        public GameSim(int players, int seed)
        {
            int count = Mathf.Clamp(players, 1, MaxPlayers);
            State = new GameState { Seed = seed, PlayerCount = count, Random = new SimRandom(unchecked((uint)seed)) };
            for (int i = 0; i < count; i++) State.Players.Add(NewPlayer(i));
        }

        // 출발 자리. 번호마다 2m씩 옆으로 선다. 맵이 생기면 맵의 출발 자리로 바꾼다(임시값).
        public Vector3 SpawnPoint(int id) => new Vector3((id - (MaxPlayers - 1) * 0.5f) * 2f, 0f, 0f);
        public float SpawnYawDeg => 0f;

        private SimPlayer NewPlayer(int id) => new SimPlayer { Id = id, Position = SpawnPoint(id), YawDeg = SpawnYawDeg };

        // ---------- 한 틱 ----------

        public void Step(IReadOnlyList<SimCommand> commands)
        {
            State.Events.Clear();
            // 참가·나가기를 먼저 한다.
            bool roster = false;
            foreach (var cmd in commands)
            {
                if (cmd.Type == SimCommandType.Join)
                {
                    roster |= Join(cmd.Key) >= 0;
                }
                else if (cmd.Type == SimCommandType.Leave && cmd.PlayerId >= 0 && cmd.PlayerId < State.Players.Count)
                {
                    var leaving = State.Players[cmd.PlayerId];
                    if (leaving.Present) Leave(leaving);
                    else if (leaving.ReserveTimer > 0f) leaving.ReserveTimer = TickDt * 0.5f;   // 맡아 둔 자리도 이번 틱에 비운다
                    roster = true;
                }
                else if (cmd.Type == SimCommandType.Disconnect && cmd.PlayerId >= 0 && cmd.PlayerId < State.Players.Count && State.Players[cmd.PlayerId].Present)
                {
                    Disconnect(State.Players[cmd.PlayerId], ReconnectSeconds);
                    roster = true;
                }
            }
            foreach (var p in State.Players) UpdateReserve(p);
            if (roster) UpdatePlayerCount();

            foreach (var cmd in commands)
            {
                if (cmd.PlayerId < 0 || cmd.PlayerId >= State.Players.Count) continue;
                var p = State.Players[cmd.PlayerId];
                if (!p.Present) continue;
                switch (cmd.Type)
                {
                    case SimCommandType.Input:
                        p.Position = cmd.Position;
                        p.YawDeg = cmd.YawDeg;
                        p.PitchDeg = cmd.PitchDeg;
                        p.Attack = cmd.Attack;
                        break;
                    case SimCommandType.Action:
                        // 아직 규칙이 없다. 사건으로만 알린다.
                        State.Events.Add(new SimEvent { Type = SimEventType.PlayerAction, PlayerId = p.Id, Key = cmd.Key });
                        break;
                }
            }
            State.Tick++;
        }

        // ---------- 참가·나가기(DP PlayerLifeSystem) ----------

        // 진행 중인 판에 들어온다. 같은 토큰으로 맡아 둔 자리가 있으면 그 자리로 돌아온다(PlayerReturned).
        // 아니면 비어 있는 자리(나간 플레이어의 번호, 맡아 둔 자리는 빼고)를 먼저 쓰고, 없으면 새 번호를 연다. 자리가 없으면(최대 인원) -1.
        // token: 들어온 사람을 알아보는 값(참가 토큰). PlayerJoined 사건의 Key로 돌려준다.
        private int Join(string token)
        {
            var already = token == null ? null : State.Players.Find(x => x.Present && x.Token == token);
            if (already != null)
            {
                State.Events.Add(new SimEvent { Type = SimEventType.PlayerReturned, PlayerId = already.Id, Key = token, To = already.Position, Amount = already.YawDeg });
                return already.Id;   // 이미 판에 있다(같은 토큰이 두 번 들어오지 않게)
            }
            var held = token == null ? null : State.Players.Find(x => !x.Present && x.ReserveTimer > 0f && x.Token == token);
            if (held != null)
            {
                held.Present = true;
                held.ReserveTimer = 0f;
                State.Events.Add(new SimEvent { Type = SimEventType.PlayerReturned, PlayerId = held.Id, Key = token, To = held.Position, Amount = held.YawDeg });
                return held.Id;
            }
            SimPlayer p = State.Players.Find(x => !x.Present && x.ReserveTimer <= 0f);
            if (p == null)
            {
                if (State.Players.Count >= MaxPlayers) return -1;
                p = NewPlayer(State.Players.Count);
                State.Players.Add(p);
            }
            else
            {
                int id = p.Id;
                p = NewPlayer(id);
                State.Players[id] = p;
            }
            p.Token = token;
            State.Events.Add(new SimEvent { Type = SimEventType.PlayerJoined, PlayerId = p.Id, Key = token, To = p.Position, Amount = p.YawDeg });
            return p.Id;
        }

        // 연결이 끊겼다. 자리를 seconds 동안 맡아 둔다. 판에서는 나간 것처럼 보인다.
        private void Disconnect(SimPlayer p, float seconds)
        {
            if (!p.Present) return;
            p.Present = false;
            p.Attack = false;
            p.ReserveTimer = Mathf.Max(seconds, TickDt);
            State.Events.Add(new SimEvent { Type = SimEventType.PlayerDisconnected, PlayerId = p.Id, Amount = p.ReserveTimer });
        }

        // 맡아 둔 자리의 시간을 센다. 다 되면 자리를 비운다.
        private void UpdateReserve(SimPlayer p)
        {
            if (p.Present || p.ReserveTimer <= 0f) return;
            p.ReserveTimer -= TickDt;
            if (p.ReserveTimer > 0f) return;
            p.ReserveTimer = 0f;
            p.Token = null;
            State.Events.Add(new SimEvent { Type = SimEventType.PlayerLeft, PlayerId = p.Id, To = p.Position });
        }

        // 판에서 나간다. 자리는 다음에 들어오는 사람이 쓴다.
        private void Leave(SimPlayer p)
        {
            if (!p.Present) return;
            p.Token = null;
            p.ReserveTimer = 0f;
            p.Present = false;
            p.Attack = false;
            State.Events.Add(new SimEvent { Type = SimEventType.PlayerLeft, PlayerId = p.Id, To = p.Position });
        }

        // 판 상태를 통째로 바꾼다(중간 참가 스냅샷, 어긋나서 다시 받은 판, 새 호스트의 판).
        public void RestoreState(GameState state)
        {
            State = state;
        }

        private void UpdatePlayerCount()
        {
            int count = 0;
            foreach (var p in State.Players) if (p.Present) count++;
            State.PlayerCount = Mathf.Clamp(count, 1, MaxPlayers);
        }
    }
}
