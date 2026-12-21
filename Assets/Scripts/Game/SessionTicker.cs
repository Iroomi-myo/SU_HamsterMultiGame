using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts
{
    // 한 판의 고정 틱 진행(DP D-36, D-51, D-81). DP의 SessionTicker와 같은 흐름이다.
    // - 혼자이거나 호스트: 프레임 시간을 모아 틱마다 내 입력을 명령으로 넣고 Step한다. 호스트면 참가자들의 명령을 더해 Step하고 그 묶음을 보낸다.
    // - 참가자: 틱마다 입력을 호스트로 보내고, 받은 틱 묶음을 일정한 속도로 꺼내 Step한다(NetPlayout, DP D-55).
    // Step 뒤의 사건은 GameSession.FrameEvents에 모은다.
    // DP에 있는 내 맞힘 예측(HitPrediction)과 사건을 1인칭에 바로 적용하기(넉백·부활)는 그런 규칙이 생기면 AfterStep에 더한다.
    public sealed class SessionTicker
    {
        private const int _maxStepsPerFrame = 5;

        public NetPlayout Playout = new NetPlayout();         // 참가자: 받은 틱을 모아 일정하게 꺼낸다(DP D-55)

        private GameSession _session;
        private List<SimCommand> _queue = new List<SimCommand>();
        private float _accumulator;

        public SessionTicker(GameSession session)
        {
            _session = session;
        }

        // 판 명령(Action). 참가자면 호스트로 보내고, 호스트가 다음 틱 묶음에 넣어 모두에게 적용한다.
        public void Enqueue(SimCommand command, GameNetworkSystem net)
        {
            if (net != null && net.IsClient) net.SendCommand(command);
            else _queue.Add(command);
        }

        // 새 판이나 다시 받은 판에서 시간을 처음부터 센다.
        public void Reset()
        {
            _accumulator = 0f;
            Playout.Reset(Time.realtimeSinceStartup);
        }

        // 한 프레임. 밀린 틱을 진행하고 보간 비율(GameSession.Alpha)을 정한다.
        public void Advance(GameSession.LocalInput input, GameNetworkSystem net)
        {
            var session = _session;
            var sim = session.Sim;
            bool client = net != null && net.IsClient;
            _accumulator = session.Paused ? 0f : _accumulator + Time.deltaTime;
            int steps = 0;
            while (_accumulator >= sim.TickDt && steps < _maxStepsPerFrame)
            {
                _accumulator -= sim.TickDt;
                steps++;
                if (client) SendInput(input, net);
                else Tick(input, net);
            }
            if (steps == _maxStepsPerFrame) _accumulator = 0f;   // 멈췄다 돌아오면 밀린 틱을 버린다
            if (client) ApplyHostTicks(net);
            session.Alpha = client ? Playout.Alpha(sim.TickDt) : Mathf.Clamp01(_accumulator / sim.TickDt);
        }

        // 혼자이거나 호스트일 때 한 틱.
        private void Tick(GameSession.LocalInput input, GameNetworkSystem net)
        {
            var session = _session;
            var player = session.Player;
            bool interact = input.TakeInteractPressed();
            if (player != null)
                _queue.Add(SimCommand.Input(session.LocalPlayerId, player.transform.position, player.YawDeg, player.PitchDeg, input.Attack, interact, input.InteractHeld));
            bool hosting = net != null && net.IsHost;
            if (hosting) net.HostBeforeStep(session.Sim, _queue);
            session.Sim.Step(_queue);
            if (hosting) net.HostAfterStep(session.Sim, _queue);
            _queue.Clear();
            AfterStep();
        }

        // 참가자: 이번 틱 입력을 호스트로 보낸다. 내 Step은 호스트의 틱 묶음이 오면 한다(ApplyHostTicks).
        private void SendInput(GameSession.LocalInput input, GameNetworkSystem net)
        {
            var player = _session.Player;
            bool interact = input.TakeInteractPressed();
            if (player != null)
                net.SendInput(player.transform.position, player.YawDeg, player.PitchDeg, input.Attack, interact, input.InteractHeld, _session.Local == null);
        }

        // 참가자: 받은 틱 묶음으로 Step한다. 몇 개를 모아 두고 일정한 속도로 꺼낸다(NetPlayout, DP D-55).
        private void ApplyHostTicks(GameNetworkSystem net)
        {
            var sim = _session.Sim;
            int apply = Playout.Advance(net.QueuedTicks, Time.deltaTime, sim.TickDt, Time.realtimeSinceStartup);
            for (int i = 0; i < apply; i++)
            {
                if (!net.TryTakeTick(out var bundle)) break;
                if (!net.CheckHash(sim, bundle)) break;
                sim.Step(bundle.Commands);
                AfterStep();
            }
        }

        // 참가자: 호스트를 잃었다. 받아 두고 아직 Step하지 않은 틱 묶음을 모두 Step한다(호스트 이전 때 잃는 진행을 줄인다, DP D-127).
        public void Drain(GameNetworkSystem net)
        {
            var sim = _session.Sim;
            while (net.TryTakeTick(out var bundle))
            {
                if (!net.CheckHash(sim, bundle)) break;
                sim.Step(bundle.Commands);
                AfterStep();
            }
        }

        private void AfterStep()
        {
            var session = _session;
            foreach (var e in session.Sim.State.Events) session.FrameEvents.Add(e);
        }
    }
}
