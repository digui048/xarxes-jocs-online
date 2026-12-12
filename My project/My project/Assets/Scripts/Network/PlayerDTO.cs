using System;
using System.Collections.Generic;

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
