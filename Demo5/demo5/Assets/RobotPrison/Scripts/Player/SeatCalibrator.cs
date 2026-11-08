using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Puts your real seated head where the visitor's chair is: turns the XR rig so you face the window and moves it so
/// the headset lands on the seat's eye point. Runs once the headset starts tracking, and again on B or Y
/// (or R on the keyboard) if you shift around in your chair.
/// </summary>
public class SeatCalibrator : MonoBehaviour
{
    public Transform rig;           // XR Origin
    public Transform head;          // the headset camera
    public Transform seatEye;       // where a seated visitor's eyes should be, facing the window

    InputAction recenter;

    IEnumerator Start()
    {
        recenter = new InputAction("Recenter", InputActionType.Button);
        recenter.AddBinding("<XRController>/secondaryButton");
        recenter.AddBinding("<Keyboard>/r");
        recenter.Enable();

        // wait (up to 5 s; in the editor without a headset it never comes) for the headset to be tracked
        for (float t = 0f; !HeadTracked() && t < 5f; t += Time.deltaTime) yield return null;
        yield return null; yield return null;        // let the TrackedPoseDriver apply that pose
        Recenter();
    }

    void Update() { if (recenter != null && recenter.WasPressedThisFrame()) Recenter(); }

    static bool HeadTracked()
    {
        var hmd = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.Head);
        return hmd.isValid && hmd.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool tracked) && tracked;
    }

    public void Recenter()
    {
        Vector3 have = head.forward; have.y = 0f;
        Vector3 want = seatEye.forward; want.y = 0f;
        if (have.sqrMagnitude > 1e-6f) rig.RotateAround(head.position, Vector3.up, Vector3.SignedAngle(have, want, Vector3.up));
        rig.position += seatEye.position - head.position;
    }

    void OnDestroy() => recenter?.Dispose();
}
