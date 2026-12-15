using UnityEngine;

// Follows a capsule, from as far as needed to see every beanstalk next to the ranking
[RequireComponent(typeof(Camera))]
public class GameCamera : MonoBehaviour
{
    const float Above = 3f;
    const float Distance = 12f;    // or more
    const float Margin = 2.5f;     // to each side of the beanstalks
    const float Speed = 5f;

    public RectTransform rankingPanel;

    readonly Vector3[] m_corners = new Vector3[4];
    Camera m_camera;

    void Awake()
    {
        m_camera = GetComponent<Camera>();
        transform.position = new Vector3(0f, Above, -Distance);
    }

    // Once per frame
    public void Follow(Vector3 target, Beanstalks stalks)
    {
        // In pixels, because the canvas is drawn on top of the screen
        rankingPanel.GetWorldCorners(m_corners);
        float free = Mathf.Clamp(m_corners[0].x / Screen.width, 0.5f, 1f);

        float left = stalks.Left - Margin;
        float right = stalks.Right + Margin;
        float widthPerMetre = 2f * Mathf.Tan(m_camera.fieldOfView * Mathf.Deg2Rad / 2f) * m_camera.aspect;
        float distance = Mathf.Max(Distance, (right - left) / (widthPerMetre * free));

        // In the middle, or a bit to the right if the last one would be behind the ranking
        float x = Mathf.Max((left + right) / 2f, right - widthPerMetre * distance * (free - 0.5f));
        Vector3 goal = new Vector3(x, target.y + Above, -distance);
        transform.position = Vector3.Lerp(transform.position, goal, 1f - Mathf.Exp(-Speed * Time.deltaTime));
    }

    // What is under the mouse, on the plane of the beanstalks (z = 0)
    public Vector2 PointAt(Vector2 mouse)
    {
        Ray ray = m_camera.ScreenPointToRay(mouse);
        return ray.GetPoint(-ray.origin.z / ray.direction.z);
    }
}
