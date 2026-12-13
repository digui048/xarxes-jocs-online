using System.IO;
using UnityEngine;

// An object that writes and reads itself. Read has to read exactly what Write wrote, in the same order
public class NetObject : MonoBehaviour
{
    public int id;      // network ID, from the linking context
    public byte type;   // which prefab, the same list on both sides

    // True if it changes all the time, then the server sends it every tick
    public virtual bool Moves { get { return false; } }

    public virtual void Write(BinaryWriter w)
    {
        w.Write(transform.position.x);
        w.Write(transform.position.y);
        w.Write(transform.position.z);
        w.Write(transform.eulerAngles.y);
    }

    // tick: when the server wrote it
    public virtual void Read(BinaryReader r, int tick)
    {
        transform.position = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        transform.rotation = Quaternion.Euler(0f, r.ReadSingle(), 0f);
    }
}
