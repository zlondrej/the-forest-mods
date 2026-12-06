using HarmonyLib;
using TheForest.Items.Inventory;
using TheForest.Utils;
using UnityEngine;

namespace VrTweaks
{
    /// <summary>
    /// VR has no Esc: the pause menu is reached through "Options" on the inventory mat. Where the mat can't open
    /// (underwater, hanging in the cave, during animations), there was no way to the menu at all. Flat-screen's Esc opens
    /// the menu there, in the world view outside the survival book, build mode and the dead camera. Here a short press of
    /// the inventory button opens the pause menu where the mat stays shut for a while (<see cref="MatShutForLong"/>),
    /// under the same conditions. Not where it is shut only for a moment (mid-jump, wading, drawing the bow): there the
    /// press does nothing, as in vanilla, rather than surprise you with the menu. (Holding the button still opens the
    /// quick select.)
    /// </summary>
    [HarmonyPatch(typeof(PlayerInventory))]
    internal static class MenuButtonPatch
    {
        // VR build only, like the input below (looked up in Prepare, so the flat-screen build doesn't fail on it).
        private static AccessTools.FieldRef<PlayerInventory, float> _inventoryToggledTime;

        private static float _pressedAt = -1f;

        // Input.GetButtonDown/Up(Action) and Input.Actions.Inventory exist in the VR build only (flat-screen uses
        // strings, and the VR string variants skip the VR controller bindings): looked up by reflection.
        private static System.Func<bool> _inventoryDown, _inventoryUp;

        private static bool Prepare()
        {
            var input = typeof(TheForest.Utils.Input);
            var actions = AccessTools.Inner(input, "Actions");
            var inventory = actions == null ? null : AccessTools.Field(actions, "Inventory");
            if (inventory == null) return true; // flat-screen build: the patch stays inert
            var action = inventory.GetValue(null);
            System.Reflection.MethodInfo Find(string name) => AccessTools.Method(input, name, new[] { inventory.FieldType });
            var down = Find("GetButtonDown");
            var up = Find("GetButtonUp");
            if (down == null || up == null || AccessTools.Field(typeof(PlayerInventory), "_inventoryToggledTime") == null) return true;
            _inventoryToggledTime = AccessTools.FieldRefAccess<PlayerInventory, float>("_inventoryToggledTime");
            _inventoryDown = () => (bool)down.Invoke(null, new[] { action });
            _inventoryUp = () => (bool)up.Invoke(null, new[] { action });
            return true;
        }

        /// <summary>
        /// The button would open the mat where the menu fits better: underwater (the game shows a "no inventory
        /// underwater" hint instead) and hanging upside down in the cave (once the lighter is lit the mat opens, upside
        /// down). Skip it, the menu opens instead.
        /// </summary>
        [HarmonyPatch(nameof(PlayerInventory.ToggleInventory))]
        [HarmonyPrefix]
        private static bool ToggleInventoryPrefix(PlayerInventory __instance)
        {
            if (!ForestVR.Enabled || _inventoryUp == null || __instance != LocalPlayer.Inventory || !_inventoryUp()) return true;
            if (__instance.CurrentView == PlayerInventory.PlayerViews.Inventory || (LocalPlayer.Stats && LocalPlayer.Stats.Dead)) return true;
            if (!Underwater() && !Hanging()) return true; // wading: the game's "no inventory in water" hint
            _redirected = true; // the game counted this as a toggle: open the menu without the toggle check
            return false;
        }

        private static bool _redirected;

        private static readonly System.Collections.Generic.List<Behaviour> Unblurred = new System.Collections.Generic.List<Behaviour>();
        private static bool _blurSearched;

        /// <summary>
        /// Every frame. The VR pause menu is a screen in the world, seen through the eye camera: opened underwater, the
        /// camera's underwater blur covered it too (flat-screen's menu is drawn over the blurred view). While the menu is
        /// open, the eye camera's blur and underwater effects are off; back on as they were when it closes.
        /// </summary>
        public static void UpdateMenuBlur()
        {
            if (!ForestVR.Enabled) return;
            var inventory = LocalPlayer.Inventory;
            var cam = LocalPlayer.MainCam;
            bool paused = inventory && inventory.CurrentView == PlayerInventory.PlayerViews.Pause;
            if (paused && cam)
            {
                foreach (var b in cam.GetComponentsInChildren<Behaviour>())
                    if (b && b.enabled && IsBlur(b) && !Unblurred.Contains(b))
                    {
                        b.enabled = false;
                        Unblurred.Add(b);
                        Plugin.Log.LogInfo($"MenuButton: {b.GetType().Name} on {b.name} off while the menu is open");
                    }
                if (!_blurSearched && Unblurred.Count == 0 && AirHud.WaterVizNow() is WaterViz water && water && water.InWater)
                {
                    // Underwater and nothing found: say what the camera has, to find the effect.
                    var names = new System.Collections.Generic.List<string>();
                    foreach (var b in cam.GetComponentsInChildren<Behaviour>())
                        if (b && b.enabled) names.Add($"{b.GetType().Name} ({b.name})");
                    Plugin.Log.LogInfo($"MenuButton: no blur found on the eye camera; it has: {string.Join(", ", names.ToArray())}");
                }
                _blurSearched = true;
            }
            else
            {
                _blurSearched = false;
                if (Unblurred.Count == 0) return;
                foreach (var b in Unblurred)
                    if (b) b.enabled = true;
                Unblurred.Clear();
            }
        }

        private static bool IsBlur(Behaviour b)
        {
            var name = b.GetType().Name;
            return name.IndexOf("Blur", System.StringComparison.OrdinalIgnoreCase) >= 0
                   || name.IndexOf("UnderWater", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Swimming or diving (not wading: the game counts any water over the waist as "in water").</summary>
        private static bool Underwater()
        {
            var water = AirHud.WaterVizNow();
            var anim = LocalPlayer.AnimControl;
            var fp = LocalPlayer.FpCharacter;
            return water && water.InWater && ((anim && anim.swimming) || (fp && fp.Diving));
        }

        private static bool Hanging() => LocalPlayer.AnimControl && LocalPlayer.AnimControl.upsideDown;

        /// <summary>
        /// The mat can't open, and won't for a while: a scene or scripted action, on a rope or a climbing wall, steering
        /// the raft, swimming or diving, hanging upside down.
        /// </summary>
        private static bool MatShutForLong()
        {
            var vr = LocalPlayer.vrPlayerControl;
            var anim = LocalPlayer.AnimControl;
            return (vr && vr.useGhostMode) || HeadPin.On || Underwater() || Hanging()
                   || (anim && (anim.useRootMotion || anim.onRope || anim.cliffClimb || anim.endGameCutScene || anim.blockInventoryOpen));
        }

        [HarmonyPatch("Update")]
        [HarmonyPostfix]
        private static void UpdatePostfix(PlayerInventory __instance)
        {
            if (!ForestVR.Enabled || _inventoryUp == null || __instance != LocalPlayer.Inventory) return;
            bool redirected = _redirected;
            _redirected = false;
            if (_inventoryDown()) _pressedAt = Time.realtimeSinceStartup;
            if (!_inventoryUp()) return;
            float pressedFor = _pressedAt < 0f ? 0f : Time.realtimeSinceStartup - _pressedAt;
            _pressedAt = -1f;
            if (pressedFor >= 0.5f) return; // a hold: the quick select
            // The game's own Update ran first: if the press opened the mat (or anything else), the view isn't the world.
            if (__instance.CurrentView != PlayerInventory.PlayerViews.World) return;
            if (!redirected && Time.realtimeSinceStartup - _inventoryToggledTime(__instance) < 0.5f) return; // the mat just closed
            if (!redirected && !MatShutForLong()) return;
            // Flat-screen's conditions for Esc.
            if ((LocalPlayer.Create && LocalPlayer.Create.CreateMode) || (LocalPlayer.PlayerDeadCam && LocalPlayer.PlayerDeadCam.activeSelf) ||
                __instance.QuickSelectGamepadSwitch)
                return;
            _restoreScene = true;
            __instance.TogglePauseMenu();
        }

        // ------------------------------------------------------------------ back from the menu, mid-scene

        private static bool _restoreScene, _saved;
        private static int _cullingMask;
        private static bool _locked, _canJump, _kinematic, _gravity;

        /// <summary>
        /// Opening the menu from a scene: remember what closing it resets. Closing sets the eye camera's layers to the
        /// default (a scene's own, e.g. the drag-away scene's, were lost) and unlocks the view and the body's physics
        /// (a scene that had locked them, e.g. hanging, would go on with the body loose).
        /// </summary>
        [HarmonyPatch(typeof(HudGui), nameof(HudGui.TogglePauseMenu))]
        [HarmonyPrefix]
        private static void TogglePauseMenuPrefix(bool on)
        {
            if (!ForestVR.Enabled) return;
            if (!on || !_restoreScene)
            {
                _restoreScene = false;
                return;
            }
            _restoreScene = false;
            var cam = LocalPlayer.MainCam;
            var fp = LocalPlayer.FpCharacter;
            var rb = LocalPlayer.Rigidbody;
            if (!cam || !fp || !rb) return;
            _cullingMask = cam.cullingMask;
            _locked = fp.Locked;
            _canJump = fp.CanJump;
            _kinematic = rb.isKinematic;
            _gravity = rb.useGravity;
            _saved = true;
        }

        [HarmonyPatch(typeof(HudGui), nameof(HudGui.TogglePauseMenu))]
        [HarmonyPostfix]
        private static void TogglePauseMenuPostfix(bool on)
        {
            if (on || !_saved) return;
            _saved = false;
            var cam = LocalPlayer.MainCam;
            var fp = LocalPlayer.FpCharacter;
            var rb = LocalPlayer.Rigidbody;
            if (cam) cam.cullingMask = _cullingMask;
            if (fp)
            {
                fp.Locked = _locked;
                fp.CanJump = _canJump;
            }
            if (rb)
            {
                rb.isKinematic = _kinematic;
                rb.useGravity = _gravity;
            }
        }
    }
}
