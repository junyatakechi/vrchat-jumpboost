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
    /// Generates the JumpBoost gimmick: every jump, a hidden plate is shown repeatedly from the apex
    /// until the player touches it, which pushes the player forward. Installed with Modular Avatar.
    /// </summary>
    public static class JumpBoostBuilder
    {
        public const string Root = "Packages/com.jayt.vrchat-jumpboost/Gimmick";
        public const string PrefabPath = Root + "/JayT_JumpBoost.prefab";
        const string PlatePath = "Plate";

        public const string PrmOn = "JB_On";
        public const string PrmSpeed = "JB_Speed";
        public const string PrmDebug = "JB_Dbg";

        // Plate offset at JB_Speed = 1. The box stays under the feet; only its pivot moves back.
        const float MaxOffset = 3f;
        // One pulse = shown for PulseOnFrames, hidden for PulseOffFrames (60 fps frames).
        const int PulseOnFrames = 2;
        const int PulseOffFrames = 2;
        // How many pulses to try after the apex before giving up.
        const float PulseLoops = 10f;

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
            public AnimationClip Off, Pulse, Hold, Speed;
        }

        static Clips BuildClips()
        {
            var c = new Clips();

            c.Off = NewClip("JB_PlateOff", 1f / 60f, false);
            SetConst(c.Off, typeof(GameObject), "m_IsActive", 0f, 1f / 60f);
            SetConst(c.Off, typeof(BoxCollider), "m_Enabled", 0f, 1f / 60f);

            // Settle time after a push or a landing, before the next jump can arm the plate.
            c.Hold = NewClip("JB_Hold", 0.15f, false);
            SetConst(c.Hold, typeof(GameObject), "m_IsActive", 0f, 0.15f);
            SetConst(c.Hold, typeof(BoxCollider), "m_Enabled", 0f, 0.15f);

            float on = PulseOnFrames / 60f;
            float len = (PulseOnFrames + PulseOffFrames) / 60f;
            c.Pulse = NewClip("JB_Pulse", len, true);
            SetSteps(c.Pulse, typeof(GameObject), "m_IsActive", on, len);
            SetSteps(c.Pulse, typeof(BoxCollider), "m_Enabled", on, len);
            // A small wiggle so the collider counts as moved while it is shown.
            var wiggle = new AnimationCurve(new Keyframe(0f, 0.15f), new Keyframe(1f / 60f, 0.16f), new Keyframe(on, 0.15f), new Keyframe(len, 0.15f));
            SetCurve(c.Pulse, typeof(BoxCollider), "m_Center.y", wiggle, true);

            c.Speed = NewClip("JB_Speed", 1f, false);
            SetCurve(c.Speed, typeof(Transform), "m_LocalPosition.z", AnimationCurve.Linear(0f, 0f, 1f, -MaxOffset), false);
            SetCurve(c.Speed, typeof(BoxCollider), "m_Center.z", AnimationCurve.Linear(0f, 0f, 1f, MaxOffset), false);
            return c;
        }

        static AnimatorController BuildController(Clips clips)
        {
            var path = Root + "/JB_FX.controller";
            AssetDatabase.DeleteAsset(path);
            var ac = AnimatorController.CreateAnimatorControllerAtPath(path);
            ac.RemoveLayer(0);

            ac.AddParameter(PrmOn, AnimatorControllerParameterType.Bool);
            ac.AddParameter(PrmSpeed, AnimatorControllerParameterType.Float);
            ac.AddParameter(PrmDebug, AnimatorControllerParameterType.Int);
            ac.AddParameter("IsLocal", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            ac.AddParameter("VelocityY", AnimatorControllerParameterType.Float);

            // Layer 1: plate offset from JB_Speed.
            var speedSm = NewLayer(ac, "JB_Speed");
            var speed = speedSm.AddState("Speed");
            speed.motion = clips.Speed;
            speed.writeDefaultValues = true;
            speed.timeParameterActive = true;
            speed.timeParameter = PrmSpeed;

            // Layer 2: arm on takeoff, pulse the plate from the apex until it is touched.
            var sm = NewLayer(ac, "JB_Dash");
            var off = State(sm, "Off", clips.Off, 0);
            var armed = State(sm, "Armed", clips.Off, 1);
            var rising = State(sm, "Rising", clips.Off, 2);
            var pulse = State(sm, "Pulse", clips.Pulse, 3);
            var done = State(sm, "Done", clips.Hold, 4);
            var settle = State(sm, "Settle", clips.Off, 5);
            sm.defaultState = off;

            Tr(off, armed, c => { c.If(PrmOn); c.If("IsLocal"); });
            Tr(armed, off, c => c.IfNot(PrmOn));
            Tr(armed, rising, c => { c.IfNot("Grounded"); c.Greater("VelocityY", 0.1f); });
            Tr(rising, pulse, c => c.Less("VelocityY", 0f));
            Tr(rising, settle, c => c.If("Grounded"));
            Tr(pulse, done, c => c.If("Grounded"));
            var giveUp = pulse.AddTransition(done);
            giveUp.hasExitTime = true;
            giveUp.exitTime = PulseLoops;
            giveUp.duration = 0f;
            var afterHold = done.AddTransition(settle);
            afterHold.hasExitTime = true;
            afterHold.exitTime = 1f;
            afterHold.duration = 0f;
            Tr(settle, armed, c => c.If("Grounded"));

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
                var plate = new GameObject(PlatePath);
                plate.transform.SetParent(go.transform, false);
                var box = plate.AddComponent<BoxCollider>();
                box.size = new Vector3(1f, 0f, 1f);
                box.center = new Vector3(0f, 0.15f, 0f);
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

        static void SetSteps(AnimationClip clip, System.Type type, string prop, float onUntil, float length)
        {
            var curve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(onUntil, 0f), new Keyframe(length, 0f));
            SetCurve(clip, type, prop, curve, true);
        }

        static void SetCurve(AnimationClip clip, System.Type type, string prop, AnimationCurve curve, bool constant)
        {
            if (constant)
            {
                for (int i = 0; i < curve.length; i++)
                {
                    AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Constant);
                    AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Constant);
                }
            }
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(PlatePath, type, prop), curve);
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
