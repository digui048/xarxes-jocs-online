using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Host only: the real world. It creates, moves and destroys the objects, and tells it to the replication of
// every client
public class WorldServer : MonoBehaviour
{
    const int MaxWaiting = 2;   // inputs of each player that can stay for the next ticks
    const float StartMargin = 0.1f;  // seconds, for a PC that ends the countdown a bit before
    const float MaxShotError = 2f;   // between where it starts and where the shooter has been

    SocketsUDPServer m_server;
    List<GameObject> m_prefabs;   // index = type
    Beanstalks m_stalks;
    float m_start;

    public event Action<NetClimber> OnClimberMoved;   // once for each input
    public event Action<ShotResultDTO> OnShotResult;

    public LinkingContext Linking { get { return m_server != null ? m_server.Linking : null; } }

    public void Begin(SocketsUDPServer server, List<GameObject> prefabs, Beanstalks stalks)
    {
        m_server = server;
        m_prefabs = prefabs;
        m_stalks = stalks;
        m_start = Time.unscaledTime;
        m_server.OnTick += Tick;
        m_server.OnPlayerGone += OnPlayerGone;
    }

    // The next round starts without the objects of this one
    void OnDestroy()
    {
        if (m_server == null) return;

        m_server.OnTick -= Tick;
        m_server.OnPlayerGone -= OnPlayerGone;
        foreach (int id in Linking.Ids.ToList()) Despawn(id);
    }

    public NetObject Spawn(byte type)
    {
        GameObject go = Instantiate(m_prefabs[type]);
        NetObject obj = go.GetComponent<NetObject>();
        obj.type = type;
        obj.id = Linking.Register(go);
        foreach (ClientProxy player in m_server.Clients) player.replication.MarkCreate(obj.id);
        return obj;
    }

    public void Despawn(int id)
    {
        if (!Linking.Ids.Contains(id)) return;

        GameObject go = Linking.Find(id);
        Linking.Unregister(id);
        foreach (ClientProxy player in m_server.Clients) player.replication.MarkDestroy(id);
        if (go != null) Destroy(go);   // already gone if the scene is closing
    }

    void OnPlayerGone(ClientProxy player)
    {
        Despawn(player.objectId);
    }

    public bool EverybodyFinished()
    {
        foreach (ClientProxy player in m_server.Clients)
            if (player.objectId != 0 && !player.finished) return false;
        return true;
    }

    void Tick()
    {
        foreach (ClientProxy player in m_server.Clients) PlayTick(player);
        foreach (int id in Linking.Ids)
        {
            if (!Linking.Find(id).GetComponent<NetObject>().Moves) continue;
            foreach (ClientProxy player in m_server.Clients) player.replication.MarkUpdate(id);
        }
    }

    // One input per tick, so the others see the capsule move at the right speed. After a late packet several come
    // together, and the ones that wait are there for the next late packet. If too many wait, they are applied now.
    // And nobody can have played more ticks than the ones that have passed
    void PlayTick(ClientProxy player)
    {
        GameObject go = Linking.Find(player.objectId);
        if (go == null) return;

        NetClimber climber = go.GetComponent<NetClimber>();
        int ticks = (int)((Time.unscaledTime - m_start) / Connection.TickInterval);
        bool first = true;
        while (player.inputs.Count > 0 && player.inputs.Peek().number <= ticks && (first || player.inputs.Count > MaxWaiting))
        {
            first = false;
            ApplyInput(player, climber, player.inputs.Dequeue());
        }
        climber.Remember(m_server.CurrentTick, m_stalks);

        // After the inputs that came before it, then the shooter is where it was on its screen
        while (player.shots.Count > 0 && player.shots.Peek().input <= climber.LastInput) Shoot(climber, player.shots.Dequeue());
    }

    // Each seed can be thrown once
    void Shoot(NetClimber shooter, ShotDTO shot)
    {
        if (m_server.HasResults || shooter.thrown >= shooter.seeds) return;
        if (!shooter.HasBeenAt(new Vector2(shot.x, shot.y), MaxShotError)) return;

        shooter.thrown++;
        NetClimber target = Shooting.FirstHit(shot, shooter, Linking.FindAll<NetClimber>());
        if (target != null) target.Fall(m_stalks);

        ShotResultDTO result = new ShotResultDTO { shooterId = shooter.id, targetId = target != null ? target.id : 0, shot = shot };
        m_server.SendShotResult(result);
        if (OnShotResult != null) OnShotResult(result);
    }

    void ApplyInput(ClientProxy player, NetClimber climber, InputDTO input)
    {
        if (m_server.HasResults || Time.unscaledTime < m_server.RoundStart - StartMargin) input.key = ClimberKey.None;
        climber.Move(input, m_stalks);
        if (input.finished) player.finished = true;
        if (OnClimberMoved != null) OnClimberMoved(climber);
    }
}
