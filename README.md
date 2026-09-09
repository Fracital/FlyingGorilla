# Flying Gorilla

![Flying Gorilla](docs/title.png)

> **A lost game, brought back to flight.**
> A decompiled Unity client, rebuilt by hand, with a new backend of its own.

Flying Gorilla v3.10.0 (`com.Pinbit.FlyingGorilla`) was an IL2CPP Android title whose source no longer exists. This repository is the recovered project: an AssetRipper export of the shipped APK, opened in Unity 6000.5.10f1, with method bodies reimplemented against the original serialized scenes, plus a self-contained Go service that replaces the retired PlayFab/Firebase backend.

|                 |                                                             |
| --------------- | ----------------------------------------------------------- |
| **Client**      | Unity `6000.5.10f1`, URP 17.5, WebGL (Brotli, PWA template) |
| **Backend**     | Go `net/http` + bbolt, no external services (`server/`)     |
| **Live target** | `https://pages.eli.gift/fg/` (API proxied at `/fg/api/`)    |
| **Branch**      | `v3.10.0-modded`                                            |

## Layout

```
Assets/_Flying Gorilla/_Scenes   Loading -> Title -> GamePlay -> GorillaSkinSelect
Assets/Scripts/Assembly-CSharp   563 recovered gameplay scripts
Assets/Editor                    WebGL build entry, offline checks, import patches
Assets/WebGLTemplates            FlyingGorillaPWA (manifest + service worker)
server/                          Go ranked API, loot config, build/deploy tooling
docs/                            Repository media
```

## Quick start

```bash
# Backend: test and build
cd server && make check

# Client: headless WebGL build (close the Unity editor first)
bash server/deploy/build-webgl.sh
```

## Documentation

- **[AGENTS.md](AGENTS.md)** — project map, procedures, and working rules. Start here.
- **[PLAN.md](PLAN.md)** — the recovery strategy and phase plan.
- **[server/README.md](server/README.md)** — API contract, configuration, limitations.
- **[server/config/README.md](server/config/README.md)** — replacement loot tables and odds.
