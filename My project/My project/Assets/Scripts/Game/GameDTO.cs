using System;
using System.Collections.Generic;

// What a player does in one tick
[Serializable]
public struct InputDTO
{
    public int number;       // 0, 1, 2... since its capsule appeared
    public ClimberKey key;
    public bool finished;    // its time is up, no more keys after this one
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
