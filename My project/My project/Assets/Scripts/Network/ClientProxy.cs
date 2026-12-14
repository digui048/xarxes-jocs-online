using System.Collections.Generic;
using System.Net;

// What the server knows about each player in the room
public class ClientProxy
{
    public EndPoint address;   // the one ReceiveFrom saw, never one written inside a message
    public Connection connection;
    public ReplicationManagerServer replication;
    public int playerId;
    public int objectId;       // network ID of its capsule, 0 if it is not playing
    public PlayerDTO data;
    public float lastSeen;     // on the server's clock
    public int pingMs;         // measured and reported by the client
    public PingDTO? ping;      // not answered yet
    public int pingArrived;    // ms
    public bool ready;         // it has the scene of this round open
    public bool finished;      // all its keys of this round are here
    public readonly Queue<InputDTO> inputs = new Queue<InputDTO>();   // the world applies them on the next tick
    public readonly Queue<ShotDTO> shots = new Queue<ShotDTO>();

    public string Name { get { return data.playerName; } }
}
