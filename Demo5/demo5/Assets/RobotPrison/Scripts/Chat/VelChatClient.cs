using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Concentus.Structs;
using Newtonsoft.Json;
using SocketIOClient;
using SocketIOClient.Newtonsoft.Json;
using UnityEngine;
using VelNet.Voice;

/// <summary>
/// The phone line to Sam, through VelChat (the lab's AI service) over Socket.IO. Adapted from lecture 7's VelChatClient:
///   1. picking up the handset opens the line, and Sam speaks first (a text message tells him the visitor picked up);
///   2. while the line is open and Sam is quiet, VelVoice's silence gate passes your speech; a short pause ends your turn;
///   3. one "chat_message" with the Opus packets: VelChat transcribes them (Whisper), answers in character (with this
///      conversation's history, kept on the server by context_id) and speaks one sentence at a time (Kokoro, Opus 24 kHz);
///   4. a second, silent command-mode request picks one gesture per sentence; keyword rules fill in until it arrives;
///   5. each sentence plays from the handset's earpiece (which has a phone filter on it) and starts its gesture.
/// Gestures you make at the glass arrive as short text messages, like "(The visitor waves at you.)".
/// </summary>
public class VelChatClient : MonoBehaviour
{
    [Tooltip("VelChat's address. Empty: read from Resources/velchat_host.txt (kept out of git)")]
    public string host = "";
    public string voiceName = SamPersona.Voice;
    public VelVoice mic;
    public AudioSource voice;           // in the player's handset earpiece
    public AgentGestures sam;
    public TextMesh status;             // the little display on the phone
    public float pauseToSend = 0.8f;    // seconds of silence that end your turn
    public float gestureCooldown = 6f;  // at most one gesture message this often
    [Tooltip("Sam's voice is multiplied by this as it is decoded (an AudioSource's volume can't go above 1)")]
    public float voiceGain = 1.4f;

    public bool OnCall { get; private set; }
    /// <summary>True while the player's voice is passing the microphone's silence gate (drives their LED mouth).</summary>
    public bool PlayerSpeaking => Time.time - lastVoiceTime < 0.15f;

    SocketIOUnity socket;
    OpusDecoder decoder;
    readonly float[] pcm = new float[480];
    readonly List<string> packets = new List<string>();
    readonly List<AudioClip> clips = new List<AudioClip>();
    AudioClip filling;
    string contextId, greeting;         // greeting: sent as soon as the line is free
    bool waiting, wantGestures, micStarted, listening, playerTurn, calledBefore;
    float lastPacketTime, lastVoiceTime = -10f, lastSpoke = -10f, lastGestureMessage = -10f;
    List<string> sentenceGestures = new List<string>();
    int sentencePlaying = -1;

    bool Connected => socket != null && socket.Connected;
    bool SamSpeaking => voice.isPlaying || clips.Count > 0;

    class AudioFrame { public byte[] frame; public int frame_number; public int total_frames; public string context_id; }
    class Thinking { public string prompt; public string context_id; }
    class Done { public string final_text; public string context_id; }

    void Start()
    {
        decoder = new OpusDecoder(24000, 1);
        contextId = Guid.NewGuid().ToString();     // a new conversation every time the app starts
#if UNITY_ANDROID && !UNITY_EDITOR
        if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone))
            UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone);
#endif
        // VelVoice raises this (from its Update) for every 40 ms Opus packet that passes its silence gate
        mic.encodedFrameAvailable += frame =>
        {
            lastVoiceTime = Time.time;
            if (!listening) return;
            packets.Add(Convert.ToBase64String(frame.array, 0, frame.count));
            lastPacketTime = Time.time;
        };

        if (string.IsNullOrWhiteSpace(host)) { var t = Resources.Load<TextAsset>("velchat_host"); host = t ? t.text.Trim() : ""; }
        if (string.IsNullOrWhiteSpace(host)) { Show("NO LINE\n(add velchat_host.txt)"); return; }
        Connect();
        Show("PICK UP\nTHE PHONE");
    }

    void Connect()
    {
        socket = new SocketIOUnity(host, new SocketIOOptions
        {
            Query = new Dictionary<string, string> { { "token", "QUEST" } },
            EIO = EngineIO.V4,
            Transport = SocketIOClient.Transport.TransportProtocol.WebSocket,
        });
        socket.JsonSerializer = new NewtonsoftJsonSerializer();
        socket.OnConnected += (s, e) => UnityThread.executeInUpdate(() =>
        {
            Debug.Log("[RobotPrison] connected to " + host);
            if (!OnCall) Show("PICK UP\nTHE PHONE");
        });
        socket.OnDisconnected += (s, e) => UnityThread.executeInUpdate(() => { Debug.Log("[RobotPrison] disconnected: " + e); Show("LINE DOWN"); });
        socket.OnError += (s, e) => UnityThread.executeInUpdate(() => Debug.Log("[RobotPrison] socket error: " + e));

        // the request was accepted; for speech, its prompt is what VelChat heard
        socket.OnUnityThread("ai_thinking", r =>
        {
            var m = r.GetValue<Thinking>();
            if (string.IsNullOrEmpty(m.context_id)) return;             // the gesture request has no context id
            Debug.Log("[RobotPrison] heard: " + m.prompt);
        });
        socket.OnUnityThread("ai_full_response_done", r =>
        {
            var m = r.GetValue<Done>();
            if (string.IsNullOrEmpty(m.context_id)) { if (wantGestures) OnGestures(m.final_text); return; }
            Debug.Log("[RobotPrison] Sam: " + m.final_text);
            var sentences = SplitSentences(m.final_text);
            sentenceGestures = new List<string>();
            foreach (var s in sentences) sentenceGestures.Add(AgentGestures.FromWords(s));   // until the model's choice arrives
            AskForGestures(sentences);
            waiting = false;
        });
        // the spoken answer: Opus, 24 kHz, 480-sample frames; frame 0 starts a new sentence
        socket.OnUnityThread("audio_frame", r =>
        {
            if (!OnCall) return;                                        // hung up: drop the rest
            var m = r.GetValue<AudioFrame>();
            if (m.frame_number == 0)
            {
                filling = AudioClip.Create("sentence", m.total_frames * 480, 1, 24000, false);
                clips.Add(filling);
            }
            int n = decoder.Decode(m.frame, 0, m.frame.Length, pcm, 0, 480);
            for (int i = 0; i < n; i++) pcm[i] = Mathf.Clamp(pcm[i] * voiceGain, -1f, 1f);
            if (n > 0 && filling != null) filling.SetData(pcm, m.frame_number * 480);
        });
        socket.OnUnityThread("error_response", r =>
        {
            Debug.LogWarning("[RobotPrison] VelChat error: " + r);
            waiting = false;
            sam.Idle();
            Show("BAD LINE\nTRY AGAIN");
        });
        socket.Connect();
    }

    // ---------- called by the phone and the gesture detector ----------

    public void PickUp()
    {
        OnCall = true;
        sam.OnPhone = true;
        StartMicrophone();
        greeting = calledBefore ? "(The visitor picks up the phone again.)" : "(The visitor picks up the phone.)";
        calledBefore = true;
        if (!Connected) Show("CONNECTING...");
    }

    public void HangUp()
    {
        OnCall = false;
        sam.OnPhone = false;
        greeting = null;
        voice.Stop(); clips.Clear(); filling = null; sentencePlaying = -1;
        listening = playerTurn = false; packets.Clear();
        sam.Idle();
        Show("PICK UP\nTHE PHONE");
    }

    /// <summary>Tell Sam what the player just did, if the line is open and nobody is talking.</summary>
    public void NotifyGesture(string what)
    {
        if (!OnCall || waiting || SamSpeaking || playerTurn || Time.time - lastGestureMessage < gestureCooldown) return;
        lastGestureMessage = Time.time;
        SendText($"(The visitor {what}.)");
    }

    // ---------- the conversation ----------

    void Update()
    {
        if (!OnCall) return;
        StartMicrophone();

        // Sam answers the phone first (once connected, and once any earlier request has finished)
        if (greeting != null && Connected && !waiting) { SendText(greeting); greeting = null; }

        // your turn: listen while Sam is quiet; a pause sends what you said
        if (voice.isPlaying) lastSpoke = Time.time;
        bool canListen = micStarted && Connected && greeting == null && !waiting && !SamSpeaking && Time.time - lastSpoke > 0.5f;
        if (canListen && !listening) { packets.Clear(); Show("SPEAK"); }
        listening = canListen;
        if (listening && packets.Count > 0)
        {
            if (!playerTurn) { playerTurn = true; sam.Listen(); Show("LISTENING..."); }
            if (Time.time - lastPacketTime > pauseToSend)
            {
                playerTurn = false;
                if (packets.Count >= 12) SendAudio();                   // about half a second of speech
                else { packets.Clear(); sam.Idle(); Show("SPEAK"); }
            }
        }

        // Sam's turn: play the sentences in order; each one starts its gesture
        if (!voice.isPlaying && clips.Count > 0)
        {
            voice.clip = clips[0]; clips.RemoveAt(0);
            voice.Play();
            sentencePlaying++;
            string g = sentencePlaying < sentenceGestures.Count ? sentenceGestures[sentencePlaying] : "beat";
            sam.Play(g, voice.clip.length);
            Show("...");
        }
        else if (!voice.isPlaying && clips.Count == 0 && sentencePlaying >= 0 && !waiting)
        {
            sentencePlaying = -1;
            sam.Idle();
        }
    }

    void StartMicrophone()
    {
        if (micStarted) return;
#if UNITY_ANDROID && !UNITY_EDITOR
        if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone)) return;
#endif
        mic.StartMicrophone();
        micStarted = true;
    }

    void SendAudio()
    {
        var toSend = new List<string>(packets);
        packets.Clear();
        Debug.Log($"[RobotPrison] sending {toSend.Count} audio packets");
        Send(new Dictionary<string, object> { { "prompt", "" }, { "opusAudioPackets", toSend } });
    }

    void SendText(string text)
    {
        Debug.Log("[RobotPrison] sending: " + text);
        Send(new Dictionary<string, object> { { "prompt", text } });
    }

    // one request at a time: VelChat is shared, so wait for ai_full_response_done before the next
    void Send(Dictionary<string, object> message)
    {
        if (!Connected || waiting) return;
        message["context_id"] = contextId;
        message["agent_system_prompt"] = SamPersona.Prompt;
        message["force_response_type"] = "text";
        message["voice_mode"] = voiceName;
        socket.Emit("chat_message", message);
        waiting = true;
        listening = false;
        sam.Think();
        Show("...");
    }

    // A second, one-shot request in command mode: no history, no speech. Its events carry no context id.
    void AskForGestures(List<string> said)
    {
        wantGestures = true;
        var numbered = new System.Text.StringBuilder();
        for (int i = 0; i < said.Count; i++) numbered.Append(i + 1).Append(". ").Append(said[i]).Append('\n');
        socket.Emit("chat_message", new Dictionary<string, object>
        {
            { "prompt", numbered.ToString() },
            { "command_mode", true },
            { "command_system_prompt",
              "You choose hand and head gestures for a robot gangster talking on a prison phone. The user message is what he is " +
              "about to say, as numbered sentences. Reply with ONLY a JSON array of strings, exactly one per numbered sentence, " +
              "each one of: wave, shrug, think, nod, shake, explain, excited, laugh, beat. " +
              "wave = greeting or goodbye; shrug = unsure or playing innocent; think = considering; nod = agreeing; shake = disagreeing; " +
              "explain = describing a heist or a plan; excited = bragging; laugh = something funny; beat = anything else. " +
              "Use beat for most sentences; at most one wave." },
            { "voice_mode", "" },
        });
    }

    void OnGestures(string json)
    {
        wantGestures = false;
        try
        {
            // models sometimes wrap JSON in extra words: take the part between [ and ]
            var m = Regex.Match(json, @"\[[^\]]*\]");
            var list = JsonConvert.DeserializeObject<List<string>>(m.Success ? m.Value : json);
            for (int i = 0; i < list.Count && i < sentenceGestures.Count; i++) sentenceGestures[i] = list[i];
            // the sentence already playing switches to the model's choice
            if (sentencePlaying >= 0 && sentencePlaying < sentenceGestures.Count && voice.isPlaying)
                sam.Play(sentenceGestures[sentencePlaying], voice.clip.length - voice.time);
        }
        catch (Exception e) { Debug.Log("[RobotPrison] gesture JSON not understood: " + json + " (" + e.Message + ")"); }
    }

    static List<string> SplitSentences(string text)
    {
        var list = new List<string>();
        foreach (var s in Regex.Split(text.Trim(), @"(?<=[.!?])\s+")) if (s.Trim().Length > 0) list.Add(s.Trim());
        if (list.Count == 0) list.Add(text);
        return list;
    }

    void Show(string s) { if (status) status.text = s; }

    void OnDestroy() { socket?.Disconnect(); socket?.Dispose(); }
}
