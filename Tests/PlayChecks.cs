#if UNITY_EDITOR
using System;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Unity.Netcode;
using Unity.Collections;
using System.IO;

namespace Riftbound
{
    public sealed class PlayChecks : MonoBehaviour
    {
        const string Key = "Riftbound.Check";
        static int stage;
        static int calls;
        static int jumped;
        static int firstContact;
        static DuelInput controls;
        static Gamepad pad;
        static LanDuelSession session;

        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/GateOfTheRift.unity");
            SessionState.SetBool(Key, true);
            Listen();
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        static void Listen()
        {
            if (SessionState.GetBool(Key, false)) EditorApplication.update += Check;
        }

        static void Check()
        {
            try
            {
                if (++calls > 15000) throw new Exception("Play check timed out");
                if (!Application.isPlaying) return;
                if (session == null)
                {
                    session = UnityEngine.Object.FindFirstObjectByType<LanDuelSession>();
                    if (session == null) return;
                    if(GameObject.Find("Home")==null) { session=null; return; }
                    SaveInterface("home");
                    session.PlayComputer();
                    stage = -1;
                    InputSystem.settings.editorInputBehaviorInPlayMode =
                        InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                    InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsInDynamicUpdate;
                    InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                    pad = InputSystem.AddDevice<Gamepad>();
                    InputSystem.EnableDevice(pad);
                    controls = new DuelInput();
                    controls.SetGameplay(true);
                    Debug.Log("RIFT CHECK entered game");
                    return;
                }
                if (stage == -1)
                {
                    if (GameObject.Find("Lobby") == null) return;
                    SaveInterface("selection");
                    session.Begin();
                    stage = 0;
                    return;
                }
                var snap = session.Snapshot;
                if (snap.Tick < 30) return;
                if (stage == 0)
                {
                    SaveFrame("court");

                    stage++;
                }
                if (stage == 1 && snap.Phase == DuelPhase.Fighting)
                {
                    jumped = snap.Tick;
                    session.SendAction(CombatAction.Jump, System.Numerics.Vector2.UnitX);
                    stage++;
                }
                if (stage == 2 && snap.Tick >= jumped + 19)
                {
                    Require(snap.PlayerOne.Height > 0.8f, "jump");
                    session.SendAction(CombatAction.Jump, System.Numerics.Vector2.UnitX);
                    stage++;
                }
                if (stage == 3 && snap.Tick >= jumped + 38)
                {
                    Require(snap.PlayerOne.Jumps == 2 && snap.PlayerOne.Height > 1.5f, "double jump");
                    SaveFrame("jump");
                    Wire(snap);
                    stage++;
                }
                // Time the jab against the approaching fighter, independently of the bot's opening speed.
                if (stage == 4 && snap.Tick > jumped + 360) throw new Exception("Bot never reached melee range");
                if (stage == 4 && snap.Tick >= jumped + 110 && snap.PlayerOne.StunTicks == 0 &&
                    System.Numerics.Vector2.Distance(snap.PlayerOne.Position, snap.PlayerTwo.Position) <= 2.85f)
                {
                    Require(snap.PlayerOne.Height == 0 && snap.PlayerOne.Jumps == 0, "landing");
                    SaveFrame("close");
                    session.SendAction(CombatAction.Strike, snap.PlayerTwo.Position - snap.PlayerOne.Position);
                    stage++;
                }
                // The bot may open with its own hit; hitstun then buffers our jab, so poll for contact
                // instead of requiring it on one exact tick.
                if (stage == 5 && (snap.PlayerTwo.HitsTaken > 0 || snap.Tick > jumped + 360))
                {
                    SaveFrame("impact");
                    Require(snap.PlayerTwo.HitsTaken > 0, "jab at close range");
                    Debug.Log("RIFT CHECK landing and melee passed");
                    firstContact = snap.Tick;
                    session.SendAction(FightingStyles.Follow(CombatAction.Heavy), System.Numerics.Vector2.UnitX);
                    stage++;
                }
                if (stage == 6 && (snap.PlayerTwo.HitsTaken >= 2 || snap.Tick >= firstContact + 40))
                {
                    Require(snap.PlayerTwo.LastHitCombo == 2 && snap.PlayerOne.FollowUp == Link.Force, $"two-hit combo {snap.PlayerTwo.HitsTaken} hits, {snap.PlayerOne.FollowUp}, {snap.PlayerOne.Cue}, stun {snap.PlayerOne.StunTicks}");
                    stage++;
                    session.gameObject.AddComponent<PlayChecks>();

                }
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Finish(1);
            }
        }

        void Update()
        {
            if (stage < 6) return;
            try
            {
                switch (stage++ - 1)
                {
                    case 6: CheckButton(GamepadButton.South, () => controls.JumpPressed); return;
                    case 7: CheckButton(GamepadButton.West, () => controls.ActionPressed == CombatAction.Strike); return;
                    case 8: CheckButton(GamepadButton.North, () => controls.ActionPressed == CombatAction.Heavy); return;
                    case 9: CheckButton(GamepadButton.East, () => controls.ActionPressed == CombatAction.Dodge); return;
                    case 10: CheckButton(GamepadButton.LeftShoulder, () => controls.Sprinting); return;
                    case 11: CheckButton(GamepadButton.LeftStick, () => controls.Sprinting); return;
                    case 12: CheckButton(GamepadButton.RightShoulder, () => controls.ActionPressed == CombatAction.Skill); return;
                }
                SaveInterface("damage");
                bool foundCombo = false;
                foreach (var label in GameObject.Find("Combat numbers").GetComponentsInChildren<UnityEngine.UI.Text>())
                    if (label.text == "2x COMBO") foundCombo = true;
                Require(foundCombo, "floating combo number");
                Debug.Log("RIFT CHECK double jump and floating combo passed");
                InputState.Change(pad, new GamepadState { leftStick = Vector2.up });
                Require(controls.Move.y > 0.9f, "walk");
                InputState.Change(pad, new GamepadState());
                Debug.Log("RIFT CHECK virtual controller passed");
                foreach(int fps in new[]{30,60,120})
                {
                    float yaw=0;
                    for(int frame=0;frame<fps/2;frame++) yaw=DuelCamera.FollowYaw(yaw,179,10f,1f/fps);
                    Require(Mathf.Abs(Mathf.DeltaAngle(yaw,179))<1.3f,"camera turnaround");
                    Require(Mathf.Abs(Mathf.DeltaAngle(359,DuelCamera.FollowYaw(359,1,21,1f/fps)))<2,"wrap");
                }
                Debug.Log("RIFT CHECK automatic camera passed");
                CheckRoster();
                Debug.Log("RIFT CHECK PASS");
                enabled = false;
                EditorApplication.delayCall += () => Finish(0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                enabled = false;
                EditorApplication.delayCall += () => Finish(1);
            }
        }

        static void CheckRoster()
        {
            var cam = UnityEngine.Object.FindFirstObjectByType<Camera>();
            var group = new GameObject("Roster check");
            var rigs = new System.Collections.Generic.List<MixamoRig>();
            try
            {
                for (Hero hero=0; (int)hero<DuelRules.HeroCount; hero++)
                {
                    var seat = new GameObject(hero.ToString()).transform;
                    seat.SetParent(group.transform);
                    seat.position = new Vector3(((int)hero - 2f) * 1.42f, 0, 6);
                    seat.rotation = Quaternion.Euler(0, 195, 0);
                    var rig = MixamoRig.TryCreate(seat, hero);
                    Require(rig != null, hero + " Humanoid rig and shared clips");
                    rigs.Add(rig);
                    Debug.Log($"RIFT MOTION {hero} {rig.UniqueStrikes} dedicated clips");
                    Require(rig.UniqueStrikes >= 1, hero + " dedicated strikes");
                    rig.Animate(new RigFrame { State = new FighterSnapshot { Hero = hero, Health = 100 }, Dt = 0.016f });
                    var meshes = seat.GetComponentsInChildren<SkinnedMeshRenderer>();
                    Require(meshes.Length > 0, hero + " skinned mesh");
                    foreach (var mesh in meshes)
                        foreach (var mat in mesh.sharedMaterials)
                            Require(mat.GetTexture("_BaseMap") && mat.GetTexture("_BumpMap"), hero + " textures");
                }
                cam.transform.position = new Vector3(0, 1.15f, 0);
                cam.transform.LookAt(new Vector3(0, 1, 6));
                cam.fieldOfView = 40;
                SaveFrame("roster");
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "-portraits") < 0)
                {
                    // Unity caches skinned vertices within one render frame. Use fresh renderers for the strikes.
                    foreach(var rig in rigs) rig.Dispose();
                    rigs.Clear();
                    foreach(Transform seat in group.transform)
                    {
                        foreach(Transform child in seat) child.gameObject.SetActive(false);
                        rigs.Add(MixamoRig.TryCreate(seat,(Hero)rigs.Count));
                    }
                    for (int tick = -22; tick <= 0; tick++)
                    foreach (var fighter in rigs)
                    {
                        var motion = FightingStyles.Select(fighter.Hero, CombatAction.Strike, 1, false, Link.None);
                        fighter.Animate(new RigFrame { State = new FighterSnapshot { Hero = fighter.Hero, Health = 100,
                            Style = motion, Profile=StrikeStyle.Jab, Cue = AttackCue.Strike, CueTicks = -tick },
                            Dt = 1f / 60f, SnapshotTick = 60 + tick, RenderTick = 60 + tick });
                    }
                    foreach(Transform body in group.transform)
                    {
                        body.rotation=Quaternion.Euler(0,125,0);
                        var anim=body.GetComponentInChildren<Animator>();
                        Vector3 Bone(HumanBodyBones id)=>body.InverseTransformPoint(anim.GetBoneTransform(id).position);
                        Debug.Log($"POSE {body.name} hand {Bone(HumanBodyBones.LeftHand)} {Bone(HumanBodyBones.RightHand)} feet {Bone(HumanBodyBones.LeftFoot)} {Bone(HumanBodyBones.RightFoot)} head {Bone(HumanBodyBones.Head)}");
                    }

                    SaveFrame("openers");
                }
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "-portraits") >= 0)
                {
                    cam.fieldOfView = 24;
                    foreach (Transform seat in group.transform)
                    {
                        seat.rotation = Quaternion.Euler(0, 158, 0);
                        cam.transform.position = seat.position + new Vector3(0, 1.49f, -2.85f);
                        cam.transform.LookAt(seat.position + Vector3.up * 1.42f);
                        SaveFrame("portrait-" + seat.name, 528, 672);
                    }
                }
                Debug.Log("RIFT CHECK textured rigs passed: " + rigs.Count);
            }
            finally
            {
                foreach (var rig in rigs) rig.Dispose();
                UnityEngine.Object.Destroy(group);
            }
        }

        static void CheckButton(GamepadButton button, Func<bool> test)
        {
            InputState.Change(pad, new GamepadState().WithButton(button));
            Require(test(), button.ToString());
            InputState.Change(pad, new GamepadState());
        }

        static void Wire(DuelSnapshot snap)
        {
            snap.PlayerTwo.LastHitCombo = 5;
            snap.PlayerTwo.FollowUp = Link.Slip;
            using var writer = new FastBufferWriter(DuelWire.SnapshotBytes, Allocator.Temp);
            DuelWire.Write(writer, snap);
            Require(writer.Length <= DuelWire.SnapshotBytes && writer.Length >= 201, "packet size");
            var reader = new FastBufferReader(writer, Allocator.Temp);
            try
            {
                var decoded = DuelWire.ReadSnapshot(ref reader);
                if(snap.Count==4) Require(decoded.Ladder[11]==1016 && decoded.PlayerFour.Element.Has(Effect.Shock)
                    && decoded.PlayerThree.Element.Zone==Zone.Storm, "team wire");
                Require(decoded.PlayerOne.Jumps == snap.PlayerOne.Jumps && decoded.PlayerOne.Height == snap.PlayerOne.Height &&
                    decoded.PlayerTwo.LastHitCombo == 5 && decoded.PlayerTwo.FollowUp == Link.Slip && decoded.PlayerTwo.Position == snap.PlayerTwo.Position, "packet roundtrip");
            }
            finally { reader.Dispose(); }
            if(snap.Count==2)
            {
                snap.Mode=3; snap.Phase=DuelPhase.Results;
                snap.Ladder=new int[12]; snap.Ladder[11]=1016;
                snap.PlayerOne.Element.Effects=Effect.Shot|Effect.Beam|Effect.Chain|Effect.Shock;
                snap.PlayerOne.Element.Zone=Zone.Storm;
                snap.PlayerOne.Element.Type=Element.Electricity;
                snap.PlayerOne.Element.Center=snap.PlayerOne.Position;
                snap.PlayerThree=snap.PlayerFour=snap.PlayerOne;
                Wire(snap);
            }
            Debug.Log("RIFT CHECK movement packet passed");
        }

        static void Require(bool condition, string name)
        {
            if (!condition) throw new Exception("RIFT CHECK failed " + name);
        }

        static void SaveInterface(string name)
        {
            var canvas = GameObject.Find("Duel interface").GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = UnityEngine.Object.FindFirstObjectByType<Camera>();
            canvas.planeDistance = 0.5f;
            Canvas.ForceUpdateCanvases();
            try { SaveFrame(name); }
            finally { canvas.renderMode = RenderMode.ScreenSpaceOverlay; }
        }

        static void SaveFrame(string name, int width = 1280, int height = 720)
        {
            var cam = UnityEngine.Object.FindFirstObjectByType<Camera>();
            var target = RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.Default,RenderTextureReadWrite.Default,4);
            var previous = RenderTexture.active;
            cam.targetTexture = target;
            cam.Render();
            RenderTexture.active = target;
            var frame = new Texture2D(width,height,TextureFormat.RGB24,false);
            frame.ReadPixels(new Rect(0,0,width,height),0,0);
            frame.Apply();
            WriteFrame(name, frame);
            UnityEngine.Object.Destroy(frame);
            RenderTexture.active = previous;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(target);
        }

        // Store the bottom-up framebuffer as BMP without adding Unity's optional image conversion module.
        static void WriteFrame(string name, Texture2D frame)
        {
            var rgb = frame.GetRawTextureData();
            using var writer = new BinaryWriter(File.Create("check-" + name + ".bmp"));
            writer.Write((ushort)0x4d42);
            writer.Write(rgb.Length + 54);
            writer.Write(0);
            writer.Write(54);
            writer.Write(40);
            writer.Write(frame.width);
            writer.Write(frame.height);
            writer.Write((ushort)1);
            writer.Write((ushort)24);
            writer.Write(new byte[24]);
            for (int i = 0; i < rgb.Length; i += 3)
                (rgb[i], rgb[i+2]) = (rgb[i+2], rgb[i]);
            writer.Write(rgb);
        }

        static void Finish(int code)
        {
            EditorApplication.update -= Check;
            SessionState.SetBool(Key, false);
            controls?.Dispose();
            if (pad != null) InputSystem.RemoveDevice(pad);
            EditorApplication.Exit(code);
        }
    }
}
#endif
