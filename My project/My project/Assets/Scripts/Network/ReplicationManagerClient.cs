using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Rebuilds the server's world from the packets of ReplicationManagerServer
public class ReplicationManagerClient : MonoBehaviour
{
    [SerializeField] List<GameObject> m_prefabs = new List<GameObject>();   // index = type

    LinkingContext m_linking = new LinkingContext();
    int m_lastSequence = -1;

    public void Init(LinkingContext linking, List<GameObject> prefabs = null)
    {
        m_linking = linking;
        if (prefabs != null) m_prefabs = prefabs;
    }

    // The type byte of the message is already read
    public void ReadPacket(BinaryReader reader)
    {
        int sequence = reader.ReadInt32();
        if (sequence <= m_lastSequence) return;   // it arrived after a newer one
        m_lastSequence = sequence;

        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadInt32();
            ReplicationAction action = (ReplicationAction)reader.ReadByte();
            GameObject go = m_linking.Find(id);

            if (action == ReplicationAction.Destroy)
            {
                if (go != null)
                {
                    Destroy(go);
                    m_linking.Unregister(id);
                }
                continue;
            }

            // An Update carries the type too, so it creates the object if its Create was lost
            byte type = reader.ReadByte();
            if (go == null)
            {
                if (type >= m_prefabs.Count) throw new IOException("Unknown object type " + type);
                go = Instantiate(m_prefabs[type]);
                go.GetComponent<NetObject>().id = id;
                m_linking.Register(go, id);
            }
            go.GetComponent<NetObject>().Read(reader);
        }
    }
}
