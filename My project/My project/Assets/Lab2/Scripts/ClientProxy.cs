using System.Net;

// What the server knows about each player in the room
public class ClientProxy
{
    public EndPoint address;   // the one ReceiveFrom saw, never one written inside a message
    public int playerId;
    public int objectId;       // network ID of its capsule, 0 if it is not playing
    public PlayerDTO2 data;
    public float lastSeen;     // on the server's clock
    public int pingMs;         // measured and reported by the client
    public TransformDTO state;
    public bool hasState;

    public string Name { get { return data.playerName; } }
}
