using UnityEngine;

/// <summary>
/// Sam's body language, from motion capture (adapted from lecture 7's AgentGestures). Rocketbox clips (Microsoft, MIT)
/// play on a Humanoid Animator and crossfade: loops for idle, listening and talking, plus one-shot gestures chosen per
/// sentence. The clips were captured standing, so he is seated in two steps: the whole model is lowered until its hips
/// rest on the chair, then foot IK plants his feet on the floor in front of it, which bends the knees. (Lowering the
/// body inside the IK pass instead would drag the hand goals along with it.) More IK keeps his head and eyes on you
/// and, while the line is open, brings his left hand (and his handset) up to his ear. Each gesture also sets an
/// expression on his LED face.
/// Sits on the model, next to its Animator (OnAnimatorIK needs that).
/// </summary>
[RequireComponent(typeof(Animator))]
public class AgentGestures : MonoBehaviour
{
    public Transform listener;          // the player's headset camera
    public AudioSource voice;           // Sam's voice (in the player's handset)
    public LedFace face;
    public float fade = 0.35f;          // crossfade time (s)

    [Header("Sitting")]
    public Transform leftFootTarget, rightFootTarget;
    [Tooltip("How far the model is lowered so the standing clips' hips rest on the chair (m)")]
    public float sitDrop = 0.36f;

    [Header("Phone")]
    public Transform handset;           // Sam's own handset
    public Transform handsetCradle, handsetAtEar;
    public Transform phoneHandTarget;   // where his left hand goes while holding the handset to his ear
    /// <summary>Set by VelChatClient while the line is open.</summary>
    public bool OnPhone { get; set; }

    // gesture name -> Animator states (clip names). Several states = pick one at random.
    static readonly string[] Idle_ = { "m_idle_neutral_01", "m_idle_breathe_02" };
    static readonly string[] Listen_ = { "m_gestic_listen_neutral_02", "m_gestic_listen_relaxed_01" };
    static readonly string[] Talk_ = { "m_gestic_talk_neutral_01", "m_gestic_talk_relaxed_01", "m_gestic_talk_relaxed_02" };
    static string[] OneShot(string g) => g switch
    {
        "wave" => new[] { "m_wave_01" },
        "shrug" => new[] { "m_gestic_shrug_01" },
        "think" => new[] { "m_gestic_thoughtful_01" },
        "nod" => new[] { "m_gestic_listen_accept_01", "m_gestic_listen_accept_03" },
        "shake" => new[] { "m_gestic_listen_deny_01" },
        "explain" or "point" => new[] { "m_gestic_presentation_right_01" },
        "big" or "excited" => new[] { "m_gestic_talk_excited_01" },
        "laugh" => new[] { "m_gestic_laugh_low" },
        _ => null,                      // beat, anything else: the talking loop
    };
    static LedFace.Expression? FaceFor(string g) => g switch
    {
        "wave" or "laugh" or "excited" or "big" => LedFace.Expression.Happy,
        "think" => LedFace.Expression.Thinking,
        "shake" => LedFace.Expression.Angry,
        "nod" or "explain" or "point" or "shrug" => LedFace.Expression.Smug,
        _ => null,
    };

    /// <summary>The clip (Animator state) names this needs; the scene builder makes one state per name.</summary>
    public static readonly string[] Clips =
    {
        "m_idle_neutral_01", "m_idle_breathe_02", "m_gestic_listen_neutral_02", "m_gestic_listen_relaxed_01",
        "m_gestic_talk_neutral_01", "m_gestic_talk_relaxed_01", "m_gestic_talk_relaxed_02", "m_wave_01", "m_gestic_shrug_01",
        "m_gestic_thoughtful_01", "m_gestic_listen_accept_01", "m_gestic_listen_accept_03", "m_gestic_listen_deny_01",
        "m_gestic_presentation_right_01", "m_gestic_talk_excited_01", "m_gestic_laugh_low",
    };
    public static bool Loops(string clip) => clip.Contains("idle") || clip.Contains("listen_neutral") || clip.Contains("listen_relaxed") || clip.Contains("talk_neutral") || clip.Contains("talk_relaxed");

    Animator anim;
    enum Loop { Idle, Listen, Talk, Think }
    Loop loop = Loop.Idle;
    string current, oneShot;
    float lookWeight, phoneWeight;

    void Awake()
    {
        anim = GetComponent<Animator>();
        transform.localPosition = Vector3.down * sitDrop;    // hips onto the chair (the clips are locked in place)
    }
    void Start() { Cross(Pick(Idle_)); }

    // ---- what VelChatClient calls ----
    public void Idle()
    {
        loop = Loop.Idle; oneShot = null; Cross(Pick(Idle_));
        if (face) face.Show(face.resting, 0f);                  // e.g. drop a leftover "thinking" face
    }
    public void Listen() { loop = Loop.Listen; oneShot = null; Cross(Pick(Listen_)); }
    public void Think()
    {
        if (loop == Loop.Think) return;
        loop = Loop.Think; oneShot = null; Cross("m_gestic_thoughtful_01");
        if (face) face.Show(LedFace.Expression.Thinking, 15f);
    }
    public void Play(string g, float seconds)
    {
        loop = Loop.Talk;
        g = string.IsNullOrEmpty(g) ? "" : g.Trim().ToLowerInvariant();
        var s = OneShot(g);
        oneShot = s != null ? Pick(s) : null;
        Cross(oneShot ?? Pick(Talk_), oneShot != null);
        if (face) face.Show(FaceFor(g) ?? face.resting, seconds);
    }

    /// <summary>Sam reacts to something the player did at the glass (from GestureDetector).</summary>
    public void React(string playerGesture)
    {
        string g = playerGesture switch { "wave" => "wave", "thumbsup" => "nod", "point" => "shrug", "knock" => "shake", "handsup" => "laugh", _ => "nod" };
        if (face) face.Show(FaceFor(g) ?? face.resting, 3f);
        if (voice != null && voice.isPlaying) return;           // mid-sentence: just the face
        var s = OneShot(g);
        if (s != null) { oneShot = Pick(s); Cross(oneShot, true); }
    }

    /// <summary>A gesture from the words alone (the rule-based way, as in BEAT, Cassell et al. 2001).</summary>
    public static string FromWords(string s)
    {
        string t = " " + s.ToLowerInvariant() + " ";
        bool Has(params string[] w) { foreach (var x in w) if (t.Contains(x)) return true; return false; }
        if (Has(" hello", " hi ", " hi,", " hey", "welcome", "goodbye", " bye")) return "wave";
        if (Has("not sure", "don't know", "do not know", "maybe", "perhaps", "depends")) return "shrug";
        if (Has(" haha", "funny", " joke")) return "laugh";
        if (Has(" great", " amazing", " awesome", " exciting", " love ")) return "excited";
        if (Has(" yes", " sure", " absolutely", " exactly", " right ")) return "nod";
        if (Has(" no ", " no,", " no.", " not really")) return "shake";
        if (Has(" you ", " you,", " you.", " your ", " you're", " this ", " here ")) return "explain";
        return "beat";
    }

    static string Pick(string[] a) => a[Random.Range(0, a.Length)];

    void Cross(string state, bool restart = false)
    {
        if (state == current && !restart) return;
        current = state;
        anim.CrossFadeInFixedTime(state, fade, 0, 0f);
    }

    void Update()
    {
        // a one-shot gesture or the thinking clip ends: back to the loop that fits
        var info = anim.GetCurrentAnimatorStateInfo(0);
        bool ending = !anim.IsInTransition(0) && info.normalizedTime > 0.92f && !info.loop;
        if (ending && (oneShot != null || loop == Loop.Think))
        {
            oneShot = null;
            if (loop == Loop.Talk && voice != null && voice.isPlaying) Cross(Pick(Talk_));
            else if (loop == Loop.Listen || loop == Loop.Think) Cross(Pick(Listen_));   // still waiting: attentive
            else { loop = Loop.Idle; Cross(Pick(Idle_)); }
        }

        // the handset is in his hand at his ear once the hand is mostly there, otherwise in its cradle
        phoneWeight = Mathf.MoveTowards(phoneWeight, OnPhone ? 1f : 0f, Time.deltaTime * 2f);
        if (handset)
        {
            var holder = phoneWeight > 0.7f ? handsetAtEar : handsetCradle;
            if (handset.parent != holder) { handset.SetParent(holder, false); handset.localPosition = Vector3.zero; handset.localRotation = Quaternion.identity; }
        }
    }

    void OnAnimatorIK(int layer)
    {
        // sit: plant the feet in front of the chair, knees forward
        Foot(AvatarIKGoal.LeftFoot, AvatarIKHint.LeftKnee, leftFootTarget);
        Foot(AvatarIKGoal.RightFoot, AvatarIKHint.RightKnee, rightFootTarget);

        // left hand up to his ear while the line is open
        if (phoneHandTarget)
        {
            float w = Mathf.SmoothStep(0f, 1f, phoneWeight);
            anim.SetIKPositionWeight(AvatarIKGoal.LeftHand, w);
            anim.SetIKPosition(AvatarIKGoal.LeftHand, phoneHandTarget.position);
        }

        // head and eyes on the listener
        if (listener)
        {
            lookWeight = Mathf.MoveTowards(lookWeight, 1f, Time.deltaTime);
            anim.SetLookAtWeight(0.85f * lookWeight, 0.1f, 0.8f, 1f, 0.6f);
            anim.SetLookAtPosition(listener.position);
        }
    }

    void Foot(AvatarIKGoal foot, AvatarIKHint knee, Transform target)
    {
        if (!target) return;
        anim.SetIKPositionWeight(foot, 1f); anim.SetIKPosition(foot, target.position);
        anim.SetIKRotationWeight(foot, 1f); anim.SetIKRotation(foot, target.rotation);
        anim.SetIKHintPositionWeight(knee, 1f); anim.SetIKHintPosition(knee, target.position + Vector3.up * 0.5f + target.forward * 0.3f);
    }
}
