using UnityEngine;

/// <summary>Draws a phone cord as a sagging curve (a quadratic Bezier) from the phone's base to its handset.</summary>
[RequireComponent(typeof(LineRenderer))]
public class PhoneCord : MonoBehaviour
{
    public Transform start, end;
    LineRenderer line;

    void Awake() => line = GetComponent<LineRenderer>();

    void LateUpdate()
    {
        Vector3 a = start.position, b = end.position;
        Vector3 mid = (a + b) * 0.5f + Vector3.down * (0.08f + 0.3f * Vector3.Distance(a, b));   // longer stretch, more sag
        for (int i = 0; i < line.positionCount; i++)
        {
            float t = i / (line.positionCount - 1f);
            line.SetPosition(i, (1 - t) * (1 - t) * a + 2 * (1 - t) * t * mid + t * t * b);
        }
    }
}
