# Flying Gorilla ranked API

Status: implemented and tested locally only. Live deployment status is unverified;
no host inspection, SSH, production requests, service restarts or deployment were
performed for this change.

The C# integration in `Assets/Scripts/Assembly-CSharp/RankedApi.cs` is the client
contract. This directory does not replace or rebuild the Unity client.

## Leaderboard model (faithful to v3.10)

The original game had no server-authoritative attempts, run tokens or timers. The
client plays, then submits a statistic; the service keeps the best value per
player and ranks on it. This implementation matches that:

- `POST /v1/stats/level` submits a cleared level (1..1000000). The stored value
  only advances on a new best.
- `POST /v1/stats/endless` submits an endless score (0..2147483647) with an
  idempotency key so a lost response can be retried safely. Reusing a key with a
  different score returns `409 idempotency_conflict`.
- `POST /v1/stats/slot` submits the slot machine level.
- Level ranking is cleared level descending, then player ID for deterministic
  ties. There is no clear-time component, no ordered-progression enforcement, no
  run expiry and no import path.

Boards: `LevelMode`, `EndlessModeScore`, `EndlessModeScore{PlayerRank}` (class
separated) and `SlotMachineLevel`. Class authority stays server side: the class
board uses the player rank the server has stored.

"Toucan" is once again only the local level-editor unlock in `SettingView`. It has
no server meaning and grants no import or progression exception.

## Earned chest policy (new design, not original balance)

Every five newly accepted statistic submissions on one account grant one
`chest_0` use. A submission that does not change the stored best value, or that
replays an already-recorded idempotency key, counts nothing. Legacy records earn
nothing retroactively and new accounts start at zero.

`player.chest_progress` (absent means zero) reports the persisted remainder in
0..4. On the fifth accepted submission it resets and the reply carries
`earned_chest: {item_id:"chest_0", instance_id:"...", remaining_uses:1}`. That
field describes the one-use grant, not the current stack balance; `GET /inventory`
is authoritative.

Progress, inventory and submission receipts commit in one transaction, so retries
and concurrent submissions cannot grant twice. Stack counts are capped at
2147483647; a full stack rejects the submission with `inventory_limit`.

Opening a chest requires the opt-in
[user-authorized replacement loot](config/README.md): one Gold x2 card (70%) or
one Diamond x2 card (30%), no key. That is new balance, not the lost original
table. Without `FG_LOOT_CONFIG`, chests remain owned but cannot be opened.

## API contract

| Route | Body | Reply |
| --- | --- | --- |
| POST `/v1/players` | `display_name`, `registration_key` | `token`, `player` |
| POST `/v1/players/recover` | `display_name`, `registration_key` | `token`, `player` |
| GET `/v1/me` | — | `player` |
| PATCH `/v1/me` | `display_name` | `player` |
| POST `/v1/stats/level` | `level` | `player`, optional `earned_chest` |
| POST `/v1/stats/endless` | `score`, `idempotency_key` | `player`, optional `earned_chest` |
| POST `/v1/stats/slot` | `level` | `player` |
| GET `/v1/leaderboard` | `limit`, `offset`, `mode`, `class` | `entries` |
| GET `/v1/leaderboard/me` | `mode`, `class` | `entry` |
| GET `/v1/leaderboard/status` | — | reset window metadata |
| GET `/v1/inventory` | — | `inventory` |
| POST `/v1/inventory/consume` | `instance_id`, `idempotency_key` | `consumed` |
| POST `/v1/inventory/open` | `instance_id`, `key_instance_id`, `idempotency_key` | `container`, `key`, `granted_items`, `inventory` |
| GET `/v1/catalog` | — | `503 catalog_unavailable` |
| GET `/v1/config` | — | `source`, `values` |
| GET `/v1/title-data` | — | `config` |
| GET `/healthz`, `/readyz` | — | liveness/readiness |

Player fields: `id`, `display_name`, `cleared_level`, `player_rank`,
`endless_best`, `slot_machine_level`, `chest_progress`.
Leaderboard entries: `player_id`, `display_name`, `score`, zero-based `position`.

### Errors and retries

Errors are `{"error":{"code":"...","message":"..."}}` with codes including
`invalid_request`, `invalid_json`, `invalid_board`, `invalid_pagination`,
`invalid_display_name`, `invalid_registration_key`, `idempotency_conflict`,
`unauthorized`, `not_found`, `item_not_owned`, `key_not_owned`,
`unknown_container_table`, `container_rules_unavailable`,
`item_rules_unavailable`, `inventory_limit`, `catalog_unavailable`,
`rate_limited`, `request_timeout`, `unavailable`, `method_not_allowed`,
`unsupported_media_type` and `body_too_large`.

Bodies must be strict JSON. Responses are `no-store`. Requests are rate limited
per client IP, and `X-Real-IP` is only trusted from `FG_TRUSTED_PROXY`.

The client persists one pending level and one pending endless score with its key,
replays them on reconnect, and clears them on acknowledgment or on a definitive
rejection (400/403/404/409/410). Tokens are stored hashed; registration keys make
account creation idempotent, and `/v1/players/recover` restores a lost token.

## Configuration

| Variable | Default |
| --- | --- |
| `FG_LISTEN` | `127.0.0.1:8787` |
| `FG_DB_PATH` | `/var/lib/fg-api/state.db` |
| `FG_REQUEST_TIMEOUT` | `5s` |
| `FG_RATE_PER_MINUTE` | `120` |
| `FG_RATE_CAPACITY` | `4096` |
| `FG_TRUSTED_PROXY` | unset (example sets `127.0.0.1/32`) |
| `FG_LOOT_CONFIG` | unset (chest opening disabled) |

Databases written by the earlier timed build are reindexed on open, so existing
accounts keep their cleared level and reappear in the level board on first start.

## Local build and verification

```bash
cd server
go vet ./...
go test ./... -count=1
CGO_ENABLED=0 go build ./cmd/fg-api
```

Unity-side offline checks live in `Assets/Editor/RankedRecoveryChecks.cs`
(`Tools > Flying Gorilla > Check Ranked Recovery`). They drive the client
coroutines against synthetic responses with no network access, covering
registration/recovery, pending level and endless submissions, idempotency-key
stability, definitive rejections, boards, config, inventory, consumption and
chest acquisition.

The Unity Editor blocks plain HTTP by default, so the editor endpoint
(`FlyingGorilla.RankedApiUrl`, default `http://127.0.0.1:8787/v1`) needs an
approved policy change or a trusted HTTPS endpoint before live editor testing.

## Service installation and publishing

`deploy/` contains `fg-api.service`, `environment.example`,
`nginx.example.conf`, `install_giftshop.py` and the latest-build-only publisher
(`publish-latest.sh` / `publish_latest.py`). nginx proxies `^~ /fg/api/` to
`http://127.0.0.1:8787/` and serves HTML, the service worker and API responses as
`no-store`; only the newest WebGL build is published, with no retained archives.

```bash
bash deploy/publish-latest.sh --source /path/to/build --host giftshop --deploy --confirm-latest-only
```

## Security and recovery limitations

- Scores and cleared levels are client-reported, exactly as in the original. The
  service validates ranges, ownership and idempotency; it cannot prove gameplay.
- Display names are freely editable and are not identities.
- Account recovery depends on the locally stored registration key; losing local
  storage without that key loses the account.
- Original catalog/grants, seasonal rewards, promotions, surveys and trusted
  purchase verification remain unreconstructed and report their limitations
  instead of reporting success.
- There is no admin role, audit UI, backup rotation, retention/compaction or
  quota for accumulated accounts and idempotency records.
