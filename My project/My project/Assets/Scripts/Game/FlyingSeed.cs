using UnityEngine;

// A seed that somebody has thrown. It is only for the eyes, the server has already decided who falls
public class FlyingSeed : MonoBehaviour
{
    const float Speed = 30f;
    const float Range = 20f;   // if it hits nobody
    const float Size = 0.7f;

    Transform m_target;        // null if it hits nobody
    Vector3 m_end;

    public static void Throw(GameObject seedPrefab, Vector3 from, Vector3 direction, NetClimber target)
    {
        GameObject go = Instantiate(seedPrefab, from, Quaternion.identity);
        go.transform.localScale = Vector3.one * Size;

        FlyingSeed seed = go.AddComponent<FlyingSeed>();
        seed.m_target = target != null ? target.transform : null;
        seed.m_end = from + direction * Range;
    }

    void Update()
    {
        if (m_target != null) m_end = m_target.position;
        transform.position = Vector3.MoveTowards(transform.position, m_end, Speed * Time.deltaTime);
        if (transform.position == m_end) Destroy(gameObject);
    }
}
