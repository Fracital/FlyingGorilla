# Flying Gorilla ranked API

Status: implemented and tested locally only. Live deployment status is unverified;
no host inspection, SSH, production requests, service restarts or deployment were
performed for this change.

The C# integration in `Assets/Scripts/Assembly-CSharp/RankedApi.cs` is the client
contract. This directory does not replace or rebuild the Unity client.

## Ranked gameplay and leaderboard

GorillaEye is the only ranked progression path. The server issues a seeded
challenge for exactly the account's next uncleared level, accepts ordered input
segments, independently replays movement and collisions, and settles progress
from server state. Direct statistic submission routes do not exist.

The only ranked board is `LevelMode`. It reads validated Postgres progress,
orders cleared level descending with account ID as the deterministic tie break,
and excludes disabled and uncleared accounts. Endless and slot gameplay remain
local modes and have no score submission or leaderboard API.

Each run is bound to its simulation configuration hash. A configuration change
rejects an in-flight run instead of replaying it under different rules. Only one
run may be open per account, nonterminal segments must be full-sized, and pacing
is checked against cumulative run age. Issuance and settlement are recorded in
the durable audit log.

"Toucan" is once again only the local level-editor unlock in `SettingView`. It has
no server meaning and grants no import or progression exception.

## Earned chest policy (new design, not original balance)

Chest acquisition from direct statistic submissions has been removed. Existing
owned chests and the authorized opening rules remain supported; GorillaEye does
not grant collectible rewards until collectible generation and collision are
fully reproduced by the server.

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
| POST `/v2/auth/login` | `username`, `password` | `200` account/tokens, or `202` passkey ceremony/options |
| POST `/v2/auth/passkey` | `ceremony_id`, `credential` | account/tokens after assertion validation |
| POST `/v2/account/passkeys/begin` | bearer auth | enrollment ceremony/options |
| POST `/v2/account/passkeys/finish` | bearer auth, `ceremony_id`, `name` (1-32 chars), `credential` | `enrolled` |
| GET `/v2/account/passkeys` | bearer auth | named passkeys for the configured RP; available through `/socket` only |
| PATCH `/v2/account/passkeys/{id}` | bearer auth, `name` (1-32 characters) | renamed passkey; available through `/socket` only |
| DELETE `/v2/account/passkeys/{id}` | bearer auth | removes a passkey unless it is the last; available through `/socket` only |
| POST `/v2/runs/start` | `mode: "level"`, `level` | seeded run challenge |
| POST `/v2/runs/{id}/segments` | `index`, `inputs`, `client_state`, `final` | validation verdict, optional reward |
| GET `/v2/leaderboard` | `limit`, `offset`, optional `mode=level` | entries |
| GET `/v2/leaderboard/me` | optional `mode=level` | entry |
| GET `/v1/inventory` | — | `inventory` |
| POST `/v1/inventory/consume` | `instance_id`, `idempotency_key` | `consumed` |
| POST `/v1/inventory/open` | `instance_id`, `key_instance_id`, `idempotency_key` | `container`, `key`, `granted_items`, `inventory` |
| GET `/v1/catalog` | — | `503 catalog_unavailable` |
| GET `/v1/config` | — | `source`, `values` |
| GET `/v1/title-data` | — | `config` |
| GET `/socket` | WebSocket upgrade using `fg.v2` (`fg.v1` compatibility) | command/reply stream |
| GET `/healthz`, `/readyz` | — | liveness/readiness |

Player fields: `id`, `display_name`, `cleared_level`, `player_rank`,
`endless_best`, `slot_machine_level`, `chest_progress`.
Leaderboard entries: `player_id`, `display_name`, `score`, zero-based `position`.

### Errors and retries

Errors are `{"error":{"code":"...","message":"..."}}` with codes including
`invalid_request`, `invalid_json`, `invalid_board`, `invalid_pagination`,
`invalid_display_name`, `invalid_registration_key`, `idempotency_conflict`,
`invalid_passkey_name`, `passkey_not_found`,
`unauthorized`, `not_found`, `item_not_owned`, `key_not_owned`,
`unknown_container_table`, `container_rules_unavailable`,
`item_rules_unavailable`, `inventory_limit`, `catalog_unavailable`,
`rate_limited`, `request_timeout`, `unavailable`, `method_not_allowed`,
`unsupported_media_type` and `body_too_large`.

Bodies must be strict JSON. Responses are `no-store`. Requests are rate limited
per client IP, and `X-Real-IP` is only trusted from `FG_TRUSTED_PROXY`.

The game client and headless runner use the `fg.v2` WebSocket subprotocol. Every
message is a binary frame with a 14-byte big-endian header: `FG` magic (2 bytes),
version (1), kind (1: command, 2: reply, 3: event), zero flags/reserved bytes (2),
sequence (4), and payload length (4). The payload remains strict UTF-8 JSON so
product request and response schemas stay shared with HTTP while framing,
correlation and input traces avoid text-envelope overhead. The gateway retains
`fg.v1` during migration, but new clients request `fg.v2` exclusively.

Command payloads contain `op`, `body`, and an optional `auth`. A valid bearer is
bound to that connection on first use; later commands may omit it until the
socket reconnects or a different token is supplied. Replies correlate through
the unsigned 32-bit header sequence, while pushed events use sequence zero.
Frames are limited to 64 KiB, origins are same-host by default, server writes use
a bounded queue, and the server sends heartbeat pings. The WebGL bridge accepts
only binary messages and bounds its receive queue to 64 frames / 4 MiB.

The client persists unsent GorillaEye segments and retries them in order. Input
traces choose the shortest lossless encoding per segment: legacy count/value
RLE, raw signed bytes, or eight-sample ZigZag delta blocks with bit-packed widths.
Adaptive binary traces use a `~`-prefixed unpadded Base64 envelope while the run
request body remains JSON; the decoder validates tick counts, ranges, canonical
codec selection, block widths and padding before replay allocation. Tokens are
stored hashed; registration keys make legacy account creation idempotent, while
the v2 account system uses short-lived signed access tokens and rotating refresh
tokens.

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
| `FG_PASSKEYS_ENABLED` | `false` |
| `FG_PASSKEY_RP_ID` | required when passkeys are enabled |
| `FG_PASSKEY_RP_ORIGINS` | required comma-separated origins when passkeys are enabled |
| `FG_PASSKEY_RP_DISPLAY_NAME` | required when passkeys are enabled |

Passkey socket operations mirror the internal product routes as `auth.passkey`,
`account.passkey.begin`, `account.passkey.finish`, `account.passkeys`,
`account.passkey.rename`, and `account.passkey.delete`. Ceremony identifiers are
single-use, expire after five minutes, and are scoped with credentials to the
configured RP ID.

Databases written by the earlier timed build are reindexed on open, so existing
accounts keep their cleared level and reappear in the level board on first start.

## Local build and verification

```bash
cd server
go vet ./...
go test ./... -count=1
CGO_ENABLED=0 go build ./cmd/fg-api
```

Unity-side GorillaEye golden replays and ranked recovery checks live under
`Assets/Editor`. Server tests cover replay parity, malformed and synthetic input,
cumulative pacing, removed statistic routes, and the Postgres leaderboard.

### Replay-mismatch triage

Every rejected segment emits one `FGREPLAY` JSON record to the service journal.
It contains the run ID, level, seed, exact encoded input segment, state before
the segment, client-reported state, server-replayed state, goal position,
tolerance, rejection reason, and simulation configuration hash. It contains no
access token or registration key. The `runs` table and audit log retain the run
and rejection reason, but not the trace, so preserve this journal record before
log rotation.

For the beta service, an authorized operator can capture recent mismatches with:

```bash
sudo journalctl -u fg-api-beta.service --since "30 minutes ago" -o cat \
  | grep 'FGREPLAY ' \
  | sed 's/^.*FGREPLAY //' > replay-mismatches.jsonl
```

Use the `run_id` to collect the preceding `FGDEBUG run.start` and
`FGDEBUG run.segment` lines from the same journal window. Do not mix main and
beta records: they use different services, secrets, databases, Redis namespaces,
and client builds.

For a level-completion rejection, compare these fields in order:

1. `tick`, `alive`, and `cleared`. A final client clear with an alive server that
  is farther than `tolerance` from `goal_z` indicates completion timing drift.
2. `pos_x`, `pos_z`, and `speed`. The first field whose absolute client/server
  delta exceeds `tolerance` identifies the simulation dimension that diverged.
3. `prior_state.tick + decoded input count` must equal both resulting ticks. A
  disagreement points to recorder/segment-boundary handling rather than physics.
4. Reproduce from `prior_state` using the captured `inputs`, `seed`, and `level`
  against the configuration identified by `config_hash`. Turn the smallest
  captured failure into a `server/internal/gorillaeye` regression test before
  changing tolerance or collision rules.

After a correction, run the targeted checks first, then the complete server
suite:

```bash
cd server
go test ./internal/gorillaeye ./internal/sim -count=1
go test ./... -count=1
```

The Unity Editor blocks plain HTTP by default, so the editor endpoint
(`FlyingGorilla.RankedApiUrl`, default `http://127.0.0.1:8787/v1`) needs an
approved policy change or a trusted HTTPS endpoint before live editor testing.

## Service installation and publishing

`deploy/` contains `fg-api.service`, `environment.example`,
`nginx.example.conf`, `install_giftshop.py` and the latest-build-only publisher
(`publish-latest.sh` / `publish_latest.py`). nginx proxies `/fg/socket` to the
WebSocket gateway at
`http://127.0.0.1:8787/`. It serves HTML, the service worker and API responses as
`no-store`; only the newest WebGL build is published, with no retained archives.

```bash
bash deploy/publish-latest.sh --source /path/to/build --host giftshop --deploy --confirm-latest-only
```

## Security and recovery limitations

- GorillaEye proves that submitted inputs produce a valid run under the server
  simulation. It cannot prove that a human rather than automation produced them.
- Display names are freely editable and are not identities.
- Account recovery depends on the locally stored registration key; losing local
  storage without that key loses the account.
- Original catalog/grants, seasonal rewards, promotions, surveys and trusted
  purchase verification remain unreconstructed and report their limitations
  instead of reporting success.
- There is no admin role, audit UI, backup rotation, or retention policy.
