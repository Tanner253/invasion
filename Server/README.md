# SWARMED server

Design: `Docs/RANKED.md` (sections 5.1 and 6 to 9) and `Docs/COOP.md`. Node 22, ES modules, no packages: only Node's own `http`, `crypto`, `sqlite`, `test`, and the global `fetch` and `WebSocket`.

No code here sends tokens, holds funds or handles a private key or seed phrase. An address is a string the player typed; the prize is sent by hand from the export.

| File | What it is |
|---|---|
| `server.mjs` | Entry. One http server: the ranked API under `/api`, the co-op relay if `relay.mjs` is there (see `RELAY.md`), and a game build directory for local play |
| `ranked.mjs` | The routes, the limits and the bucket sizes (constants at the top) |
| `checks.mjs` | The cheap checks, each with a named reason; the base58 decoder; the log scanner; the clock rules (both ways), the score bound and the replay budget |
| `store.mjs` | Storage on `node:sqlite`, prepared statements only |
| `verify.mjs` | The verifier worker: replays pending runs in headless Chrome over the DevTools Protocol |
| `static.mjs` | Serves `HORDE_WEB` with the right types and `Content-Encoding` for `.br` and `.gz` |
| `ratelimit.mjs`, `util.mjs` | Token buckets; small HTTP and crypto helpers |
| `test/` | `node:test` tests over real HTTP. `review.test.mjs` has one test per finding of the review |
| `testkit/` | What the tests share: `helpers.mjs`, and `fakegame/`, a stand-in game for the replay contract (and pages that break it on purpose). Kept out of `test/` so `node --test` counts only tests |

## Run

```
node Server/server.mjs            # the API (and the relay) on http://127.0.0.1:8787
node Server/verify.mjs            # the verifier worker; stop it with Ctrl+C so it closes its Chrome
cd Server && node --test          # all tests (ranked and relay)
```

Local play against a build, with the verifier:

```
set HORDE_WEB=Builds\WebGL
set HORDE_BUILDS=dev
set HORDE_VERIFY_TOKEN=<any 16+ characters>
node Server/server.mjs
set HORDE_BUILD_URLS=dev=http://127.0.0.1:8787/
node Server/verify.mjs
```

## Environment

| Variable | Meaning | Default |
|---|---|---|
| `PORT` (or `HORDE_PORT`), `HORDE_HOST` | Where to listen | `8787`, `127.0.0.1` (use `0.0.0.0` on a host) |
| `HORDE_HMAC_KEY` | Signs tickets and keys the stored hashes of session, device and network. Changing it orphans every session, limit and ban | random, printed once (development only) |
| `HORDE_ADMIN_TOKEN` | Bearer token for `/api/admin/*` | random, printed once (development only) |
| `HORDE_VERIFY_TOKEN` | Bearer token for `/api/verify/*`; the worker needs the same value | random, printed once (development only) |
| `HORDE_DB` | SQLite file | `Server/data/horde.db` |
| `HORDE_BUILDS` | Comma list of the active build ids. A build that was active and is no longer listed goes to grace (runs in hand may finish, no new tickets) for 24 hours | unset: one build `dev` |
| `HORDE_ORIGINS` | Comma list of page origins allowed to call the API | the page's own origin and `http://localhost:*` |
| `HORDE_TRUST_PROXY` | `1`: one proxy in front, the caller's address is the last `X-Forwarded-For` entry. A larger number: that many proxies, counted from the right | off: the socket's address |
| `HORDE_BOARD_SIZE` | Board size of seasons made on demand | 100 |
| `HORDE_PERIOD` | `day`: one board per UTC day, cut at 00:00 UTC; a run counts for the day its ticket was taken and may come in up to three hours after the cut, so a day is final at 03:00 UTC (`finalAt`). Anything else: one board per UTC month. `/api/season` and `/api/leaderboard` carry the prize table (`rules.rewards`, `rewards`, SOL by place, `REWARDS` in ranked.mjs) and `/api/season` names the `previous` day while this server still holds it | month |
| `HORDE_LIMIT_FRESH`, `HORDE_LIMIT_KNOWN` | Tickets an hour per network for new and for known sessions (see Ticket limits). One person can use up the `fresh` count for everybody new on a shared network (a campus, a carrier's shared addresses); raise it there, at the price of more seeds per hour for a seed fisher on that network | 6, 60 |
| `HORDE_WEB` | A game build directory to serve at `/` | unset: nothing served |
| Worker: `HORDE_SERVER` | The API's URL | `http://127.0.0.1:8787` |
| Worker: `HORDE_BUILD_URLS` | `id=url,id=url`: where each build's files are | none: a run on an unlisted build is not judged, and is parked for the admin after three tries |
| Worker: `HORDE_CHROME` | Path of the Chrome binary | the usual Windows, Linux and Mac places |
| Worker: `HORDE_GL` | `auto`, `hardware` or `software` (SwiftShader) | `auto`: hardware WebGL if Chrome has it, else SwiftShader |
| Worker: `HORDE_VERIFY_BUDGET_MS` | One wall-clock budget for every replay, in place of the server's. Not longer than the server's or a second worker could be handed a run still being replayed | unset: the budget the server names for each run |

Secrets must be at least 16 characters. None is ever written to the database or the log, except a generated one, which is printed once at start.

**Before going online.** The session cookie is `SameSite=Lax`, so the page and the API must be on the same site (the same origin, a path rewritten to this server, or a sub-domain of the page's domain listed in `HORDE_ORIGINS`, with the page's requests sending credentials). Behind a proxy set `HORDE_TRUST_PROXY` and check what the host really puts in `X-Forwarded-For`: without it every player is on the proxy's network and they share one network's limits.

## Identity and what is stored

A ticket belongs to a browser session (cookie `horde_sid`: 128 random bits, HttpOnly, SameSite=Lax, set with the first ticket), a device hash the page sends, and a network prefix (IPv4 /24, IPv6 /56). The database holds only keyed hashes (HMAC-SHA256) of the three. Limits, strikes and bans attach to those; an address alone is never limited, and is banned only when the admin bans that address by hand.

The device string is computed by the page, so anybody can send anybody's and identical phones send the same one. It is therefore never the only key of a limit: the device's daily tickets and its rate buckets count that device *on the caller's network*. The bare device hash is kept as a review signal (strikes, the export's overlap report), and the admin views say whether the network matched too.

A run below the cutoff leaves nothing but counters: its ticket and wave reports are deleted. A run that reached the queue is kept. Housekeeping runs at start and every hour: tickets that never became a run go after two days, counters after a week, sessions not seen for 400 days, and the order log of a rejected run after 14 days (its row, the replay's result and the SHA-256 of the log stay as evidence). The database's size is logged each time.

## Public endpoints

JSON in, JSON out. Errors are `{ ok: false, reason }` with a 4xx status; `429` carries `Retry-After`. Bodies over the cap get `413`. Times are milliseconds since 1970.

| Endpoint | Body | Answer |
|---|---|---|
| `GET /api/season` | | `{ season: { id, name, startsAt, endsAt, frozen, ended }, rules: { version, boardSize }, builds: [ids] }`. `503 no_season` when no season covers now and none can be made (see Seasons) |
| `POST /api/ranked/ticket` | `{ address, device, build }` | `{ ticket, seed, season, rules: { version, boardSize }, issuedAt, expiresAt, build, address, sig }`. `ticket` is an opaque string: send it back exactly. `seed` is a fresh uint32. `sig` is an HMAC over the other fields. `expiresAt` is 3 hours on, or the season's end if that is sooner. Reasons: `bad_address`, `bad_device`, `bad_build`, `banned` (with `kind` and `message`), `build_not_active`, `season_frozen`, `pending_limit`, `session_limit`, `device_limit`, `network_limit`, `no_season` |
| `POST /api/ranked/wave` | `{ ticket, wave, tick, hash, score }` (and `sig` if you like: it is checked when sent) | `{ ok: true }`. Waves from 1, in order, once each, tick growing; the same report twice is accepted (a retry). Reasons: `bad_signature`, `no_ticket`, `wrong_session`, `ticket_abandoned`, `already_submitted`, `expired`, `build_retired`, `wave_order`, `score_too_high`, `too_fast`, `too_slow` |
| `POST /api/ranked/submit` | `{ ticket, wave, tick, score, hash, log }`, up to 3 MB | Always 200 once the body is well-formed: `{ status: 'pending', run, cutoff }`, `{ status: 'below', cutoff, reason? }` or `{ status: 'rejected', reason }` |
| `GET /api/leaderboard?season=ID` | | `{ season, entries: [{ rank, address, score, wave, at, status: 'verified', run }], pending: [{ address, score, wave, at }], cutoff }`. `entries` is the board: replayed runs only, best score first, earlier submission first on a tie, ranked 1 to N. `pending` is apart from it: up to 20 runs waiting for their replay, oldest first, with what they *claim*; they hold no rank and take no place. `address` is shortened (`Abcd..wxyz`). Rejected and stuck runs never appear. `cutoff` is the lowest verified score once the board is full, 0 until then |
| `GET /api/runs/ID` | | A verified run: `{ run, season, address, score, wave, tick, hash, build, seed, rules, submittedAt, verifiedAt, waves: [...], result: { ok, wave, tick, score, hash, detail } }`, plus `log` with `?log=1`. Anything not verified is 404 |

`hash` is a string of up to 128 characters from `A-Z a-z 0-9 + / = _ -`, or an integer. `wave`, `tick` and `score` are integers. `wave` in the submit is the wave the run ended in, so the last reported wave is `wave` or `wave - 1`.

The order log: lines `tick,op,arg,...` separated by `\n`; decimal integers only (a minus sign is allowed on an argument), each up to 2147483647 either way; ticks from 1 and never decreasing; ops 1 to 49; at most 8 arguments a line; at most 64 lines on one tick; at most 200,000 lines and 3 MB. These are the game's own rules (`Order.Parse` and `LoadReplay` in `Game.Orders.cs`), so a log the game would refuse is refused here instead of costing the verifier a replay.

### Ticket limits

The build must be active. One active ticket per session (asking again gives up the one in hand, and it still counts). All numbers are at the top of `ranked.mjs` and are the owner's to change.

| Limit | Value | Reason given |
|---|---|---|
| Per session | 10 a UTC day | `session_limit` |
| Per device hash on one network | 10 a UTC day | `device_limit` |
| Per network, new sessions | 6 an hour, shared by every request with no cookie and every session younger than a day or without a finished run | `network_limit` |
| Per network, known sessions | 60 an hour, shared by sessions older than a day that have finished a run (a submit that passed the cheap checks) | `network_limit` |
| Runs waiting for a verdict (pending or stuck) | 2 per session, 8 per network: no new ticket until one is judged | `pending_limit`, `Retry-After: 60` |

The network's limit is by the hour, not until midnight, and a flood of cookieless requests uses up only the new-session count: players already known on that network keep playing. With a verifier that is started by hand, the waiting-run caps are what a player meets first: two runs above the cutoff, then no ticket until the worker has run.

### The server's clock

The game runs at 30 ticks a second, at speed 1 to 3. The server times every run from the ticket to each wave report to the submit, with its own clock.

- **Not faster** (`too_fast`): ticks may not exceed (seconds since the ticket) x 90 x 1.05 + 300.
- **Not slower** (`too_slow`): the game never runs below speed 1, so real time beyond the game time is pause. For each stretch (ticket to first report, report to report, last report to submit) the server counts `real time - ticks / 30 x 1.05 - 2 s` when that is positive, and adds it up on the ticket. Over 10 minutes (the pause allowance of `Docs/RANKED.md` section 5) plus 1 minute for the start, the report or the submit is refused. Time saved at 2x or 3x hides pause inside the same stretch, but is not carried over to the next: this is why the game must report every wave when it ends.
- For the game: time on the draft and tech screens, a hidden tab, and time the simulation falls more than 5% behind real time on a slow device all count as pause here. Count them against the same allowance in the game and end the run there, or the server ends it with `too_slow`.

A claimed score is bounded too (`score_too_high`): at most 2000 points for every tick played, at every wave report and at the submit. It is far above what section 5.1 can pay; it stops a made-up score at tick 0. If the score table grows, `SCORE_PER_TICK` in `checks.mjs` is the number.

### What the submit checks, in order

| Reason | Check |
|---|---|
| `bad_signature` | The ticket string's tag (or the `sig`, if sent) is not the server's |
| `no_ticket` | No such ticket (also after a run below the cutoff: its ticket is gone) |
| `wrong_session` | The ticket was issued to another session |
| `ticket_abandoned`, `already_submitted` | A newer ticket replaced it; or it has been submitted before. One submit per ticket, ever |
| | From here the ticket is spent, whatever the answer |
| `expired` | Past the ticket's `expiresAt`: 3 hours, or the end of its season |
| `build_retired` | The build is neither active nor in grace |
| `banned`, `season_frozen` | Banned since the ticket was issued; the season's board is frozen |
| `bad_log`, `log_too_long` | The log is not as described above |
| `tick_before_log` | The final tick is before the last order |
| `wave_mismatch`, `wave_tick`, `wave_score` | The last wave report is not `wave` or `wave - 1`; its tick is past the final tick; its score is over the final score |
| `score_too_high` | More than 2000 points a tick |
| `too_fast`, `too_slow` | The server's clock, as above |
| `pending_limit` | (after the cutoff) This session already has 2 runs waiting for a verdict, or this network 8 |

Then the cutoff, **taken from verified runs only**. If the board is full and the score is not above its lowest verified entry, or the address already has a verified run at least as good (`reason: 'own_best'`), the answer is `below` and no run is stored. Otherwise the run is stored as pending and waits for its replay. A pending run changes nothing on the board: it takes no place, moves no cutoff and does not stand in for its address's verified entry. Only its replay does.

Rate limits (token buckets, sizes in `ranked.mjs`): every public endpoint takes a token from the caller's session and network buckets, and from the bucket of its device on that network. A wave report takes the device token only when it is in order.

## Seasons

A season is a UTC month, made when first asked for, with the month as its id (`2026-12`). The admin can make one by hand with other dates and another board size; while it covers now it is the current season, in front of the month's own. No season is ever current outside its dates: if the month's id is taken by a hand-made season with other dates, the month's own season is made as `2026-12-auto`.

A season ends at `endsAt`. A ticket never outlives its season (`expiresAt`), so no run enters after the end, and a run still going at that moment is not taken: the game should show the player the ticket's `expiresAt`. `frozen` is true once the season has ended or the admin froze it; `ended` says which. Runs submitted before the end are still replayed afterwards, so the board of a closed season can change until its queue is empty: the export says when it is final.

## Verifier API

Header `Authorization: Bearer <HORDE_VERIFY_TOKEN>`.

- `POST /api/verify/next` -> a pending run, `{ run, seed, build, rules: { version, boardSize }, log, claimed: { wave, tick, score, hash }, waves: [{ wave, tick, hash, score }], budgetMs, attempt }`; or `204`. The queue is served by fewest attempts first, then the network served longest ago (one source cannot keep the worker to itself), then the oldest. `budgetMs` is the wall clock the replay may take: 60 s and the claimed ticks at 150 a second (so 2 minutes for a 5 minute run, under 2 hours for the longest run a ticket allows). The run is held for that budget plus 5 minutes, then goes back to the queue.
- `POST /api/verify/result { run, ok, wave, tick, score, hash, detail }` -> `{ status: 'verified' | 'rejected', run }`. Verified only when `ok` is true and all four equal the claim exactly; anything else is rejected with the detail kept, and the run's session, device and network each get a strike. Three strikes in a season make a flag for the admin; nothing is banned automatically.
- `POST /api/verify/result { run, judged: false, detail }` -> `{ status: 'pending' | 'stuck', run }`. The worker could not judge the run. Nobody gets a strike; the run goes back to the queue at once, behind the runs not tried yet.

**Stuck.** A run gets three attempts (a claim counts as one, whether or not anything was posted). After the third without a verdict it is parked as `stuck`: out of the queue, off the pending list, flagged for the admin with the last reason the worker gave, listed in the export's `unsettled.stuck`. The admin sends it round again (`review` with `retry`) or removes it.

### The board copy (keeping the board through restarts)

The free host keeps no disk: every restart or redeploy starts with an empty database. The worker keeps the board
for it (`keeper.mjs`, on when `HORDE_BACKUP_FILE` names a file):

- `GET /api/backup` -> `{ ok, boot, at, runs, blob }`. `blob` is the last 8 days' seasons, verified runs and bans,
  gzipped and sealed with AES-256-GCM under a key made from `HORDE_HMAC_KEY`: the worker can keep it and send it
  back, but cannot read it or put anything into it. `boot` is new every time the server starts.
- `POST /api/backup { blob }` -> `{ ok, boot, added: { seasons, runs, bans } }`. Puts a copy back; anything the server
  already holds is left alone, so a copy sent twice changes nothing. `400 bad_backup` for a copy that was changed,
  made up, or sealed under another key. Bodies up to 8 MB.

The keeper fetches the copy every minute and writes it to its file; when `boot` changes it sends the last copy back
first. The workflow keeps the file between shifts in the Actions cache. If the worker is not running when the
server restarts, the board is back as soon as the next shift starts. Changing `HORDE_HMAC_KEY` makes every kept copy
unreadable (the keeper then keeps the server's new one).

### The replay contract with the game

The worker opens `BUILD_URL/index.html?replay=1&nopause=1` in a tab that has a browser context of its own, waits up to 180 s for `window.hordeReplayStart` to be a function, defines `window.hordeReplayResult = function (jsonString) {...}` and calls `window.hordeReplayStart(JSON.stringify({ seed, rules, log, until }))`. `until` is the claimed final tick: the game stops the replay one tick past it and answers `{ ok: false, error: 'the run went on past the claimed tick N' }`, so a claim that ends early is rejected after its own length of replay instead of the half hour of game a log can run on for (the game ends a replay by itself 54,000 ticks after the log's last order). A build older than the field ignores it; the budget still bounds it. The game replays as fast as it can and calls `window.hordeReplayResult(JSON.stringify({ ok, wave, tick, score, hash, waves: [{ wave, tick, hash, score }] }))`.

- `hordeReplayStart` may return at once and answer later, or work through the whole log before it returns: it is called from a timer task and the budget covers both.
- A replay the game cannot do is `{ ok: false }`, with an `error` text if it has one and nothing else needed. That, and a throw from `hordeReplayStart`, are a failed replay: the run is **rejected**.
- A good result must be complete and inside what the server takes: `wave` up to 100000, `tick` up to 2147483647, `score` up to 1e12, `hash` as described above. Anything else is "not judged".
- **The replay must not read anything kept from earlier visits** (PlayerPrefs, IndexedDB, localStorage: perks, settings, a saved run). The worker gives every replay empty storage, which hides such a read here; in a player's browser it would make an honest run fail its replay.
- No dialogs: an `alert()` blocks the page. The worker dismisses it and counts the run as not judged.

The worker compares each wave the player reported with the replay's (hash, tick, score; the first difference goes in the detail) and posts the replay's own final numbers. **Not judged**, posted with `judged: false`: no URL for the build, the page never offers `hordeReplayStart`, a dialog, a crash, no answer inside the budget, an answer that is no result. After any of these the worker kills its Chrome and starts a new one for the next run. Every wait on the page has a deadline, so a page that never stops working cannot hold the worker. One run at a time; one Chrome with a throwaway profile under the temp directory, removed when that Chrome goes, also when it dies by itself. A worker that has no Chrome takes no run.

`testkit/fakegame/` honours the same contract: `sim.mjs` is a small integer simulation, and both the page and the tests import that one file. `broken/`, `alert/`, `busy/` and `sticky/` are pages that break it in the ways above.

## Admin API

Header `Authorization: Bearer <HORDE_ADMIN_TOKEN>`; a token in the query string is not read. Every action is written to `admin_log`.

| Endpoint | What it does |
|---|---|
| `GET /api/admin/export?season=ID&format=csv\|json` | JSON: `{ season, final, unsettled: { pending: [run ids], stuck: [run ids] }, entries }`. `entries` is the verified top N: rank, full address, score, wave, run id, submitted and verified times, review, device and network hashes, `overlaps`: the other entries and waiting runs that share its device hash or its network, each with `shared: ['device', 'network']` saying which (a device hash alone is weak evidence), and `tickets`: `{ address, device, network }`, each `{ issued, submitted }`, the season's tickets for that address, device hash and network and how many were spent on a submit (the fishing report: many more issued than submitted is seeds thrown away or runs played side by side; on a shared network the network's numbers are everybody's). CSV: three more columns, `tickets_address`, `tickets_device`, `tickets_network`, as `N issued / M submitted`. **`final` is true only when the season is closed (ended or frozen), no run is waiting or stuck, and for a daily season its `finalAt` (the cut plus the three-hour ticket life) has passed; until then a replay can still change who is first. Do not pay from a list that is not final.** CSV: the entries, with `X-Horde-Final` and `X-Horde-Unsettled` (a count) as response headers |
| `POST /api/admin/ban { run, reason }` | Bans that run's device and network and takes its entry off the board |
| `POST /api/admin/ban { kind: 'device'\|'network'\|'address', value, reason }` | `value` is an address, or a device or network hash as the export and the flags show it |
| `POST /api/admin/review { run, verdict: 'ok'\|'remove'\|'retry', note }` | `ok` records the verdict; `remove` takes the run off the board or out of the queue; `retry` puts a stuck run back in the queue with its attempts at zero (`409 not_stuck` for any other run) |
| `POST /api/admin/season/freeze { season }` | No more tickets or submits for that season; the board stays readable. Runs already submitted are still replayed: see `final` |
| `GET /api/admin/flags` | Flags with the current strike count, whether the key is banned, `runStatus` of the run named, and for a flag on a device hash `networks`: how many networks its rejected runs came from (one hash from many networks may be many people, or somebody sending a rival's device string) |
| `POST /api/admin/season { id, name, startsAt, endsAt, boardSize? }` | A season by hand (see Seasons) |
| `POST /api/admin/build { build, state: 'active'\|'grace'\|'retired' }` | Move a build by hand |
| `POST /api/admin/restore { season, entries }` | Puts a saved board back by hand: `entries` as `export` gives them (run, address, score, wave, submittedAt, verifiedAt, review, device, network). Each goes back as a verified run; runs the server already holds are left alone. A past daily season the server lost is made again. The fallback when the board copy above is not running |

Example: `curl -H "Authorization: Bearer %HORDE_ADMIN_TOKEN%" "http://127.0.0.1:8787/api/admin/export?format=csv"`.

## Known limits

- A player at 2x or 3x can pause for as long as the speed saved inside the same wave, unseen by the server's clock. Closing that needs the speed changes in the order log and a check in the replay.
- Replay speed in headless Chrome (2026-12-10, the camera off in replays): about 650 ticks a second with a GPU, about 130 with SwiftShader. `REPLAY_MIN_TPS` (150 ticks a second) in `checks.mjs` sets the budget, so a SwiftShader worker is just under it on long runs and may time out: run the worker with a GPU and `HORDE_GL=hardware`.
- New sessions from one network share 6 tickets an hour (`HORDE_LIMIT_FRESH`). A network that is one carrier's whole address pool can still be kept at that limit by somebody on it; players known there for a day are not affected.
- The seed comes with the ticket. A player can throw bad seeds away, run several tickets at once from fresh cookies, or plan a seed offline with a bot and submit a legal log at a human pace. The replay cannot tell such a run from a played one; the export's `tickets` counts and `overlaps` are what show it.
- The order log of a verified or removed run is kept for good, and up to 3 MB each; only rejected runs lose theirs.
