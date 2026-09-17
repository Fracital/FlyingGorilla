# Flying Gorilla

![Flying Gorilla](docs/title.png)

> **A lost game, brought back to flight.**
> A decompiled Unity client, rebuilt by hand, with a new backend of its own.

Flying Gorilla v3.10.0 (`com.Pinbit.FlyingGorilla`) was an IL2CPP Android title whose source no longer exists. This repository is the recovered project: an AssetRipper export of the shipped APK, opened in Unity 6000.5.10f1, with method bodies reimplemented against the original serialized scenes, plus a self-contained Go service that replaces the retired PlayFab/Firebase backend.

|                 |                                                             |
| --------------- | ----------------------------------------------------------- |
| **Client**      | Unity `6000.5.10f1`, URP 17.5, WebGL (Brotli, PWA template) |
| **Backend**     | Go `net/http` + bbolt, no external services (`server/`)     |
| **Main**        | `https://pages.eli.gift/fg/` with API at `/fg/api/`          |
| **Beta**        | `https://pages.eli.gift/fg/beta/` with API at `/fg/beta/api/` |
| **Branches**    | `v3.10.0-modded` (main), `v3.10.0-anticheat` (beta)         |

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

## Main and beta environments

The public main and anticheat beta deployments share the `giftshop` host and
nginx process, but they are independent applications behind distinct URL
prefixes. Main uses `/fg/`, `/fg/api/`, and `/fg/socket`; beta uses
`/fg/beta/`, `/fg/beta/api/`, and `/fg/beta/socket`.

The API processes do not share durable or transient application state. Main is
`fg-api.service` on `127.0.0.1:8787`; beta is `fg-api-beta.service` on
`127.0.0.1:8788`. Beta has its own PostgreSQL database, Redis logical database,
bbolt state file, token/run secrets, configuration directory, and WebGL root.
Accounts, sessions, runs, inventory, leaderboards, and pending client state in
one environment therefore do not appear in the other. The WebGL client also
uses a separate browser-storage namespace when loaded from `/fg/beta/`.

| Resource | Main | Beta |
| --- | --- | --- |
| WebGL root | `/var/www/pages.eli.gift/fg/` | `/var/www/pages.eli.gift/fg/beta/` |
| API service | `fg-api.service` | `fg-api-beta.service` |
| Listener | `127.0.0.1:8787` | `127.0.0.1:8788` |
| Environment | `/etc/fg-api/environment` | `/etc/fg-api-beta/environment` |
| Runtime state | `/var/lib/fg-api/` | `/var/lib/fg-api-beta/` |
| PostgreSQL | `fg_api` | `fg_api_beta` |
| Redis DB | default/main DB | DB 1 |

The checked-in `server/deploy/deploy.sh` and `publish-latest.sh` defaults are
for **main only**. Do not point them at beta without first adding and testing an
explicit beta-aware deployment path; otherwise they can replace or restart the
main deployment. Full operating details are in [AGENTS.md](AGENTS.md#8-deployment-boundary).

## Documentation

- **[AGENTS.md](AGENTS.md)** — project map, procedures, and working rules. Start here.
- **[PLAN.md](PLAN.md)** — the recovery strategy and phase plan.
- **[server/README.md](server/README.md)** — API contract, configuration, limitations.
- **[server/config/README.md](server/config/README.md)** — replacement loot tables and odds.
