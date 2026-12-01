using System;
using System.Collections.Generic;

// What each player tells the server about its own capsule
[Serializable]
public struct ClimberStateDTO
{
    public int sequence;   // an older one that arrives later is ignored
    public int id;
    public float x;
    public float y;
    public float z;
    public float rotY;
    public int level;
    public ClimberAction action;
    public bool finished;   // its time is up, this is the last level it reached
}

[Serializable]
public struct GameStartDTO
{
    public int seed;         // of the beanstalks, and it tells one round from another
    public float timeLeft;   // seconds
    public int yourId;       // network ID of your capsule, 0 if you only watch
}

[Serializable]
public struct ResultDTO
{
    public string name;
    public int metres;
}

[Serializable]
public struct GameOverDTO
{
    public int seed;
    public List<ResultDTO> results;   // highest first
}
