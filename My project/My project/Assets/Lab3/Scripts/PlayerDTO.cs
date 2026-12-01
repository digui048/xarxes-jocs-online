using System;
using System.Collections.Generic;

[Serializable]
public struct PlayerDTO
{
    public string playerName;
    public int level;
    public List<string> ownedPokemons;
}

[Serializable]
public class Pokemon
{
    public string name;
}

[Serializable]
public struct PlayerDTO2
{
    public string playerName;
    public int level;
    public List<Pokemon> ownedPokemons;
}

public enum MsgType : byte
{
    Text = 1,
    Player = 2,
    ClimberState = 3,
    GameStart = 4,
    GameOver = 5,
    Replication = 6,
    Hello = 7,
    Welcome = 8,
    Refuse = 9,
    Ping = 10,
    Pong = 11,
    Ready = 12,
}
