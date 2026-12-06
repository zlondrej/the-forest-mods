using System.Collections.Generic;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.Rendering;

namespace VrTweaks
{
    /// <summary>
    /// The player's body in first-person scenes (theatre skipped). VR first person keeps the body meshes
    /// (VRPlayerAdapter.PlayerMeshesToDisable) as shadows only, and shows the VR hands instead of the animated arms; the
    /// theatre shows the body and arms for its screen. Here the body is shown the same way in first person, except the
    /// head (its meshes are on the "Camera" layer, which the eye camera doesn't draw, so they stay invisible either way),
    /// and everything is put back afterwards.
    /// </summary>
    internal static class BodyView
    {
        private static readonly List<KeyValuePair<Renderer, ShadowCastingMode>> Changed = new List<KeyValuePair<Renderer, ShadowCastingMode>>();
        private static bool _shown, _armsActivated, _handsWereEnabled;

        public static bool Shown => _shown;

        public static void Show()
        {
            if (_shown) return;
            var adapter = LocalPlayer.vrAdapter;
            if (!adapter || adapter.PlayerMeshesToDisable == null) return;
            int headLayer = LayerMask.NameToLayer("Camera");
            foreach (var go in adapter.PlayerMeshesToDisable)
            {
                if (!go) continue;
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    if (!r || r.shadowCastingMode != ShadowCastingMode.ShadowsOnly) continue; // only what VR hid
                    if (r == adapter.PlayerHead1 || r.gameObject.layer == headLayer || IsHead(r.name)) continue;
                    Changed.Add(new KeyValuePair<Renderer, ShadowCastingMode>(r, r.shadowCastingMode));
                    r.shadowCastingMode = ShadowCastingMode.On;
                }
            }
            // The arms: the outfit's own (bare arms or just hands, drawn by the loop above) instead of the VR hands,
            // which are only hidden from view (their object's active state is the game's: cutscenes switch it, and
            // putting an old one back undid them). Only if the outfit has neither switched on are the bare arms.
            if (adapter.defaultPlayerArms && adapter.VRPlayerHands)
            {
                _handsWereEnabled = adapter.VRPlayerHands.enabled;
                adapter.VRPlayerHands.enabled = false;
                _armsActivated = !adapter.defaultPlayerArms.gameObject.activeSelf && !OutfitHandsActive(adapter);
                if (_armsActivated)
                {
                    adapter.defaultPlayerArms.gameObject.SetActive(true);
                    adapter.defaultPlayerArms.shadowCastingMode = ShadowCastingMode.On;
                }
            }
            _shown = true;
        }

        // Head pieces (the head itself, hoods, hair, beards, face details): they would block the view. Also the
        // rebreather (char_Rebreather_mod, worn over the face): VR shows its mouthpiece in front of the eye camera
        // instead (MainCamNew/mouthpiece), as flat-screen does.
        private static readonly string[] HeadParts = { "head", "hair", "beard", "eyelash", "eyebrow", "eye", "teeth", "mask", "rebreather" };

        internal static bool IsHead(string name)
        {
            var lower = name.ToLowerInvariant();
            foreach (var part in HeadParts)
                if (lower.Contains(part)) return true;
            return false;
        }

        /// <summary>The player is gone (its renderers with it): forget them.</summary>
        public static void Abandon()
        {
            Changed.Clear();
            _shown = false;
        }

        public static void Restore()
        {
            if (!_shown) return;
            foreach (var pair in Changed)
                if (pair.Key) pair.Key.shadowCastingMode = pair.Value;
            Changed.Clear();
            var adapter = LocalPlayer.vrAdapter;
            if (adapter && adapter.defaultPlayerArms && adapter.VRPlayerHands)
            {
                adapter.VRPlayerHands.enabled = _handsWereEnabled;
                if (_armsActivated)
                {
                    adapter.defaultPlayerArms.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                    adapter.defaultPlayerArms.gameObject.SetActive(false);
                }
            }
            _armsActivated = false;
            _shown = false;
        }

        /// <summary>The outfit's "just hands" mesh (long sleeves) is switched on.</summary>
        private static bool OutfitHandsActive(VRPlayerAdapter adapter)
        {
            foreach (var go in adapter.PlayerMeshesToDisable)
            {
                if (!go) continue;
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                    if (r && r.name == "char_arms_JustHands_GEO") return r.gameObject.activeInHierarchy;
            }
            return false;
        }
    }
}
