# Flying Gorilla v3.10 Recovery — Implementation Plan

## Environment & key paths (for a fresh session)

- **Project (work here):** `/home/user/src/Flying_Gorilla/recovery_v310_project/ExportedProject`
- **Editor:** Unity `6000.6.0f1` at `/home/user/Unity/Hub/Editor/6000.6.0f1/Editor/Unity` (launched via Unity Hub; an instance is normally already running with the project open).
- **Editor bundled packages (for GUIDs/versions):** `/home/user/Unity/Hub/Editor/6000.6.0f1/Editor/Data/Resources/PackageManager/BuiltInPackages/` (contains `com.unity.ugui@2.6.0`, `com.unity.render-pipelines.universal@17.6.0`, etc.)
- **IL2CPP dump (signatures reference, 27 MB):** `/home/user/src/Flying_Gorilla/recovery/il2cppdumper/dump.cs`; DummyDll signatures: `/home/user/src/Flying_Gorilla/recovery/il2cppdumper/DummyDll/`
- **Native libs / metadata (proof it's IL2CPP):** `recovery/lib/arm64-v8a/libil2cpp.so`, `recovery/assets/bin/Data/Managed/Metadata/global-metadata.dat`
- **Main project (DIFFERENT VERSION — logic reference ONLY, do NOT drop-in):** `/home/user/src/Flying_Gorilla/Assets/Scripts` (184 real scripts), `/home/user/src/Flying_Gorilla/Assets/ScriptableObjects` (121 assets)
- **Empty-body verifier tool built earlier:** `/tmp/ilcheck` (uses System.Reflection.Metadata to print IL byte counts; system `dotnet` available at `/usr/bin/dotnet`).

## Git (inside ExportedProject; `git` works there)

- `142e946` init — raw AssetRipper stubs
- `052536c` **v1 — CURRENT HEAD** — stubs + ALL infra fixes (URP, ugui, math/burst removal, UI GUID remap, real UIView). This is the correct baseline.
- `3c08ab8` port — BAD bulk-port of main project; **already discarded** via `git reset --hard 052536c` + `git clean -fd`.
- `PLAN.md` is currently untracked.

## How to drive Unity (MCP — "Unity" tools in this workspace)

The Unity Editor exposes an MCP server (com.unity.ai.assistant). Available tools:
- `Unity.GetConsoleLogs` (filter `logTypes: Error`) — read runtime/compile errors. **Primary feedback loop.**
- `RunCommand` — compile+run a C# snippet in-editor. Class MUST be `internal class CommandScript : IRunCommand`; namespace auto-added. **`System.Reflection` is BLOCKED.** URP/UGUI types usable directly. Use for: `AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport|ForceUpdate)`, inspecting scene objects, checking `Application.isPlaying`.
- `Unity.SceneView.Capture...` / camera capture — screenshots (NOTE: Scene view camera does NOT show ScreenSpaceOverlay UI; only Game view does).
- When RunCommand returns `"Unity not detected (no fresh discovery files found)"` it means the editor is mid-compile/reload — wait and retry, or check `Logs/Editor.log` directly.

## Fast compile-error check (CLI, no editor)

```bash
cd /home/user/src/Flying_Gorilla/recovery_v310_project/ExportedProject
tail -4000 Logs/Editor.log | grep -oP 'error CS\d+' | sort | uniq -c        # histogram
tail -4000 Logs/Editor.log | grep -hoP 'Assets/\S.*\.cs\(\d+,\d+\): error CS\d+: .*' | sort -u   # unique
ls -la --time-style=+%H:%M:%S Library/ScriptAssemblies/Assembly-CSharp.dll    # rebuild time
```
`Logs/Editor.log` is huge (~100 MB+); always `tail` a bounded window and compare the last-error line number against total lines to judge staleness.

## Context

`recovery_v310_project/ExportedProject` is an **AssetRipper export** of the Flying Gorilla v3.10 **IL2CPP** Android APK, opened in **Unity 6000.6.0f1**.

Because the APK is IL2CPP (C# → C++ → native ARM), **no managed method bodies survive**. AssetRipper/Il2CppDumper/Cpp2IL recover only:
- Type definitions, class hierarchies, field layouts, method **signatures**
- Serialized assets (scenes, prefabs, 625 `.asset` files, materials, etc.)

Every C# method body in `Assets/Scripts/Assembly-CSharp/` (556 files) is an **empty stub**. The scenes/prefabs ARE correctly serialized against these stub field layouts — that wiring is intact and must be preserved.

## What is already fixed (infra — committed at `v1` / 052536c)

- **Mathematics/Burst**: removed ripped `Unity.Mathematics.dll` + `Unity.Burst*.dll` (engine/package provide them). 1278 CS0433 gone.
- **URP**: added `com.unity.render-pipelines.universal` (now 17.6.0); removed ripped URP12 DLLs; created + assigned `Assets/Settings/URP17_PipelineAsset.asset` + `URP17_Renderer.asset`. Black screen fixed.
- **UGUI/TMP**: added `com.unity.ugui` (now 2.6.0; built-in, supplies UnityEngine.UI + TextMeshPro); removed ripped `UnityEngine.UI.dll` + `Unity.TextMeshPro.dll`.
- **UI GUID remap** (`remap_ui_guids.py`): remapped 1742 UI/TMP script refs across 46 scenes/prefabs/assets from ripped-DLL GUIDs → ugui package script GUIDs. Missing components in Title scene: 1165 → 5 (5 = non-critical DebugUIPanel types). UI graphics visible: 0 → 805/808.
- **EM_GIFRecorderPass.cs**: removed URP12-only `override` on Configure/Execute.
- **UIView.cs**: implemented real body (hideOnAwake hides views on Awake; DOTween show/hide). This is the base class for all views.
- **EasyMobile VungleClientImpl / StrongToWeakDictionary**: added required base-ctor calls.

## What went wrong (the abandoned `port` commit — reverted)

Bulk-porting the **main project** (`/home/user/src/Flying_Gorilla/Assets/Scripts`, 184 real scripts) over the stubs FAILED because the main project is a **DIFFERENT/NEWER version**:
- v3.10 scene serializes `TitleManager.titleCamera` + `TitleManager.lotteryManager`.
- Main-project `TitleManager` has `titleSceneInfo`, `gold`, `noAdsPopup`, `removeAdsInfo` — different fields → null at runtime → NRE storm.
- Field counts diverge across most files (MainButtonsView 4 vs 7, GamePlayView 4 vs 7, CameraController 3 vs 5, …).
- Main project references 121 ScriptableObject `.asset` GUIDs that the v3.10 scenes reference **zero** of.

Conclusion: **the main project is NOT a source of drop-in code for v3.10.** It can only be a *reference* for logic/intent, ported field-by-field where signatures actually match.

## Guiding principles

1. **Never change a stub's fields** (name/type/order/`[SerializeField]`). Scenes bind to them. Only fill in method **bodies**.
2. Work **runtime-error-driven**: enter Play, read the NRE, fix that script's body, repeat. Don't pre-implement 556 files.
3. Reference material for intended behavior:
   - `recovery/il2cppdumper/dump.cs` (27 MB) — real signatures, RVAs, field offsets, attribute data.
   - Main project scripts — logic *reference only*, adapt to v3.10 fields.
4. Preserve all infra fixes. Re-run a build/compile check after each batch.
5. Commit after each working milestone.

## Scene boot order (EditorBuildSettings)

Loading → Title → GamePlay → GorillaSkinSelect

## Execution phases

### Phase 0 — Baseline (DONE)
- Reset to `v1` (052536c): stubs + infra. Verify compiles with 0 CS errors, UI remap intact.

### Phase 1 — Boot chain (Loading + Title)
Make the game boot to a functional title menu.
- Implement bodies for the Title-scene NRE offenders, in dependency order:
  - `TitleManager` (fields: titleCamera, lotteryManager, IsShowLottery, Instance) — orchestrates title view show/hide.
  - `MainButtonsView`, `GamePlayView`, and other `UIView` subclasses — wire Show/Hide via the already-real `UIView` base.
  - `FirebaseLogin` — guard/no-op when Firebase unavailable in editor (anonymous sign-in must not hard-crash).
  - `ProgressBar`, `GorillaCrown`, `HeaderView`, `Currency`, `Switch`, `TabUI`, etc.
- Success = Title renders with only the correct view(s) visible, buttons interactable, no NREs.

### Phase 2 — Gameplay (GamePlay scene)
- `GamePlayManager`, `PlayerController`, `PlayerInput`, `PlayerCollision`, `CameraController`, obstacle/`StageObject`/spawner scripts, scoring.
- Success = a level is playable start→finish.

### Phase 3 — Meta scenes
- `GorillaSkinSelect` (skin/wing select managers, scroll views), lottery, egg, lootbox, achievements.

### Phase 4 — Services / hardening
- Firebase (Analytics/RemoteConfig/Firestore), PlayFab, Ads (AdController — v3.10 GMA API), IAP: make them editor-safe no-ops or guarded so they never block gameplay.
- Clear residual warnings; final pass.

## Known non-blockers
- `Microsoft.Bcl.HashCode_AIA` netstandard2.1 validation Error — benign, from `com.unity.ai.assistant`. Optional: add `EXCLUDE_BCL_HASHCODE` to ProjectSettings scriptingDefineSymbols (Standalone) to silence.
- 5 missing components (DebugUIPanel debug types) — non-critical.

## Verification loop (per script)
1. Enter Play (or use MCP RunCommand to inspect).
2. `Unity.GetConsoleLogs` (errors) → pick top NRE.
3. Read stub + dump.cs signature + main-project reference.
4. Implement body preserving fields.
5. Recompile (MCP AssetDatabase.Refresh), re-enter Play, confirm that NRE gone.
6. Commit at milestones (title boots, level plays, etc.).

## Phase 1 concrete starting point (observed Title-scene runtime NREs)

When the ported (wrong) version ran, Title threw these — the SAME stubs (now reverted to correct-field versions) still need bodies. Start here, top-down:

- `Assets/Scripts/Assembly-CSharp/TitleManager.cs` — `Start()` shows the initial title UI. v3.10 fields: `public static TitleManager Instance; public TitleCameraScript titleCamera; public static bool IsShowLottery; public LotteryManager lotteryManager;`. Scene binds `titleCamera`→fileID 5759, `lotteryManager`→fileID 6063. Body must set `Instance`, show the correct starting view, wire lottery toggle.
- `Assets/Scripts/Assembly-CSharp/UIView.cs` — **ALREADY IMPLEMENTED** (real DOTween show/hide; `hideOnAwake=true` hides views on Awake). This is the base for all `*View` classes. Subclasses only need their own logic; base handles show/hide.
- `UIView` subclasses needing bodies: `MainButtonsView`, `GamePlayView`, `GameOverView`, `StageClearView`, `SettingView`, `PopupView`, `LotteryView`, `UpgradePopup`, `ExpGroup`, `LeaderboardRewardPopup` (each `Assets/Scripts/Assembly-CSharp/<name>.cs`).
- `Assets/Scripts/Assembly-CSharp/FirebaseLogin.cs` — `Awake()→Login()` calls `FirebaseAuth.DefaultInstance` which NREs in editor. Make editor-safe (guard/try-catch/no-op) so it never blocks boot.
- `Assets/Scripts/Assembly-CSharp/ProgressBar.cs` — `OnEnable()→SetProgressBar()` NRE (line ~26/46). Needs its serialized refs handled/guarded.
- `Assets/Scripts/Assembly-CSharp/GorillaCrown.cs` — `Start()→SetCrown()` uses `RemoveAdsInfo removeAds` (may be an unassigned SO ref); guard null.
- Likely also: `HeaderView`, `Currency`, `Switch`, `TabUI`, `LevelStartButton`, `GameModeSelectSwitch`.

**Note on ScriptableObject "Info" refs:** several stubs have `[SerializeField]` refs to SO configs (`RemoveAdsInfo`, `GameInfo`, etc.). The v3.10 scenes MAY already bind AssetRipper-exported `.asset` instances (recovery has 625 `.asset` files) — check the scene's serialized block for that MonoBehaviour before assuming null. If genuinely unbound in v3.10 data, guard for null rather than inventing wiring.

## Useful one-liners

```bash
# See how a scene serializes a given script's MonoBehaviour (find its guid then grep):
SCRIPT=TitleManager; SC="Assets/Scripts/Assembly-CSharp/$SCRIPT.cs"
G=$(grep -oP 'guid: \K\w+' "$SC.meta"); grep -n -A15 "guid: $G" "Assets/_Flying Gorilla/_Scenes/Title.unity" | head -40
# Look up real signatures/intent in the IL2CPP dump:
grep -n -A40 'class TitleManager ' /home/user/src/Flying_Gorilla/recovery/il2cppdumper/dump.cs | head -60
# Reference logic from the (different-version) main project:
sed -n '1,200p' "/home/user/src/Flying_Gorilla/Assets/Scripts/Title/TitleManager.cs"
```

