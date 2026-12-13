using System.Collections.Generic;
using UnityEngine;

// Host only: puts seeds on the leaves above the players, and decides when they are taken
public class SeedSpawner : MonoBehaviour
{
    const byte SeedType = 1;             // index in the list of prefabs
    const float SpawnInterval = 2.5f;    // seconds
    const float Lifetime = 8f;           // seconds
    const int MinLeavesAbove = 3;
    const int MaxLeavesAbove = 6;
    const float BelowCapsule = 0.2f;     // from the centre of a capsule standing on the leaf

    class Seed
    {
        public int id;
        public NetClimber climber;   // the only one who can reach this beanstalk
        public int level;
        public float dieAt;
        public bool reached;
    }

    readonly List<NetClimber> m_climbers = new List<NetClimber>();
    readonly List<Seed> m_seeds = new List<Seed>();
    WorldServer m_world;
    Beanstalks m_stalks;
    float m_nextSpawn;

    public void Begin(WorldServer world, Beanstalks stalks)
    {
        m_world = world;
        m_stalks = stalks;
        m_nextSpawn = Time.time + SpawnInterval;
        m_world.OnClimberMoved += OnClimberMoved;
    }

    public void AddClimber(NetClimber climber)
    {
        m_climbers.RemoveAll(c => c == null);   // the ones who left
        m_climbers.Add(climber);
    }

    // The round is over
    public void Stop()
    {
        foreach (Seed seed in m_seeds) m_world.Despawn(seed.id);
        m_seeds.Clear();
        m_world.OnClimberMoved -= OnClimberMoved;
        m_world = null;
    }

    void Update()
    {
        if (m_world == null) return;

        foreach (Seed seed in m_seeds.FindAll(s => s.climber == null || Time.time > s.dieAt)) Remove(seed);

        if (Time.time < m_nextSpawn) return;
        m_nextSpawn = Time.time + SpawnInterval;
        Spawn();
    }

    // A jump always lands, so whoever was going to this leaf takes the seed when it stands on it, or when the
    // next jump has already started
    void OnClimberMoved(NetClimber climber)
    {
        Seed seed = m_seeds.Find(s => s.climber == climber);
        if (seed == null) return;

        if (climber.Level == seed.level) seed.reached = true;
        if (!seed.reached || climber.Level == seed.level && climber.State.InTheAir) return;

        climber.TakeSeed();
        Remove(seed);
    }

    void Remove(Seed seed)
    {
        m_world.Despawn(seed.id);
        m_seeds.Remove(seed);
    }

    // For a random player among the ones who have no seed on their beanstalk
    void Spawn()
    {
        List<NetClimber> free = m_climbers.FindAll(c => c != null &&
            c.Level + MaxLeavesAbove <= Beanstalks.Levels && !m_seeds.Exists(s => s.climber == c));
        if (free.Count == 0) return;

        NetClimber climber = free[Random.Range(0, free.Count)];
        int level = climber.Level + Random.Range(MinLeavesAbove, MaxLeavesAbove + 1);

        NetObject seed = m_world.Spawn(SeedType);
        seed.transform.position = m_stalks.Stand(climber.Column, level) + Vector3.down * BelowCapsule;
        m_seeds.Add(new Seed { id = seed.id, climber = climber, level = level, dieAt = Time.time + Lifetime });
    }
}
