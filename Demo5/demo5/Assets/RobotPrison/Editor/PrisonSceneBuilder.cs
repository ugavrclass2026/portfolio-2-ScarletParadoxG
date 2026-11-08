using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features.Interactions;
using VelNet.Voice;

/// <summary>
/// Builds Assets/RobotPrison/RobotPrison.unity from scratch, so the whole scene is readable as code and can be
/// rebuilt after any change (the same approach as lecture 7's AvatarDemoBuilder). Menu: Robot Prison ▸ Build Scene.
///
/// Layout, in meters. The visitor sits at the origin facing +Z with their eyes at (0, 1.2, 0). The visiting window
/// is at z = 0.6, with a phone on the visitor's right-hand wall. Sam sits on the far side at z = 1.45, facing the
/// visitor, with his own phone on his left.
/// </summary>
public static class PrisonSceneBuilder
{
    const string Root = "Assets/RobotPrison";
    const string ScenePath = Root + "/RobotPrison.unity";
    const string SamFbx = Root + "/Models/Rocketbox/Male_Adult_01.fbx";
    const string ClipDir = Root + "/Animations/";

    const float GlassZ = 0.6f, SamZ = 1.45f, PhoneWallX = 0.62f;
    static readonly Vector3 SeatEye = new Vector3(0f, 1.2f, 0f);
    static readonly Vector2 GlassSize = new Vector2(1.0f, 0.95f);
    static readonly Vector3 GlassCenter = new Vector3(0f, 1.275f, GlassZ);

    static int L(string name) => LayerMask.NameToLayer(name);

    [MenuItem("Robot Prison/Build Scene")]
    public static void Build()
    {
        SetupProject();
        SetupSamImport();

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        BuildLighting();
        var room = BuildRoom();
        var glass = BuildGlass(room);

        // the visitor: headset, controllers, robot body
        var origin = new GameObject("XR Origin").transform;
        var cam = BuildHeadset(origin);
        glass.GetComponent<StereoMirror>().head = cam.transform;           // the reflection follows your eyes
        var leftCtrl = BuildController(origin, true);
        var rightCtrl = BuildController(origin, false);
        var player = BuildPlayer(cam.transform, leftCtrl, rightCtrl);

        // the phone line: microphone + VelChat
        var line = new GameObject("Phone Line (VelChat)");
        var mic = line.AddComponent<VelVoice>(); mic.autostartMicrophone = false;
        var chat = line.AddComponent<VelChatClient>(); chat.mic = mic;
        player.chat = chat;

        // the phones (the visitor's on their right, Sam's on his left: both on the +X wall)
        var visitorPhone = BuildVisitorPhone(room, new Vector3(0f, 1.05f, 0.3f), chat);
        var samCradle = Anchor(room, "Sam Handset Cradle", new Vector3(PhoneWallX - 0.035f, 1.08f, 1.0f), HandsetOnWall);
        PhoneBase(room, new Vector3(0f, 1.05f, 1.0f));
        var samHandset = Handset("Sam's Handset", Mat("Phone", new Color(0.12f, 0.12f, 0.13f)));
        samHandset.SetParent(samCradle, false);
        Cord(room, new Vector3(PhoneWallX - 0.015f, 0.93f, 1.0f), samHandset.Find("Cord Socket"));

        // Sam
        var sam = BuildSam(cam.transform, chat.voice, samHandset, samCradle);
        chat.sam = sam;

        // gestures and seating
        var gd = new GameObject("Gesture Detector").AddComponent<GestureDetector>();
        gd.head = cam.transform; gd.leftHand = leftCtrl; gd.rightHand = rightCtrl;
        gd.leftPose = leftCtrl.GetComponent<HandPose>(); gd.rightPose = rightCtrl.GetComponent<HandPose>();
        gd.glass = glass; gd.samHead = sam.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
        gd.sam = sam; gd.chat = chat; gd.playerFace = player.face;

        var seat = new GameObject("Seat Calibrator").AddComponent<SeatCalibrator>();
        seat.rig = origin; seat.head = cam.transform;
        seat.seatEye = Anchor(room, "Seat Eye Point", SeatEye, Quaternion.identity);

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        Debug.Log("[RobotPrison] scene built: " + ScenePath);
    }

    // ---------- the APK ----------

    const string ApkPath = "Builds/RobotPrison.apk";                    // Builds/ is in .gitignore

    /// <summary>
    /// Builds Builds/RobotPrison.apk for Quest 2 and 3 from the scene (building the scene first if it doesn't exist yet).
    /// Install it with: adb install -r Builds/RobotPrison.apk
    /// Batch: Unity -batchmode -quit -projectPath . -buildTarget Android -executeMethod PrisonSceneBuilder.BuildApk
    /// </summary>
    [MenuItem("Robot Prison/Build APK")]
    public static void BuildApk()
    {
        if (!System.IO.File.Exists(ScenePath)) Build();
        SetupProject();
        PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "com.portfolio2.robotprison");
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = ApkPath,
            target = BuildTarget.Android,
            options = BuildOptions.None,
        });
        var s = report.summary;
        Debug.Log($"[RobotPrison] APK build {s.result}: {ApkPath}, {s.totalSize / (1024 * 1024)} MB, {s.totalErrors} errors, {s.totalTime.TotalSeconds:F0} s");
        if (Application.isBatchMode && s.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
    }

    // ---------- project ----------

    static void SetupProject()
    {
        EnsureLayers("MirrorSurface", "MirrorOnly", "Player");
        PlayerSettings.productName = "Robot Prison";
        PlayerSettings.Android.forceInternetPermission = true;          // VelChat is on the internet

        // controller profiles: Quest 2 (Touch) and Quest 3 (Touch Plus), on the headset and over Link
        foreach (var group in new[] { BuildTargetGroup.Android, BuildTargetGroup.Standalone })
        {
            UnityEditor.XR.OpenXR.Features.FeatureHelpers.RefreshFeatures(group);
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
            if (settings == null) continue;
            foreach (var f in settings.GetFeatures<OpenXRInteractionFeature>())
                if (f is OculusTouchControllerProfile || f is MetaQuestTouchPlusControllerProfile) f.enabled = true;
            EditorUtility.SetDirty(settings);
        }
    }

    // The Rocketbox model is Humanoid; its clips share its skeleton, so they copy its avatar (as in lecture 7).
    static void SetupSamImport()
    {
        var model = (ModelImporter)AssetImporter.GetAtPath(SamFbx);
        if (model.animationType != ModelImporterAnimationType.Human)
        {
            model.animationType = ModelImporterAnimationType.Human;
            model.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            model.materialImportMode = ModelImporterMaterialImportMode.None;    // the skin is hidden anyway
            model.SaveAndReimport();
        }
        var avatar = AssetDatabase.LoadAllAssetsAtPath(SamFbx).OfType<Avatar>().First();
        foreach (var name in AgentGestures.Clips)
        {
            var imp = (ModelImporter)AssetImporter.GetAtPath(ClipDir + name + ".fbx");
            if (imp == null) throw new System.Exception("missing clip " + name);
            if (imp.animationType == ModelImporterAnimationType.Human && imp.clipAnimations.Length == 1 && imp.clipAnimations[0].name == name) continue;
            imp.animationType = ModelImporterAnimationType.Human;
            imp.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
            imp.sourceAvatar = avatar;
            imp.materialImportMode = ModelImporterMaterialImportMode.None;
            imp.importBlendShapes = false;
            var c = imp.defaultClipAnimations[0];
            c.name = name;
            c.loopTime = AgentGestures.Loops(name);
            c.lockRootRotation = c.lockRootHeightY = c.lockRootPositionXZ = true;    // in place: he stays in his chair
            c.keepOriginalOrientation = c.keepOriginalPositionY = c.keepOriginalPositionXZ = true;
            imp.clipAnimations = new[] { c };
            imp.SaveAndReimport();
        }
    }

    static AnimatorController BuildSamController()
    {
        const string path = ClipDir + "Sam.controller";
        AssetDatabase.DeleteAsset(path);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
        var layers = ctrl.layers; layers[0].iKPass = true; ctrl.layers = layers;     // OnAnimatorIK: sitting, phone, look-at
        var sm = ctrl.layers[0].stateMachine;
        foreach (var name in AgentGestures.Clips)
        {
            var clip = AssetDatabase.LoadAllAssetsAtPath(ClipDir + name + ".fbx").OfType<AnimationClip>().First(c => !c.name.StartsWith("__preview"));
            var st = sm.AddState(name); st.motion = clip;
            if (name == "m_idle_neutral_01") sm.defaultState = st;
        }
        EditorUtility.SetDirty(ctrl);
        return ctrl;
    }

    // ---------- the room ----------

    static void BuildLighting()
    {
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.3f, 0.31f, 0.34f);
        // the visitor's side is brighter than Sam's, which is what makes the visitor's reflection show in the glass
        Light("Booth Light", LightType.Point, new Vector3(0f, 2.3f, 0.05f), Quaternion.identity, new Color(1f, 0.95f, 0.85f), 2.2f, 3.5f);
        Light("Cell Light", LightType.Spot, new Vector3(0f, 2.45f, 1.1f), Quaternion.LookRotation(new Vector3(0f, -1f, 0.25f)), new Color(0.85f, 0.9f, 1f), 5f, 4f);
    }

    static void Light(string name, LightType type, Vector3 pos, Quaternion rot, Color color, float intensity, float range)
    {
        var l = new GameObject(name).AddComponent<Light>();
        l.type = type; l.color = color; l.intensity = intensity; l.range = range; l.spotAngle = 75f;
        l.shadows = LightShadows.None;                                      // shadows are expensive on Quest
        l.transform.SetPositionAndRotation(pos, rot);
    }

    static Transform BuildRoom()
    {
        var room = new GameObject("Visiting Room").transform;
        Material floor = Mat("Floor", new Color(0.36f, 0.37f, 0.38f)), visitorWall = Mat("Visitor Wall", new Color(0.55f, 0.62f, 0.56f)),
                 cellWall = Mat("Cell Wall", new Color(0.3f, 0.3f, 0.32f)), steel = Mat("Steel", new Color(0.55f, 0.57f, 0.6f), 0.6f),
                 stripe = Mat("Warning Stripe", new Color(0.95f, 0.5f, 0.08f)), chair = Mat("Chair", new Color(0.25f, 0.3f, 0.42f));

        Box(room, "Floor", new Vector3(0f, -0.05f, 0.7f), new Vector3(1.4f, 0.1f, 3.6f), floor);
        Box(room, "Ceiling", new Vector3(0f, 2.65f, 0.7f), new Vector3(1.4f, 0.1f, 3.6f), cellWall);

        // visitor's booth
        Box(room, "Visitor Back Wall", new Vector3(0f, 1.3f, -1.05f), new Vector3(1.4f, 2.6f, 0.1f), visitorWall);
        foreach (float x in new[] { -0.65f, 0.65f })
            Box(room, "Visitor Partition", new Vector3(x, 1.3f, -0.2f), new Vector3(0.06f, 2.6f, 1.6f), visitorWall);
        Box(room, "Visitor Counter", new Vector3(0f, 0.76f, 0.43f), new Vector3(1.24f, 0.04f, 0.34f), steel);
        Box(room, "Visitor Chair Seat", new Vector3(0f, 0.45f, -0.02f), new Vector3(0.45f, 0.05f, 0.42f), chair);
        Box(room, "Visitor Chair Back", new Vector3(0f, 0.78f, -0.25f), new Vector3(0.45f, 0.6f, 0.04f), chair);
        Box(room, "Visitor Chair Post", new Vector3(0f, 0.22f, -0.02f), new Vector3(0.06f, 0.44f, 0.06f), steel);

        // the dividing wall around the window
        Box(room, "Wall Below Window", new Vector3(0f, 0.4f, GlassZ), new Vector3(1.24f, 0.8f, 0.08f), visitorWall);
        Box(room, "Wall Above Window", new Vector3(0f, 2.2f, GlassZ), new Vector3(1.24f, 0.9f, 0.08f), visitorWall);
        foreach (float x in new[] { -0.56f, 0.56f })
            Box(room, "Window Jamb", new Vector3(x, GlassCenter.y, GlassZ), new Vector3(0.12f, GlassSize.y, 0.08f), visitorWall);
        foreach (var (pos, size) in new[] {
            (new Vector3(0f, GlassCenter.y + GlassSize.y / 2f, GlassZ), new Vector3(GlassSize.x + 0.04f, 0.03f, 0.1f)),
            (new Vector3(0f, GlassCenter.y - GlassSize.y / 2f, GlassZ), new Vector3(GlassSize.x + 0.04f, 0.03f, 0.1f)),
            (new Vector3(-GlassSize.x / 2f, GlassCenter.y, GlassZ), new Vector3(0.03f, GlassSize.y, 0.1f)),
            (new Vector3(GlassSize.x / 2f, GlassCenter.y, GlassZ), new Vector3(0.03f, GlassSize.y, 0.1f)) })
            Box(room, "Window Frame", pos, size, steel);
        Label(room, "VISITATION  -  ALL CALLS ARE MONITORED", new Vector3(0f, 1.95f, GlassZ - 0.045f), Quaternion.identity, 0.035f, new Color(0.15f, 0.17f, 0.15f));

        // Sam's side
        Box(room, "Cell Back Wall", new Vector3(0f, 1.3f, 2.45f), new Vector3(1.4f, 2.6f, 0.1f), cellWall);
        Box(room, "Cell Stripe", new Vector3(0f, 1.0f, 2.395f), new Vector3(1.24f, 0.12f, 0.01f), stripe);
        foreach (float x in new[] { -0.65f, 0.65f })
            Box(room, "Cell Partition", new Vector3(x, 1.3f, 1.5f), new Vector3(0.06f, 2.6f, 1.8f), cellWall);
        Box(room, "Cell Counter", new Vector3(0f, 0.76f, 0.77f), new Vector3(1.24f, 0.04f, 0.34f), steel);
        Box(room, "Sam Chair Seat", new Vector3(0f, 0.45f, SamZ + 0.03f), new Vector3(0.5f, 0.05f, 0.45f), steel);
        Box(room, "Sam Chair Back", new Vector3(0f, 0.8f, SamZ + 0.27f), new Vector3(0.5f, 0.7f, 0.05f), steel);
        Box(room, "Sam Chair Post", new Vector3(0f, 0.22f, SamZ + 0.03f), new Vector3(0.07f, 0.44f, 0.07f), steel);
        Label(room, "COGSWORTH PENITENTIARY FOR ROBOTS", new Vector3(0f, 2.05f, 2.39f), Quaternion.identity, 0.045f, new Color(0.9f, 0.9f, 0.85f));
        // (3D text draws on top of everything, so signs go where nothing passes in front of them)
        Label(room, "CELL BLOCK C  -  MAXIMUM SECURITY", new Vector3(0f, 1.9f, 2.385f), Quaternion.identity, 0.025f, new Color(0.95f, 0.55f, 0.2f));
        return room;
    }

    // The window: an invisible collider (so the handset bumps into it) and a quad that adds the visitor's reflection.
    static Transform BuildGlass(Transform room)
    {
        var col = new GameObject("Glass Collider").AddComponent<BoxCollider>();
        col.transform.SetParent(room); col.transform.position = GlassCenter; col.size = new Vector3(GlassSize.x, GlassSize.y, 0.01f);

        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = "Window Glass";
        Object.DestroyImmediate(q.GetComponent<Collider>());
        q.transform.SetParent(room);
        q.transform.SetPositionAndRotation(GlassCenter, Quaternion.identity);      // seen from the visitor (its -Z side)
        q.transform.localScale = new Vector3(GlassSize.x, GlassSize.y, 1f);
        q.layer = L("MirrorSurface");
        var mat = LoadOrCreate("Glass Reflection", Shader.Find("RobotPrison/GlassReflection"));
        mat.SetFloat("_Strength", 0.35f);
        var r = q.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off;
        var mirror = q.AddComponent<StereoMirror>();
        mirror.size = GlassSize; mirror.resolution = 512; mirror.far = 6f;
        // Only you (and the handset) show in the glass: reflecting the whole bright booth would wash Sam out.
        mirror.reflect = (1 << L("Player")) | (1 << L("MirrorOnly"));
        return q.transform;
    }

    // ---------- the visitor ----------

    static Camera BuildHeadset(Transform origin)
    {
        var go = new GameObject("Main Camera") { tag = "MainCamera" };
        go.transform.SetParent(origin, false);
        go.transform.localPosition = SeatEye;                               // the editor's view until a headset tracks it
        var cam = go.AddComponent<Camera>();
        cam.nearClipPlane = 0.02f; cam.farClipPlane = 30f;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
        cam.cullingMask = ~(1 << L("MirrorOnly"));                           // your own head shows only in the glass
        go.AddComponent<AudioListener>();
        Track(go, "<XRHMD>/centerEyePosition", "<XRHMD>/centerEyeRotation", "<XRHMD>/trackingState");
        return cam;
    }

    static Transform BuildController(Transform origin, bool left)
    {
        string side = left ? "{LeftHand}" : "{RightHand}";
        var go = new GameObject(left ? "Left Controller" : "Right Controller");
        go.transform.SetParent(origin, false);
        Track(go, $"<XRController>{side}/devicePosition", $"<XRController>{side}/deviceRotation", $"<XRController>{side}/trackingState");
        var grabPoint = new GameObject("Grab Point").transform; grabPoint.SetParent(go.transform, false);
        var hand = go.AddComponent<Hand>();
        hand.grabPoint = grabPoint;
        hand.grabAction = new InputAction("Grab", InputActionType.Button);           // grip or trigger, whichever you like
        hand.grabAction.AddBinding($"<XRController>{side}/gripPressed");
        hand.grabAction.AddBinding($"<XRController>{side}/triggerPressed");
        go.AddComponent<HandPose>().isLeft = left;
        return go.transform;
    }

    static void Track(GameObject go, string position, string rotation, string state)
    {
        var tpd = go.AddComponent<TrackedPoseDriver>();
        tpd.positionInput = new InputActionProperty(new InputAction("Position", InputActionType.Value, position, expectedControlType: "Vector3"));
        tpd.rotationInput = new InputActionProperty(new InputAction("Rotation", InputActionType.Value, rotation, expectedControlType: "Quaternion"));
        tpd.trackingStateInput = new InputActionProperty(new InputAction("Tracking State", InputActionType.Value, state, expectedControlType: "Integer"));
    }

    // The visitor's robot (built like lecture 7's IK robot): a box body pinned to the headset, IK arms to the
    // controllers, claw hands that follow the triggers and thumbs, an LED face only the glass shows, and legs on the chair.
    static RobotAvatar BuildPlayer(Transform hmd, Transform leftCtrl, Transform rightCtrl)
    {
        Material body = Mat("Player Body", new Color(0.45f, 0.55f, 0.66f), 0.5f), joint = Mat("Player Joint", new Color(0.16f, 0.18f, 0.22f), 0.5f);
        var root = new GameObject("Player Robot").transform;
        Transform Bone(string n, Transform p, Vector3 pos) { var t = new GameObject(n).transform; t.SetParent(p); t.position = pos; return t; }
        var hips = Bone("Hips", root, new Vector3(0f, 0.95f, 0f));
        var chest = Bone("Chest", hips, new Vector3(0f, 1.32f, 0f));
        var neck = Bone("Neck", chest, new Vector3(0f, 1.5f, 0f));
        var head = Bone("Head", neck, new Vector3(0f, 1.58f, 0f));
        Transform lu = Bone("L Upper Arm", chest, new Vector3(-0.2f, 1.44f, 0f)), ll = Bone("L Forearm", lu, new Vector3(-0.47f, 1.44f, 0f)), lh = Bone("L Hand", ll, new Vector3(-0.73f, 1.44f, 0f));
        Transform ru = Bone("R Upper Arm", chest, new Vector3(0.2f, 1.44f, 0f)), rl = Bone("R Forearm", ru, new Vector3(0.47f, 1.44f, 0f)), rh = Bone("R Hand", rl, new Vector3(0.73f, 1.44f, 0f));

        Box(hips, "Pelvis", hips.position, new Vector3(0.3f, 0.14f, 0.2f), joint, false);
        Box(chest, "Torso", new Vector3(0f, 1.22f, 0f), new Vector3(0.36f, 0.44f, 0.22f), body, false);
        Limb(neck, neck.position, head.position, 0.07f, joint);
        foreach (var (a, b, thick) in new[] { (lu, ll, 0.085f), (ll, lh, 0.075f), (ru, rl, 0.085f), (rl, rh, 0.075f) })
        {
            var g = Prim(PrimitiveType.Capsule, root, Vector3.zero, Vector3.one, body); g.name = a.name + " Visual";
            var lv = g.AddComponent<LimbVisual>(); lv.from = a; lv.to = b; lv.thickness = thick;
        }
        foreach (var j in new[] { lu, ll, ru, rl }) Prim(PrimitiveType.Sphere, j, Vector3.zero, Vector3.one * 0.1f, joint);
        ClawHand(lh, true, body, joint, leftCtrl.GetComponent<HandPose>());
        ClawHand(rh, false, body, joint, rightCtrl.GetComponent<HandPose>());

        // the head: on MirrorOnly, so the headset camera doesn't draw it but the glass does
        var hv = new GameObject("Head Visual").transform; hv.SetParent(head, false); hv.localPosition = new Vector3(0f, 0.1f, 0.01f);
        Prim(PrimitiveType.Cube, hv, Vector3.zero, new Vector3(0.22f, 0.19f, 0.21f), body);
        Prim(PrimitiveType.Cylinder, hv, new Vector3(0f, 0.13f, 0f), new Vector3(0.012f, 0.04f, 0.012f), joint);
        Prim(PrimitiveType.Sphere, hv, new Vector3(0f, 0.18f, 0f), Vector3.one * 0.03f, Mat("Player LED", new Color(0.2f, 0.9f, 1f)));
        var face = LedScreen(hv, new Vector3(0f, 0f, 0.106f), Quaternion.Euler(0f, 180f, 0f), new Vector2(0.18f, 0.1125f), "Player Face");
        face.ledColor = new Color(0.2f, 0.9f, 1f); face.offColor = new Color(0.02f, 0.05f, 0.06f); face.resting = LedFace.Expression.Neutral;
        SetLayer(root.gameObject, L("Player"));                             // reflected in the glass
        SetLayer(hv.gameObject, L("MirrorOnly"));                           // ...and the head only there

        var a2 = root.gameObject.AddComponent<RobotAvatar>();
        a2.hmd = hmd; a2.leftController = leftCtrl; a2.rightController = rightCtrl;
        a2.head = head; a2.chest = chest;
        a2.leftUpper = lu; a2.leftLower = ll; a2.leftHand = lh; a2.rightUpper = ru; a2.rightLower = rl; a2.rightHand = rh;
        a2.face = face;

        // seated legs: they belong to the chair, since nothing tracks your legs
        var legs = new GameObject("Player Robot Legs").transform;
        foreach (float x in new[] { -0.1f, 0.1f })
        {
            Box(legs, "Thigh", new Vector3(x, 0.53f, 0.15f), new Vector3(0.13f, 0.12f, 0.4f), body, false);
            Box(legs, "Shin", new Vector3(x, 0.27f, 0.34f), new Vector3(0.11f, 0.48f, 0.11f), body, false);
            Box(legs, "Foot", new Vector3(x, 0.04f, 0.4f), new Vector3(0.11f, 0.07f, 0.2f), joint, false);
            Prim(PrimitiveType.Sphere, legs, new Vector3(x, 0.52f, 0.34f), Vector3.one * 0.12f, joint);
        }
        SetLayer(legs.gameObject, L("Player"));
        return a2;
    }

    // A claw hand in the controller's frame (+Z forward through the fist, +Y up): a fist block, an index finger and the
    // other fingers hinged at the front (they curl about X), and a thumb on top hinged at its base.
    static void ClawHand(Transform hand, bool left, Material body, Material joint, HandPose pose)
    {
        Prim(PrimitiveType.Cube, hand, new Vector3(0f, 0f, -0.005f), new Vector3(0.055f, 0.075f, 0.07f), joint);
        Transform Hinge(string n, Vector3 at, Vector3 partOffset, Vector3 partSize)
        {
            var h = new GameObject(n).transform; h.SetParent(hand, false); h.localPosition = at;
            Prim(PrimitiveType.Cube, h, partOffset, partSize, body);
            return h;
        }
        pose.index = Hinge("Index", new Vector3(0f, 0.022f, 0.03f), new Vector3(0f, 0f, 0.03f), new Vector3(0.045f, 0.016f, 0.06f));
        pose.fingers = Hinge("Fingers", new Vector3(0f, -0.012f, 0.03f), new Vector3(0f, 0f, 0.03f), new Vector3(0.05f, 0.04f, 0.06f));
        pose.thumb = Hinge("Thumb", new Vector3(left ? 0.02f : -0.02f, 0.035f, -0.005f), new Vector3(0f, 0.025f, 0f), new Vector3(0.018f, 0.05f, 0.018f));
    }

    // ---------- phones ----------

    // the handset hangs on the +X wall, earpiece up, its speaker side (-X) facing the wall
    static readonly Quaternion HandsetOnWall = Quaternion.LookRotation(Vector3.up, Vector3.forward);

    static Transform BuildVisitorPhone(Transform room, Vector3 at, VelChatClient chat)
    {
        var baseT = PhoneBase(room, at);
        var cradle = Anchor(room, "Visitor Handset Cradle", new Vector3(PhoneWallX - 0.035f, at.y + 0.03f, at.z), HandsetOnWall);

        var handset = Handset("Visitor Handset", Mat("Phone", new Color(0.12f, 0.12f, 0.13f)));
        handset.SetPositionAndRotation(cradle.position, cradle.rotation);
        var rb = handset.gameObject.AddComponent<Rigidbody>();
        rb.useGravity = false; rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        var box = handset.gameObject.AddComponent<BoxCollider>(); box.center = new Vector3(-0.005f, 0f, 0f); box.size = new Vector3(0.05f, 0.045f, 0.23f);
        handset.gameObject.AddComponent<Grabbable>();
        SetLayer(handset.gameObject, L("Player"));                          // you see yourself holding it in the glass

        // Sam's voice, from the earpiece, through a telephone band-pass (300 Hz - 3.4 kHz is the classic phone band) and a little crunch
        var speaker = handset.Find("Speaker").gameObject;
        var voice = speaker.AddComponent<AudioSource>();
        voice.playOnAwake = false; voice.spatialBlend = 1f; voice.rolloffMode = AudioRolloffMode.Logarithmic; voice.minDistance = 0.2f; voice.maxDistance = 3f;
        speaker.AddComponent<AudioHighPassFilter>().cutoffFrequency = 400f;
        speaker.AddComponent<AudioLowPassFilter>().cutoffFrequency = 3200f;
        speaker.AddComponent<AudioDistortionFilter>().distortionLevel = 0.15f;
        chat.voice = voice;

        var ringer = baseT.gameObject.AddComponent<AudioSource>();
        ringer.playOnAwake = false; ringer.spatialBlend = 1f; ringer.minDistance = 0.3f; ringer.volume = 0.6f;

        var phone = handset.gameObject.AddComponent<Phone>();
        phone.chat = chat; phone.cradle = cradle; phone.ringer = ringer;
        Cord(room, new Vector3(PhoneWallX - 0.015f, at.y - 0.12f, at.z), handset.Find("Cord Socket"));

        // the phone's little status display, facing the visitor
        Box(room, "Phone Display", new Vector3(PhoneWallX - 0.004f, at.y + 0.2f, at.z), new Vector3(0.008f, 0.07f, 0.15f), Mat("Display", new Color(0.03f, 0.08f, 0.04f)), false);
        chat.status = Label(room, "", new Vector3(PhoneWallX - 0.01f, at.y + 0.2f, at.z), Quaternion.LookRotation(Vector3.right), 0.014f, new Color(0.3f, 1f, 0.4f));
        return handset;
    }

    static Transform PhoneBase(Transform room, Vector3 at)
    {
        var b = Box(room, "Phone Base", new Vector3(PhoneWallX - 0.015f, at.y, at.z), new Vector3(0.03f, 0.24f, 0.12f), Mat("Phone Base", new Color(0.3f, 0.31f, 0.33f), 0.5f), false);
        Box(room, "Phone Hook", new Vector3(PhoneWallX - 0.04f, at.y + 0.1f, at.z), new Vector3(0.025f, 0.015f, 0.04f), Mat("Phone Hook", new Color(0.6f, 0.62f, 0.65f), 0.6f), false);
        return b.transform;
    }

    // a handset along its local Z: earpiece at +Z, mouthpiece at -Z, the speaker holes on the -X side
    static Transform Handset(string name, Material m)
    {
        var t = new GameObject(name).transform;
        Prim(PrimitiveType.Cube, t, Vector3.zero, new Vector3(0.03f, 0.028f, 0.15f), m);
        Prim(PrimitiveType.Cube, t, new Vector3(-0.008f, 0f, 0.085f), new Vector3(0.045f, 0.045f, 0.06f), m);
        Prim(PrimitiveType.Cube, t, new Vector3(-0.008f, 0f, -0.085f), new Vector3(0.045f, 0.045f, 0.06f), m);
        new GameObject("Speaker").transform.SetParent(t, false); t.Find("Speaker").localPosition = new Vector3(-0.03f, 0f, 0.085f);
        new GameObject("Cord Socket").transform.SetParent(t, false); t.Find("Cord Socket").localPosition = new Vector3(0f, 0f, -0.115f);
        return t;
    }

    static void Cord(Transform room, Vector3 start, Transform end)
    {
        var go = new GameObject("Phone Cord"); go.transform.SetParent(room);
        var line = go.AddComponent<LineRenderer>();
        line.positionCount = 20; line.widthMultiplier = 0.008f; line.useWorldSpace = true;
        line.sharedMaterial = Mat("Cord", new Color(0.08f, 0.08f, 0.09f)); line.shadowCastingMode = ShadowCastingMode.Off;
        var cord = go.AddComponent<PhoneCord>();
        cord.start = Anchor(room, "Cord Start", start, Quaternion.identity); cord.end = end;
    }

    // ---------- Sam ----------

    // Screen Slasher Sam: the Rocketbox skeleton (so the motion capture fits) with its skin hidden and robot parts
    // riding on the bones: an orange plated body, an LED screen face with a crack, and a smuggled fedora.
    static AgentGestures BuildSam(Transform listener, AudioSource voice, Transform handset, Transform cradle)
    {
        var root = new GameObject("Screen Slasher Sam").transform;
        root.SetPositionAndRotation(new Vector3(0f, 0f, SamZ), Quaternion.LookRotation(Vector3.back));
        var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(SamFbx), root);
        model.name = "Rocketbox Skeleton";
        var anim = model.GetComponent<Animator>();
        Transform B(HumanBodyBones b) => anim.GetBoneTransform(b);
        // face the model along the root's forward: its right shoulder should be on the root's right
        Vector3 across = B(HumanBodyBones.RightUpperArm).position - B(HumanBodyBones.LeftUpperArm).position;
        Vector3 facing = Vector3.Cross(across, Vector3.up); facing.y = 0f;
        model.transform.rotation = Quaternion.FromToRotation(facing.normalized, root.forward) * model.transform.rotation;
        model.transform.localPosition = Vector3.zero;
        foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.enabled = false;
        anim.runtimeAnimatorController = BuildSamController();
        anim.applyRootMotion = false;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;               // the skin is hidden, but the bones must move

        Material orange = Mat("Sam Orange", new Color(0.92f, 0.45f, 0.1f), 0.45f), steel = Mat("Sam Steel", new Color(0.22f, 0.23f, 0.25f), 0.55f),
                 hat = Mat("Fedora", new Color(0.07f, 0.07f, 0.08f), 0.2f), band = Mat("Fedora Band", new Color(0.6f, 0.08f, 0.06f));
        Vector3 fwd = root.forward, up = Vector3.up, left = -root.right;
        Quaternion faceUs = Quaternion.LookRotation(-fwd, up);              // quads and text that face the visitor
        Transform hips = B(HumanBodyBones.Hips), spine = B(HumanBodyBones.Spine), neck = B(HumanBodyBones.Neck), head = B(HumanBodyBones.Head);
        Transform upperChest = B(HumanBodyBones.UpperChest) ?? B(HumanBodyBones.Chest) ?? spine;

        // body
        BoxOn(hips, "Pelvis", hips.position + up * 0.02f, new Vector3(0.38f, 0.2f, 0.26f), orange, root.rotation);
        Vector3 torso = (spine.position + neck.position) * 0.5f;
        BoxOn(upperChest, "Torso", torso, new Vector3(0.38f, (neck.position - spine.position).magnitude + 0.08f, 0.27f), orange, root.rotation);
        BoxOn(upperChest, "Chest Plate", torso + fwd * 0.137f + up * 0.05f, new Vector3(0.2f, 0.09f, 0.005f), steel, root.rotation);
        Label(upperChest, "0001", torso + fwd * 0.141f + up * 0.05f, faceUs, 0.03f, new Color(1f, 0.85f, 0.4f));
        Limb(neck, neck.position, head.position, 0.09f, steel);

        // head: a steel box with the LED screen face, and a fedora
        Vector3 hc = head.position + up * 0.09f + fwd * 0.02f;
        BoxOn(head, "Head", hc, new Vector3(0.28f, 0.23f, 0.26f), steel, root.rotation);
        var face = LedScreen(head, hc + fwd * 0.131f, faceUs, new Vector2(0.23f, 0.144f), "Sam Face", true);
        face.ledColor = new Color(1f, 0.18f, 0.1f); face.slashScar = true; face.resting = LedFace.Expression.Smug; face.voice = voice;
        CylOn(head, "Fedora Brim", hc + up * 0.122f, new Vector3(0.4f, 0.006f, 0.4f), hat);
        CylOn(head, "Fedora Crown", hc + up * 0.17f, new Vector3(0.25f, 0.05f, 0.25f), hat);
        CylOn(head, "Fedora Band", hc + up * 0.14f, new Vector3(0.255f, 0.014f, 0.255f), band);
        foreach (float s in new[] { -1f, 1f })                             // ear bolts
            BoxOn(head, "Ear Bolt", hc + root.right * (0.145f * s), new Vector3(0.02f, 0.07f, 0.07f), orange, root.rotation);

        // arms, hands and fingers
        foreach (string side in new[] { "Left", "Right" })
        {
            Transform Bn(string n) => B((HumanBodyBones)System.Enum.Parse(typeof(HumanBodyBones), side + n));
            Transform upper = Bn("UpperArm"), lower = Bn("LowerArm"), hand = Bn("Hand");
            Limb(upper, upper.position, lower.position, 0.11f, orange);
            Limb(lower, lower.position, hand.position, 0.09f, orange);
            SphereOn(upper, upper.position, 0.14f, steel);
            SphereOn(lower, lower.position, 0.11f, steel);
            var mid = Bn("MiddleProximal");
            if (mid) BoxOn(hand, "Palm", (hand.position + mid.position) * 0.5f, new Vector3(0.09f, 0.035f, (mid.position - hand.position).magnitude + 0.02f), steel, Quaternion.LookRotation(mid.position - hand.position, up));
            foreach (string finger in new[] { "Thumb", "Index", "Middle", "Ring", "Little" })
            {
                Transform p = Bn(finger + "Proximal"), i = Bn(finger + "Intermediate"), d = Bn(finger + "Distal");
                if (!p || !i || !d) continue;
                Limb(p, p.position, i.position, 0.022f, steel);
                Limb(i, i.position, d.position, 0.02f, steel);
                Limb(d, d.position, d.position + (d.position - i.position) * 0.8f, 0.018f, steel);
            }
        }

        // legs
        foreach (string side in new[] { "Left", "Right" })
        {
            Transform Bn(string n) => B((HumanBodyBones)System.Enum.Parse(typeof(HumanBodyBones), side + n));
            Transform upper = Bn("UpperLeg"), lower = Bn("LowerLeg"), foot = Bn("Foot");
            Limb(upper, upper.position, lower.position, 0.14f, orange);
            Limb(lower, lower.position, foot.position, 0.12f, orange);
            SphereOn(lower, lower.position, 0.13f, steel);
            BoxOn(foot, "Boot", foot.position + fwd * 0.06f - up * 0.04f, new Vector3(0.12f, 0.08f, 0.24f), steel, root.rotation);
        }

        // behaviour: motion capture, sitting, phone, look-at, face
        var g = model.AddComponent<AgentGestures>();
        g.listener = listener; g.voice = voice; g.face = face;
        g.leftFootTarget = Anchor(root, "Left Foot Target", root.TransformPoint(-0.13f, 0.09f, 0.42f), root.rotation);
        g.rightFootTarget = Anchor(root, "Right Foot Target", root.TransformPoint(0.13f, 0.09f, 0.42f), root.rotation);

        // holding the phone: the handset sits against the left side of his head, earpiece up, mouthpiece toward his mouth
        Vector3 z = (up * 0.8f - fwd * 0.5f).normalized;                     // handset's long axis
        Quaternion atEar = Quaternion.LookRotation(z, Vector3.Cross(z, left)); // its speaker side (-X) toward his head
        Vector3 ear = hc + left * 0.16f - up * 0.02f;
        g.handsetAtEar = Anchor(head, "Handset At Ear", ear - z * 0.085f, atEar);
        g.phoneHandTarget = Anchor(head, "Phone Hand Target", ear - z * 0.1f + left * 0.05f, atEar);
        g.handset = handset; g.handsetCradle = cradle;
        return g;
    }

    // ---------- helpers ----------

    static LedFace LedScreen(Transform parent, Vector3 pos, Quaternion rot, Vector2 size, string name, bool world = false)
    {
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = name;
        Object.DestroyImmediate(q.GetComponent<Collider>());
        var r = q.GetComponent<MeshRenderer>();
        r.sharedMaterial = LoadOrCreate("LED Screen", Shader.Find("Universal Render Pipeline/Unlit"));
        r.shadowCastingMode = ShadowCastingMode.Off;
        if (world) { q.transform.SetPositionAndRotation(pos, rot); q.transform.localScale = new Vector3(size.x, size.y, 1f); q.transform.SetParent(parent, true); }
        else { q.transform.SetParent(parent, false); q.transform.localPosition = pos; q.transform.localRotation = rot; q.transform.localScale = new Vector3(size.x, size.y, 1f); }
        var face = q.AddComponent<LedFace>(); face.screen = r;
        return face;
    }

    static GameObject Prim(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Material m)
    {
        var g = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false); g.transform.localPosition = localPos; g.transform.localScale = scale;
        g.GetComponent<MeshRenderer>().sharedMaterial = m;
        return g;
    }

    // a box placed in world space (axis-aligned), with or without a collider
    static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Material m, bool collider = true)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = name;
        if (!collider) Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.position = pos; g.transform.localScale = size;
        g.transform.SetParent(parent, true);
        g.GetComponent<MeshRenderer>().sharedMaterial = m;
        return g;
    }

    // parts that ride on a bone: made in world space, then parented keeping their world pose
    static void BoxOn(Transform bone, string name, Vector3 pos, Vector3 size, Material m, Quaternion rot)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = name;
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.SetPositionAndRotation(pos, rot); g.transform.localScale = size;
        g.transform.SetParent(bone, true);
        g.GetComponent<MeshRenderer>().sharedMaterial = m;
    }

    static void CylOn(Transform bone, string name, Vector3 pos, Vector3 scale, Material m)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder); g.name = name;
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.position = pos; g.transform.localScale = scale;
        g.transform.SetParent(bone, true);
        g.GetComponent<MeshRenderer>().sharedMaterial = m;
    }

    static void SphereOn(Transform bone, Vector3 pos, float size, Material m)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); g.name = "Joint";
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.position = pos; g.transform.localScale = Vector3.one * size;
        g.transform.SetParent(bone, true);
        g.GetComponent<MeshRenderer>().sharedMaterial = m;
    }

    // a capsule from a to b, riding on a bone
    static void Limb(Transform bone, Vector3 a, Vector3 b, float thick, Material m)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Capsule); g.name = bone.name + " Limb";
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.SetPositionAndRotation((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, b - a));
        g.transform.localScale = new Vector3(thick, (b - a).magnitude * 0.5f, thick);
        g.transform.SetParent(bone, true);
        g.GetComponent<MeshRenderer>().sharedMaterial = m;
    }

    static Transform Anchor(Transform parent, string name, Vector3 pos, Quaternion rot)
    {
        var t = new GameObject(name).transform;
        t.SetPositionAndRotation(pos, rot);
        t.SetParent(parent, true);
        return t;
    }

    // 3D text (legacy TextMesh): readable when you look along its +Z
    static TextMesh Label(Transform parent, string text, Vector3 pos, Quaternion rot, float letterHeight, Color color)
    {
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var go = new GameObject("Text: " + text);
        go.transform.SetPositionAndRotation(pos, rot);
        go.transform.SetParent(parent, true);
        var tm = go.AddComponent<TextMesh>();
        tm.text = text; tm.font = font; tm.fontSize = 64; tm.characterSize = letterHeight * 0.15f;
        tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = color;
        go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        return tm;
    }

    static void SetLayer(GameObject g, int layer) { foreach (var t in g.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer; }

    static Material Mat(string name, Color c, float smoothness = 0.3f)
    {
        var m = LoadOrCreate(name, Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material LoadOrCreate(string name, Shader shader)
    {
        var path = Root + "/Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        return m;
    }

    static void EnsureLayers(params string[] names)
    {
        var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = tm.FindProperty("layers");
        foreach (var n in names)
        {
            bool exists = false;
            for (int i = 8; i < 32; i++) if (layers.GetArrayElementAtIndex(i).stringValue == n) exists = true;
            if (exists) continue;
            for (int i = 8; i < 32; i++)
                if (string.IsNullOrEmpty(layers.GetArrayElementAtIndex(i).stringValue)) { layers.GetArrayElementAtIndex(i).stringValue = n; break; }
        }
        tm.ApplyModifiedProperties();
    }
}
