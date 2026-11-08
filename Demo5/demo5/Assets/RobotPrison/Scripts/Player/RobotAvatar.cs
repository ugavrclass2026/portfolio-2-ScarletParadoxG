using UnityEngine;

/// <summary>
/// Drives the player's robot from the headset and the two controllers (a trimmed version of lecture 7's
/// HalfBodyAvatar: controllers only). Every frame, in LateUpdate:
///   1. reset the driven bones to their bind pose (so IK twist never builds up),
///   2. turn the body toward where the head faces, with a dead zone so glancing around doesn't swivel it,
///   3. twist the chest part of the way toward the head,
///   4. move the whole robot so its head bone sits where the headset is, and copy the headset's rotation,
///   5. two-bone IK for each arm to its controller; the hand copies the controller's rotation.
/// The robot's LED face talks while your voice passes the microphone's silence gate.
/// </summary>
public class RobotAvatar : MonoBehaviour
{
    [Header("Tracking")]
    public Transform hmd;
    public Transform leftController, rightController;

    [Header("Bones")]
    public Transform head, chest;
    public Transform leftUpper, leftLower, leftHand, rightUpper, rightLower, rightHand;

    [Header("Fit")]
    public Vector3 hmdToHead = new Vector3(0f, -0.1f, -0.09f);     // head bone, in the headset's frame
    public Vector3 elbowPole = new Vector3(0.3f, -0.5f, -0.3f);    // right elbow bends toward this (mirrored for the left)
    public float deadZone = 25f, turnSpeed = 120f;
    [Range(0f, 1f)] public float chestTwist = 0.5f;

    [Header("Face")]
    public LedFace face;
    public VelChatClient chat;

    Transform[] driven;
    Quaternion[] bind;
    Quaternion headRest;
    float yaw;
    bool yawSet;

    void Start()
    {
        driven = new[] { head, chest, leftUpper, leftLower, leftHand, rightUpper, rightLower, rightHand };
        bind = new Quaternion[driven.Length];
        for (int i = 0; i < driven.Length; i++) bind[i] = driven[i].localRotation;
        headRest = Quaternion.Inverse(transform.rotation) * head.rotation;
    }

    void LateUpdate()
    {
        if (face && chat) face.talkLevel = chat.PlayerSpeaking ? 1f : 0f;
        if (hmd == null) return;
        for (int i = 0; i < driven.Length; i++) driven[i].localRotation = bind[i];

        // 2. body yaw follows the head once it has turned past the dead zone
        Vector3 f = hmd.forward; f.y = 0f;
        float headYaw = f.sqrMagnitude > 1e-6f ? Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg : yaw;
        if (!yawSet) { yaw = headYaw; yawSet = true; }
        float off = Mathf.DeltaAngle(yaw, headYaw);
        if (Mathf.Abs(off) > deadZone) yaw = Mathf.MoveTowardsAngle(yaw, headYaw - Mathf.Sign(off) * deadZone, turnSpeed * Time.deltaTime);
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        // 3. chest twist
        chest.rotation = Quaternion.AngleAxis(Mathf.DeltaAngle(yaw, headYaw) * chestTwist, Vector3.up) * chest.rotation;

        // 4. head bone pinned to the headset
        transform.position += hmd.position + hmd.rotation * hmdToHead - head.position;
        head.rotation = hmd.rotation * headRest;

        // 5. arms
        Arm(leftUpper, leftLower, leftHand, leftController, -1f);
        Arm(rightUpper, rightLower, rightHand, rightController, 1f);
    }

    void Arm(Transform upper, Transform lower, Transform hand, Transform controller, float side)
    {
        Vector3 target; Quaternion rotation;
        if (controller != null && controller.localPosition.sqrMagnitude > 1e-6f)
        {
            target = controller.position; rotation = controller.rotation;
        }
        else
        {
            // not tracked (or no headset): rest the hand on the counter in front
            target = chest.position + transform.rotation * new Vector3(0.18f * side, -0.3f, 0.3f);
            rotation = transform.rotation;
        }
        Vector3 pole = upper.position + transform.rotation * new Vector3(elbowPole.x * side, elbowPole.y, elbowPole.z);
        TwoBoneIK.Solve(upper, lower, hand, target, pole);
        hand.rotation = rotation;
    }
}
