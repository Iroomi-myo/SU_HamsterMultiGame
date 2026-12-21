using System;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Assets.Scripts
{
    // 주소와 포트를 다루는 도우미(직접 IP 접속). IPv4만 쓴다.
    public static class NetAddress
    {
        public const ushort DefaultPort = 7777;   // 호스트가 먼저 써 보는 포트(UDP). 쓰는 중이면 다음 번호로 간다
        public const int PortTries = 20;

        public static bool TryParseIPv4(string text, out IPAddress ip)
        {
            ip = null;
            if (string.IsNullOrEmpty(text) || text.Split('.').Length != 4) return false;
            return IPAddress.TryParse(text, out ip) && ip.AddressFamily == AddressFamily.InterNetwork;
        }

        // 공유기 안쪽이나 내 PC에서만 통하는 주소인가(인터넷에서 이 주소로는 못 들어온다).
        // 127/8, 10/8, 172.16/12, 192.168/16, 169.254/16(자동 주소), 100.64/10(통신사 공유망).
        public static bool IsPrivate(string address)
        {
            if (!TryParseIPv4(address, out var ip)) return true;
            var b = ip.GetAddressBytes();
            if (b[0] == 127 || b[0] == 10 || b[0] == 0) return true;
            if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;
            if (b[0] == 192 && b[1] == 168) return true;
            if (b[0] == 169 && b[1] == 254) return true;
            if (b[0] == 100 && b[1] >= 64 && b[1] <= 127) return true;
            return false;
        }

        // 이 PC가 공유기 안쪽에서 쓰는 주소. 바깥으로 나가는 길의 주소를 묻고(패킷은 보내지 않는다), 길이 없으면 켜진 랜카드의 첫 주소, 그것도 없으면 127.0.0.1.
        public static string LocalLanAddress()
        {
            try
            {
                using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    socket.Connect("8.8.8.8", 53);
                    if (socket.LocalEndPoint is IPEndPoint local && !IPAddress.IsLoopback(local.Address)) return local.Address.ToString();
                }
            }
            catch (Exception)
            {
            }
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
                        if (unicast.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(unicast.Address)) return unicast.Address.ToString();
                }
            }
            catch (Exception)
            {
            }
            return "127.0.0.1";
        }

        // first부터 차례로 비어 있는 UDP 포트를 찾는다. 없으면 0.
        public static ushort FreeUdpPort(ushort first, int tries)
        {
            for (int i = 0; i < tries && first + i <= ushort.MaxValue; i++)
            {
                ushort port = (ushort)(first + i);
                if (IsUdpPortFree(port)) return port;
            }
            return 0;
        }

        // 운영체제가 골라 주는 비어 있는 UDP 포트. 못 구하면 0.
        public static ushort AnyFreeUdpPort()
        {
            try
            {
                using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    socket.Bind(new IPEndPoint(IPAddress.Any, 0));
                    return (ushort)((IPEndPoint)socket.LocalEndPoint).Port;
                }
            }
            catch (Exception)
            {
                return 0;
            }
        }

        private static bool IsUdpPortFree(ushort port)
        {
            try
            {
                using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    socket.ExclusiveAddressUse = true;
                    socket.Bind(new IPEndPoint(IPAddress.Any, port));
                    return true;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        // "1.2.3.4", "1.2.3.4:7777", "localhost", "localhost:7777"을 읽는다. 포트가 없으면 DefaultPort.
        public static bool TryParseEndpoint(string text, out string address, out ushort port)
        {
            address = null;
            port = DefaultPort;
            if (string.IsNullOrEmpty(text)) return false;
            text = text.Trim();
            int colon = text.LastIndexOf(':');
            string host = colon >= 0 ? text.Substring(0, colon) : text;
            if (colon >= 0 && (!ushort.TryParse(text.Substring(colon + 1), out port) || port == 0)) return false;
            if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)) host = "127.0.0.1";
            if (!TryParseIPv4(host, out var ip)) return false;
            address = ip.ToString();
            return true;
        }
    }
}
