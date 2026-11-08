using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Picks up Grabbables with the controller's grip or trigger (trimmed from lecture 7's Hand: no locomotion or throwing,
/// since the visitor stays seated). Sits on a controller object driven by a TrackedPoseDriver.
///   1. Select: the closest Grabbable within grabRadius of the grab point lights up.
///   2. Grab: on press, remember where the object should sit, with its attach point on the grab point.
///   3. Hold: every physics step, set its velocities to exactly reach that pose, so it still bumps into things.
///   4. Release: when both grip and trigger are let go.
/// </summary>
public class Hand : MonoBehaviour
{
    public InputAction grabAction;      // bound to gripPressed and triggerPressed by the scene builder
    public Transform grabPoint;
    public float grabRadius = 0.08f;

    public Grabbable Selected { get; private set; }
    public Grabbable Held { get; private set; }

    Transform holdTarget;               // where the held object should be, as a child of the grab point
    bool wasPressed;

    void Awake()
    {
        holdTarget = new GameObject("Hold Target").transform;
        holdTarget.SetParent(grabPoint, false);
    }

    void OnEnable() => grabAction.Enable();
    void OnDisable() { grabAction.Disable(); Release(); }

    void Update()
    {
        bool pressed = grabAction.IsPressed();      // true while either bound button is held
        if (Held == null) Select(FindClosest());
        if (pressed && !wasPressed && Selected != null) Grab(Selected);
        else if (!pressed && Held != null) Release();
        wasPressed = pressed;
    }

    void FixedUpdate()
    {
        if (Held == null) return;
        var body = Held.Body;
        body.linearVelocity = (holdTarget.position - body.position) / Time.fixedDeltaTime;
        Quaternion remaining = (holdTarget.rotation * Quaternion.Inverse(body.rotation)).normalized;
        remaining.ToAngleAxis(out float angle, out Vector3 axis);
        if (angle > 180f) angle -= 360f;                               // the short way round
        body.angularVelocity = Mathf.Abs(angle) < 0.01f ? Vector3.zero : axis * (angle * Mathf.Deg2Rad) / Time.fixedDeltaTime;
    }

    Grabbable FindClosest()
    {
        Grabbable closest = null;
        float best = float.MaxValue;
        foreach (var c in Physics.OverlapSphere(grabPoint.position, grabRadius))
        {
            var g = c.attachedRigidbody ? c.attachedRigidbody.GetComponent<Grabbable>() : null;
            if (g == null) continue;
            float d = Vector3.Distance(grabPoint.position, c.ClosestPoint(grabPoint.position));
            if (d < best) { best = d; closest = g; }
        }
        return closest;
    }

    void Select(Grabbable g)
    {
        if (g == Selected) return;
        if (Selected) Selected.Highlight(false);
        Selected = g;
        if (Selected) Selected.Highlight(true);
    }

    void Grab(Grabbable g)
    {
        if (g.HeldBy != null) g.HeldBy.Release();                      // pass it from hand to hand
        Held = g; g.HeldBy = this;
        Select(null);
        g.Body.isKinematic = false;
        // the object's pose relative to its attach point becomes its pose relative to the grab point
        holdTarget.SetParent(g.AttachPoint, false);
        holdTarget.SetPositionAndRotation(g.transform.position, g.transform.rotation);
        holdTarget.SetParent(grabPoint, false);
    }

    public void Release()
    {
        if (Held == null) return;
        Held.Body.linearVelocity = Vector3.zero;
        Held.Body.angularVelocity = Vector3.zero;
        Held.HeldBy = null;
        Held = null;
    }
}
