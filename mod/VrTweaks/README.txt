VR Tweaks for The Forest VR
===========================

INSTALL
  Copy everything in this zip into The Forest's game folder, so that winhttp.dll sits next to TheForestVR.exe
  (Steam: right-click The Forest > Manage > Browse local files). Only does something in TheForestVR.exe; the
  flat-screen game is left as it is.

  To check it works: start the game, then open BepInEx\LogOutput.log in the game folder. Further down there are
  "VR Tweaks ... applied" lines.

UNINSTALL
  Just this mod: delete BepInEx\plugins\VrTweaks. Everything: see UNINSTALL in ArrowFixes-README.txt.

WHAT IT DOES
  - Immersive camera: scripted scenes (crawling into caves, getting on and off ropes, drinking and filling a pot,
    the raft, skinning, keycard doors, the artifact, story scenes, waking up hanging in the cave, dying) play in
    first person, seen through the character's eyes as in flat-screen, instead of on a screen in a dark room
    (vanilla VR's "theatre mode"; filling a pot had no scene at all, the body crouched away from your view). Your
    headset turns the view; its position follows the character's head, smoothed so the animation's small movements
    don't shake it. Your body is visible (not the head). On a rope you look around and lean freely, at the
    character's height. When a scene ends, the view stays where it is and the character turns to face where you
    look (out of a cave passage or off a rope it faced the scene's own way).
  - Pause menu: a short press of the inventory button opens the pause menu where the inventory can't open for a
    while (swimming or diving, hanging in the cave, scenes and other animations, on a rope or climbing wall, steering
    the raft), as Esc does in flat-screen. Where it is shut only for a moment (mid-jump, wading, drawing the bow) the
    press does nothing, as in vanilla. Holding it still opens the quick select. Opened underwater, the menu isn't
    blurred by the underwater view.
  - Auto-run: once you run out of stamina, stamina regenerates while you keep walking with the stick fully forward
    (in vanilla you had to ease off the stick first). To sprint again, ease off and push the stick again, as before.
    Not on ropes, where holding sprint while exhausted doesn't regenerate stamina, as in flat-screen.
  - Underwater air bar: shown in front of your view while you hold your breath (vanilla VR never shows it), sharp
    or blurred by the underwater blur.
  - Throwing (spear, molotov, bombs, rocks, balls) only throws when you release the throw trigger. Vanilla also
    threw when you pressed it while your hand was moving, e.g. backwards while winding up.
  - Ropes: sprint + stick down starts the fast slide, as in flat-screen (vanilla VR almost never started it).
  - Your body is drawn (torso and legs, with clothes, armour and backpack; not the head or the rebreather, whose
    mouthpiece is shown in front of your eyes instead; a bare torso, closed over
    the neck, is drawn inside the clothes and fills loose ones, so you see skin through the collar, not into the
    body), with the outfit's own arms and hands instead of the VR hands, also with the inventory mat open (in the
    caves too, where it opens in a room of its own). Vanilla VR only draws its shadow. It stands
    upright with its head under yours (vanilla leaned it forward, more so when you looked down); leaning in your
    room still leans it. Climbing with the climbing axe (or on a rope), it faces the wall as the animation has it,
    whichever way you look. Knocked down by an explosion, you see it through the character's eyes as it is thrown back
    and gets up (vanilla kept the view and the arms at your headset and controllers, away from the body); the same
    when a hard landing hurts and it crouches from the blow. Riding the
    turtle shell, it sits on the shell as the animation has it, arms included, with its head drawn below you
    (instead of reaching up for your controllers). Pulling a sled or flying the hang glider, your view is at the
    character's head as in the first-person scenes (the headset only turns it: walking about your room doesn't
    move it away from the body), and the body stays as the game has it (turning it with your head turned the sled),
    its arms holding on as the animation has them; after landing the view is back at the character's head, facing
    its way. Carrying the glider on foot, the body follows you as usual, the glider in its hands as in flat-screen
    (vanilla VR hung it in front of the hips for your own hands to reach). After a turn in flight, the glider flies
    where it points within a moment (in vanilla it slid sideways for seconds, more so at top speed).
  - Handedness: the bow (crossbow, slingshot) follows only the "right handed bow" option; vanilla also put it in the
    left hand with left-handed weapons. The quick-select backpack always opens in the left hand (the held weapon
    moves to the right hand meanwhile). With the hands mirrored (bow in the left hand, or left-handed weapons), the
    body's arms reach for the controller on their own side instead of crossing over (what they hold still changes
    hands). Elbows always fold down and away from the body, for other VR players too as you see them.
  - Typing in VR (multiplayer server filter, passwords, server name): the field shows what you type on the SteamVR
    keyboard as you type (vanilla kept only the last letter), and the keyboard opens again after Done.
  - Building placement: while you hold the rotate button, twisting the aiming hand like a knob turns the building
    (a quarter turn of the hand turns it half around; a double-headed arc arrow shows around the controller). The
    building keeps facing you as you turn around in your room, and stays as far as you aim (vanilla brought it up to
    your feet when you turned without your body turning along).

SETTINGS
  In BepInEx\config\forestmods.vrtweaks.cfg (created on first start). Changes apply as soon as you save the file,
  while the game runs (except where the file says otherwise):
  - [ImmersiveCamera]: each scene can go back to theatre mode (false; Knockdown: vanilla's view, the arms animated), and
    the smoothing of the first-person view can be tuned.
  - [UnderwaterAirBar]: on/off, distance, height, size and blur of the air bar.
  - [Movement] SprintThreshold: how far to push the stick to sprint with auto-run (0.85 = vanilla).
  - [PlayerBody] Visible: draw your body (true) or only its shadow, as in vanilla (false); BackOffsetLookingAhead,
    BackOffsetLookingDown: how far behind your eyes it sits looking ahead and looking down (metres); TurnAfter,
    TurnAfterLookingDown: how far you turn your head before it turns along (degrees); LookingDownFrom,
    LookingDownOver: from how far down (degrees) the "looking down" values take over, and over how many more
    degrees; FollowAfter: how far your head moves before it follows (metres); Armor: which armour is drawn
    (None, Limbs = arms and legs only, All); Backpack: draw the backpack.
  - [BuildingRotation]: how much the hand twist turns a building (0 = off), whether only while the rotate button
    is held, and whether the building keeps facing you as you turn.
  The other fixes are always on.

CREDITS
  BepInEx 5.4.23.6 (https://github.com/BepInEx/BepInEx), LGPL-2.1, included unmodified.
