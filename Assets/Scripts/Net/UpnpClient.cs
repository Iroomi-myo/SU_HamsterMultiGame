using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace Assets.Scripts
{
    // 공유기에 포트를 열어 달라고 요청한다(UPnP IGD). 모든 함수가 네트워크를 기다리므로 NetPortMapper가 배경 스레드에서만 부른다. Unity API는 쓰지 않는다.
    // 순서: 공유기 찾기(SSDP, UDP 멀티캐스트 239.255.255.250:1900) → 기기 설명(XML)에서 WAN 연결 서비스의 제어 주소 찾기 → SOAP으로 요청.
    // 쓰는 요청: AddPortMapping(열기), DeletePortMapping(닫기), GetExternalIPAddress(바깥 주소).
    // 공유기에서 UPnP가 꺼져 있거나 공유기가 없으면 찾기에서 실패한다. NAT-PMP·PCP는 쓰지 않는다.
    public sealed class UpnpClient
    {
        public string ControlUrl;      // 찾은 공유기의 제어 주소
        public string ServiceType;     // urn:schemas-upnp-org:service:WANIPConnection:1 등
        public string LocalAddress;    // 그 공유기와 이어진 내 안쪽 주소

        private const int HttpTimeoutMs = 3000;
        private static readonly string[] SearchTargets =
        {
            "urn:schemas-upnp-org:device:InternetGatewayDevice:1",
            "urn:schemas-upnp-org:service:WANIPConnection:1",
            "urn:schemas-upnp-org:service:WANIPConnection:2",
            "urn:schemas-upnp-org:service:WANPPPConnection:1",
        };

        // 공유기를 찾는다. timeoutMs 동안 응답을 기다린다.
        public bool Discover(int timeoutMs)
        {
            foreach (var local in LocalAddresses())
            {
                foreach (string location in Search(local, timeoutMs))
                {
                    if (!ReadDescription(location)) continue;
                    LocalAddress = local.ToString();
                    return true;
                }
            }
            return false;
        }

        private static List<IPAddress> LocalAddresses()
        {
            var list = new List<IPAddress>();
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
                        if (unicast.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(unicast.Address)) list.Add(unicast.Address);
                }
            }
            catch (Exception)
            {
            }
            // 바깥으로 나가는 길의 주소를 먼저 써 본다(가상 랜카드가 여럿이어도 진짜 공유기를 먼저 찾는다).
            if (NetAddress.TryParseIPv4(NetAddress.LocalLanAddress(), out var main))
            {
                list.RemoveAll(x => x.Equals(main));
                if (!IPAddress.IsLoopback(main)) list.Insert(0, main);
            }
            return list;
        }

        // 그 랜카드에서 찾기 요청을 보내고 응답의 LOCATION(기기 설명 주소)들을 모은다.
        private static List<string> Search(IPAddress local, int timeoutMs)
        {
            var found = new List<string>();
            try
            {
                using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    socket.Bind(new IPEndPoint(local, 0));
                    var target = new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900);
                    foreach (string st in SearchTargets)
                    {
                        byte[] request = Encoding.ASCII.GetBytes(
                            "M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: " + st + "\r\n\r\n");
                        socket.SendTo(request, target);
                        socket.SendTo(request, target);   // UDP라 잃어버릴 수 있어 두 번 보낸다
                    }
                    var buffer = new byte[4096];
                    var until = DateTime.UtcNow.AddMilliseconds(timeoutMs);
                    while (true)
                    {
                        int left = (int)(until - DateTime.UtcNow).TotalMilliseconds;
                        if (left <= 0) break;
                        socket.ReceiveTimeout = left;
                        EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                        int size;
                        try
                        {
                            size = socket.ReceiveFrom(buffer, ref from);
                        }
                        catch (SocketException)
                        {
                            break;   // 시간이 다 됐다
                        }
                        string location = Header(Encoding.ASCII.GetString(buffer, 0, size), "LOCATION");
                        if (location != null && !found.Contains(location))
                        {
                            found.Add(location);
                            until = DateTime.UtcNow.AddMilliseconds(Math.Min(left, 400));   // 하나 찾았으면 조금만 더 기다린다
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
            return found;
        }

        private static string Header(string response, string name)
        {
            foreach (string line in response.Split('\n'))
            {
                int colon = line.IndexOf(':');
                if (colon <= 0) continue;
                if (string.Equals(line.Substring(0, colon).Trim(), name, StringComparison.OrdinalIgnoreCase)) return line.Substring(colon + 1).Trim();
            }
            return null;
        }

        // 기기 설명에서 WAN 연결 서비스의 제어 주소를 찾는다.
        private bool ReadDescription(string location)
        {
            string xml;
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(location);
                request.Proxy = null;
                request.Timeout = HttpTimeoutMs;
                request.ReadWriteTimeout = HttpTimeoutMs;
                using (var response = request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                    xml = reader.ReadToEnd();
            }
            catch (Exception)
            {
                return false;
            }
            string baseUrl = Element(xml, "URLBase");
            if (string.IsNullOrEmpty(baseUrl)) baseUrl = location;
            string bestType = null, bestControl = null;
            int at = 0;
            while (true)
            {
                int start = xml.IndexOf("<service>", at, StringComparison.OrdinalIgnoreCase);
                if (start < 0) break;
                int end = xml.IndexOf("</service>", start, StringComparison.OrdinalIgnoreCase);
                if (end < 0) break;
                string block = xml.Substring(start, end - start);
                at = end + 1;
                string type = Element(block, "serviceType");
                string control = Element(block, "controlURL");
                if (type == null || control == null) continue;
                bool ip = type.IndexOf(":WANIPConnection:", StringComparison.OrdinalIgnoreCase) >= 0;
                bool ppp = type.IndexOf(":WANPPPConnection:", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!ip && !ppp) continue;
                if (bestType == null || ip)
                {
                    bestType = type;
                    bestControl = control;
                }
                if (ip) break;
            }
            if (bestType == null) return false;
            try
            {
                ControlUrl = new Uri(new Uri(baseUrl), bestControl).ToString();
            }
            catch (Exception)
            {
                return false;
            }
            ServiceType = bestType;
            return true;
        }

        // <name>값</name>의 값. 없으면 null. 이름 앞에 접두사가 붙은 태그(<u:name>)는 다루지 않는다(응답 인자는 접두사가 없다).
        private static string Element(string xml, string name)
        {
            int open = xml.IndexOf("<" + name + ">", StringComparison.OrdinalIgnoreCase);
            if (open < 0) return null;
            int from = open + name.Length + 2;
            int close = xml.IndexOf("</" + name + ">", from, StringComparison.OrdinalIgnoreCase);
            return close < 0 ? null : xml.Substring(from, close - from).Trim();
        }

        // 바깥 포트(UDP)를 내 안쪽 포트로 잇는다. leaseSeconds 뒤에 공유기가 스스로 지운다(0이면 지울 때까지). 실패하면 errorCode에 UPnP 오류 번호(모르면 -1).
        // 자주 보는 번호: 718 다른 기기가 그 포트를 쓰는 중, 725 기한 있는 것은 받지 않음(0으로 다시), 724 안팎 포트가 같아야 함.
        public bool AddMapping(ushort externalPort, ushort internalPort, string description, int leaseSeconds, out int errorCode)
        {
            string args =
                "<NewRemoteHost></NewRemoteHost>" +
                "<NewExternalPort>" + externalPort + "</NewExternalPort>" +
                "<NewProtocol>UDP</NewProtocol>" +
                "<NewInternalPort>" + internalPort + "</NewInternalPort>" +
                "<NewInternalClient>" + LocalAddress + "</NewInternalClient>" +
                "<NewEnabled>1</NewEnabled>" +
                "<NewPortMappingDescription>" + description + "</NewPortMappingDescription>" +
                "<NewLeaseDuration>" + leaseSeconds + "</NewLeaseDuration>";
            return Soap("AddPortMapping", args, out _, out errorCode);
        }

        public bool DeleteMapping(ushort externalPort)
        {
            string args =
                "<NewRemoteHost></NewRemoteHost>" +
                "<NewExternalPort>" + externalPort + "</NewExternalPort>" +
                "<NewProtocol>UDP</NewProtocol>";
            return Soap("DeletePortMapping", args, out _, out _);
        }

        // 공유기의 바깥 주소. 못 얻으면 null.
        public string ExternalAddress()
        {
            if (!Soap("GetExternalIPAddress", "", out string body, out _)) return null;
            string address = Element(body, "NewExternalIPAddress");
            return NetAddress.TryParseIPv4(address, out var ip) ? ip.ToString() : null;
        }

        private bool Soap(string action, string args, out string body, out int errorCode)
        {
            body = null;
            errorCode = -1;
            if (ControlUrl == null) return false;
            string envelope =
                "<?xml version=\"1.0\"?>" +
                "<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\">" +
                "<s:Body><u:" + action + " xmlns:u=\"" + ServiceType + "\">" + args + "</u:" + action + "></s:Body></s:Envelope>";
            byte[] data = Encoding.UTF8.GetBytes(envelope);
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(ControlUrl);
                request.Proxy = null;
                request.Method = "POST";
                request.Timeout = HttpTimeoutMs;
                request.ReadWriteTimeout = HttpTimeoutMs;
                request.ContentType = "text/xml; charset=\"utf-8\"";
                request.Headers.Add("SOAPAction", "\"" + ServiceType + "#" + action + "\"");
                request.ContentLength = data.Length;
                using (var stream = request.GetRequestStream()) stream.Write(data, 0, data.Length);
                using (var response = request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                    body = reader.ReadToEnd();
                return true;
            }
            catch (WebException error)
            {
                // 공유기가 거절하면 HTTP 500과 함께 오류 번호를 준다.
                try
                {
                    if (error.Response != null)
                        using (var reader = new StreamReader(error.Response.GetResponseStream(), Encoding.UTF8))
                        {
                            string text = reader.ReadToEnd();
                            if (int.TryParse(Element(text, "errorCode"), out int code)) errorCode = code;
                        }
                }
                catch (Exception)
                {
                }
                return false;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
