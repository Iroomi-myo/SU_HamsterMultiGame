using System;
using System.Collections.Generic;

namespace Assets.Scripts
{
    // 호스트가 사라졌을 때 새 호스트 후보의 순서. 판 상태와 명단(주소)만으로 정하므로 모두 같은 순서가 나온다.
    // - 먼저: 다른 사람이 붙을 수 있는 후보를 판 번호 순서로. 붙을 수 있다는 것은 자동 포트 포워딩이 됐거나(HasExternal),
    //   남은 사람이 모두 호스트에 안쪽 주소로 붙어 있던 경우(모두 같은 네트워크라 안쪽 주소로 붙는다)다.
    // - 다음: 나머지를 판 번호 순서로(붙지 못할 수 있지만 다른 방법이 없을 때 해 본다).
    public static class NetCandidates
    {
        public static List<int> Order(GameState state, int excludeSlot, Func<string, NetEndpointInfo?> endpointOf)
        {
            bool allPrivate = true;
            foreach (var p in state.Players)
            {
                if (!p.Present || p.Id == excludeSlot || p.Token == null) continue;
                var info = endpointOf(p.Token);
                if (!info.HasValue || !info.Value.JoinedPrivately) allPrivate = false;
            }
            var first = new List<int>();
            var rest = new List<int>();
            foreach (var p in state.Players)
            {
                if (!p.Present || p.Id == excludeSlot || p.Token == null) continue;
                var info = endpointOf(p.Token);
                bool reachable = info.HasValue && (info.Value.HasExternal || (allPrivate && !string.IsNullOrEmpty(info.Value.LanAddress)));
                (reachable ? first : rest).Add(p.Id);
            }
            first.AddRange(rest);
            return first;
        }

        // 내가(mine) 그 후보(target)에 붙을 때 쓸 주소. 둘 다 호스트에 안쪽 주소로 붙어 있었으면 같은 네트워크이므로 안쪽 주소를 쓴다
        // (같은 공유기 안에서 바깥 주소로 돌아 들어오는 것은 막는 공유기가 많다). 붙을 주소가 없으면 false.
        public static bool AddressFor(NetEndpointInfo mine, NetEndpointInfo target, out string address, out ushort port)
        {
            bool sameNetwork = mine.JoinedPrivately && target.JoinedPrivately;
            if (target.HasExternal && !sameNetwork)
            {
                address = target.ExternalAddress;
                port = target.ExternalPort;
                return true;
            }
            address = target.LanAddress;
            port = target.LanPort;
            if (!string.IsNullOrEmpty(address) && port != 0) return true;
            address = target.ExternalAddress;
            port = target.ExternalPort;
            return target.HasExternal;
        }
    }
}
