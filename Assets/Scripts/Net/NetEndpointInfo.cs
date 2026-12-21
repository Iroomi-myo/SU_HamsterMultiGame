using Unity.Netcode;

namespace Assets.Scripts
{
    // 한 사람이 호스트가 되면 다른 사람이 붙을 주소. 참가자가 호스트에 알리고(HM.Endpoint), 호스트가 명단(HM.Roster)에 실어 모두에게 돌린다.
    // 호스트가 사라지면 남은 사람들이 이 주소로 새 호스트에 붙는다(NetMigrator, NetCandidates).
    public struct NetEndpointInfo
    {
        public bool HasExternal;          // 자동 포트 포워딩이 되어 인터넷에서 ExternalAddress:ExternalPort로 들어올 수 있다
        public string ExternalAddress;
        public ushort ExternalPort;
        public string LanAddress;         // 공유기 안쪽 주소. 같은 네트워크(같은 PC 포함)에서는 이 주소로 붙는다
        public ushort LanPort;
        public bool JoinedPrivately;      // 이 사람은 호스트에 안쪽 주소로 붙었다(호스트와 같은 네트워크에 있다)

        public void Write(FastBufferWriter w)
        {
            w.WriteValueSafe(HasExternal);
            w.WriteValueSafe(ExternalAddress ?? "");
            w.WriteValueSafe(ExternalPort);
            w.WriteValueSafe(LanAddress ?? "");
            w.WriteValueSafe(LanPort);
            w.WriteValueSafe(JoinedPrivately);
        }

        public static NetEndpointInfo Read(FastBufferReader r)
        {
            var info = new NetEndpointInfo();
            r.ReadValueSafe(out info.HasExternal);
            r.ReadValueSafe(out info.ExternalAddress);
            r.ReadValueSafe(out info.ExternalPort);
            r.ReadValueSafe(out info.LanAddress);
            r.ReadValueSafe(out info.LanPort);
            r.ReadValueSafe(out info.JoinedPrivately);
            return info;
        }

        // 받은 값이 주소 모양인지 본다(남이 보낸 값이다). 아니면 그 칸을 비운다.
        public void Sanitize()
        {
            if (!NetAddress.TryParseIPv4(ExternalAddress, out _) || ExternalPort == 0 || NetAddress.IsPrivate(ExternalAddress))
            {
                HasExternal = false;
                ExternalAddress = "";
                ExternalPort = 0;
            }
            if (!NetAddress.TryParseIPv4(LanAddress, out _) || LanPort == 0)
            {
                LanAddress = "";
                LanPort = 0;
            }
        }
    }
}
