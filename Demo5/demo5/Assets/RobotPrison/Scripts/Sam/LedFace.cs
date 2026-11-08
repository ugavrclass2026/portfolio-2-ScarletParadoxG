using UnityEngine;

/// <summary>
/// A robot's LED screen face: a tiny texture (32 x 20 pixels, point-filtered so every pixel reads as an LED) redrawn
/// every frame. The eyes show an expression and it blinks every few seconds. Lip sync comes from the voice itself:
/// every frame it looks at the 20 ms of the clip that is playing right now and measures
///   loudness  (RMS)                 how far the mouth opens (closed between syllables and on m, b, p)
///   hiss      (zero-crossing rate)  which shape: few crossings = round (oo, oh), some = open (ah, eh),
///                                   many = teeth (s, sh, f, ee), since hissy sounds flip sign very often
/// Used by Sam and by the player's robot (which just flaps while you talk).
/// </summary>
public class LedFace : MonoBehaviour
{
    public enum Expression { Neutral, Happy, Angry, Sad, Smug, Surprised, Thinking }

    public Renderer screen;                                   // a quad with an Unlit material
    public Color ledColor = new Color(1f, 0.2f, 0.12f);
    public Color offColor = new Color(0.06f, 0.03f, 0.03f);
    [Tooltip("The expression it goes back to after Show() wears off")]
    public Expression resting = Expression.Neutral;
    [Tooltip("Sam's signature crack across the screen")]
    public bool slashScar;

    [Header("Lip sync")]
    [Tooltip("The mouth follows what this audio source is playing")]
    public AudioSource voice;
    [Tooltip("Without a voice source: set this to 1 while talking (the mouth flaps), 0 when quiet")]
    public float talkLevel;
    // tuned on Sam's voice (am_onyx): voiced 20 ms windows cross zero 0.015-0.07 times per sample, hiss about 0.3
    public float loudnessGain = 6f;             // RMS -> mouth opening (0..1)
    public float roundBelow = 0.022f;           // zero crossings per sample: below = oo/oh
    public float teethAbove = 0.12f;            // above = s/sh/ee

    const int W = 32, H = 20;
    Texture2D tex;
    Color32[] px;
    Color32 on, off, crack;
    Expression expression;
    float expressionUntil, open, hiss, nextBlink, blinkUntil;
    readonly float[] window = new float[480];   // 20 ms at VelChat's 24 kHz

    /// <summary>Show an expression for a while, then go back to resting.</summary>
    public void Show(Expression e, float seconds = 3f) { expression = e; expressionUntil = Time.time + seconds; }

    void Start()
    {
        tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        px = new Color32[W * H];
        screen.material.SetTexture("_BaseMap", tex);
        on = ledColor; off = offColor; crack = new Color(0.7f, 0.75f, 0.8f);
        expression = resting;
    }

    void Update()
    {
        Listen();
        if (expressionUntil > 0f && Time.time > expressionUntil) { expression = resting; expressionUntil = 0f; }
        if (Time.time > nextBlink) { blinkUntil = Time.time + 0.12f; nextBlink = Time.time + Random.Range(2.5f, 5.5f); }

        Draw();
        tex.SetPixels32(px);
        tex.Apply(false);
    }

    // loudness and hiss of the 20 ms being played (read from the clip, so the phone filters don't change it)
    void Listen()
    {
        float targetOpen = talkLevel * (0.4f + 0.6f * Mathf.Abs(Mathf.Sin(Time.time * 13f))), targetHiss = 0f;
        if (voice != null && voice.isPlaying && voice.clip != null && voice.clip.samples > window.Length)
        {
            voice.clip.GetData(window, Mathf.Min(voice.timeSamples, voice.clip.samples - window.Length));
            float sum = 0f; int crossings = 0;
            for (int i = 0; i < window.Length; i++)
            {
                sum += window[i] * window[i];
                if (i > 0 && (window[i] >= 0f) != (window[i - 1] >= 0f)) crossings++;
            }
            targetOpen = Mathf.Clamp01(Mathf.Sqrt(sum / window.Length) * loudnessGain);
            targetHiss = crossings / (float)window.Length;
        }
        float k = 1f - Mathf.Exp(-Time.deltaTime * 25f);
        open = Mathf.Lerp(open, targetOpen, k);
        hiss = Mathf.Lerp(hiss, targetHiss, k);
    }

    // ---------- drawing (pixel coordinates: x right 0..31, y up 0..19) ----------

    void Draw()
    {
        for (int i = 0; i < px.Length; i++) px[i] = off;
        bool blink = Time.time < blinkUntil && expression != Expression.Surprised;
        Eye(9, true, blink);
        Eye(22, false, blink);
        Mouth();
        if (slashScar) { Line(3, 19, 14, 0, crack); Line(9, 9, 13, 12, crack); }
    }

    void Eye(int cx, bool left, bool blink)
    {
        if (blink) { Rect(cx - 2, 12, 4, 1, on); return; }
        switch (expression)
        {
            case Expression.Happy:                                      // ^ ^
                Line(cx - 2, 11, cx, 14, on); Line(cx, 14, cx + 2, 11, on); break;
            case Expression.Angry:                                      // brows slope down toward the nose
                Rect(cx - 2, 11, 4, 3, on);
                if (left) Line(cx - 3, 17, cx + 2, 15, on); else Line(cx - 2, 15, cx + 3, 17, on); break;
            case Expression.Sad:                                        // brows slope up toward the nose
                Rect(cx - 2, 11, 4, 3, on);
                if (left) Line(cx - 3, 15, cx + 2, 17, on); else Line(cx - 2, 17, cx + 3, 15, on); break;
            case Expression.Smug:                                       // half-closed, one brow up
                Rect(cx - 2, 11, 4, 2, on); Rect(cx - 2, 14, 4, 1, on);
                if (!left) Rect(cx - 2, 17, 4, 1, on); break;
            case Expression.Surprised:                                  // wide rings
                Outline(cx - 3, 10, 6, 6, on); break;
            case Expression.Thinking:                                   // looking up and away
                Rect(cx, 13, 3, 3, on); break;
            default:
                Rect(cx - 2, 11, 4, 4, on); break;
        }
    }

    void Mouth()
    {
        if (open > 0.08f)                                               // talking: the shape of the sound
        {
            int h = 1 + Mathf.RoundToInt(open * 5f);
            if (voice != null && hiss > teethAbove)                     // s, sh, f, ee: clenched teeth
            {
                Outline(10, 3, 12, 3, on);
                for (int x = 12; x < 21; x += 2) Set(x, 4, on);
            }
            else if (voice != null && hiss < roundBelow)                // oo, oh: a round mouth
                Outline(13, 4 - h / 2, 6, h + 2, on);
            else                                                        // ah, eh: wide open
                Rect(11, 5 - h / 2, 10, h, on);
            return;
        }
        switch (expression)
        {
            case Expression.Happy: Rect(12, 4, 8, 1, on); Rect(11, 5, 1, 1, on); Rect(20, 5, 1, 1, on); break;
            case Expression.Angry:
            case Expression.Sad: Rect(12, 5, 8, 1, on); Rect(11, 4, 1, 1, on); Rect(20, 4, 1, 1, on); break;
            case Expression.Smug: Rect(12, 4, 7, 1, on); Rect(19, 5, 1, 1, on); Rect(20, 6, 1, 1, on); break;
            case Expression.Surprised: Outline(14, 3, 4, 4, on); break;
            case Expression.Thinking:                                   // ". . ." filling in
                int dots = 1 + (int)(Time.time * 2.5f) % 3;
                for (int d = 0; d < dots; d++) Rect(12 + d * 4, 4, 2, 2, on);
                break;
            default: Rect(12, 4, 8, 1, on); break;
        }
    }

    void Set(int x, int y, Color32 c) { if (x >= 0 && x < W && y >= 0 && y < H) px[y * W + x] = c; }

    void Rect(int x, int y, int w, int h, Color32 c)
    {
        for (int j = y; j < y + h; j++) for (int i = x; i < x + w; i++) Set(i, j, c);
    }

    void Outline(int x, int y, int w, int h, Color32 c)
    {
        Rect(x, y, w, 1, c); Rect(x, y + h - 1, w, 1, c); Rect(x, y, 1, h, c); Rect(x + w - 1, y, 1, h, c);
    }

    void Line(int x0, int y0, int x1, int y1, Color32 c)                // Bresenham
    {
        int dx = Mathf.Abs(x1 - x0), dy = -Mathf.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, err = dx + dy;
        while (true)
        {
            Set(x0, y0, c);
            if (x0 == x1 && y0 == y1) break;
            int e2 = 2 * err;
            if (e2 >= dy) { err += dy; x0 += sx; }
            if (e2 <= dx) { err += dx; y0 += sy; }
        }
    }
}
