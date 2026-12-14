using System.Collections.Generic;
using UnityEngine;

// Network ID <-> GameObject, one table per machine. Only the server creates IDs
public class LinkingContext
{
    readonly Dictionary<int, GameObject> m_objects = new Dictionary<int, GameObject>();
    int m_nextId = 1;   // 0 means "no ID"

    public int Count { get { return m_objects.Count; } }
    public IEnumerable<int> Ids { get { return m_objects.Keys; } }

    // Server. IDs are never reused, a late packet could move the wrong object
    public int Register(GameObject go)
    {
        int id = m_nextId++;
        m_objects[id] = go;
        return id;
    }

    // Client, with the ID that came in the message
    public void Register(GameObject go, int id)
    {
        m_objects[id] = go;
    }

    // null if unknown
    public GameObject Find(int id)
    {
        GameObject go;
        return m_objects.TryGetValue(id, out go) ? go : null;
    }

    // The objects that have this component
    public List<T> FindAll<T>() where T : Component
    {
        List<T> found = new List<T>();
        foreach (GameObject go in m_objects.Values)
        {
            T component = go != null ? go.GetComponent<T>() : null;
            if (component != null) found.Add(component);
        }
        return found;
    }

    public void Unregister(int id)
    {
        m_objects.Remove(id);
    }
}
