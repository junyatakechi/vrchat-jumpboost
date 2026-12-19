using System.Collections.Generic;
using System.IO;
using System.Linq;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using VRC.SDKBase;

namespace JayT.JumpBoost.Editor
{
    /// <summary>
    /// Generates the JumpBoost gimmick. From the apex of a jump a leaning plate stays just below the feet. While the
    /// player walks, the player climbs it. When the player stops, the player hovers. The next jump removes the plate,
    /// and the player dashes forward. Installed with Modular Avatar.
    /// </summary>
    public static class JumpBoostBuilder
    {
        public const string Root = "Packages/com.jayt.vrchat-jumpboost/Gimmick";
        public const string PrefabPath = Root + "/JayT_JumpBoost.prefab";
        // The plate sits under a Tilt object at the feet. Tilt leans the plate while climbing; the speed setting moves the plate itself.
        const string TiltPath = "Tilt";
        const string PlatePath = TiltPath + "/Plate";

        public const string PrmOn = "JB_On";
        public const string PrmDebug = "JB_Dbg";
        // Tuning only: how steep the plate leans while climbing, 0..1 maps to 0..MaxTilt degrees.
        public const string PrmTilt = "JB_Tilt";
        // Tuning only: how far below the feet the plate sits, 0..1 maps to 0..MaxDrop metres.
        public const string PrmDrop = "JB_Drop";
        // The dash speed. 0..1 maps to 0..MaxPivotBack metres between the plate's pivot and its box.
        public const string PrmSpeed = "JB_DashSpeed";

        // The plate sits JB_Drop * MaxDrop below the feet. The player lands on it once falling fast
        // enough to cross this gap in one frame, so a smaller gap catches the player sooner after the apex.
        const float MaxDrop = 0.05f;
        const float DefaultDrop = 0.2f;
        // While JumpBoost is on but the plate is not used, it stays shown, parked this far below the feet. A plate
        // that has just been shown does not catch the player in the same jump, so it is moved instead of shown.
        const float Park = 10f;
        const float PlateSize = 3f;
        // The plate's pivot sits behind its box, which stays under the feet. The dash speed is proportional to this
        // distance: at 0 there is no dash, and 0.5 m is the speed of version 0.5.0, so 4 m is 8 times that.
        const float MaxPivotBack = 4f;
        const float DefaultSpeed = 0.25f;
        // At 3 times or more, a walking player is thrown off at the moment of landing on the plate. So the player lands
        // at BoardPivotBack, and BoardTime after landing the speed moves to the chosen one over RampTime. Moving the
        // pivot at once sometimes throws off a player who stands still.
        const float BoardPivotBack = 0.5f;
        const float BoardTime = 0.1f;
        const float RampTime = 0.25f;
        // While the plate is there, it leans up towards the front. It follows the player, so the player keeps climbing
        // by walking, and only moves by walking, whatever VelocityZ says. Removing the plate is what starts the dash.
        const float MaxTilt = 60f;
        // 36 degrees. At 45 degrees the player no longer stands on the plate.
        const float DefaultTilt = 0.6f;
        // The round bottom of the player's capsule. A leaning plate is lowered by this so that it stays outside.
        const float CapsuleRadius = 0.2f;
        // Rising faster than this from the plate means the player jumped again. A jump starts at about 2.9, and
        // VelocityY stays near 0 while climbing. Grounded is not used: it stays true when jumping while climbing.
        const float JumpVelocity = 1.5f;
        // Making a fist while climbing cancels: the player drops straight down. Removing the plate from under a walking
        // player always leaves some forward speed, so locomotion is first disabled for this long on the plate, and
        // stays disabled until the plate is surely gone.
        const float CancelTime = 0.1f;
        const int Fist = 1;

        [MenuItem("JayT/JumpBoost/Build Assets")]
        public static void Build()
        {
            EnsureFolder(Root);
            var clips = BuildClips();
            var controller = BuildController(clips);
            var menu = BuildMenu();
            BuildPrefab(controller, menu);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[JumpBoost] Built " + PrefabPath);
        }

        [MenuItem("JayT/JumpBoost/Install To Selected Avatar")]
        public static void InstallToSelection()
        {
            var go = Selection.activeGameObject;
            var desc = go ? go.GetComponentInParent<VRCAvatarDescriptor>() : null;
            if (desc == null)
            {
                EditorUtility.DisplayDialog("JumpBoost", "Select an avatar that has a VRC Avatar Descriptor.", "OK");
                return;
            }
            Install(desc.gameObject);
        }

        public static GameObject Install(GameObject avatarRoot)
        {
            if (!File.Exists(PrefabPath)) Build();
            var existing = avatarRoot.transform.Cast<Transform>().FirstOrDefault(t => t.name == "JayT_JumpBoost");
            if (existing != null) Object.DestroyImmediate(existing.gameObject);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, avatarRoot.transform);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            Undo.RegisterCreatedObjectUndo(inst, "Install JumpBoost");
            Debug.Log("[JumpBoost] Installed to " + avatarRoot.name);
            return inst;
        }

        class Clips
        {
            public AnimationClip Off, Parked, Hold, Board, Speed, Still, Cancel, Level, Tilt;
            public Motion Climb;
        }

        static Clips BuildClips()
        {
            var c = new Clips();

            c.Off = NewClip("JB_PlateOff", 1f / 60f, false);
            SetConst(c.Off, typeof(GameObject), "m_IsActive", 0f, 1f / 60f);
            SetConst(c.Off, typeof(BoxCollider), "m_Enabled", 0f, 1f / 60f);
            SetConst(c.Off, typeof(BoxCollider), "m_Center.y", -Park, 1f / 60f);

            c.Parked = BuildPlate("JB_PlateParked", 1f / 60f, -Park);

            // Settle time after the plate is removed, before the next jump can arm the plate.
            c.Hold = BuildPlate("JB_Hold", 0.15f, -Park);

            c.Board = NewClip("JB_Board", BoardTime, false);
            SetConst(c.Board, typeof(Transform), "m_LocalPosition.z", -BoardPivotBack, BoardTime);
            SetConst(c.Board, typeof(BoxCollider), "m_Center.z", BoardPivotBack, BoardTime);

            c.Speed = NewClip("JB_DashSpeed", 1f, false);
            SetCurve(c.Speed, typeof(Transform), "m_LocalPosition.z", Line(0f, -MaxPivotBack), false);
            SetCurve(c.Speed, typeof(BoxCollider), "m_Center.z", Line(0f, MaxPivotBack), false);

            c.Still = NewClip("JB_Still", 1f / 60f, false);
            SetConst(c.Still, typeof(Transform), "m_LocalPosition.z", 0f, 1f / 60f);
            SetConst(c.Still, typeof(BoxCollider), "m_Center.z", 0f, 1f / 60f);

            c.Cancel = BuildPlate("JB_Cancel", CancelTime, -DefaultDrop * MaxDrop);

            BuildTilt(c);

            // The plate is under the feet. JB_Drop sets the gap.
            var climb = new BlendTree
            {
                name = "JB_Climb",
                blendType = BlendTreeType.Simple1D,
                blendParameter = PrmDrop,
                useAutomaticThresholds = false,
                hideFlags = HideFlags.HideInHierarchy,
            };
            climb.AddChild(BuildPlate("JB_Climb_Near", 1f / 60f, 0f), 0f);
            climb.AddChild(BuildPlate("JB_Climb_Far", 1f / 60f, -MaxDrop), 1f);
            c.Climb = climb;
            return c;
        }

        // Level keeps the plate flat. Tilt is read by JB_Tilt through motion time: 0 is flat, 1 is MaxTilt degrees.
        static void BuildTilt(Clips c)
        {
            c.Level = NewClip("JB_Level", 1f, false);
            c.Tilt = NewClip("JB_Tilt", 1f, false);
            const int steps = 12;
            var angle = new Keyframe[steps + 1];
            var lower = new Keyframe[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                var t = i / (float)steps;
                var deg = t * MaxTilt;
                angle[i] = new Keyframe(t, -deg);
                lower[i] = new Keyframe(t, -CapsuleRadius * (1f / Mathf.Cos(deg * Mathf.Deg2Rad) - 1f));
            }
            SetTilt(c.Tilt, Linear(angle), Linear(lower));
            SetTilt(c.Level, Line(0f, 0f), Line(0f, 0f));
        }

        static void SetTilt(AnimationClip clip, AnimationCurve angle, AnimationCurve height)
        {
            SetCurve(clip, TiltPath, typeof(Transform), "localEulerAnglesRaw.x", angle, false);
            SetCurve(clip, TiltPath, typeof(Transform), "localEulerAnglesRaw.y", Line(0f, 0f), false);
            SetCurve(clip, TiltPath, typeof(Transform), "localEulerAnglesRaw.z", Line(0f, 0f), false);
            SetCurve(clip, TiltPath, typeof(Transform), "m_LocalPosition.x", Line(0f, 0f), false);
            SetCurve(clip, TiltPath, typeof(Transform), "m_LocalPosition.y", height, false);
            SetCurve(clip, TiltPath, typeof(Transform), "m_LocalPosition.z", Line(0f, 0f), false);
        }

        static AnimationCurve Linear(Keyframe[] keys)
        {
            var curve = new AnimationCurve(keys);
            for (int i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
            }
            return curve;
        }

        static AnimationClip BuildPlate(string name, float length, float centerY)
        {
            var clip = NewClip(name, length, false);
            SetConst(clip, typeof(GameObject), "m_IsActive", 1f, length);
            SetConst(clip, typeof(BoxCollider), "m_Enabled", 1f, length);
            SetConst(clip, typeof(BoxCollider), "m_Center.y", centerY, length);
            return clip;
        }

        static AnimationCurve Line(float from, float to)
        {
            var curve = new AnimationCurve(new Keyframe(0f, from), new Keyframe(1f, to));
            AnimationUtility.SetKeyRightTangentMode(curve, 0, AnimationUtility.TangentMode.Linear);
            AnimationUtility.SetKeyLeftTangentMode(curve, 1, AnimationUtility.TangentMode.Linear);
            return curve;
        }

        static AnimatorController BuildController(Clips clips)
        {
            var path = Root + "/JB_FX.controller";
            AssetDatabase.DeleteAsset(path);
            var ac = AnimatorController.CreateAnimatorControllerAtPath(path);
            ac.RemoveLayer(0);
            AssetDatabase.AddObjectToAsset(clips.Climb, ac);

            ac.AddParameter(PrmOn, AnimatorControllerParameterType.Bool);
            ac.AddParameter(PrmDebug, AnimatorControllerParameterType.Int);
            ac.AddParameter(PrmSpeed, AnimatorControllerParameterType.Float);
            ac.AddParameter(PrmDrop, AnimatorControllerParameterType.Float);
            ac.AddParameter(PrmTilt, AnimatorControllerParameterType.Float);
            ac.AddParameter("IsLocal", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            ac.AddParameter("VelocityY", AnimatorControllerParameterType.Float);
            ac.AddParameter("GestureLeft", AnimatorControllerParameterType.Int);
            ac.AddParameter("GestureRight", AnimatorControllerParameterType.Int);

            var sm = NewLayer(ac, "JB_Dash");
            var off = State(sm, "Off", clips.Off, 0);
            var armed = State(sm, "Armed", clips.Parked, 1);
            var rising = State(sm, "Rising", clips.Parked, 2);
            var dash = State(sm, "Dash", clips.Hold, 4);
            var settle = State(sm, "Settle", clips.Parked, 5);
            // A hand that was already a fist when climbing started does not cancel until it opens once.
            // Index: 1 = the left hand is still held, 2 = the right hand is still held.
            var climb = new AnimatorState[4];
            var climbNames = new[] { "Climb", "ClimbLeftHeld", "ClimbRightHeld", "ClimbBothHeld" };
            for (int i = 0; i < 4; i++) climb[i] = State(sm, climbNames[i], clips.Climb, 6);
            var cancel = State(sm, "Cancel", clips.Cancel, 7);
            var drop = State(sm, "Drop", clips.Hold, 3);
            sm.defaultState = off;
            Locomotion(cancel, true);
            Locomotion(drop, true);
            foreach (var state in new[] { off, armed, settle }) Locomotion(state, false);

            Tr(off, armed, c => { c.If(PrmOn); c.If("IsLocal"); });
            Tr(armed, off, c => c.IfNot(PrmOn));
            Tr(armed, rising, c => { c.IfNot("Grounded"); c.Greater("VelocityY", 0.1f); });
            for (int i = 0; i < 4; i++)
            {
                var held = i;
                Tr(rising, climb[i], c =>
                {
                    c.Less("VelocityY", 0f);
                    if ((held & 1) != 0) c.Eq("GestureLeft", Fist); else c.NotEqual("GestureLeft", Fist);
                    if ((held & 2) != 0) c.Eq("GestureRight", Fist); else c.NotEqual("GestureRight", Fist);
                });
            }
            Tr(rising, settle, c => c.If("Grounded"));
            for (int i = 0; i < 4; i++)
            {
                Tr(climb[i], off, c => c.IfNot(PrmOn));
                Tr(climb[i], dash, c => c.Greater("VelocityY", JumpVelocity));
                if ((i & 1) != 0) Tr(climb[i], climb[i & ~1], c => c.NotEqual("GestureLeft", Fist));
                else Tr(climb[i], cancel, c => c.Eq("GestureLeft", Fist));
                if ((i & 2) != 0) Tr(climb[i], climb[i & ~2], c => c.NotEqual("GestureRight", Fist));
                else Tr(climb[i], cancel, c => c.Eq("GestureRight", Fist));
            }
            AtEnd(cancel, drop);
            AtEnd(drop, settle);
            AtEnd(dash, settle);
            Tr(settle, armed, c => c.If("Grounded"));

            // Dash speed, set by JB_DashSpeed through motion time once the player stands on the plate. It stays until
            // the player is back on the ground (JB_Dbg 0 to 2).
            var speedLayer = NewLayer(ac, "JB_DashSpeed");
            var waitState = speedLayer.AddState("Wait");
            waitState.motion = clips.Board;
            waitState.writeDefaultValues = true;
            var boardState = speedLayer.AddState("Board");
            boardState.motion = clips.Board;
            boardState.writeDefaultValues = true;
            var speedState = speedLayer.AddState("Speed");
            speedState.motion = clips.Speed;
            speedState.writeDefaultValues = true;
            speedState.timeParameterActive = true;
            speedState.timeParameter = PrmSpeed;
            // Cancelling (JB_Dbg 7) puts the pivot under the feet, so nothing pushes the player forward.
            var stillState = speedLayer.AddState("Still");
            stillState.motion = clips.Still;
            stillState.writeDefaultValues = true;
            speedLayer.defaultState = waitState;
            foreach (var from in new[] { waitState, boardState, speedState }) Tr(from, stillState, c => c.Eq(PrmDebug, 7));
            Tr(stillState, waitState, c => c.Less(PrmDebug, 3f));
            Tr(waitState, boardState, c => { c.Eq(PrmDebug, 6); c.If("Grounded"); });
            Tr(boardState, waitState, c => c.NotEqual(PrmDebug, 6));
            var boarded = AtEnd(boardState, speedState);
            boarded.duration = RampTime;
            boarded.interruptionSource = TransitionInterruptionSource.Destination;
            Tr(speedState, waitState, c => c.Less(PrmDebug, 3f));

            // Lean the plate only while climbing and cancelling (JB_Dbg 6 and 7).
            var tiltLayer = NewLayer(ac, "JB_Tilt");
            var level = tiltLayer.AddState("Level");
            level.motion = clips.Level;
            level.writeDefaultValues = true;
            var tilted = tiltLayer.AddState("Tilted");
            tilted.motion = clips.Tilt;
            tilted.writeDefaultValues = true;
            tilted.timeParameterActive = true;
            tilted.timeParameter = PrmTilt;
            tiltLayer.defaultState = level;
            Tr(level, tilted, c => c.Greater(PrmDebug, 5f));
            Tr(tilted, level, c => c.Less(PrmDebug, 6f));

            EditorUtility.SetDirty(ac);
            return ac;
        }

        static VRCExpressionsMenu BuildMenu()
        {
            var subPath = Root + "/JB_Menu.asset";
            var rootPath = Root + "/JB_MenuRoot.asset";
            AssetDatabase.DeleteAsset(subPath);
            AssetDatabase.DeleteAsset(rootPath);

            var sub = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
            sub.controls = new List<VRCExpressionsMenu.Control>
            {
                new VRCExpressionsMenu.Control
                {
                    name = "JumpBoost",
                    type = VRCExpressionsMenu.Control.ControlType.Toggle,
                    parameter = new VRCExpressionsMenu.Control.Parameter { name = PrmOn },
                    value = 1f,
                },
                new VRCExpressionsMenu.Control
                {
                    name = "Speed",
                    type = VRCExpressionsMenu.Control.ControlType.RadialPuppet,
                    parameter = new VRCExpressionsMenu.Control.Parameter { name = "" },
                    subParameters = new[] { new VRCExpressionsMenu.Control.Parameter { name = PrmSpeed } },
                },
            };
            AssetDatabase.CreateAsset(sub, subPath);

            var root = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
            root.controls = new List<VRCExpressionsMenu.Control>
            {
                new VRCExpressionsMenu.Control
                {
                    name = "JumpBoost",
                    type = VRCExpressionsMenu.Control.ControlType.SubMenu,
                    parameter = new VRCExpressionsMenu.Control.Parameter { name = "" },
                    subMenu = sub,
                },
            };
            AssetDatabase.CreateAsset(root, rootPath);
            return root;
        }

        static void BuildPrefab(AnimatorController controller, VRCExpressionsMenu menu)
        {
            var go = new GameObject("JayT_JumpBoost");
            try
            {
                var tilt = new GameObject(TiltPath);
                tilt.transform.SetParent(go.transform, false);
                var plate = new GameObject("Plate");
                plate.transform.SetParent(tilt.transform, false);
                var box = plate.AddComponent<BoxCollider>();
                plate.transform.localPosition = new Vector3(0f, 0f, -BoardPivotBack);
                box.size = new Vector3(PlateSize, 0f, PlateSize);
                box.center = new Vector3(0f, -Park, BoardPivotBack);
                box.isTrigger = false;
                plate.SetActive(false);

                var merge = go.AddComponent<ModularAvatarMergeAnimator>();
                merge.animator = controller;
                merge.layerType = VRCAvatarDescriptor.AnimLayerType.FX;
                merge.pathMode = MergeAnimatorPathMode.Relative;
                merge.matchAvatarWriteDefaults = false;

                var prms = go.AddComponent<ModularAvatarParameters>();
                prms.parameters.Add(new ParameterConfig { nameOrPrefix = PrmOn, syncType = ParameterSyncType.Bool, localOnly = true, saved = true, defaultValue = 1f, hasExplicitDefaultValue = true });
                prms.parameters.Add(new ParameterConfig { nameOrPrefix = PrmTilt, syncType = ParameterSyncType.Float, localOnly = true, saved = false, defaultValue = DefaultTilt, hasExplicitDefaultValue = true });
                prms.parameters.Add(new ParameterConfig { nameOrPrefix = PrmSpeed, syncType = ParameterSyncType.Float, localOnly = true, saved = true, defaultValue = DefaultSpeed, hasExplicitDefaultValue = true });
                prms.parameters.Add(new ParameterConfig { nameOrPrefix = PrmDrop, syncType = ParameterSyncType.Float, localOnly = true, saved = false, defaultValue = DefaultDrop, hasExplicitDefaultValue = true });
                prms.parameters.Add(new ParameterConfig { nameOrPrefix = PrmDebug, syncType = ParameterSyncType.Int, localOnly = true, saved = false, defaultValue = 0f, hasExplicitDefaultValue = true });

                var installer = go.AddComponent<ModularAvatarMenuInstaller>();
                installer.menuToAppend = menu;

                // Overwrite in place so the prefab keeps its GUID and scenes that use it stay linked.
                PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // ---- helpers ----

        class Cond
        {
            readonly AnimatorStateTransition _t;
            public Cond(AnimatorStateTransition t) { _t = t; }
            public void If(string p) => _t.AddCondition(AnimatorConditionMode.If, 0, p);
            public void IfNot(string p) => _t.AddCondition(AnimatorConditionMode.IfNot, 0, p);
            public void Greater(string p, float v) => _t.AddCondition(AnimatorConditionMode.Greater, v, p);
            public void Less(string p, float v) => _t.AddCondition(AnimatorConditionMode.Less, v, p);
            public void Eq(string p, int v) => _t.AddCondition(AnimatorConditionMode.Equals, v, p);
            public void NotEqual(string p, int v) => _t.AddCondition(AnimatorConditionMode.NotEqual, v, p);
        }

        static void Tr(AnimatorState from, AnimatorState to, System.Action<Cond> conds)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = false;
            t.exitTime = 0f;
            t.duration = 0f;
            t.hasFixedDuration = true;
            conds(new Cond(t));
        }

        static AnimatorStateTransition AtEnd(AnimatorState from, AnimatorState to)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = true;
            t.exitTime = 1f;
            t.duration = 0f;
            t.hasFixedDuration = true;
            return t;
        }

        static AnimatorStateMachine NewLayer(AnimatorController ac, string name)
        {
            var sm = new AnimatorStateMachine { name = name, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(sm, ac);
            ac.AddLayer(new AnimatorControllerLayer { name = name, stateMachine = sm, defaultWeight = 1f });
            return sm;
        }

        static AnimatorState State(AnimatorStateMachine sm, string name, Motion motion, int debugValue)
        {
            var s = sm.AddState(name);
            s.motion = motion;
            s.writeDefaultValues = true;
            var driver = s.AddStateMachineBehaviour<VRCAvatarParameterDriver>();
            driver.localOnly = true;
            driver.parameters = new List<VRC_AvatarParameterDriver.Parameter>
            {
                new VRC_AvatarParameterDriver.Parameter
                {
                    type = VRC_AvatarParameterDriver.ChangeType.Set,
                    name = PrmDebug,
                    value = debugValue,
                },
            };
            return s;
        }

        static void Locomotion(AnimatorState state, bool disable)
        {
            state.AddStateMachineBehaviour<VRCAnimatorLocomotionControl>().disableLocomotion = disable;
        }

        static AnimationClip NewClip(string name, float length, bool loop)
        {
            var path = Root + "/" + name + ".anim";
            AssetDatabase.DeleteAsset(path);
            var clip = new AnimationClip { name = name, frameRate = 60f };
            AssetDatabase.CreateAsset(clip, path);
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            return clip;
        }

        static void SetConst(AnimationClip clip, System.Type type, string prop, float value, float length)
        {
            SetCurve(clip, type, prop, new AnimationCurve(new Keyframe(0f, value), new Keyframe(length, value)), true);
        }

        static void SetCurve(AnimationClip clip, System.Type type, string prop, AnimationCurve curve, bool constant)
        {
            SetCurve(clip, PlatePath, type, prop, curve, constant);
        }

        static void SetCurve(AnimationClip clip, string path, System.Type type, string prop, AnimationCurve curve, bool constant)
        {
            if (constant)
            {
                for (int i = 0; i < curve.length; i++)
                {
                    AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Constant);
                    AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Constant);
                }
            }
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, type, prop), curve);
        }

        static void EnsureFolder(string path)
        {
            var parts = path.Split('/');
            var cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                var next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }
    }
}
