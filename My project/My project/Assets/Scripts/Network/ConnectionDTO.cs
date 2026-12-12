using System;

[Serializable]
public struct HelloDTO
{
    public int version;
    public PlayerDTO player;   // not read if the version is another one
}

[Serializable]
public struct WelcomeDTO
{
    public int playerId;
    public string name;   // the server cleans it, or picks one if it was empty
}

[Serializable]
public struct PingDTO
{
    public int time;     // ms, on the client's clock
    public int pingMs;   // the last one the client measured
}

// The answer to a Ping
[Serializable]
public struct PongDTO
{
    public int time;     // the one of the Ping
    public int waited;   // ms that the server had it until its next packet, they are not network
}

// The client is in the round of this seed, so the server can stop repeating its GameStart
[Serializable]
public struct ReadyDTO
{
    public int seed;
}
