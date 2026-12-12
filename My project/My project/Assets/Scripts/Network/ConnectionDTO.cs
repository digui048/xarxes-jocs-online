using System;

[Serializable]
public struct HelloDTO
{
    public int version;
    public PlayerDTO2 player;   // not read if the version is another one
}

[Serializable]
public struct WelcomeDTO
{
    public int playerId;
    public string name;   // the server cleans it, or picks one if it was empty
}

// The server sends it back as it came, in a Pong
[Serializable]
public struct PingDTO
{
    public int time;     // ms, on the client's clock
    public int pingMs;   // the last one the client measured
}

// The client is in the round of this seed, so the server can stop repeating its GameStart
[Serializable]
public struct ReadyDTO
{
    public int seed;
}
