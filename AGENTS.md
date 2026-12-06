# Notes for AI agents

BepInEx 5 mods for The Forest, one install with two games: `TheForest.exe` (flat-screen, Unity 5.6) and
`TheForestVR.exe` (VR, Unity 2017.4). Start with [README.md](README.md) for the mods, building and the layout; each
mod's `README.txt` lists everything it changes and its settings. This file adds how to work here, what has been
learned about the game, and where things stand. If `AGENTS.local.md` exists, read it too.

## Rules

- No local paths or personal details in committed files. Scripts read the game folder from `GAME_DIR`.

## Build, check, install

```bash
export GAME_DIR='/path/to/steamapps/common/The Forest'
scripts/check-plugin.sh VrTweaks   # build, then check every game member used against both builds
scripts/install.sh VrTweaks        # build and copy into the game (fails while the game runs: files locked)
```

- The mods compile against the flat-screen assemblies; the VR build's code differs slightly. `check-plugin.sh`
  (`scripts/RefCheck`) catches members missing in either build. Run it after every change.
- Members looked up by name at runtime (Harmony targets given as strings, reflection) go in the mod's
  `name-lookups.txt`, as `Type::Member`; a `?` prefix means it may be absent in a build.
- RefCheck reports multidimensional arrays (`double[,]`) as missing: use jagged arrays.
- Game code for reference: `scripts/decompile.sh` writes `decompiled/Assembly-CSharp` (flat) and
  `decompiled/Assembly-CSharp-VR`. Read the VR one for anything VR.
- Asset inspection: Python with UnityPy in `tools/pyenv` (run with `-I` when reading game files).
- Log: `$GAME_DIR/BepInEx/LogOutput.log`. Each mod logs what it applied and short status lines.

## Releasing

1. Bump the mod's version in `Plugin.cs` (`[BepInPlugin]`) and its `.csproj`.
2. `scripts/package.sh` → `dist/ForestMods-<commit>.zip`; rename to `ForestMods-<version>.zip`.
3. `gh release create v<version>` with the zip and release notes; the tag is lightweight. Releases so far:
   v1.0.0, v1.1.0.

`DevCheats` and any temporary diagnostics stay out of releases: diagnostics go inside `#if DIAGNOSTICS`, which
`install.sh` defines (`-p:Diagnostics=true`) and `package.sh` doesn't.

## The mods

- **ArrowFixes** (flat and VR): arrows keep their type (bone, modern, fire, poison) through crafting, pickup, the
  arrow basket and firing, in multiplayer too; arrow type cycling with painted icons; VR switches by looking at the
  bow hand. Known issues in `KNOWN_ISSUES.md`.
- **MeatBadges** (flat and VR): "L"/"S" badges on meat and small meat icons.
- **VrTweaks** (VR only; every patch is skipped in the flat-screen game). Main pieces:
  - `Patches/ImmersiveCamera.cs`: scripted scenes in first person instead of vanilla's "theatre" screen, per scene
    setting. Also the sled and glider view, the knockdown and hard landings, filling a pot (played as drinking), and
    `AnimatedBody`, which decides when the body's arms follow the animation instead of the controllers.
  - `Patches/HeadPin.cs`: holds the view at the character's head (headset only turns it) while a scene or ride
    lasts; optionally reparents the VR skeleton to the player for scenes.
  - `Patches/BodyView.cs`: shows the body (not the head) in scenes.
  - `PlayerBody.cs`: draws the body in normal play (vanilla VR only draws its shadow), with the outfit's own arms and
    hands instead of the VR hands; armour and backpack settings.
  - `InnerTorso.cs`: a bare, neckless torso built at runtime from the T-shirt mesh, swelled to just inside the worn
    outfits and closed over the neck with a thin-plate-spline lid, so looking down through a collar shows skin, not
    the inside of the body. Rebuilt when the outfit changes.
  - `BodyPlacement.cs`, `Patches/SpinePatch.cs`: the body stands upright under your head, turns after your head
    does, sits back from your eyes; not applied while riding the sled or glider, or climbing.
  - `Patches/HandednessPatch.cs`: bow follows only the bow option, backpack in the left hand, arms reach for their own
    side's controller, elbows down.
  - Smaller fixes: `AutoRunStaminaPatch`, `SprintThresholdPatch`, `RopeSlidePatch`, `ThrowOnReleasePatch`,
    `MenuButtonPatch`, `VrKeyboardPatch`, `BuildingRotationPatch`, `AirHud.cs`.
  - Settings in `BepInEx/config/forestmods.vrtweaks.cfg`, reloaded while the game runs.
- **ForestEntrypointFix**: preloader patcher so one shared BepInEx loads in both builds (they need different
  entry-point assemblies).
- **DevCheats**: test-only, not in the release zip or the default install list. God mode, free building, unlimited
  items, all schematic pages; `[General] Enabled` and each cheat toggle live in `forestmods.devcheats.cfg`.

## Modding techniques and pitfalls

### Two builds, one codebase
- Plugins target **.NET 3.5** (`net35`, the games' old Mono) with `LangVersion latest`; HarmonyX and BepInEx come
  from `tools/downloads/BepInEx_win_x64_5.4.23.6`.
- Compile against the flat-screen `Assembly-CSharp`; anything only in the VR build (SteamVR, Valve's
  InteractionSystem `Hand`, `VRThrowable`, VR input overloads) is reached **by reflection** and patched by hand with
  `harmony.Patch(...)` inside `ApplyVrOnly`, and listed in `name-lookups.txt`.
- Some APIs differ in signature between builds: `TheForest.Utils.Input` takes action names as strings in flat-screen
  and `Input.Actions.*` objects in VR (`ArrowFixes/InputCompat.cs` resolves the right overload once); prompt widgets'
  action enums differ too (set "Rotate" by name).
- `ForestVR.Enabled` tells which build runs. VrTweaks registers every patch but each one returns early outside VR.

### Harmony
- Each fix is applied on its own (`Plugin.Apply` / `ApplyVrOnly`) inside try/catch, logging `<Fix>: applied` or why
  not, so one broken patch leaves the others working. Per-frame work in `Plugin.Update` is wrapped the same way and
  switches itself off after an exception instead of spamming the log.
- HarmonyX silently skips a class without a class-level `[HarmonyPatch]`: `Apply` treats "patched nothing" as an
  error.
- Transpilers are used for hard-coded constants and expressions (`SprintThresholdPatch`: the 0.85 threshold;
  `BuildingRotationPatch`: the aimed point in `KeepAboveTerrain.Update`). Move labels with the replaced instruction.
- To change one flag for one method only, set it in a prefix and restore it in a postfix (`RopeSlidePatch`).
- `__runOriginal` in a postfix tells whether a prefix skipped the original (used in the throw diagnostics).

### Config
- Settings reload while the game runs: the plugin checks the cfg file's timestamp every second, calls
  `Config.Reload()`, re-applies the values and logs `Settings changed: ...`. The plugin logs every setting at start,
  so a test log says what it ran with.

### Unity quirks
- Unity's `==` treats destroyed objects as null. To notice "a different object" (after a multiplayer rehost the
  player and its rig are replaced), compare with `ReferenceEquals`, and also reset when the old one is destroyed.
- Hiding something the game also switches on and off (e.g. `ActiveBonusListener` objects): scale it to zero instead
  of `SetActive`/`Renderer.enabled`, so the two don't fight.
- Tinting without new materials: `MaterialPropertyBlock` on the renderers.
- Most of the game's textures and meshes aren't readable at runtime. Textures: draw them into a temporary
  `RenderTexture` and `ReadPixels` back (`ArrowFixes/GameBadges.cs`). Meshes: find one that is readable (the
  T-shirt, `char_TShirt_default`, is; most outfits aren't) or generate geometry (the arrow cloth wraps).
- Painting icons takes long enough to freeze a frame: do the pixel work on a background thread at startup and only
  create the `Texture2D` on the main thread when first shown.
- Pixel and mesh code that uses no Unity types can be shared with offline tools: `PngMask.cs`, `ArrowIconPainter.cs`
  and `ClothWrapBuilder.cs` are also compiled into `scripts/ClothPreview`, which writes the same images as the game.
- Use jagged arrays, not `T[,]` (RefCheck flags them; the old Mono profile is the reason).
- Layers: the head's meshes are on the "Camera" layer, which the VR eye camera doesn't draw. The NGUI HUD is layer
  "HUD" (8), drawn by cameras looking at the HUD's own area far from the player.

### Multiplayer (Bolt)
- New data rides on vanilla events' unused fields, so modded and vanilla players still work together: the arrow
  basket sends arrow types in `ItemHolderAddItem`/`TakeItem`'s spare `ContentType`/`ContentInfo`/`ContentValue`, the
  host is the authority, and a client only switches to the modded behaviour once a modded host has answered.
- New enum values in synced fields fall back sensibly on vanilla peers (stuck-arrow type 3 = modern shows as a
  normal arrow there).
- Arrow bases are stored in `ItemProperties.ActiveBonusValue`, unused for arrows in vanilla but already saved and
  synced, so no new save or network format was needed.

### Offline asset work (Python)
- `tools/pyenv` has UnityPy (and numpy/Pillow). Run it with `-I` when reading game files. It reads meshes, textures,
  MonoBehaviours and prefabs straight from `$GAME_DIR/TheForest*_Data/*.assets`.
- `scripts/scan_components.py`, `dump_arrow_prefabs.py`, `inspect_arrow_pickups.py` find which prefab carries which
  component and values (that's how the bone arrow pickup bug was found).
- Geometry was prototyped offline before going in game: the inner torso was built in Python from the extracted body
  and outfit meshes, rendered to contact sheets from several angles, checked for clipping against every outfit, and
  exported as OBJ for a look in Blender, then ported to C#. Much faster than restarting VR per try.
- `scripts/chalk-icons.html` renders the chalk-style PNG icons (twist arrow, meat badges) that ship embedded.

### Shell and files (Windows)
- Git Bash collapses backslashes when passing arguments to native programs: in perl/sed write `\x5c`.
- PowerShell's `Set-Content`/`Out-File` write a BOM or the ANSI code page: write files with the editor tools or
  Python (`encoding="utf-8"`), keep LF line endings.
- Installing fails while the game runs (DLLs locked).

### Debugging
- Testing happens in the game, by hand; the log is what comes back. One line per state change, not per frame
  (`ArrowFixes/Dbg.cs` logs only when a key's message changes), and name the values that decide the outcome.
- For a bug that can't be reproduced here, add a clearly marked TEMPORARY diagnostics patch (as
  `DropThrowDiagnostics.cs`, inside `#if DIAGNOSTICS`), and remove it once solved. Remove the log lines added to
  chase a problem once it's solved too; keep "applied", settings, warnings and errors.

## What has been learned about the game

### Units and the VR body
- World units aren't metres. For the character's body, metres per mesh unit = 1.5 / the neck bone's height.
- VR keeps the body as shadow-only meshes (`VRPlayerAdapter.PlayerMeshesToDisable`) and draws floating VR hands.
  The skeleton hangs off the headset rig: `VRPlayerAdapter.JointsOffsetTransform` under
  `VRPlayerControl.VROffsetTransform`. It followed the head only past 40 cm (`MovePlayerThreshold`) and turned only
  past 105° (`RoomScaleCameraAlign`).
- The game's head point `VRCameraOrigin` sits ~23 cm ahead of the spine, so vanilla's spine bend
  (`VRPlayerControl.updateSpineRotation`) leaned the body ~13° forward; it also followed the eyes, which move forward
  when you look down. SpinePatch bends towards the neck instead.
- `invertRotateConstrain.FixedUpdate` resets the skeleton's local rotation every physics step, between frames. Things
  checked then (the survival book's tabs under the controller's `LaserPointerTr` ray, via `CameraMouseEvents`) saw
  the body turned away from where it was drawn. BodyPlacement restores its pose in a postfix there.
- Room-scale steps animate from `playerAnimatorControl.modLocalVel` (movement since the last physics step).
- The neck belongs to the head mesh, so with the head hidden the collar is open: hence InnerTorso.
- Handedness: every weapon is held in the game's "RightHand" object; left-handed play mirrors the hands
  (`VRPlayerControl.ApplyMirroredHands`), scaling forearms and the hands mesh by -1 on x and feeding finger curls
  (`VrFingerCurl`) from the other controller. The bow always attaches to "RightHand".

### Scenes (theatre mode)
- Every scripted action sets `VRPlayerControl.useGhostMode`; `VRTheatreController` shows the theatre whenever that
  flag is set, without knowing why. ImmersiveCamera notes which action started it and skips the theatre per case.
- When the theatre is skipped, whatever `SwitchToGameMode` would reset must be reset by hand (rig offset, stepped
  mode `UseSteppedGhostMode`, stand positions), or the rig and body drift apart afterwards.
- Positional tracking is a global setting: if the player disappears mid-scene (drowning → game over → menu), turn it
  back on or the menu view stays frozen.
- In single player drowning never marks the player dead, so the death runs again every tick; run it once.
- The hanging scene teleports and poses the player seconds before it turns ghost mode on; flat-screen's camera
  follows the head joint while `camFollowHead.followAnim` is set, VR's code skips that.
- Knockdown (`knockedDown`) and filling a pot have no theatre in vanilla VR; the mod turns them into first-person
  cases. Drinking's end is `FpCharacter.drinking` dropping.
- The VR pause menu is a camera rendering into a texture on a world screen `VR_PauseMenu`, appearing a frame or two
  after it opens. It is seen through the eye camera, so its underwater effects (`UnderWaterPostEffect`,
  `WaterBlurEffect`) blurred it until switched off while it is open.
- Releasing a pinned view must put the rig back in the same frame. Waiting a frame let
  `VRPlayerControl.RoomScaleCameraAlign` (LateUpdate) see the restored rig over 105° from the character and turn the
  player, which turned a player-relative continuation with it (cave passages leave the character facing back the
  way it came: the view came back turned ~180°). Continue in world terms, relative to the player only if teleported.
- Hard landings play the base-layer state `landHeavy` (`playerAnimatorControl.landHeavyHash`), no ghost mode.
- In the caves the inventory mat opens in a room of its own (`VRInventoryTreeDisabler`, "fake cave"): the eye camera's
  culling mask then leaves out the arms' layer; the VR hands are moved to layer 23.

### Riding and holding
- `VRPlayerControl.canUpdateMovement` is false while pushing a sled or flying the glider. The sled hangs from
  `char_Spine2/sledHingeJoint`: turning the body with the head turns the sled, so the body is left alone then.
- The glider: flat-screen holds it in the right hand (`rightHandHeld`, local rotation Euler(180, 0, 0)) and its
  animations grip the bar there; VR moves it to `char_Hips/VRGliderPos` for your own hands (`pickupGlider`, and
  `Update` sets its tilt every frame). With the body's arms animated, GliderGrip puts it back in the hand.
- Glider flight (`playerAnimatorControl.HandleGliderControl`): steering turns the player at once, but the velocity only
  slowly follows, hardly at all at the 40 speed cap: it slid 10-35° sideways after turns. GliderGrip turns the
  horizontal velocity to the heading (0.4 s).
- Climbing with the climbing axe (`cliffClimb`) is no scene: the game sets `onRope` and root motion, no ghost mode.
- Developer mode (`developermodeon` on the title screen; F1 opens the console) makes the glider attach backwards in
  saves. It's vanilla, not the mods; use DevCheats for testing instead.

### Input, throwing, dropping
- VR has no Esc: the pause menu is "Options" on the inventory mat, unreachable where the mat can't open.
- VR auto-run: the stick past 0.85 is the sprint button; exhausted, running restarted the stamina-recovery delay
  every frame. On a rope, VR feeds the climb animation the measured velocity (0) instead of the stick.
- `VRThrowable` tries a throw both on trigger press and release, with the hand's speed then (minimum
  `MinThrowVelocity` 500). Dropping: `Input.GetDropInput` (0.2 s hold) → `PlayerInventory.Update`, blocked by
  `BlockDrop`, `_blockPutAway`, `_VRBlockPutAway`, being upside down, or an empty hand.
- SteamVR keyboard: current SteamVR answers `GetKeyboardText` with the last character only, and sends
  `KeyboardDone`, not the deprecated `KeyboardClosed` the game waits for.
- Building placement finds the building where the aim crosses a vertical line in front of the body
  (`KeepAboveTerrain.Update`), which doesn't turn with you in your room.

### Items and crafting
- An item's upgrade is the single `ItemProperties.ActiveBonus`; coatings (cloth/fire, poison) overwrote the bone or
  modern base in vanilla. Inventory and mat visuals switch by `ActiveBonusListener(Multi/Mat)`.
- The `ArrowBone` fired-arrow prefab's PickUp has ActiveBonus -1: the root cause of bone arrows turning plain.
- The crafting mat counts arrows and keeps each one's properties on its display object; vanilla moved and removed
  them by ActiveBonus only.
- `ArrowModern`'s tip is ~0.8 units further ahead of its pivot than the wooden arrow's, so effects placed for wooden
  arrows trail behind it.
- Meat (123) and small meat (207) share one HUD picture. Small meat comes from birds and squirrels.
- Outfits (clothes from suitcases) aren't items: no recipe uses them. On the inventory mat, Equip wears one and
  Combine (the craft button in VR) drops it on the ground (`PlayerClothing.DropOutfit`).
- Item ids used: schematic pages 308 (church), 309 (glider), 310 (rollercoaster), 311 (tower). Cheats live in
  `Cheats` (`GodMode`, `Creative` = build hack, `NoSurvival`, `InfiniteEnergy`); the item hack is
  `InventoryItemFilter_Unlimited`.

### BepInEx with two builds
- Both builds share `BepInEx.cfg`, whose `[Preloader.Entrypoint] Assembly` is defaulted for whichever build started
  first (`UnityEngine.dll` in 5.6, `UnityEngine.CoreModule.dll` in 2017.4); the other then silently loads no plugins.
  ForestEntrypointFix sets it per run from a preloader patcher.

## Things tried and dropped

- Smooth physical crouch (the body crouching gradually as you lower your head): removed in `742ff25`.
- A floating arrow-type icon next to the VR bow: reverted; look-at-the-bow-hand switching instead.
- A flat plate or a dome over the neck: replaced by the thin-plate-spline lid of InnerTorso. Leaving the T-shirt's hem out of it fixed creasing, swelling to the worn outfits filled loose ones.

## Where things stand (December 2026)

- Latest release: **v1.1.0** (`3a42070`). On `main` since then, unreleased: DevCheats, and VrTweaks: sled and
  glider view and arms, the glider in the hands and its flight path, filling a pot and hard landings in first person,
  the body after a rehost, the rebreather, scene ends, the pause menu button, climbing, the arms with the mat open.
  VrTweaks still says 1.1.0; the next release would be 1.2.0.
- Not yet tested in the game: the rehost fix, DevCheats.
- Open: in multiplayer, tennis balls sometimes can't be dropped or thrown. `Patches/DropThrowDiagnostics.cs`
  (temporary, `DropThrow:` log lines, installed builds only) is in to find out why. Remove it once solved.
- Dropped: smooth physical crouch (tried, removed in `742ff25`).
