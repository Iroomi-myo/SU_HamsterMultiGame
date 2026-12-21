using Unity.Netcode;

namespace Assets.Scripts
{
    // 판 명령(SimCommand)을 네트워크 메시지로 쓰고 읽는다(DP D-51, DP D-81). 틱 묶음과 참가자의 명령 보내기가 쓴다.
    public sealed class NetCommandCodec
    {
        public void Write(FastBufferWriter w, SimCommand cmd)
        {
            w.WriteValueSafe((byte)cmd.Type);
            w.WriteValueSafe(cmd.PlayerId);
            if (cmd.Type == SimCommandType.Input)
            {
                w.WriteValueSafe(cmd.Position);
                w.WriteValueSafe(cmd.YawDeg);
                w.WriteValueSafe(cmd.PitchDeg);
                w.WriteValueSafe((byte)((cmd.Attack ? 1 : 0) | (cmd.Interact ? 2 : 0) | (cmd.InteractHeld ? 4 : 0)));
                return;
            }
            w.WriteValueSafe(cmd.Key != null);
            if (cmd.Key != null) w.WriteValueSafe(cmd.Key);
        }

        public SimCommand Read(FastBufferReader r)
        {
            var cmd = new SimCommand();
            r.ReadValueSafe(out byte type);
            cmd.Type = (SimCommandType)type;
            r.ReadValueSafe(out cmd.PlayerId);
            if (cmd.Type == SimCommandType.Input)
            {
                r.ReadValueSafe(out cmd.Position);
                r.ReadValueSafe(out cmd.YawDeg);
                r.ReadValueSafe(out cmd.PitchDeg);
                r.ReadValueSafe(out byte flags);
                cmd.Attack = (flags & 1) != 0;
                cmd.Interact = (flags & 2) != 0;
                cmd.InteractHeld = (flags & 4) != 0;
                return cmd;
            }
            r.ReadValueSafe(out bool hasKey);
            if (hasKey)
            {
                r.ReadValueSafe(out string key);
                cmd.Key = key;
            }
            return cmd;
        }
    }
}
