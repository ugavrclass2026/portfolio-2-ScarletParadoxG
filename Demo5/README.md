# Robot Prison

A seated VR experience for Meta Quest 2 and 3. You're a small robot visiting **Screen Slasher Sam**, boss of the
notorious Robo Gang, in a prison visiting booth. You sit across the glass from him, pick up the phone and talk to him
out loud. He answers in character about his heists, his gang and his time inside, gestures as he talks, and reacts
when you wave, point or knock on the glass. You can see your own robot body reflected in the window.

## Purpose

My main purpose for this demo was to showcase how an AI it's avatar could come together to play a character with a distinct personality and role. Rather than having the AI be a general assistant or trainer, I wanted to give it unique context that could allow it more chances to emote and just generally be silly. I put a focus on making Sam extra expressive to emphasize his character.

## How to play

1. **Sit down** and put the headset on. The game lines your head up with the visitor's chair. If you shift in your
   seat, press **B** or **Y** to recenter.
2. **The phone on your right rings.** Reach over and grab it with **grip or trigger**, then hold it to your ear.
3. **Sam answers first.** When the phone's display says **SPEAK**, just talk. A short pause sends what you said.
   While he's thinking the display shows **...**
4. **Gesture at him:** wave, give a thumbs up, point at him, knock on the glass, or throw both hands up. He reacts
   right away, and answers out loud if the line is open.
5. **Let go of the phone** to hang up. Pick it up again to carry on the same conversation.

## Running it

- Open `demo5/` in **Unity 6000.5** with Android build support.
- VelChat's address goes in `demo5/Assets/RobotPrison/Resources/velchat_host.txt`. That file is kept out of git, so
  create it with the address from the course page.
- **Robot Prison ▸ Build Scene** generates the whole scene from code.
- **Robot Prison ▸ Build APK** writes `demo5/Builds/RobotPrison.apk`. Install it with
  `adb install -r Builds/RobotPrison.apk` and allow microphone access the first time it runs.

## How it works

### The AI (VelChat)

[VelChatClient.cs](demo5/Assets/RobotPrison/Scripts/Chat/VelChatClient.cs) talks to the lab's VelChat service over
Socket.IO.

- **Listening:** VelVoice records the microphone as Opus audio packets, and its silence gate passes only speech.
  When you pause, the packets go to VelChat in one `chat_message`.
- **Thinking:** VelChat transcribes your speech (Whisper) and a language model answers as Sam. Sam's personality,
  gang and heist history are in [SamPersona.cs](demo5/Assets/RobotPrison/Scripts/Chat/SamPersona.cs), sent as the
  system prompt. A `context_id` keeps the whole conversation's history on the server, so he remembers what you said.
- **Speaking:** the reply comes back as speech in a Kokoro voice (`am_onyx`), one sentence at a time. It plays from
  the handset's earpiece through a telephone filter (a 400 Hz to 3.2 kHz band plus a little distortion).
- **Gestures:** a second, one-off request asks the model to pick a gesture for each sentence (wave, shrug, nod,
  laugh and so on). Simple keyword rules stand in until its answer arrives.
- **Your gestures** reach Sam as short messages, such as *"(The visitor waves at you.)"*, so he can react in words.

### Sam's avatar

- **Body:** Sam is built on a Microsoft Rocketbox skeleton with its skin hidden. Solid robot parts (an orange plated
  body, a fedora, a screen for a face) are attached to the bones, so they move with the skeleton.
- **Motion capture:** Rocketbox motion-capture clips, recorded from real actors, drive the skeleton through a
  Humanoid Animator that blends between them.
  [AgentGestures.cs](demo5/Assets/RobotPrison/Scripts/Sam/AgentGestures.cs) chooses idle, listening, thinking,
  talking, or the gesture picked for each sentence.
- **IK:** the clips were recorded standing, so Unity's humanoid IK seats him (feet planted in front of the chair)
  and brings his left hand and handset up to his ear while you're on the line. It also turns his head and eyes
  toward you.
- **Face and lip sync:** [LedFace.cs](demo5/Assets/RobotPrison/Scripts/Sam/LedFace.cs) draws a 32×20-pixel LED face
  with expressions (smug, happy, angry, thinking and more), blinks, and his trademark crack. For lip sync it reads
  the 20 ms of voice playing right now: loudness sets how far the mouth opens, and how hissy the sound is picks the
  shape (round for *oo*, wide for *ah*, teeth for *s* and *ee*).

### Your avatar

- **Tracking:** your robot follows the headset and both controllers.
  [RobotAvatar.cs](demo5/Assets/RobotPrison/Scripts/Player/RobotAvatar.cs) pins its head to the headset, turns the
  body to follow your head (with a dead zone), and solves each arm with two-bone IK to its controller.
- **Hands:** claw hands follow the controller's sensors. Grip closes the fingers, the trigger curls the index
  finger, and lifting your thumb off the buttons raises the robot's thumb, so a point or a thumbs-up shows.
- **Legs:** they're posed sitting on the chair, since nothing tracks them.
- **Reflection:** the window is a stereo mirror
  ([StereoMirror.cs](demo5/Assets/RobotPrison/Scripts/Booth/StereoMirror.cs)). Each eye gets its own reflection
  camera, so the reflection has real depth. The glass shader adds it faintly on top of the view through the window.
  Only your robot and the handset are reflected, and your head is drawn only in the reflection, never from inside
  it. Your robot's LED face moves its mouth while you talk.

## Credits

- The VelChat client, motion-capture gestures, stereo mirror, two-bone IK and grabbing are adapted from the course's
  lecture 7 example project.
- Avatar skeleton and motion-capture clips: [Microsoft Rocketbox](https://github.com/microsoft/Microsoft-Rocketbox)
  (MIT).
- VelNet (for VelVoice and the Opus codec) is embedded in `demo5/Packages/` with one line patched, because
  `GetInstanceID()` is a compile error in Unity 6000.5.

  ### Link

	https://github.com/ugavrclass2026/portfolio-2-ScarletParadoxG/releases/tag/demo5

  ### Video

  https://youtu.be/I-EOFKibvuI
