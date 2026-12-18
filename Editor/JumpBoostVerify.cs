using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace JayT.JumpBoost.Editor
{
    /// <summary>
    /// Runs the same NDMF / Modular Avatar processing as an upload on a copy of the avatar,
    /// and reports whether the JumpBoost layers, parameters and menu were merged.
    /// </summary>
    public static class JumpBoostVerify
    {
        [MenuItem("JayT/JumpBoost/Verify Selected Avatar")]
        public static void VerifySelection()
        {
            var desc = Selection.activeGameObject ? Selection.activeGameObject.GetComponentInParent<VRCAvatarDescriptor>() : null;
            if (desc == null) { Debug.LogError("[JumpBoost] Select an avatar"); return; }
            Debug.Log(Verify(desc.gameObject));
        }

        public static string Verify(GameObject avatar)
        {
            var clone = Object.Instantiate(avatar);
            var sb = new StringBuilder("[JumpBoost] VERIFY " + avatar.name + "\n");
            try
            {
                nadena.dev.ndmf.AvatarProcessor.ProcessAvatar(clone);
                var desc = clone.GetComponent<VRCAvatarDescriptor>();
                var fx = desc.baseAnimationLayers.FirstOrDefault(l => l.type == VRCAvatarDescriptor.AnimLayerType.FX).animatorController as AnimatorController;
                sb.AppendLine("FX layers: " + (fx == null ? "none" : string.Join(", ", fx.layers.Select(l => l.name + "(w" + l.defaultWeight + ")"))));
                if (fx != null)
                {
                    foreach (var layer in fx.layers.Where(l => l.name.StartsWith("JB_")))
                    {
                        foreach (var st in layer.stateMachine.states)
                        {
                            var s = st.state;
                            sb.Append("  ").Append(layer.name).Append('/').Append(s.name).Append(" motion=").Append(s.motion ? s.motion.name : "-").Append(" wd=").Append(s.writeDefaultValues);
                            foreach (var t in s.transitions)
                                sb.Append(" -> ").Append(t.destinationState ? t.destinationState.name : "exit").Append('[')
                                  .Append(string.Join("&", t.conditions.Select(c => c.parameter + ":" + c.mode + ":" + c.threshold)))
                                  .Append(t.hasExitTime ? " exit@" + t.exitTime : "").Append(']');
                            sb.AppendLine();
                        }
                    }
                    var curves = fx.animationClips.Where(c => c.name.StartsWith("JB_"))
                        .SelectMany(c => AnimationUtility.GetCurveBindings(c).Select(b => c.name + ":" + b.path + "." + b.propertyName)).Distinct();
                    sb.AppendLine("JB curve paths: " + string.Join(", ", curves));
                }
                var prms = desc.expressionParameters;
                sb.AppendLine("Params: " + string.Join(", ", prms.parameters.Where(p => p.name.StartsWith("JB_")).Select(p => p.name + "/" + p.valueType + "/saved=" + p.saved + "/synced=" + p.networkSynced + "/def=" + p.defaultValue)));
                sb.AppendLine("Synced bits used: " + prms.CalcTotalCost() + " / 256");
                var menu = desc.expressionsMenu;
                sb.AppendLine("Top menu: " + string.Join(", ", menu.controls.Select(c => c.name)));
                var plate = clone.transform.Find("JayT_JumpBoost/Tilt/Plate");
                sb.AppendLine("Plate path: " + (plate ? "JayT_JumpBoost/Tilt/Plate found, active=" + plate.gameObject.activeSelf : "MISSING (path may be renamed)"));
            }
            catch (System.Exception e)
            {
                sb.AppendLine("VERIFY FAIL: " + e);
            }
            finally
            {
                Object.DestroyImmediate(clone);
            }
            return sb.ToString();
        }
    }
}
