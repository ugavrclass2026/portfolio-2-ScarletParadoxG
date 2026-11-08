using UnityEngine;

/// <summary>
/// Watches your hands for gestures Sam can react to:
///   wave      an open hand up near your head, swinging side to side
///   thumbsup  a fist with the thumb lifted off the buttons, held briefly
///   point     index finger off the trigger, aimed at Sam, held briefly
///   knock     a hand reaching the glass while moving toward it
///   handsup   both hands above your head
/// Sam reacts with his body and face right away; if the phone line is open he also answers out loud
/// (VelChatClient sends a message like "(The visitor waves at you.)"). Your own LED face reacts too.
/// </summary>
public class GestureDetector : MonoBehaviour
{
    public Transform head, leftHand, rightHand;      // the headset and controllers
    public HandPose leftPose, rightPose;
    public Transform glass;                          // the window; its forward points toward Sam
    public Transform samHead;
    public AgentGestures sam;
    public VelChatClient chat;
    public LedFace playerFace;
    public float cooldown = 4f;

    class HandTrack
    {
        public bool seen; public Vector3 lastPos; public float glassDistance;
        public float swingSign, lastSwing; public int swings;
        public float thumbTime, pointTime;
        public Hand grabber;            // the Hand on the same controller
    }
    readonly HandTrack left = new HandTrack(), right = new HandTrack();
    float handsUpTime, lastGesture = -10f;

    void Update()
    {
        Watch(leftHand, leftPose, left);
        Watch(rightHand, rightPose, right);

        bool up = Tracked(leftHand) && Tracked(rightHand) && leftHand.position.y > head.position.y + 0.1f && rightHand.position.y > head.position.y + 0.1f;
        handsUpTime = up ? handsUpTime + Time.deltaTime : 0f;
        if (handsUpTime > 0.5f && Fire("handsup")) handsUpTime = float.NegativeInfinity;
    }

    void Watch(Transform hand, HandPose pose, HandTrack t)
    {
        if (t.grabber == null) t.grabber = hand.GetComponent<Hand>();
        bool holding = t.grabber != null && t.grabber.Held != null;      // a hand holding the phone isn't gesturing
        if (!Tracked(hand)) { t.seen = false; return; }
        Vector3 p = hand.position;
        float glassDistance = Vector3.Dot(glass.position - p, glass.forward);   // > 0 on the visitor's side
        if (!t.seen) { t.seen = true; t.lastPos = p; t.glassDistance = glassDistance; return; }
        Vector3 v = (p - t.lastPos) / Mathf.Max(Time.deltaTime, 1e-4f);
        t.lastPos = p;

        // wave: count direction changes of a fast sideways swing; three within a short time is a wave
        float sideways = Vector3.Dot(v, head.right);
        if (!holding && pose.Open && p.y > head.position.y - 0.15f && Mathf.Abs(sideways) > 0.4f && Mathf.Sign(sideways) != t.swingSign)
        {
            t.swings = Time.time - t.lastSwing < 0.6f ? t.swings + 1 : 1;
            t.swingSign = Mathf.Sign(sideways); t.lastSwing = Time.time;
            if (t.swings >= 3 && Fire("wave")) t.swings = 0;
        }

        // thumbs up and pointing must be held a moment (and released before they count again)
        t.thumbTime = !holding && pose.ThumbsUp ? t.thumbTime + Time.deltaTime : 0f;
        if (t.thumbTime > 0.4f && Fire("thumbsup")) t.thumbTime = float.NegativeInfinity;
        bool aimed = Vector3.Angle(hand.forward, samHead.position - p) < 20f;
        t.pointTime = !holding && pose.Pointing && aimed ? t.pointTime + Time.deltaTime : 0f;
        if (t.pointTime > 0.6f && Fire("point")) t.pointTime = float.NegativeInfinity;

        // knock: the hand arrives at the glass moving toward it
        if (t.glassDistance > 0.03f && glassDistance <= 0.03f && Vector3.Dot(v, glass.forward) > 0.4f) Fire("knock");
        t.glassDistance = glassDistance;
    }

    static bool Tracked(Transform hand) => hand.localPosition.sqrMagnitude > 1e-6f;

    /// <summary>Sends the gesture to Sam unless one was sent recently. Returns whether it was sent.</summary>
    bool Fire(string gesture)
    {
        if (Time.time - lastGesture < cooldown) return false;
        lastGesture = Time.time;
        Debug.Log("[RobotPrison] gesture: " + gesture);
        sam.React(gesture);
        chat.NotifyGesture(gesture switch
        {
            "wave" => "waves at you",
            "thumbsup" => "gives you a thumbs up",
            "point" => "points right at you",
            "knock" => "knocks on the glass",
            "handsup" => "throws both hands up in the air",
            _ => gesture,
        });
        if (playerFace) playerFace.Show(gesture == "knock" ? LedFace.Expression.Angry : LedFace.Expression.Happy, 2f);
        return true;
    }
}
