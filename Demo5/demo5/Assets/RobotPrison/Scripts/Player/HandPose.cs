using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Reads how closed the hand is from the controller (grip, trigger, and whether the thumb is resting on a button)
/// and poses the robot hand to match, so a point or a thumbs-up shows on your avatar and in the glass.
/// GestureDetector reads the same values. The hand parts are hinged at their base and built in the controller's
/// frame: +Z forward through the fist, +Y up, so curling is a rotation about X.
/// </summary>
public class HandPose : MonoBehaviour
{
    public bool isLeft;
    [Header("Robot hand parts")]
    public Transform fingers, index, thumb;
    public float curl = 100f, thumbFold = 75f;

    public float Grip { get; private set; }
    public float Trigger { get; private set; }
    public bool ThumbResting { get; private set; }      // thumb on the thumbstick or a face button
    public bool IndexResting { get; private set; }      // finger on the trigger

    public bool Open => Grip < 0.3f && Trigger < 0.3f;
    public bool ThumbsUp => Grip > 0.7f && Trigger > 0.5f && !ThumbResting;
    public bool Pointing => Grip > 0.7f && !IndexResting;

    InputAction grip, trigger, thumbTouch, indexTouch;
    Quaternion fingersRest, indexRest, thumbRest;
    float thumbAmount;

    void Awake()
    {
        string h = isLeft ? "<XRController>{LeftHand}" : "<XRController>{RightHand}";
        grip = new InputAction("Grip", InputActionType.Value, h + "/grip");
        trigger = new InputAction("Trigger", InputActionType.Value, h + "/trigger");
        thumbTouch = new InputAction("Thumb Touch", InputActionType.Button);
        foreach (var c in new[] { "thumbstickTouched", "primaryTouched", "secondaryTouched", "thumbrestTouched" }) thumbTouch.AddBinding(h + "/" + c);
        indexTouch = new InputAction("Index Touch", InputActionType.Button, h + "/triggerTouched");
        if (fingers) fingersRest = fingers.localRotation;
        if (index) indexRest = index.localRotation;
        if (thumb) thumbRest = thumb.localRotation;
    }

    void OnEnable() { grip.Enable(); trigger.Enable(); thumbTouch.Enable(); indexTouch.Enable(); }
    void OnDisable() { grip.Disable(); trigger.Disable(); thumbTouch.Disable(); indexTouch.Disable(); }
    void OnDestroy() { grip.Dispose(); trigger.Dispose(); thumbTouch.Dispose(); indexTouch.Dispose(); }

    void Update()
    {
        Grip = grip.ReadValue<float>();
        Trigger = trigger.ReadValue<float>();
        ThumbResting = thumbTouch.IsPressed();
        IndexResting = indexTouch.IsPressed() || Trigger > 0.05f;

        if (fingers) fingers.localRotation = fingersRest * Quaternion.AngleAxis(curl * Grip, Vector3.right);
        if (index) index.localRotation = indexRest * Quaternion.AngleAxis(curl * Mathf.Max(Trigger, IndexResting ? 0.2f : 0f), Vector3.right);
        thumbAmount = Mathf.MoveTowards(thumbAmount, ThumbResting ? 1f : 0f, Time.deltaTime * 8f);
        if (thumb) thumb.localRotation = thumbRest * Quaternion.AngleAxis(thumbFold * thumbAmount, Vector3.right);
    }
}
