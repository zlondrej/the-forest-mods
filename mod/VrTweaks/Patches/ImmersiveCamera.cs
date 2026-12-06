using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TheForest.Buildings.World;
using TheForest.Player.Actions;
using TheForest.Utils;
using UnityEngine;

namespace VrTweaks
{
    /// <summary>
    /// During scripted animations VR switches to "theatre mode": the scene is shown on a screen in a small dark room. Every
    /// such action sets VRPlayerControl.useGhostMode, and VRTheatreController switches the theatre on whenever that flag is
    /// set, without knowing why. Here each action notes its case when it starts; when the theatre is about to switch on,
    /// a case set to immersive skips it, so the view stays first person, pinned to the character's head with the headset
    /// only rotating it (see <see cref="HeadPin"/>). Ghost mode itself (the animation driving the body) is unchanged.
    ///
    /// Being knocked down by an explosion is no scene in vanilla VR: the animation throws the body back and down while
    /// the view and the arms stay with the headset and controllers (you saw your body from above, headless, its arms
    /// stretched up to the controllers). As a first-person case, ghost mode is switched on for it here, so it plays as
    /// the other scenes do. Otherwise the view stays with the headset as in vanilla, but with the body drawn its arms
    /// play the animation, it stays where it stood, and its head is drawn once thrown clear of your eyes
    /// (<see cref="AnimatedBody"/>).
    /// </summary>
    internal static class ImmersiveCamera
    {
        internal enum Case { None, Caves, Climbing, Drinking, Raft, Skinning, KeypadDoors, Artifact, StoryScenes, HangingInCave, Death, Knockdown }

        /// <summary>Per case: true = immersive (first person), false = theatre (vanilla).</summary>
        internal static readonly Dictionary<Case, bool> Immersive = new Dictionary<Case, bool>();

        private sealed class Trigger
        {
            public readonly Case Case;
            public readonly Type Type;
            public readonly string[] Methods;

            public Trigger(Case c, Type type, params string[] methods)
            {
                Case = c;
                Type = type;
                Methods = methods;
            }
        }

        // The actions that switch theatre mode on, per case.
        private static readonly Trigger[] Triggers =
        {
            new Trigger(Case.Caves, typeof(playerEnterCaveAction), "doCave"),
            new Trigger(Case.Climbing, typeof(PlayerClimbRopeAction), "enterClimbRope", "enterClimbRopeTop"),
            new Trigger(Case.Drinking, typeof(WaterSource), "enableDrinkParams"),
            new Trigger(Case.Raft, typeof(RaftPush), "onRaft"),
            new Trigger(Case.Skinning, typeof(PlayerSkinAnimalAction), "skinAnimalRoutine"),
            new Trigger(Case.KeypadDoors, typeof(playerOpenKeypadDoorAction), "openDoorRoutine", "lockPlayerParams"),
            new Trigger(Case.Artifact, typeof(playerPlaceArtifactAction), "placeArtifactRoutine"),
            new Trigger(Case.StoryScenes, typeof(PlayerStats), "dragAwayCutScene", "EndgameWakeUp"),
            new Trigger(Case.HangingInCave, typeof(PlayerStats), "hangingInCaveCutScene"),
            new Trigger(Case.StoryScenes, typeof(PlayerEndCrashAction), "doEndPlaneCrashRoutine", "doShutDownRoutine", "lockPlayerParams"),
            new Trigger(Case.StoryScenes, typeof(PlayerGirlPickupAction), "girlToMachineRoutine"),
            new Trigger(Case.StoryScenes, typeof(PlayerGirlTransformAction), "doGirlTransformRoutine", "lockPlayerParams"),
            new Trigger(Case.StoryScenes, typeof(PlayerPickupTimmyAction), "pickupTimmyRoutine", "lockPlayerParams"),
            new Trigger(Case.StoryScenes, typeof(TriggerCutScene), "startPlayerInPlane"),
            new Trigger(Case.Death, typeof(PlayerStats), "DeathInWater", "FallDownDead", "KillMeFast", "KillPlayer"),
            new Trigger(Case.Knockdown, typeof(playerHitReactions), "enableExplodeCamera"),
        };

        private static Case _case;       // the action that started last
        private static bool _wasGhost;   // scene active (ghost mode or a pin) in the previous frame
        private static Case _sceneCase;  // _case when the active scene started
        private static Case _skipping;   // case whose theatre is being skipped (cleaned up after it ends)

        public static void Apply(Harmony harmony)
        {
            foreach (var trigger in Triggers)
            {
                foreach (var name in trigger.Methods)
                {
                    var method = AccessTools.GetDeclaredMethods(trigger.Type).FirstOrDefault(m => m.Name == name)
                                 ?? throw new MissingMethodException(trigger.Type.Name, name);
                    // One prefix per case: a static method per case keeps it simple without closures.
                    harmony.Patch(method, prefix: new HarmonyMethod(typeof(ImmersiveCamera), "Start" + trigger.Case));
                }
            }
            harmony.Patch(AccessTools.Method(typeof(VRTheatreController), nameof(VRTheatreController.SwitchToTheatreMode)),
                prefix: new HarmonyMethod(typeof(ImmersiveCamera), nameof(SwitchToTheatrePrefix)));
            harmony.Patch(AccessTools.Method(typeof(VRTheatreController), "Update"),
                postfix: new HarmonyMethod(typeof(ImmersiveCamera), nameof(TheatreUpdatePostfix)));
            harmony.Patch(AccessTools.Method(typeof(PlayerStats), "releaseFromHanging"),
                prefix: new HarmonyMethod(typeof(ImmersiveCamera), nameof(ReleaseFromHangingPrefix)));
            harmony.Patch(AccessTools.Method(typeof(VRPlayerControl), "canUpdateMovement"),
                postfix: new HarmonyMethod(typeof(ImmersiveCamera), nameof(CanUpdateMovementPostfix)));
            harmony.Patch(AccessTools.Method(typeof(PlayerStats), "DeathInWater"),
                prefix: new HarmonyMethod(typeof(ImmersiveCamera), nameof(DeathInWaterPrefix)));
            harmony.Patch(AccessTools.Method(typeof(TriggerCutScene), "startPlayerInPlane"),
                prefix: new HarmonyMethod(typeof(ImmersiveCamera), nameof(PlaneIntroPrefix)));
            var fillPot = AccessTools.Method(typeof(PlayerFillPotAction), "doFillPotRoutine");
            if (fillPot != null)
                harmony.Patch(fillPot, prefix: new HarmonyMethod(typeof(ImmersiveCamera), nameof(FillPotPrefix)));
        }

        private static bool _fillingPot, _landingHard;

        /// <summary>
        /// A hard landing (a fall that hurts): the character crouches from the blow for a moment (the base layer's
        /// "landHeavy" state). No theatre in vanilla VR: the body crouched away from the view, which stayed at your
        /// headset. With knockdowns set to first person it plays as filling a pot does: the view pinned to the head,
        /// the body shown, the arms animated; until the state is over.
        /// </summary>
        private static bool LandingHard()
        {
            var anim = LocalPlayer.AnimControl;
            var animator = LocalPlayer.Animator;
            bool now = anim && animator
                       && (animator.GetCurrentAnimatorStateInfo(0).shortNameHash == anim.landHeavyHash
                           || (animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).shortNameHash == anim.landHeavyHash));
            if (!now) _landingHard = false;
            return now;
        }

        /// <summary>
        /// Filling a pot (or a water skin) at the water: no theatre in vanilla VR (unlike drinking), the view just stays
        /// at the headset while the body crouches to the water, away from it. With drinking set to first person, it
        /// plays as the drinking scene does: the view pinned to the head, the skeleton on the body, the body shown as in
        /// the scenes, the arms animated (AnimatedBody); until the game's drinking flag drops at its end.
        /// </summary>
        private static void FillPotPrefix()
        {
            var vr = LocalPlayer.vrPlayerControl;
            if (!ForestVR.Enabled || !vr || vr.useGhostMode || HeadPin.On || !Is(Immersive, Case.Drinking)) return;
            _fillingPot = true;
            BodyView.Show();
            HeadPin.Start(FillingPot);
        }

        /// <summary>Filling a pot, as started above: the game's drinking flag is up (set in the routine's first step).</summary>
        private static bool FillingPot()
        {
            if (!_fillingPot) return false;
            var fps = LocalPlayer.FpCharacter;
            _fillingPot = fps && fps.drinking;
            return _fillingPot;
        }

        private static bool _planeIntro;

        /// <summary>The plane intro: you start seated, see <see cref="RestoreGameModeRig"/>.</summary>
        private static void PlaneIntroPrefix() => _planeIntro = true;

        private static float _drownedAt = float.NegativeInfinity;

        /// <summary>
        /// Drowning in single player never marks the player dead, so every drowning tick after it (about once a second)
        /// runs the drowning death again, and each of those a few seconds later restarts the death animation
        /// (KillMeFast: cross-fade with no blend, sounds, ghost mode, the rig detached again). The theatre hides it; in
        /// first person the body flickered between two poses and the scene dragged on. Run it once per death.
        /// </summary>
        private static bool DeathInWaterPrefix(PlayerStats __instance)
        {
            if (!ForestVR.Enabled || __instance != LocalPlayer.Stats) return true;
            if (UnityEngine.Time.time - _drownedAt < 30f) return false;
            _drownedAt = UnityEngine.Time.time;
            return true;
        }

        private static void Started(Case c) => _case = c;
        private static void StartCaves() => Started(Case.Caves);
        private static void StartClimbing() => Started(Case.Climbing);
        private static void StartDrinking() => Started(Case.Drinking);
        private static void StartRaft() => Started(Case.Raft);
        private static void StartSkinning() => Started(Case.Skinning);
        private static void StartKeypadDoors() => Started(Case.KeypadDoors);
        private static void StartArtifact() => Started(Case.Artifact);
        private static void StartStoryScenes() => Started(Case.StoryScenes);
        /// <summary>
        /// The hanging scene starts (teleport, hanging pose) well before it turns ghost mode on, and the view fell through
        /// the ground meanwhile: pin it right away when the scene is first person.
        /// </summary>
        private static void StartHangingInCave()
        {
            Started(Case.HangingInCave);
            if (!ForestVR.Enabled || !Is(Immersive, Case.HangingInCave)) return;
            _hangingSince = UnityEngine.Time.time;
            _hangingSeen = false;
            HeadPin.Start(StillHanging);
            BodyView.Show();
        }

        private static bool Is(Dictionary<Case, bool> settings, Case c) => settings.TryGetValue(c, out var on) && on;
        private static void StartDeath() => Started(Case.Death);
        private static void StartKnockdown() => Started(Case.Knockdown);

        private static bool _knockdownGhost; // ghost mode switched on here, for a knockdown

        private static bool KnockedDown(VRPlayerControl vr) =>
            vr && LocalPlayer.AnimControl && LocalPlayer.AnimControl.knockedDown && LocalPlayer.vrPlayerControl == vr;

        /// <summary>
        /// Knocked down (the game's knockedDown, set from the blast until the character is back up), and the case is
        /// first person: ghost mode on meanwhile, so the theatre is asked for and skipped as for the other scenes (the
        /// view at the head, the body playing the animation, arms included). Off again when the character is up, unless
        /// another scene took over meanwhile (dying from the blast: that scene's ghost mode is its own).
        /// </summary>
        private static void UpdateKnockdown(VRPlayerControl vr)
        {
            if (!vr) return;
            if (!_knockdownGhost)
            {
                if (_case != Case.Knockdown || vr.useGhostMode) return;
                if (!KnockedDown(vr)) _case = Case.None; // up again (theatre case): forgotten, as a scene's case is
                else if (Is(Immersive, Case.Knockdown))
                {
                    vr.useGhostMode = true;
                    _knockdownGhost = true;
                }
            }
            else if (_case != Case.Knockdown || !KnockedDown(vr))
            {
                if (_case == Case.Knockdown) vr.useGhostMode = false;
                _knockdownGhost = false;
            }
        }

        /// <summary>
        /// Knocked down outside ghost mode (the case set to vanilla's view), riding the turtle shell, pulling a sled,
        /// holding or flying the hang glider, with the body drawn: the arms play the animation instead of reaching for
        /// the controllers (HandednessPatch; filling a pot too, body drawn or not; the glider goes into the hands:
        /// GliderGrip). Except carrying the glider on foot (<see cref="CarryingGlider"/>), the body stays where it stood
        /// instead of following your head (BodyPlacement), its head drawn once clear of your eyes (PlayerBody). Body
        /// not drawn: all as vanilla.
        /// </summary>
        public static bool AnimatedBody
        {
            get
            {
                var vr = LocalPlayer.vrPlayerControl;
                if (!vr || vr.useGhostMode) return false;
                if (_fillingPot || _landingHard) return true; // first-person scenes without ghost mode: the body is shown either way
                if (!PlayerBody.Drawn) return false;
                if (KnockedDown(vr)) return true;
                // Riding (or holding the glider, which leaves the hands nothing else to do), in the world only: the
                // inventory, the book and the menus are worked with the hands at the controllers.
                var anim = LocalPlayer.AnimControl;
                var inventory = LocalPlayer.Inventory;
                bool world = inventory && inventory.CurrentView == TheForest.Items.Inventory.PlayerInventory.PlayerViews.World;
                return world && ((anim && (anim.doShellRideMode || anim.holdingGlider)) || Riding());
            }
        }

        /// <summary>
        /// Holding the hang glider on foot (not flying): you walk about as usual, so the body follows you as usual
        /// (only its arms are animated, holding the glider).
        /// </summary>
        public static bool CarryingGlider
        {
            get
            {
                var anim = LocalPlayer.AnimControl;
                return anim && anim.holdingGlider && !anim.flyingGlider;
            }
        }

        private static float _hangingSince;
        private static bool _hangingSeen;

        /// <summary>
        /// Pulling a sled or flying the hang glider: the view is pinned to the character's head as in the first-person
        /// scenes (HeadPin: the headset only turns it), so walking about your room doesn't move it away from the body.
        /// The skeleton stays where VR has it (anchored to the body as in the scenes, the glider hung from its hips
        /// backwards and tilted up); BodyPlacement leaves it alone meanwhile. The game already stops VR room-scale
        /// movement then.
        /// </summary>
        private static bool Riding()
        {
            var fps = LocalPlayer.FpCharacter;
            var anim = LocalPlayer.AnimControl;
            return ForestVR.Enabled && ((fps && fps.PushingSled) || (anim && anim.flyingGlider));
        }

        /// <summary>
        /// Hanging upside down in the cave: the animator's hangingBool, cleared when the player is cut down. Before it is
        /// first set (the scene's first seconds), hold for up to 15 s.
        /// </summary>
        private static bool StillHanging()
        {
            bool hanging = LocalPlayer.Animator && LocalPlayer.Animator.GetBool("hangingBool");
            if (hanging) _hangingSeen = true;
            return hanging || (!_hangingSeen && UnityEngine.Time.time - _hangingSince < 15f);
        }

        private static readonly AccessTools.FieldRef<VRTheatreController, bool> SteppedMode =
            AccessTools.FieldRefAccess<VRTheatreController, bool>("steppedMode");

        private static readonly AccessTools.FieldRef<VRTheatreController, UnityEngine.Vector3> StoredVrOffsetPos =
            AccessTools.FieldRefAccess<VRTheatreController, UnityEngine.Vector3>("storeVrOffsetPos");

        // Where SwitchToGameMode puts the VR rig under the head when there is no stored position.
        private static readonly UnityEngine.Vector3 RigUnderHead = new UnityEngine.Vector3(0f, -4.27549f, -0.206f);

        /// <summary>Skip the theatre (stay first person) when the action that asked for it is set to immersive.</summary>
        private static bool SwitchToTheatrePrefix(VRTheatreController __instance)
        {
            if (!ForestVR.Enabled || __instance.theatreOn) return true;
            if (_case == Case.None || !Immersive.TryGetValue(_case, out var immersive) || !immersive) return true;
            _skipping = _case;
            KeepRigOnHead(__instance);
            BodyView.Show();
            // Climbing: pinned only while getting on and off the rope or wall; on it, the headset moves the view
            // horizontally (its height stays at the head).
            HeadPin.Start(_case == Case.HangingInCave ? StillHanging : (Func<bool>)null,
                _case == Case.Climbing ? InClimbTransition : (Func<bool>)null);
            // The body plays the scene as in the theatre (skeleton on the body), so the animator gets the theatre's
            // ghostMode flag too: without it the scene's full-body animations don't finish (cut down from hanging, the
            // fall never reached idle, so the controls never came back).
            if (HeadPin.On && !__instance.ghostFromTheatreMode)
            {
                __instance.ghostFromTheatreMode = true;
                _setGhostFlag = true;
            }
            return false;
        }

        private static bool _setGhostFlag;  // ghostFromTheatreMode set here, to clear when the scene ends

        private static readonly int ClimbingTag = Animator.StringToHash("climbing");
        private static readonly int ClimbIdleTag = Animator.StringToHash("climbIdle");

        /// <summary>
        /// Getting onto or off the rope/wall: the body's animator (base layer) is not (or not only) in the plain climbing
        /// states, which the game itself tags "climbing" and "climbIdle".
        /// </summary>
        private static bool InClimbTransition()
        {
            var animator = LocalPlayer.Animator;
            if (!animator) return true;
            if (!IsClimbState(animator.GetCurrentAnimatorStateInfo(0))) return true;
            return animator.IsInTransition(0) && !IsClimbState(animator.GetNextAnimatorStateInfo(0));
        }

        private static bool IsClimbState(AnimatorStateInfo state) => state.tagHash == ClimbingTag || state.tagHash == ClimbIdleTag;

        /// <summary>
        /// Cut down from hanging: flat-screen's camera follows the animation (falling on the back, getting up), VR's code
        /// leaves that out, so the pinned view stayed upside down. Follow the head as flat-screen does.
        /// </summary>
        private static void ReleaseFromHangingPrefix()
        {
            if (ForestVR.Enabled && HeadPin.On) HeadPin.FollowHead = true;
        }

        /// <summary>
        /// While the view is pinned the headset's position means nothing for the body, but VR's room-scale code would
        /// still move and turn the player toward it (and bend the spine to it) when movement isn't locked, e.g. in the
        /// first second of the hanging scene: no VR movement updates while a pin is on.
        /// </summary>
        private static void CanUpdateMovementPostfix(ref bool __result)
        {
            if (__result && HeadPin.On) __result = false;
        }

        /// <summary>
        /// What the theatre's SwitchToGameMode does to the VR rig when a scene ends, which nothing did when the theatre
        /// was skipped: the VR offset back under the head anchor at its standard place, not turned; the rig kept upright
        /// (its turn only); the eye recentered over the body; the physical-crouching rig height. Scenes move these: the
        /// plane intro puts the offset at a camera spot behind the player (afterwards the view swung around a point
        /// away from the head when the body turned), the drag-away scene turns the VR space to the dragged body (the
        /// view stayed tilted).
        /// </summary>
        private static void RestoreGameModeRig(VRTheatreController theatre)
        {
            var vr = LocalPlayer.vrPlayerControl;
            var anchor = LocalPlayer.CamFollowHead ? LocalPlayer.CamFollowHead.transform : null;
            if (!vr || !vr.VROffsetTransform || !anchor) return;
            vr.VROffsetTransform.parent = anchor;
            vr.VROffsetTransform.localPosition = RigUnderHead;
            vr.VROffsetTransform.localEulerAngles = Vector3.zero;
            Level(vr.VRCameraRig);
            RecenterOnBody();
            if (PlayerPreferences.VRUsePhysicalCrouching && vr.VRCameraRig)
            {
                var p = vr.VRCameraRig.localPosition;
                vr.VRCameraRig.localPosition = new Vector3(p.x, theatre.offsetRigHeight, p.z);
            }
            // The plane intro starts seated: the game centres the eye on the seat, and the view's height came back from
            // there. In play the game corrects the eye height only when it is off by more than 0.5 m, so a smaller
            // offset stayed all session (the pause menu, at a fixed height, sat off from the view). Centre the eye on
            // the body, height included, as the game does itself.
            if (_planeIntro)
            {
                _planeIntro = false;
                vr.centerVrSpaceAroundHead();
            }
        }

        private static void Level(Transform t)
        {
            if (t) t.localRotation = Quaternion.Euler(0f, HeadPin.Heading(t.localRotation), 0f);
        }

        /// <summary>As when the theatre ends: the rig is moved so the eye is (horizontally) over the body's camera origin.</summary>
        private static void RecenterOnBody()
        {
            var vr = LocalPlayer.vrPlayerControl;
            if (!vr || !vr.VRCamera || !vr.VRCameraOrigin || !vr.VRCameraRig) return;
            var position = vr.VRCamera.position;
            position.y = vr.VRCameraOrigin.position.y;
            vr.VRCameraRig.position -= position - vr.VRCameraOrigin.position;
        }

        /// <summary>
        /// Some actions (skinning, getting onto a rope) call UseSteppedGhostMode, which detaches the VR rig from the
        /// head for the theatre; only SwitchToGameMode reattaches it, and that does nothing when the theatre never
        /// switched on. Without this the view stayed put (looking like third person) and afterwards rig and body
        /// drifted apart (stuck, flickering between two positions).
        /// </summary>
        private static void KeepRigOnHead(VRTheatreController theatre)
        {
            var vr = LocalPlayer.vrPlayerControl;
            var head = LocalPlayer.CamFollowHead ? LocalPlayer.CamFollowHead.transform : null;
            if (!vr || !vr.VROffsetTransform || !head || vr.VROffsetTransform.parent == head) return;
            vr.VROffsetTransform.parent = head;
            vr.VROffsetTransform.localPosition = SteppedMode(theatre) ? StoredVrOffsetPos(theatre) : RigUnderHead;
            vr.VROffsetTransform.localEulerAngles = UnityEngine.Vector3.zero;
            SteppedMode(theatre) = false;
        }

        /// <summary>
        /// Every frame (from the plugin): if the player went away mid-scene (drowning ends in a game over that loads the
        /// menu while the scene still runs), undo what would otherwise outlive it, positional tracking above all.
        /// </summary>
        public static void CheckPlayerGone()
        {
            if (!ForestVR.Enabled || (!HeadPin.On && !BodyView.Shown && _case == Case.None)) return;
            if (LocalPlayer.vrPlayerControl) return; // Unity null: destroyed with the game scene
            HeadPin.Abandon();
            BodyView.Abandon();
            _case = _skipping = _sceneCase = Case.None;
            _wasGhost = _setGhostFlag = _knockdownGhost = false;
            _drownedAt = float.NegativeInfinity;
            _planeIntro = false;
        }

        /// <summary>
        /// When the scene ends (ghost mode off and no pin holding on), forget the case (an action that never turned ghost
        /// mode on is overridden later). If the theatre was skipped, also clear what SwitchToGameMode would have reset
        /// (stand positions, stepped mode, the VR rig).
        /// </summary>
        private static void TheatreUpdatePostfix(VRTheatreController __instance)
        {
            var vr = LocalPlayer.vrPlayerControl;
            UpdateKnockdown(vr);
            bool ghost = vr && vr.useGhostMode;
            if (!ghost && !HeadPin.On && Is(Immersive, Case.Knockdown) && LandingHard())
            {
                _landingHard = true;
                BodyView.Show();
                HeadPin.Start(LandingHard);
            }
            if (!ghost && !HeadPin.On && Riding())
            {
                // Landing, the view goes back to the standing character's head (in flight it was at the head of the
                // body lying under the glider).
                var anim = LocalPlayer.AnimControl;
                HeadPin.Start(Riding, anchorSkeleton: false, recentreAtEnd: anim && anim.flyingGlider);
            }
            HeadPin.Tick();
            // The pin ends with ghost mode, or later for scenes that outlast it (hanging: the game ends ghost mode
            // while the player still hangs).
            if (!ghost && HeadPin.On && !HeadPin.Holding) HeadPin.Stop();
            if (!ghost && !HeadPin.On && BodyView.Shown) BodyView.Restore();
            bool active = ghost || HeadPin.On;
            if (_wasGhost && !active)
            {
                if (_skipping != Case.None && !__instance.theatreOn)
                {
                    RestoreGameModeRig(__instance);
                    __instance.vrPos1 = null;
                    __instance.vrPos2 = null;
                    __instance.useCustomPosition = false;
                    SteppedMode(__instance) = false;
                }
                if (_setGhostFlag && !__instance.theatreOn) __instance.ghostFromTheatreMode = false;
                _setGhostFlag = false;
                // Forget the case, unless the next scene already noted its own (dying outside the caves, the death
                // scene ends in the very frame the drag-away scene starts).
                if (_case == _sceneCase) _case = Case.None;
                _skipping = Case.None;
            }
            else if (!_wasGhost && active)
            {
                _sceneCase = _case;
            }
            _wasGhost = active;
            HeadPin.ContinueNow(); // a view released this frame continues now that the rig is reset
        }
    }
}
