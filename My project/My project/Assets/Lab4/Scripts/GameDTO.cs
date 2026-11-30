using System;
using System.Collections.Generic;

[Serializable]
public struct ClimberDTO
{
    public int id;   // network ID of its capsule, as in the rest of the messages
    public string name;
}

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
}

[Serializable]
public struct GameStartDTO
{
    public int seed;
    public float duration;
    public int yourId;
    public List<ClimberDTO> climbers;
}

[Serializable]
public struct ResultDTO
{
    public int id;
    public int metres;
}

[Serializable]
public struct GameOverDTO
{
    public List<ResultDTO> results;   // highest first
}
