using UnityEngine;

// A seed that somebody has thrown. It is only for the eyes, the server decides who falls
public class FlyingSeed : MonoBehaviour
{
    const float Speed = 18f;        // mine. It takes about as long as the answer of the server
    const float OthersTime = 0.1f;  // the server has already answered, and the rivals are drawn this late
    const float Range = 20f;        // if it hits nobody
    const float Size = 0.7f;

    NetClimber m_target;            // null if it hits nobody
    Vector3 m_end;
    float m_speed;

    public static void Throw(GameObject seedPrefab, Vector3 from, Vector3 direction, NetClimber target, bool mine)
    {
        GameObject go = Instantiate(seedPrefab, from, Quaternion.identity);
        go.transform.localScale = Vector3.one * Size;

        FlyingSeed seed = go.AddComponent<FlyingSeed>();
        seed.m_target = target;
        seed.m_end = from + direction * Range;
        seed.m_speed = mine || target == null ? Speed : Vector3.Distance(from, target.transform.position) / OthersTime;
    }

    void Update()
    {
        if (m_target != null) m_end = m_target.transform.position;
        transform.position = Vector3.MoveTowards(transform.position, m_end, m_speed * Time.deltaTime);
        if (transform.position != m_end) return;

        if (m_target != null) m_target.Flash();
        Destroy(gameObject);
    }
}
