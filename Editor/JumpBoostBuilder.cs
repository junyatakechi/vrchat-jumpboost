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
    /// Generates the JumpBoost gimmick: every jump, a plate is moved to just below the feet from the apex
    /// for a while. The plate first leans so that the player walks up it, then lies flat. Each time the player lands
    /// on it, the player is pushed forward. Installed with Modular Avatar.
    /// </summary>
    public static class JumpBoostBuilder
    {
        public const string Root = "Packages/com.jayt.vrchat-jumpboost/Gimmick";
        public const string PrefabPath = Root + "/JayT_JumpBoost.prefab";
        // The plate sits under a Tilt object at the feet. Tilt leans the plate while climbing; JB_Pivot moves the plate itself.
        const string TiltPath = "Tilt";
        const string PlatePath = TiltPath + "/Plate";

        public const string PrmOn = "JB_On";
        public const string PrmSpeed = "JB_Speed";
        public const string PrmDebug = "JB_Dbg";
        public const string PrmHeight = "JB_Height";
        // Tuning only: how steep the plate leans while climbing, 0..1 maps to 0..MaxTilt degrees.
        public const string PrmTilt = "JB_Tilt";
        // Tuning only: how far below the feet the plate sits while gliding, 0..1 maps to 0..MaxDrop metres.
        public const string PrmDrop = "JB_Drop";
        // Tuning only: how far behind the box the pivot sits, 0..1 maps to 0..MaxPivotBack metres.
        public const string PrmPivot = "JB_Pivot";

        // While gliding, the plate sits JB_Drop * MaxDrop below the feet. The player lands on it once falling fast
        // enough to cross this gap in one frame, so a smaller gap catches the player sooner after the apex.
        const float MaxDrop = 0.05f;
        const float DefaultDrop = 0.2f;
        // While JumpBoost is on but not gliding, the plate stays shown, parked this far below the feet. A plate
        // that has just been shown does not catch the player in the same jump, so it is moved instead of shown.
        const float Park = 10f;
        const float PlateSize = 3f;
        // The plate's pivot sits this far behind its box. The player is pushed from the pivot towards the box,
        // so a pivot behind the box pushes forward.
        const float MaxPivotBack = 1f;
        const float DefaultPivot = 0.5f;
        // How long the plate stays after the apex, at JB_Speed = 0 and 1. The longer it stays, the faster the push.
        const float MinGlide = 0.4f;
        const float MaxGlide = 2.0f;
        // Before the glide, the plate leans up towards the front, and the player walks up it. The plate follows the
        // player, so only the player's own walking climbs, not the push. An avatar cannot read its height, so the
        // climb ends by time. JB_Height 0..1 maps to 1..MaxHeightTimes normal jumps.
        const float JumpHeight = 0.45f;
        // Measured on flat ground at 36 degrees, walking at 2 m/s: height without a climb, and climbing speed.
        const float GlideHeight = 0.39f;
        const float ClimbSpeed = 0.86f;
        const float MaxHeightTimes = 5f;
        const float DefaultHeight = 0.5f;
        const float MaxTilt = 60f;
        // 36 degrees. At 45 degrees the player no longer stands on the plate.
        const float DefaultTilt = 0.6f;
        const float MinClimb = 1f / 60f;
        const float MaxClimb = (MaxHeightTimes * JumpHeight - GlideHeight) / ClimbSpeed;
        // The round bottom of the player's capsule. A leaning plate is lowered by this so that it stays outside.
        const float CapsuleRadius = 0.2f;
        // Rising faster than this from the plate means the player jumped again. The plate is parked, or it
        // would stop the jump after about 0.1 s.
        const float RejumpVelocity = 1.5f;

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
            public AnimationClip Off, Parked, Hold, Pivot, Level, Tilt;
            public Motion Glide, Climb;
        }

        static Clips BuildClips()
        {
            var c = new Clips();

            c.Off = NewClip("JB_PlateOff", 1f / 60f, false);
            SetConst(c.Off, typeof(GameObject), "m_IsActive", 0f, 1f / 60f);
            SetConst(c.Off, typeof(BoxCollider), "m_Enabled", 0f, 1f / 60f);
            SetConst(c.Off, typeof(BoxCollider), "m_Center.y", -Park, 1f / 60f);

            c.Parked = BuildPlate("JB_PlateParked", 1f / 60f, -Park);

            // Settle time after a glide, before the next jump can arm the plate.
            c.Hold = BuildPlate("JB_Hold", 0.15f, -Park);

            c.Pivot = NewClip("JB_Pivot", 1f, false);
            SetCurve(c.Pivot, typeof(Transform), "m_LocalPosition.z", Line(0f, -MaxPivotBack), false);
            SetCurve(c.Pivot, typeof(BoxCollider), "m_Center.z", Line(0f, MaxPivotBack), false);

            BuildTilt(c);

            // The plate is under the feet for a time set by a dial: a blend tree of clips of different lengths plays
            // for a length between them. JB_Drop sets the gap.
            c.Climb = PlateTree("JB_Climb", PrmHeight, MinClimb, MaxClimb);
            c.Glide = PlateTree("JB_Glide", PrmSpeed, MinGlide, MaxGlide);
            return c;
        }

        static BlendTree PlateTree(string name, string timeParameter, float min, float max)
        {
            var tree = new BlendTree
            {
                name = name,
                blendType = BlendTreeType.FreeformCartesian2D,
                blendParameter = timeParameter,
                blendParameterY = PrmDrop,
                hideFlags = HideFlags.HideInHierarchy,
            };
            tree.AddChild(BuildPlate(name + "_Short_Near", min, 0f), new Vector2(0f, 0f));
            tree.AddChild(BuildPlate(name + "_Long_Near", max, 0f), new Vector2(1f, 0f));
            tree.AddChild(BuildPlate(name + "_Short_Far", min, -MaxDrop), new Vector2(0f, 1f));
            tree.AddChild(BuildPlate(name + "_Long_Far", max, -MaxDrop), new Vector2(1f, 1f));
            return tree;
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
            AssetDatabase.AddObjectToAsset(clips.Glide, ac);
            AssetDatabase.AddObjectToAsset(clips.Climb, ac);

            ac.AddParameter(PrmOn, AnimatorControllerParameterType.Bool);
            ac.AddParameter(PrmSpeed, AnimatorControllerParameterType.Float);
            ac.AddParameter(PrmDebug, AnimatorControllerParameterType.Int);
            ac.AddParameter(PrmPivot, AnimatorControllerParameterType.Float);
            ac.AddParameter(PrmDrop, AnimatorControllerParameterType.Float);
            ac.AddParameter(PrmHeight, AnimatorControllerParameterType.Float);
            ac.AddParameter(PrmTilt, AnimatorControllerParameterType.Float);
            ac.AddParameter("IsLocal", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            ac.AddParameter("VelocityY", AnimatorControllerParameterType.Float);

            // Arm on takeoff, show the plate from the apex for the glide time. Landing on the plate makes
            // Grounded true for a frame, so the glide ends by time only.
            var sm = NewLayer(ac, "JB_Dash");
            var off = State(sm, "Off", clips.Off, 0);
            var armed = State(sm, "Armed", clips.Parked, 1);
            var rising = State(sm, "Rising", clips.Parked, 2);
            var glide = State(sm, "Glide", clips.Glide, 3);
            var done = State(sm, "Done", clips.Hold, 4);
            var settle = State(sm, "Settle", clips.Parked, 5);
            var climb = State(sm, "Climb", clips.Climb, 6);
            var rejump = State(sm, "Rejump", clips.Parked, 7);
            sm.defaultState = off;

            Tr(off, armed, c => { c.If(PrmOn); c.If("IsLocal"); });
            Tr(armed, off, c => c.IfNot(PrmOn));
            Tr(armed, rising, c => { c.IfNot("Grounded"); c.Greater("VelocityY", 0.1f); });
            Tr(rising, climb, c => c.Less("VelocityY", 0f));
            Tr(rising, settle, c => c.If("Grounded"));
            var climbEnd = climb.AddTransition(glide);
            climbEnd.hasExitTime = true;
            climbEnd.exitTime = 1f;
            climbEnd.duration = 0f;
            // Jumping again from the plate adds one normal jump, then glides without climbing again.
            Tr(glide, rejump, c => { c.IfNot("Grounded"); c.Greater("VelocityY", RejumpVelocity); });
            Tr(rejump, glide, c => c.Less("VelocityY", 0f));
            Tr(rejump, settle, c => c.If("Grounded"));
            var glideEnd = glide.AddTransition(done);
            glideEnd.hasExitTime = true;
            glideEnd.exitTime = 1f;
            glideEnd.duration = 0f;
            var afterHold = done.AddTransition(settle);
            afterHold.hasExitTime = true;
            afterHold.exitTime = 1f;
            afterHold.duration = 0f;
            Tr(settle, armed, c => c.If("Grounded"));

            // Pivot offset, set by JB_Pivot through motion time.
            var tunePivot = NewLayer(ac, "JB_Pivot");
            var pivotState = tunePivot.AddState("Pivot");
            pivotState.motion = clips.Pivot;
            pivotState.writeDefaultValues = true;
            pivotState.timeParameterActive = true;
            pivotState.timeParameter = PrmPivot;
            tunePivot.defaultState = pivotState;

            // Lean the plate only while JB_Dash is in Climb (JB_Dbg 6).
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
            Tr(level, tilted, c => c.Eq(PrmDebug, 6));
            Tr(tilted, level, c => c.NotEqual(PrmDebug, 6));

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
                new VRCExpressionsMenu.Control
                {
                    name = "Height",
                    type = VRCExpressionsMenu.Control.ControlType.RadialPuppet,
                    parameter = new VRCExpressionsMenu.Control.Parameter { name = "" },
                    subParameters = new[] { new VRCExpressionsMenu.Control.Parameter { name = PrmHeight } },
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
                plate.transform.localPosition = new Vector3(0f, 0f, -DefaultPivot * MaxPivotBack);
                box.size = new Vector3(PlateSize, 0f, PlateSize);
                box.center = new Vector3(0f, -Park, DefaultPivot * MaxPivotBack);
                box.isTrigger = false;
                plate.SetActive(false);

                var merge = go.AddComponent<ModularAvatarMergeAnimator>();
                merge.animator = controller;
                merge.layerType = VRCAvatarDescriptor.AnimLayerType.FX;
                merge.pathMode = MergeAnimatorPathMode.Relative;
                merge.matchAvatarWriteDefaults = false;

                var prms = go.AddComponent<ModularAvatarParameters>();
                prms.parameters.Add(new ParameterConfig { nameOrPrefix = PrmOn, syncType = ParameterSyncType.Bool, localOnly = true, saved = true, defaultValue = 1f, hasExplicitDefaultValue = true });
                prms.parameters.Add(new ParameterConfig { nameOrPrefix = PrmSpeed, syncType = ParameterSyncType.Float, localOnly = true, saved = true, defaultValue = 0.5f, hasExplicitDefaultValue = true });
                prms.parameters.Add(new ParameterConfig { nameOrPrefix = PrmHeight, syncType = ParameterSyncType.Float, localOnly = true, saved = true, defaultValue = DefaultHeight, hasExplicitDefaultValue = true });
                prms.parameters.Add(new ParameterConfig { nameOrPrefix = PrmTilt, syncType = ParameterSyncType.Float, localOnly = true, saved = false, defaultValue = DefaultTilt, hasExplicitDefaultValue = true });
                prms.parameters.Add(new ParameterConfig { nameOrPrefix = PrmPivot, syncType = ParameterSyncType.Float, localOnly = true, saved = false, defaultValue = DefaultPivot, hasExplicitDefaultValue = true });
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
