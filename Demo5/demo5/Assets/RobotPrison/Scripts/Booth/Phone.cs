using UnityEngine;

/// <summary>
/// The visitor's phone handset. It rings until you first answer; picking it up opens the line to Sam, and letting go
/// hangs up and sends it back to its cradle. Sam's voice plays from an AudioSource in the earpiece, with telephone
/// filters on it (set up by the scene builder).
/// </summary>
[RequireComponent(typeof(Grabbable))]
public class Phone : MonoBehaviour
{
    public VelChatClient chat;
    public Transform cradle;            // where the handset rests
    public AudioSource ringer;
    public float returnSpeed = 8f;

    Grabbable grabbable;
    bool offHook;

    void Awake() => grabbable = GetComponent<Grabbable>();

    void Start()
    {
        grabbable.Body.isKinematic = true;
        if (ringer) { ringer.clip = RingTone(); ringer.loop = true; ringer.PlayDelayed(2f); }
    }

    void Update()
    {
        bool held = grabbable.HeldBy != null;
        if (held && !offHook) { offHook = true; if (ringer) ringer.Stop(); chat.PickUp(); }
        else if (!held && offHook) { offHook = false; grabbable.Body.isKinematic = true; chat.HangUp(); }
    }

    void FixedUpdate()
    {
        if (offHook) return;            // glide back onto the hook (moved through the Rigidbody, so interpolation stays smooth)
        var body = grabbable.Body;
        float k = 1f - Mathf.Exp(-returnSpeed * Time.fixedDeltaTime);
        body.MovePosition(Vector3.Lerp(body.position, cradle.position, k));
        body.MoveRotation(Quaternion.Slerp(body.rotation, cradle.rotation, k));
    }

    // two short bursts of 440 + 480 Hz, then a pause (2.5 s, looped)
    static AudioClip RingTone()
    {
        const int rate = 22050;
        var data = new float[(int)(rate * 2.5f)];
        for (int i = 0; i < data.Length; i++)
        {
            float t = i / (float)rate;
            bool ringing = t < 0.4f || (t > 0.6f && t < 1.0f);
            data[i] = ringing ? 0.2f * (Mathf.Sin(2 * Mathf.PI * 440 * t) + Mathf.Sin(2 * Mathf.PI * 480 * t)) : 0f;
        }
        var clip = AudioClip.Create("Ring", data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
