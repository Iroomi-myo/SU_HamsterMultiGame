using System;
using System.Threading.Tasks;
using UnityEngine;

namespace Assets.Scripts
{
    // 자동 포트 포워딩(UPnP)을 배경에서 하고 결과를 들고 있는다. 공유기와의 통신은 몇 초 걸릴 수 있어 배경 스레드에서 하고(UpnpClient),
    // 결과는 Tick(프레임마다)에서 받아 온다. 호스트는 방을 열 때, 참가자는 접속할 때 시작한다(참가자도 호스트를 이어받으려면 포트가 열려 있어야 한다).
    // - 바깥 포트는 안쪽 포트와 같은 번호부터 써 보고, 다른 기기가 쓰는 중이면 다음 번호로 간다(ExternalTries번).
    // - 기한(LeaseSeconds)을 두고 열어 게임이 갑자기 꺼져도 공유기에 남지 않게 한다. 기한 있는 것을 받지 않는 공유기에는 기한 없이 연다.
    //   오래 하는 판을 위해 RenewSeconds마다 다시 요청한다.
    // - 그만둘 때(Release) 연 포트를 닫는다.
    public sealed class NetPortMapper
    {
        public const int DiscoverMs = 3000;
        public const int ExternalTries = 5;
        public const int LeaseSeconds = 7200;
        public const float RenewSeconds = 1800f;
        public const string Description = "SU_Hamster";

        public NetPortStatus Status;
        public NetPortFail Fail;
        public string ExternalAddress;   // Open일 때 공유기의 바깥 주소
        public ushort ExternalPort;
        public string LanAddress;        // 내 안쪽 주소(시작하자마자 정해진다)
        public ushort InternalPort;      // 내가 듣는(들을) 포트

        // 배경 작업 하나의 결과. 배경 스레드가 채우고 Done을 마지막에 켠다.
        private sealed class Job
        {
            public volatile bool Done;
            public volatile bool Cancelled;   // 끝나기 전에 그만뒀다. 열었으면 배경에서 바로 닫는다
            public ushort InternalPort;
            public UpnpClient Client;
            public bool Opened;
            public NetPortFail Fail;
            public string ExternalAddress;
            public ushort ExternalPort;
            public string LanAddress;
            public int Lease;
        }

        private Job _job;             // 진행 중이거나 열어 둔 작업
        private bool _reported;       // 끝난 결과를 이미 가져갔다
        private float _renewAt;

        // 시작한다. 이미 같은 포트로 하고 있거나 열었으면 그대로 둔다.
        public void Begin(ushort internalPort)
        {
            if (_job != null && _job.InternalPort == internalPort && Status != NetPortStatus.None) return;
            Release();
            InternalPort = internalPort;
            LanAddress = NetAddress.LocalLanAddress();
            ExternalAddress = null;
            ExternalPort = 0;
            Fail = NetPortFail.None;
            Status = NetPortStatus.Working;
            _reported = false;
            var job = new Job { InternalPort = internalPort };
            _job = job;
            Task.Run(() => Work(job));
        }

        // 프레임마다. 배경 작업이 방금 끝났으면 결과를 옮기고 한 번 true(부르는 쪽이 방 코드를 고치거나 주소를 알린다).
        public bool Tick()
        {
            var job = _job;
            if (job == null) return false;
            if (!_reported && job.Done)
            {
                _reported = true;
                if (job.LanAddress != null) LanAddress = job.LanAddress;
                Fail = job.Fail;
                if (job.Opened)
                {
                    Status = NetPortStatus.Open;
                    ExternalAddress = job.ExternalAddress;
                    ExternalPort = job.ExternalPort;
                    _renewAt = Time.realtimeSinceStartup + RenewSeconds;
                    Debug.Log($"자동 포트 포워딩: 열었습니다. 바깥 {ExternalAddress}:{ExternalPort} → 안쪽 {LanAddress}:{InternalPort} (UDP)");
                }
                else
                {
                    Status = NetPortStatus.Failed;
                    Debug.LogWarning($"자동 포트 포워딩: 열지 못했습니다({Fail}). 같은 네트워크에서만 접속할 수 있습니다. 인터넷으로 하려면 공유기에서 UPnP를 켜거나 UDP 포트 {InternalPort}를 이 PC({LanAddress})로 직접 열어야 합니다.");
                }
                return true;
            }
            // 기한이 지나기 전에 다시 요청한다.
            if (Status == NetPortStatus.Open && job.Lease > 0 && Time.realtimeSinceStartup >= _renewAt)
            {
                _renewAt = Time.realtimeSinceStartup + RenewSeconds;
                Task.Run(() =>
                {
                    if (!job.Cancelled) job.Client.AddMapping(job.ExternalPort, job.InternalPort, Description, job.Lease, out _);
                });
            }
            return false;
        }

        // 그만둔다. 연 포트는 배경에서 닫는다. wait: 닫기를 잠깐(1초까지) 기다린다(게임을 끌 때).
        public void Release(bool wait = false)
        {
            var job = _job;
            _job = null;
            Status = NetPortStatus.None;
            Fail = NetPortFail.None;
            ExternalAddress = null;
            ExternalPort = 0;
            if (job == null) return;
            job.Cancelled = true;
            if (!job.Done || !job.Opened) return;   // 아직 하는 중이면 배경 작업이 끝날 때 스스로 닫는다
            var task = Task.Run(() => job.Client.DeleteMapping(job.ExternalPort));
            if (wait)
            {
                try
                {
                    task.Wait(1000);
                }
                catch (Exception)
                {
                }
            }
        }

        // 배경 스레드. Unity API를 부르지 않는다.
        private static void Work(Job job)
        {
            try
            {
                var client = new UpnpClient();
                job.Client = client;
                if (!client.Discover(DiscoverMs))
                {
                    job.Fail = NetPortFail.NoRouter;
                    return;
                }
                job.LanAddress = client.LocalAddress;
                int lease = LeaseSeconds;
                bool mapped = false;
                ushort external = job.InternalPort;
                for (int i = 0; i < ExternalTries && !mapped && !job.Cancelled; i++)
                {
                    external = (ushort)Math.Min(ushort.MaxValue, job.InternalPort + i);
                    mapped = client.AddMapping(external, job.InternalPort, Description, lease, out int code);
                    if (!mapped && code == 725 && lease != 0)
                    {
                        lease = 0;   // 기한 있는 것은 받지 않는 공유기
                        mapped = client.AddMapping(external, job.InternalPort, Description, lease, out code);
                    }
                    if (!mapped && code != 718 && code != 724) break;   // 포트가 겹친 것이 아니면 다음 번호를 써 봐도 소용없다
                }
                if (!mapped)
                {
                    job.Fail = NetPortFail.Refused;
                    return;
                }
                job.ExternalPort = external;
                job.Lease = lease;
                string address = client.ExternalAddress();
                if (job.Cancelled || address == null || NetAddress.IsPrivate(address))
                {
                    // 그만뒀거나, 바깥 주소가 공인 IP가 아니라 열어도 인터넷에서 못 들어온다. 연 것을 닫는다.
                    client.DeleteMapping(external);
                    job.Fail = address == null ? NetPortFail.Refused : NetPortFail.NotPublic;
                    return;
                }
                job.ExternalAddress = address;
                job.Opened = true;
            }
            catch (Exception)
            {
                job.Fail = NetPortFail.Refused;
            }
            finally
            {
                job.Done = true;
                // 끝나는 사이에 그만뒀으면(Release가 Done 전에 지나갔다) 여기서 닫는다.
                if (job.Cancelled && job.Opened)
                {
                    try
                    {
                        job.Client.DeleteMapping(job.ExternalPort);
                    }
                    catch (Exception)
                    {
                    }
                }
            }
        }
    }
}
