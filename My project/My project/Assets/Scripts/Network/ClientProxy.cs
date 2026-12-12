using System.Net;

// What the server knows about each player in the room
public class ClientProxy
{
    public EndPoint address;   // the one ReceiveFrom saw, never one written inside a message
    public Connection connection;
    public int playerId;
    public int objectId;       // network ID of its capsule, 0 if it is not playing
    public PlayerDTO data;
    public float lastSeen;     // on the server's clock
    public int pingMs;         // measured and reported by the client
    public PingDTO? ping;      // not answered yet
    public int pingArrived;    // ms
    public ClimberStateDTO state;   // the last one it sent, the server's world uses it on the next tick
    public bool hasState;
    public int readySeed;      // the last round it said it is in

    public string Name { get { return data.playerName; } }
}
