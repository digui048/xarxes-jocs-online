using System.Collections.Generic;
using System.IO;
using UnityEngine;

// On the PCs that are not the host: a copy of the server's world, rebuilt from its packets
[RequireComponent(typeof(ReplicationManagerClient))]
public class WorldClient : MonoBehaviour
{
    SocketsUDPClient m_client;
    ReplicationManagerClient m_replication;
    readonly LinkingContext m_linking = new LinkingContext();

    public LinkingContext Linking { get { return m_linking; } }
    public int NewestTick { get { return m_replication.NewestTick; } }

    public void Begin(SocketsUDPClient client, List<GameObject> prefabs)
    {
        m_client = client;
        m_replication = GetComponent<ReplicationManagerClient>();
        m_replication.Init(m_linking, prefabs);
        m_client.OnReplication += OnReplication;
        m_client.SendReady();
    }

    void OnDestroy()
    {
        if (m_client != null) m_client.OnReplication -= OnReplication;
    }

    void OnReplication(BinaryReader reader)
    {
        try { m_replication.ReadPacket(reader); }
        catch (IOException) { Debug.Log("[CLIENT] Dropped a broken Replication message"); }
    }
}
