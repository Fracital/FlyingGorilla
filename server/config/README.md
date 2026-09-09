# User-authorized replacement loot

`loot-replacement-v1.json` is a purpose-built production replacement for the lost
loot table, explicitly authorized by the user. It is **new balance, not the
original or a recovered table**, and is not the synthetic unit-test fixture.
Revision: `replacement-2026-09-08-v1`.

## Chest odds and quantities

Opening one owned `chest_0` consumes one chest use, requires **no key**, and grants
exactly one of these inventory cards:

| Card | Item ID | Quantity | Odds |
| --- | --- | --- | --- |
| Gold x2 | `gold_x2` | 1 single-use card | 70% |
| Diamond x2 | `diamond_x2` | 1 single-use card | 30% |

The positive integer weights sum to 100. Every successful open has a nonempty
reward; there are no chest/key loops or direct currency grants. The allowlist
contains only these two cards and `chest_0`. The loader rejects unsupported reward
IDs even if somebody adds them to the file's allowlist. The generic loader still
accepts relative integer weights; tests pin this revision's exact 70/30 split.
Future tuning must use a new file/revision and update the balance tests and odds.
Previously persisted opening receipts retain their original reward and revision.

## Existing client support and limits

`Assets/MonoBehaviour/CardCatalog.asset` has consumable entries, localized text
references and icons for all three IDs. `Inventory.ConsumeCard` opens `chest_0`
through the existing no-key adapter. Its reward popup displays the granted card,
and `PlayFabInventory.OpenContainer` reconciles the returned inventory snapshot.
No full remote catalog is required for these known cards.

Consuming a Gold x2 or Diamond x2 card doubles the corresponding **current local
balance**, not a fixed payout of two gold/diamonds. At zero balance it adds zero.
The server persists the card decrement, but the currency effect is a client
callback and is not atomic with that decrement; an interrupted callback still
needs reconciliation. This replacement does not redesign that existing economy.

## Gameplay acquisition (new design, not original balance)

The server grants one `chest_0` use for every **five newly accepted statistic
submissions**, counting both new best level clears (`POST /v1/stats/level`) and
newly accepted endless scores (`POST /v1/stats/endless`). A submission that does
not change the stored best value, or that replays an already-recorded
idempotency key, counts nothing.

Progress is stored on the player in 0..4, with missing legacy fields defaulting to
zero. New accounts and pre-existing records get no starting chests and earn
nothing retroactively. No retrospective awards or public grant endpoint are added.
Progress, inventory and submission receipts commit atomically; duplicates,
concurrent retries and rollback do not grant twice.

`player.chest_progress` (absent means zero) reports the persisted remainder.
Optional `earned_chest` on a submission reply reports a one-use grant and its real
instance ID, not the current stack balance. `GET /inventory` is authoritative. The
client refreshes the existing inventory view after successful acknowledgment or
pending reconciliation, persists failed refreshes for retry, and shows a chest
toast only on first local acknowledgment. No layout changes or new grant UI are
required.

Elapsed time includes transit and idle/retry delays: it is **not proof of active
gameplay or survival**. The exact rule and transactional limits are documented in
[the server README](../README.md#earned-chest-policy-new-design-not-original-balance).
The full remote catalog and purchase verifier remain unavailable.

Acquisition itself is independent of this optional loot config. Without
`FG_LOOT_CONFIG`, earned chests stay owned but opening remains unavailable. This
file's odds, quantities and revision are unchanged by the acquisition feature.

## Invented chest tiers (`loot-tiers-v1.json`, not installed)

`loot-tiers-v1.json` is an alternative, newly invented multi-table config,
revision `tiers-2026-09-09-v1`. It is not original balance and is not installed;
only one file can be loaded at a time through `FG_LOOT_CONFIG`.

| Container | Key | Rewards |
| --- | --- | --- |
| `chest_0` | none | Gold x2 x1 (70%), Diamond x2 x1 (30%) |
| `chest_1` | none | Gold x2 x2 (55%), Diamond x2 x1 (45%) |
| `chest_2` | `chest_key_2` | Gold x2 x3 (40%), Diamond x2 x2 (60%) |

`chest_0` keeps the shipped 70/30 balance, so loading this file instead does not
change existing chests. The server grants only `chest_0`, and the client's card
catalog and `Inventory.ConsumeCard` only recognize `chest_0`, so the `chest_1`,
`chest_2` and `chest_key_2` tiers are reachable only if those items are granted
by some future acquisition path and the client learns the new IDs.


## Opt-in installation (not performed)

The executable already reads `FG_LOOT_CONFIG`. Unset/empty keeps container rules
disabled; a missing or invalid configured file aborts startup before the database
or listener is initialized. There is no fallback to this replacement or test loot.

For a separately authorized installation, place this repository's
`server/config/loot-replacement-v1.json` at
`/etc/fg-api/loot-replacement-v1.json`, owned by `root:fg-api`, mode `0640`, outside
the webroot. Ensure the existing directory is traversable by the `fg-api` group.
Set this line in the existing `/etc/fg-api/environment`:

```ini
FG_LOOT_CONFIG=/etc/fg-api/loot-replacement-v1.json
```

The supplied service reads that environment file and runs as `fg-api`; its working
directory is `/var/lib/fg-api`, so use the absolute config path above. The env
sample leaves activation commented out. Installers and deployment defaults are
unchanged. Loading a new revision requires a separately authorized service start
or restart. No installation, remote request, deployment or restart was performed.

Local validation: `go test ./...`, `go test -race ./...`, `go vet ./...`, and
`CGO_ENABLED=0 go build -o /tmp/fg-api-loot-validation ./cmd/fg-api` from `server`.
Tests read the actual shipped JSON, enumerate draws 0..99 (including both sides
of 69/70), reject invalid rewards, and verify no-key grants, persisted retries,
card consumption and fail-closed startup. Acquisition tests also earn a chest via
real accepted completions and then GET/open/consume it using this shipped config.
The config alone needs no client rebuild. Shipping the new completion inventory
refresh and toast changes does require a rebuilt client; none was built here.
