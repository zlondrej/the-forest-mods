using HarmonyLib;
using TheForest.Utils;
using UnityEngine;

namespace VrTweaks
{
    /// <summary>
    /// The hang glider in the hands. Flat-screen carries it in the right hand (under rightHandHeld, where the prefab
    /// has it), and its animations hold its bar there. VR moves it to a spot ahead of the hips (char_Hips/VRGliderPos,
    /// tilted while flying) for your own hands to reach; so with the body's arms playing those animations
    /// (ImmersiveCamera.AnimatedBody) the hands held nothing, the bar somewhere else. Meanwhile it goes back to the
    /// right hand, as in flat-screen; otherwise (body not drawn, inventory open) it stays where VR puts it.
    /// </summary>
    internal static class GliderGrip
    {
        private static bool _captured, _inHand;
        private static Vector3 _handPosition;
        private static Quaternion _handRotation = Quaternion.Euler(180f, 0f, 0f); // the prefab's, until seen

        /// <summary>VR build only.</summary>
        public static bool Apply(Harmony harmony)
        {
            var update = AccessTools.Method(typeof(PlayerHangGliderAction), "Update");
            var pickup = AccessTools.Method(typeof(PlayerHangGliderAction), "pickupGlider");
            var control = AccessTools.Method(typeof(playerAnimatorControl), "HandleGliderControl");
            if (update == null || pickup == null) return false;
            harmony.Patch(pickup, prefix: new HarmonyMethod(typeof(GliderGrip), nameof(PickupPrefix)));
            harmony.Patch(update, postfix: new HarmonyMethod(typeof(GliderGrip), nameof(UpdatePostfix)));
            if (control != null) harmony.Patch(control, postfix: new HarmonyMethod(typeof(GliderGrip), nameof(ControlPostfix)));
            else Plugin.Log.LogWarning("GliderGrip: the glider's flight control wasn't found, the flight path stays as in vanilla");
            return true;
        }

        /// <summary>Seconds the flight path takes to swing round to the glider's heading.</summary>
        private const float PathCatchUp = 0.4f;

        /// <summary>
        /// The flight path after a turn. Steering turns the character (and the glider) at once, but the game only nudges
        /// the velocity towards the new heading (playerAnimatorControl.HandleGliderControl), and at top speed, where the
        /// velocity is clamped, hardly at all: the glider slid sideways for seconds after a turn (a test flight's log:
        /// 10-35° off after turns, a few degrees flying straight). In VR, moving sideways to where you face feels wrong.
        /// After the game's forces each physics step, the horizontal velocity is turned towards the heading, speed and
        /// climb or sink kept.
        /// </summary>
        private static void ControlPostfix(playerAnimatorControl __instance)
        {
            if (!ForestVR.Enabled || __instance != LocalPlayer.AnimControl) return;
            var rb = LocalPlayer.Rigidbody;
            var root = LocalPlayer.Transform;
            if (!rb || !root) return;
            var v = rb.velocity;
            var flat = new Vector3(v.x, 0f, v.z);
            var heading = new Vector3(root.forward.x, 0f, root.forward.z);
            if (flat.sqrMagnitude < 1f || heading.sqrMagnitude < 1e-4f) return;
            float off = Vector3.Angle(flat, heading) * Mathf.Deg2Rad;
            float step = off * (1f - Mathf.Exp(-Time.fixedDeltaTime / PathCatchUp));
            var turned = Vector3.RotateTowards(flat, heading.normalized * flat.magnitude, step, 0f);
            rb.velocity = new Vector3(turned.x, v.y, turned.z);
        }

        /// <summary>The first pickup finds the glider still where the prefab has it: remember its pose in the hand.</summary>
        private static void PickupPrefix(PlayerHangGliderAction __instance)
        {
            _inHand = false;
            var glider = __instance.gliderHeld ? __instance.gliderHeld.transform : null;
            var hand = LocalPlayer.ScriptSetup ? LocalPlayer.ScriptSetup.rightHandHeld : null;
            if (_captured || !glider || !hand || glider.parent != hand) return;
            _handPosition = glider.localPosition;
            _handRotation = glider.localRotation;
            _captured = true;
        }

        /// <summary>After VR has placed (and tilted) the glider for this frame.</summary>
        private static void UpdatePostfix(PlayerHangGliderAction __instance)
        {
            if (!ForestVR.Enabled) return;
            try { Place(__instance); }
            catch (System.Exception e) { Plugin.Log.LogError($"GliderGrip: {e}"); }
        }

        private static void Place(PlayerHangGliderAction action)
        {
            var anim = LocalPlayer.AnimControl;
            var glider = action.gliderHeld ? action.gliderHeld.transform : null;
            var hand = LocalPlayer.ScriptSetup ? LocalPlayer.ScriptSetup.rightHandHeld : null;
            if (!glider || !anim || !anim.holdingGlider) return;
            bool inHand = hand && ImmersiveCamera.AnimatedBody;
            if (inHand)
            {
                if (glider.parent != hand) glider.SetParent(hand, false);
                glider.localPosition = _handPosition;
                glider.localRotation = _handRotation;
            }
            else if (_inHand && action.VRGliderTr)
            {
                // Back where VR has it; the game sets its tilt every frame.
                glider.SetParent(action.VRGliderTr, false);
                glider.localPosition = Vector3.zero;
            }
            if (inHand != _inHand) Plugin.Log.LogInfo($"GliderGrip: glider {(inHand ? "in the right hand" : "where VR has it")}");
            _inHand = inHand;
        }
    }
}
