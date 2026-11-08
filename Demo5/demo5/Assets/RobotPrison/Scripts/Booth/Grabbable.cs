using UnityEngine;

/// <summary>
/// Marks a rigidbody that a Hand can pick up, and tints it while a hand is close enough to grab it
/// (trimmed from lecture 7's Grabbable).
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Grabbable : MonoBehaviour
{
    [Tooltip("This point lands on the hand's grab point when grabbed. Empty: the object's own pivot.")]
    public Transform attachPoint;
    public Color highlightColor = new Color(1f, 0.85f, 0.35f);

    public Rigidbody Body { get; private set; }
    public Hand HeldBy { get; set; }
    public Transform AttachPoint => attachPoint != null ? attachPoint : transform;

    Renderer[] visuals;
    Color[] normalColors;
    int highlightCount;                 // two hands can highlight it at once

    void Awake()
    {
        Body = GetComponent<Rigidbody>();
        visuals = GetComponentsInChildren<Renderer>();
        normalColors = new Color[visuals.Length];
        for (int i = 0; i < visuals.Length; i++) normalColors[i] = visuals[i].material.color;
    }

    public void Highlight(bool on)
    {
        highlightCount += on ? 1 : -1;
        for (int i = 0; i < visuals.Length; i++) visuals[i].material.color = highlightCount > 0 ? highlightColor : normalColors[i];
    }
}
