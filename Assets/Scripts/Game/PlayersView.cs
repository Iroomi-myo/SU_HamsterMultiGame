using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts
{
    // 다른 사람의 몸을 그린다(DP PlayersView의 자리). 판 상태를 읽기만 한다. 모델이 없어 캡슐을 쓴다(임시).
    // 판의 위치는 틱마다 바뀌므로 그린 자리를 판의 자리로 부드럽게 끌어당긴다.
    public sealed class PlayersView : MonoBehaviour
    {
        public GameSession Session;

        private Dictionary<int, Transform> _bodies = new Dictionary<int, Transform>();
        private List<int> _gone = new List<int>();

        private void LateUpdate()
        {
            var session = Session;
            var sim = session != null ? session.Sim : null;
            _gone.Clear();
            foreach (var pair in _bodies)
                if (sim == null || pair.Key >= sim.State.Players.Count || !sim.State.Players[pair.Key].Present || pair.Key == session.LocalPlayerId) _gone.Add(pair.Key);
            foreach (int id in _gone)
            {
                Destroy(_bodies[id].gameObject);
                _bodies.Remove(id);
            }
            if (sim == null || session.Mode != SessionMode.Playing) return;
            foreach (var p in sim.State.Players)
            {
                if (!p.Present || p.Id == session.LocalPlayerId) continue;
                var target = p.Position + Vector3.up * BodyHeight * 0.5f;
                if (!_bodies.TryGetValue(p.Id, out var body))
                {
                    body = Create(p.Id);
                    body.position = target;
                    _bodies[p.Id] = body;
                }
                float pull = 1f - Mathf.Exp(-Time.deltaTime * 15f);
                body.position = (body.position - target).sqrMagnitude > 64f ? target : Vector3.Lerp(body.position, session.Smooth(body.position, target), pull);
                body.rotation = Quaternion.Slerp(body.rotation, Quaternion.Euler(0f, p.YawDeg, 0f), pull);
            }
        }

        public const float BodyHeight = 0.6f;   // 임시값. PlayerController의 CharacterController 높이와 맞춘다

        private Transform Create(int id)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "Player " + (id + 1);
            Destroy(go.GetComponent<Collider>());   // 내 CharacterController가 보간 중인 몸에 밀리지 않게
            go.transform.SetParent(transform, false);
            go.transform.localScale = new Vector3(BodyHeight * 0.7f, BodyHeight * 0.5f, BodyHeight * 0.7f);
            return go.transform;
        }

        private void OnDestroy()
        {
            foreach (var body in _bodies.Values)
                if (body != null) Destroy(body.gameObject);
            _bodies.Clear();
        }
    }
}
