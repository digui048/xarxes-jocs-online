using System.IO;
using UnityEngine;

public enum ClimberAction : byte { Idle = 0, Jump = 1, Fall = 2, SuperJump = 3 }

// What a capsule is doing. Times are in ticks
public struct ClimberState
{
    const int MissPenalty = 6;       // without control after a fall

    public int level;                // leaves climbed, 0 is the ground. In the air, the one where it lands
    public int side;                 // where it looks: -1 left, 1 right, 0 the camera
    public ClimberAction jump;       // the last one it did
    public Vector3 from;             // where that jump started
    public int tick;                 // since then
    public int flight;               // how long it is in the air
    public int streak;               // right jumps in a row
    public int seedCharge;
    public bool charged;             // the super jump is ready
    public int stood;                // the leaf it was on in the last tick, 0 in the air. It does not travel

    public bool InTheAir { get { return tick < flight; } }
    public bool Busy { get { return tick < BusyTicks; } }
    public bool BusyNextTick { get { return tick + 1 < BusyTicks; } }
    public ClimberAction Action { get { return InTheAir ? jump : ClimberAction.Idle; } }

    int BusyTicks { get { return flight + (jump == ClimberAction.Fall ? MissPenalty : 0); } }

    public void Write(BinaryWriter w)
    {
        w.Write((byte)level);
        w.Write((sbyte)side);
        w.Write((byte)jump);
        w.Write(from.x);
        w.Write(from.y);
        w.Write(from.z);
        w.Write((byte)tick);
        w.Write((byte)flight);
        w.Write((byte)streak);
        w.Write((byte)seedCharge);
        w.Write(charged);
    }

    public static ClimberState Read(BinaryReader r)
    {
        return new ClimberState
        {
            level = r.ReadByte(), side = r.ReadSByte(), jump = (ClimberAction)r.ReadByte(),
            from = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()),
            tick = r.ReadByte(), flight = r.ReadByte(), streak = r.ReadByte(), seedCharge = r.ReadByte(),
            charged = r.ReadBoolean(),
        };
    }
}
