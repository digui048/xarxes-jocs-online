using System;
using System.Collections.Generic;

[Serializable]
public struct ClimberDTO
{
    public int id;   // network ID of its capsule, as in the rest of the messages
    public string name;
}

[Serializable]
public struct TransformDTO
{
    public int id;
    public float x;
    public float y;
    public float z;
    public float rotY;
}

[Serializable]
public struct DestroyDTO
{
    public int id;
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
