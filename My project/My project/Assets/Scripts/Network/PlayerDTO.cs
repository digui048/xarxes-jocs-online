using System;

// What the others know about a player
[Serializable]
public struct PlayerDTO
{
    public string playerName;
    public byte color;   // index in CapsuleColors. The server changes it if somebody else has it
}
