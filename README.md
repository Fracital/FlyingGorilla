# Flying Gorilla

![Flying Gorilla](docs/title.png)

> **A lost game, brought back to flight.**
> A decompiled Unity client, rebuilt by hand, with a new backend of its own.

Flying Gorilla v3.10.0 (`com.Pinbit.FlyingGorilla`) was an IL2CPP Android title whose source no longer exists. This repository is the recovered project: an AssetRipper export of the shipped APK, opened in Unity 6000.5.10f1, with method bodies reimplemented against the original serialized scenes, plus a self-contained Go service that replaces the retired PlayFab/Firebase backend.

|                 |                                                             |
| --------------- | ----------------------------------------------------------- |
| **Client**      | Unity `6000.5.10f1`, URP 17.5, WebGL (Brotli, PWA template) |
| **Backend**     | Go `net/http` + bbolt, no external services (`server/`)     |
| **Live game**   | `https://pages.eli.gift/fg/` with API at `/fg/api/`          |
| **Branch**      | `v3.10.0-anticheat` (the live game)                          |

`main`/`v4` are an older lineage and `v3.10.0-modded` an earlier pre-anticheat
recovery line; neither is deployed. The `/fg/beta/` URL is a retired leftover
that serves no client.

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

## The live environment

There is one live game. It was promoted from the old anticheat "beta" to main
on 2026-09-29 and now serves `https://pages.eli.gift/fg/`, with the API at
`/fg/api/` and the ranked WebSocket at `/fg/socket`. The single PostgreSQL
database is `fg_api_beta`; the single Redis logical database is `1`. Accounts,
sessions, runs, inventory, leaderboards, and pending client state all live in
that one backend.

The service is `fg-api.service` on `127.0.0.1:8787`, binary
`/opt/fg-api/fg-api`, environment `/etc/fg-api/environment`, runtime state
`/var/lib/fg-api/`, WebGL root `/var/www/pages.eli.gift/fg/`.

A retired leftover, `fg-api-beta.service` on `127.0.0.1:8788`, still answers
`/fg/beta/api/` and `/fg/beta/socket` against the **same** `fg_api_beta`
database and Redis DB `1`, but its WebGL root is empty and it serves no client.
It is not a separate environment. Do not deploy to it or treat it as live.

The checked-in `server/deploy/deploy.sh` and `publish-latest.sh` target the live
game. Full operating details are in [AGENTS.md](AGENTS.md#8-deployment-boundary).

## Documentation

- **[AGENTS.md](AGENTS.md)** — project map, procedures, and working rules. Start here.
- **[PLAN.md](PLAN.md)** — the recovery strategy and phase plan.
- **[server/README.md](server/README.md)** — API contract, configuration, limitations.
- **[server/config/README.md](server/config/README.md)** — replacement loot tables and odds.
