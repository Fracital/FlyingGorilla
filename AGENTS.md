# AGENTS.md — Flying Gorilla v3.10 recovery

Working guide for agents and humans editing this repository. Read this before
touching anything; `PLAN.md` holds the longer-form recovery narrative.

---

## 1. What this project is

`recovery_v310_project/ExportedProject` is an **AssetRipper export of the Flying
Gorilla v3.10.0 IL2CPP Android APK** (`com.Pinbit.FlyingGorilla`), opened in
**Unity 6000.6.0f1** and repaired into a working, buildable game.

Because the APK was IL2CPP (C# -> C++ -> native ARM), **no managed method bodies
survived the rip**. What survived, and what the project is built on:

- Type definitions, class hierarchies, field layouts, method signatures.
- Fully serialized assets: scenes, prefabs, materials, `.asset` ScriptableObjects.

So the scenes and prefabs are *correct* and are bound to the stub field layouts.
Recovery work means **filling in method bodies without disturbing fields**.

The original online backend (PlayFab + Firebase) is gone. It has been replaced by
`server/` — a standalone Go service that owns accounts, statistics, leaderboards
and inventory.

### Current state

- `v3.10.0-anticheat` is the live branch — it is the game. `main`/`v4` hold an
  older lineage; `v3.10.0-modded` is an earlier, pre-anticheat recovery line.
- The game is live at `https://pages.eli.gift/fg/`. There is one deployment and
  one database (`fg_api_beta`). See §8 for the exact topology and operating
  boundary.
- The `/fg/beta/` URL is a retired leftover: it proxies to an older binary and
  serves no client of its own. Do not treat it as a separate environment and do
  not call the live game "beta".
- Working tree normally carries only `Assets/AudioMixerController/AudioMixer.mixer`
  churn (see §7) plus untracked local scratch.

---

## 2. Repository map

```
ExportedProject/
├── AGENTS.md                   This file
├── README.md                   Repository front page
├── CLAUDE.md                   Agent behaviour rules for this repo
├── PLAN.md                     Recovery strategy, phases, environment paths
├── GorillaError.txt            Captured Android logcat from the original APK (gitignored)
├── remap_ui_guids.py           One-shot UI/TMP script-GUID remapper (see §6)
├── remote_config_data          Dumped Firebase Remote Config defaults (binary + JSON)
├── docs/title.png              Repository banner
├── Assets/                     Unity project (see below)
├── Packages/manifest.json      URP 17.6.0, ugui 2.6.0, Addressables 2.11.2, Localization, IAP
├── ProjectSettings/            Editor 6000.6.0f1; build settings, player settings
├── server/                     Go backend + build/deploy/publish tooling
├── build/outputs/              Local build logs (gitignored)
├── Data/, Library/, Logs/, UserSettings/, .utmp/   Generated; never commit
└── .claude/settings.local.json Local tool permission allowlist
```

### Assets/

AssetRipper groups assets by *type*, not by feature — that is why the tree looks
unusual. Do not "tidy" it; GUID references depend on the current paths.

| Path | Contents |
| --- | --- |
| `Assets/_Flying Gorilla/_Scenes` | The four real scenes: `Loading`, `Title`, `GamePlay`, `GorillaSkinSelect` |
| `Assets/_Flying Gorilla/Localization`, `Audios` | Localization tables, audio assets |
| `Assets/Scripts/Assembly-CSharp` | 563 `.cs` files — the entire game code surface |
| `Assets/Editor` | `WebGLBuild.cs`, `RankedRecoveryChecks.cs`, `AssetRipperPatches/AudioMixerPostprocessor.cs` |
| `Assets/MonoBehaviour` | Ripped ScriptableObject instances, e.g. `CardCatalog.asset` |
| `Assets/WebGLTemplates/FlyingGorillaPWA` | `index.html`, `manifest.webmanifest`, `ServiceWorker.js`, icons |
| `Assets/Settings` | `URP17_PipelineAsset.asset`, `URP17_Renderer.asset` (hand-created during repair) |
| `Assets/AddressableAssetsData` | Addressables groups; `link.xml` and `addressables_content_state.bin` are generated and gitignored |
| `Assets/_Recovery` | Salvaged scene fragments (`0.unity`, `0 (1..3).unity`) — reference material only |
| `Assets/Material`, `Mesh`, `Texture2D`, `Sprite`, `AudioClip`, … | Type-bucketed ripped assets |

**Scene boot order** (EditorBuildSettings): `Loading` -> `Title` -> `GamePlay` ->
`GorillaSkinSelect`.

### server/

```
server/
├── cmd/fg-api/main.go          Entry point; reads FG_* env, fail-closed loot loading
├── internal/api/
│   ├── http.go                 Routing, middleware, error envelopes
│   ├── model.go, types.go      Player/entry/inventory models
│   ├── store.go                bbolt persistence, reindex-on-open
│   ├── runs.go                 Statistic submission + chest progress
│   ├── container.go            Chest opening / loot draw
│   ├── limit.go                Per-IP rate limiting
│   └── *_test.go               api, stats, container, loot, recovery, model tests
├── config/
│   ├── loot-replacement-v1.json  INSTALLED: chest_0 -> Gold x2 70% / Diamond x2 30%
│   ├── loot-tiers-v1.json        NOT installed: invented chest_0/1/2 tiers
│   └── README.md                 Odds, revisions, opt-in install procedure
├── deploy/
│   ├── build-webgl.sh          Headless Unity WebGL build
│   ├── prepare_build.cjs       Content-hashed bundle URLs + SW retirement
│   ├── test_cache.cjs          Cache-busting tests
│   ├── publish-latest.sh / publish_latest.py / test_publish.py   Latest-build-only publisher
│   ├── deploy.sh               Go binary deploy (DO NOT RUN — see §8)
│   ├── install_giftshop.py     Host bootstrap
│   ├── fg-api.service, environment.example, nginx.example.conf
└── Makefile                    test / race / vet / syntax / build / check
```

---

## 3. Architecture and game model

### Client -> server contract

`Assets/Scripts/Assembly-CSharp/RankedApi.cs` is the single client integration
point: a `DontDestroyOnLoad` singleton with a serial coroutine job queue and
locally persisted `SavedState` (registration key, hashed token, one pending level,
one pending endless score + its idempotency key, pending slot level, pending
consume/open, pending inventory refresh). It replays pending work on reconnect and
clears it on acknowledgment or on definitive rejection (400/403/404/409/410).

Editor endpoint: `FlyingGorilla.RankedApiUrl`, default
`http://127.0.0.1:8787/v1`. In production nginx proxies `^~ /fg/api/` to
`http://127.0.0.1:8787/`.

In WebGL, the ranked socket path is derived from the page path. A client loaded
from `/fg/` connects to `/fg/socket` and uses the `/fg/` `PlayerPrefs` storage
key. (The retired `/fg/beta/` path derived a `/fg/beta/socket` path and a
different storage key; that path no longer serves a client.)

### Leaderboards — faithful to v3.10

The original had **no server-authoritative runs, tokens or timers**. The client
plays, then submits a statistic; the server keeps the best value per player.

- `POST /v1/stats/level` — cleared level (1..1,000,000), advances only on a new best.
- `POST /v1/stats/endless` — score with an idempotency key; reuse with a different
  score returns `409 idempotency_conflict`.
- `POST /v1/stats/slot` — slot machine level.
- Level ranking: cleared level descending, then player ID for deterministic ties.
  No clear-time component, no ordered-progression enforcement, no import path.

Boards: `LevelMode`, `EndlessModeScore`, `EndlessModeScore{PlayerRank}`
(class-separated, class authority stays server side), `SlotMachineLevel`.

**"Toucan" is only the local level-editor unlock in `SettingView`.** It has no
server meaning and grants no import or progression exception. Do not reintroduce
any server-side Toucan behaviour.

### Chests and loot — new design, not original balance

- One `chest_0` use per **five newly accepted** statistic submissions. Submissions
  that do not change the stored best, or that replay a known idempotency key,
  count nothing. Nothing is granted retroactively.
- `player.chest_progress` (absent = 0) is the persisted remainder in 0..4.
  `earned_chest` on a reply describes the one-use grant; `GET /v1/inventory` is
  authoritative.
- Progress, inventory and receipts commit in one transaction; retries and
  concurrency cannot double-grant. Full stacks reject with `inventory_limit`.
- Opening requires `FG_LOOT_CONFIG`. Installed table: Gold x2 (70%) / Diamond x2
  (30%), no key, revision `replacement-2026-09-08-v1`. Without the config, chests
  remain owned but unopenable — fail-closed, no fallback table.
- Consuming a Gold/Diamond card **doubles the current local balance**; it is not a
  fixed payout.

Full route table, error codes and configuration variables: `server/README.md`.

---

## 4. Non-negotiable rules

1. **Never change a stub's fields** — name, type, order, or `[SerializeField]`.
   Scenes and prefabs bind to them by index. Only fill in method **bodies**.
2. **Never bulk-port from the main project.**
   `/home/user/src/Flying_Gorilla/Assets/Scripts` is a *different, newer* version.
   Field counts diverge (`MainButtonsView` 4 vs 7, `CameraController` 3 vs 5, …)
   and it references 121 ScriptableObjects that v3.10 scenes reference zero of.
   A previous bulk port was reverted. Use it as *logic reference only*, ported
   field-by-field where signatures actually match.
3. **Do not reorganize `Assets/`.** The type-bucketed layout is load-bearing for GUIDs.
4. **Preserve the infra repairs** listed in §5. Re-breaking them costs hours.
5. **Never commit generated trees:** `Library/`, `Logs/`, `Data/`, `build/`,
   `UserSettings/`, `.utmp/`, Addressables `link.xml` /
   `addressables_content_state.bin`, `*.log`, `GorillaError.txt`.
6. **Never edit the same file with parallel replace calls.** They race against a
   shared base and silently drop edits. Same-file edits are sequential.
7. **Do not deploy, restart, SSH or touch remote hosts** without an explicit
   request for that exact action. See §8.

---

## 5. Infra repairs already in place

These fixes make the export compile and render. Understand them before changing
packages, DLLs or render settings.

| Area | Repair |
| --- | --- |
| Mathematics / Burst | Removed ripped `Unity.Mathematics.dll`, `Unity.Burst*.dll`; engine/packages supply them (~1278 CS0433 resolved) |
| URP | Added `com.unity.render-pipelines.universal` (now 17.6.0), removed ripped URP12 DLLs, created and assigned `Assets/Settings/URP17_*` (fixed black screen) |
| UGUI / TMP | Added `com.unity.ugui` (now 2.6.0), removed ripped `UnityEngine.UI.dll` and `Unity.TextMeshPro.dll` |
| UI GUIDs | `remap_ui_guids.py` remapped 1742 script refs across 46 scenes/prefabs/assets; missing components in Title 1165 -> 5 |
| `EM_GIFRecorderPass.cs` | Dropped URP12-only `override` on `Configure`/`Execute` |
| `UIView.cs` | Real implementation (DOTween show/hide, `hideOnAwake`); base class for every `*View` |
| EasyMobile | Added required base-constructor calls in `VungleClientImpl`, `StrongToWeakDictionary` |
| Render loop | Gatcha overlay camera no longer breaks URP; skin materials reimported to valid URP keyword state |

**Known non-blockers:** `Microsoft.Bcl.HashCode_AIA` netstandard2.1 validation
error (from `com.unity.ai.assistant`), and 5 missing `DebugUIPanel` components in
the Title scene.

---

## 6. Procedures

### Recover a script body (the core loop)

1. Enter Play, or drive the editor via the Unity MCP tools.
2. Read errors: `Unity.GetConsoleLogs` with `logTypes: Error`. Take the top NRE.
3. Read the stub, then the real signature in the IL2CPP dump
   (`/home/user/src/Flying_Gorilla/recovery/il2cppdumper/dump.cs`), then the
   main-project script as intent reference.
4. Implement the body. Fields untouched (§4.1).
5. Recompile (`AssetDatabase.Refresh(ForceSynchronousImport|ForceUpdate)` via
   `RunCommand`), re-enter Play, confirm that NRE is gone.
6. Commit at milestones.

Inspect how a scene serializes a script:

```bash
SCRIPT=TitleManager; SC="Assets/Scripts/Assembly-CSharp/$SCRIPT.cs"
G=$(grep -oP 'guid: \K\w+' "$SC.meta")
grep -n -A15 "guid: $G" "Assets/_Flying Gorilla/_Scenes/Title.unity" | head -40
```

### Check compile errors without the editor

```bash
tail -4000 Logs/Editor.log | grep -oP 'error CS\d+' | sort | uniq -c
tail -4000 Logs/Editor.log | grep -hoP 'Assets/\S.*\.cs\(\d+,\d+\): error CS\d+: .*' | sort -u
ls -la --time-style=+%H:%M:%S Library/ScriptAssemblies/Assembly-CSharp.dll
```

`Logs/Editor.log` is 100 MB+. Always use a bounded `tail`, and compare the last
error's line number against the total to judge staleness.

### Drive the Unity editor (MCP)

- `Unity.GetConsoleLogs` — primary feedback loop.
- `RunCommand` — compiles and runs a C# snippet in-editor. The class **must** be
  `internal class CommandScript : IRunCommand`; the namespace is added for you.
  **`System.Reflection` is blocked.** URP/UGUI types are directly usable.
- Scene-view capture does **not** show `ScreenSpaceOverlay` UI; only the Game view does.
- `"Unity not detected (no fresh discovery files found)"` means the editor is
  mid-compile/reload. Wait and retry, or read `Logs/Editor.log`.

### Backend: test, CI, and build

Local gate and CI use `holywisp ci` (configured in `.holywisp-ci.json`, live at `https://ci.eli.gift/` on devbox `holywisp-ci.service`, bwrap-sandboxed with GitHub Commit Status reporting). Pushing to `origin` triggers `https://ci.eli.gift/webhook/github` automatically.

```bash
# Fast local gate (or call hw_verify MCP tool)
cmake -S server -B server/build-c -DCMAKE_BUILD_TYPE=Release -DFG_WERROR=ON
cmake --build server/build-c -j
ctest --test-dir server/build-c --output-on-failure

# Track holywisp CI runs from CLI (or hw_ci MCP tool)
holywisp ci latest fg
holywisp ci watch <runId>
holywisp ci logs <runId>

# Deploy when green (requires explicit authorization)
# hw_ship / hw_deploy for target fg

# Legacy Go backend checks (kept during retirement)
cd server
make check        # test + race + vet + syntax + build
make test         # go test ./... -count=1  AND  python3 -m unittest discover -s deploy -p 'test_*.py'
go vet ./...
CGO_ENABLED=0 go build -trimpath -o bin/fg-api ./cmd/fg-api
node deploy/test_cache.cjs      # cache-busting / service-worker retirement tests
```

Always re-run a build after a multi-edit sequence rather than trusting edit
confirmations.

### Client offline checks

`Tools > Flying Gorilla > Check Ranked Recovery` (`Assets/Editor/RankedRecoveryChecks.cs`)
drives the `RankedApi` coroutines against synthetic responses with no network:
registration/recovery, pending level and endless submissions, idempotency-key
stability, definitive rejections, boards, config, inventory, consumption, chest
acquisition.

The Unity Editor blocks plain HTTP by default, so live editor testing against
`http://127.0.0.1:8787/v1` needs an approved policy change or an HTTPS endpoint.

### Build the WebGL client

```bash
bash server/deploy/build-webgl.sh
```

- Close the Unity editor first — batchmode cannot take `Temp/UnityLockfile`.
- Defaults: `UNITY_VERSION=6000.6.0f1`, `OUTPUT_DIR=~/Downloads/gorillagame/meal/meal`,
  log `/tmp/fg-webgl-build.log`. The script wipes `OUTPUT_DIR` first so deleted
  assets cannot survive into a publish.
- **The output folder must be named `meal`.** WebGL names its artifacts after the
  build folder, and the published asset names depend on it. `WebGLBuild.cs`
  enforces this and fails otherwise.
- Template `FlyingGorillaPWA`; Brotli compression, decompression fallback off;
  `ProductName = "Flying Gorilla"` drives the page title and PWA manifest name.
- Menu equivalent: `Flying Gorilla > Build WebGL`.

### Publish the client

```bash
bash server/deploy/publish-latest.sh --source /path/to/build --host giftshop \
  --deploy --confirm-latest-only
```

Only the newest build is published; nothing is archived. `prepare_build.cjs`
rewrites bundle URLs to content-hashed names and drives the service-worker
retirement path — this is what fixed stale-cache boot failures, so keep
`test_cache.cjs` green. nginx serves HTML, the service worker and API responses as
`no-store`.

### Re-run the UI GUID remap

`remap_ui_guids.py` is a **one-shot historical repair**, already applied and
committed. Only re-run it after re-ripping assets, and diff the result before
committing.

---

## 7. Gotchas

- **`Assets/AudioMixerController/AudioMixer.mixer` churns on open.** Unity rewrites
  it; `Assets/Editor/AssetRipperPatches/AudioMixerPostprocessor.cs` normalizes the
  ripped asset. Expect it dirty in `git status` and do not commit noise diffs.
- **`Logs/Editor.log` is enormous.** Never `cat` it.
- **Grep hits inside logs are not evidence.** Log files embed request payloads and
  echo source code and past commands back as fake "events". Confirm a hit is a real
  record before diagnosing from it.
- **Scores are client-reported.** The service validates ranges, ownership and
  idempotency; it cannot prove gameplay. Elapsed time includes transit and retry
  delay and is not proof of play.
- **Account recovery depends on the locally stored registration key.** Losing local
  storage without it loses the account.
- **Still unreconstructed:** original catalog/grants, seasonal rewards, promotions,
  surveys, trusted purchase verification. These report their limitation rather than
  faking success — keep it that way.
- **No admin role, audit UI, backup rotation, retention/compaction or account quota.**
- `remote_config_data` is a raw Firebase Remote Config dump (binary framing with
  embedded JSON) holding the tuning values: `AdFrequency`, `EndlessMode*`,
  `LevelModeSpeed*`, `SlotPayoutMultiplierBase`, `SlotSymbolSettings`.

---

## 8. Deployment boundary

`server/deploy/deploy.sh` builds a Linux binary, streams artifacts over a single
SSH connection to `fg:/opt/fg-api` (CT 206 on divide, 172.16.5.206, reached through
`root@91.199.82.174`; giftshop was retired on 2026-11-17), cuts over atomically and restarts
`fg-api.service`.

### Live topology — one game

There is a single live game. The "beta" was promoted to main on 2026-09-29 and
now serves `/fg/`; the old pre-anticheat stack and its `fg_api` database are
gone. The one database that exists and matters is `fg_api_beta`, and both
systemd units point at it.

| Resource | Live game (`/fg/`) |
| --- | --- |
| Branch | `v3.10.0-anticheat` |
| Client URL | `https://pages.eli.gift/fg/` |
| HTTP API prefix | `/fg/api/` |
| WebSocket | `/fg/socket` |
| nginx upstream | `127.0.0.1:8787` |
| systemd unit | `fg-api.service` |
| Binary | `/opt/fg-api/fg-api` |
| Environment | `/etc/fg-api/environment` |
| bbolt/runtime dir | `/var/lib/fg-api/` |
| Host | `fg` (CT 206, 172.16.5.206); the edge proxies `/fg/api/` and `/fg/socket` to `:8787` |
| PostgreSQL database | `fg_api_beta` on terp.db (role `fg_api`, TLS verify-full) |
| Redis logical database | `1` (local Redis on `fg`) |
| Static root | the edge (CT 201), `/srv/static/pages.eli.gift/fg/`, rsync as `static` (infra `roles/edge_static`) |

The PostgreSQL database owns accounts, progression, economy, inventory, skins,
slot state, and validated runs; Redis logical database `1` owns sessions and
live run state; the bbolt file holds the remaining legacy API state. There is no
second environment to isolate from.

**The retired `/fg/beta/` leftover.** A second unit, `fg-api-beta.service`
(`127.0.0.1:8788`, binary `/opt/fg-api-beta/fg-api`), still runs and nginx still
proxies `/fg/beta/api/` and `/fg/beta/socket` to it. It points at the **same**
`fg_api_beta` database and Redis database `1`, but it is an older binary
(predating the server-side banana/chest pricing) and its static root
`/var/www/pages.eli.gift/fg/beta/` is empty — it serves no client. It is not a
separate environment and must not be deployed to, promoted, or treated as live.
Decommissioning it is a separate, explicitly authorized task.

**Do not run it, and do not SSH, restart services, inspect the remote host or send
production requests unless the user explicitly asks for that exact action.** If a
deployment fails, stop and report; do not retry or investigate the host.

Loot config installation is likewise opt-in and separately authorized: place
`server/config/loot-replacement-v1.json` at `/etc/fg-api/loot-replacement-v1.json`
(`root:fg-api`, `0640`, outside the webroot) and set `FG_LOOT_CONFIG` in
`/etc/fg-api/environment`. Loading a new revision requires an authorized restart.

---

## 9. Git conventions

- Work on `v3.10.0-modded`. `main`/`v4` are an older lineage; do not merge across.
- Commit at working milestones (title boots, level plays, backend suite green).
- Subject line: imperative, describing the fixed behaviour — e.g. *"Stop the gatcha
  overlay camera from breaking the URP render loop"*, *"Let Banana Rush clear
  instead of running forever"*.
- Use body paragraphs for the model/behaviour rationale on substantial changes.
- Do not commit documentation of your own changes unless it was requested.
- Comments explain only what the code cannot show, in one short line.

---

## 10. Environment reference

| Item | Path |
| --- | --- |
| Project | `/home/user/src/Flying_Gorilla/recovery_v310_project/ExportedProject` |
| Unity editor | `/home/user/Unity/Hub/Editor/6000.6.0f1/Editor/Unity` |
| Built-in packages (GUIDs/versions) | `/home/user/Unity/Hub/Editor/6000.6.0f1/Editor/Data/Resources/PackageManager/BuiltInPackages/` |
| IL2CPP dump (27 MB) | `/home/user/src/Flying_Gorilla/recovery/il2cppdumper/dump.cs` |
| DummyDll signatures | `/home/user/src/Flying_Gorilla/recovery/il2cppdumper/DummyDll/` |
| Native libs / metadata | `recovery/lib/arm64-v8a/libil2cpp.so`, `recovery/assets/bin/Data/Managed/Metadata/global-metadata.dat` |
| Main project (reference only) | `/home/user/src/Flying_Gorilla/Assets/Scripts` |
| Live site | `https://pages.eli.gift/fg/` |
| Retired leftover (not live) | `https://pages.eli.gift/fg/beta/` |
