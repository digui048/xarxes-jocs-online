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

// A seed thrown at a rival
[Serializable]
public struct ShotDTO
{
    public int input;      // the last one of the shooter before it
    public float tick;     // of the server, the one on the screen of the shooter
    public float x;
    public float y;
    public float dirX;
    public float dirY;
}

// What the server tells everybody about a shot
[Serializable]
public struct ShotResultDTO
{
    public int shooterId;   // network IDs
    public int targetId;    // 0 if it hits nobody
    public ShotDTO shot;
}

[Serializable]
public struct GameStartDTO
{
    public int seed;         // of the beanstalks, and it tells one round from another
    public float timeLeft;   // seconds, with the countdown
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
