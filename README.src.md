<!-- README schema v4.1 -->
<!--
  SOURCE of the store README (README schema v4.1, no pictures on the owner's word: screenshots/shots.json).
  Edit THIS file, then run:  python3 tools/fold.py --check-badges
  The fold forges HexiumDist/README.md from it. Never edit that output. Settings go through {{key ...}}, defaults through {{gen ...}}.
-->
# 🍜 NoodlesMcDoodles

{{rune ᚱ | NOODLESMCDOODLES | A FAST LINK SHOULD FEEL FAST | c9a227}}
{{badge VERSION | {{version}} | 8b1e1e}}
{{badge SERVER-SIDE | CLIENTS OPTIONAL | 1f4e79}}

| ⚡ **up to 256 KiB/s** | 🖥️ **Server-side** | 🎮 **Crossplay** | 🧯 **One switch** |
|:-:|:-:|:-:|:-:|
| per player, vanilla 150 | players need nothing | welcome, at vanilla rates | back to vanilla, live |

> *The ropes between the longhouses were tangled, and every message waited on the slowest runner. Untangle them, and each runner keeps his own pace.*

### Your connection is fast. Now the game is too.

In vanilla Valheim, the area you stand in is run by whichever player loaded it first, and every connection is held
to the same fixed send rate. Your view of the world is only as good as the slowest link running it.

NoodlesMcDoodles hands that job to your dedicated server and lets every player's connection run as fast as it can
take. Install it on the server and you're done: players without the mod get the benefit too.

---

{{rune ᛞ | NEW IN {{version}} | FAIR TO CROSSPLAY, LIGHT ON THE SERVER | 8b1e1e}}

**Crossplay players keep everything vanilla gives them, and the server does less for nothing.**

| You | It |
|---|---|
| **have crossplay friends who load slowly** | gives them vanilla's full 90 seconds and full send window. Earlier versions cut both short. |
| **stand near the same creatures as others** | now really hands calm creatures to the player with the best ping. Before, this setting never moved anything. A creature in a fight, carrying a rider or following someone stays where it is. |
| **have several players on at once** | sends to as many of them per tick as you set. A healthy server was mistaken for a struggling one and held back. |
| **edit the config while it runs** | always notices, within a few seconds. Edits from some editors and server panels used to be missed until a restart. |
| **switch features off** | leaves their busiest code out of the server entirely. Switch one back on and it loads at once, no restart. |

---

{{rune ᚾ | BEFORE YOU INSTALL | READ THIS | b8860b}}

| | If… | Then… |
|---|---|---|
| 🖥️ | you run a dedicated server | install it there. That's where the real work happens. |
| 👥 | your players don't install it | that's fine. Everything server-side still applies to them. |
| 🔄 | you're updating from an older version | just swap the DLL. Your config is upgraded on first start and the old file is kept as a backup. |
| 🧯 | something ever looks wrong | type `noodles disable` in the console. Everything is back to vanilla at once, no restart. |

---

{{rune ᛉ | I | THE SERVER RUNS THE WORLD | c9a227}}

**No more lag from the player who happened to get there first.**

| | |
|---|---|
| 🔹 **Server-run areas** | Creatures, builds, smelters, kilns, doors and terrain are run by the dedicated server. |
| 🔹 **Players keep what's theirs** | Your character, chests, carts, ships and items on the ground stay with the players handling them. |
| 🔹 **Best ping wins** | When players share an area, calm creatures the server doesn't run go to whoever has the best ping, not whoever arrived first. |
| 🔹 **Never mid-use** | A ship, cart, chest or smelter someone is using is never taken from them. |

<details>
<summary>📖 <b>Read the saga</b> — why the first player's connection matters</summary>

In vanilla, a zone belongs to the nearest connected player for as long as they're there. That player's game runs
everything in it and sends it to everyone else. If their connection is the slowest on the server, their upload
and their ping quietly become everyone else's lag. Raising send rates alone doesn't fix that.

With {{key ServerRunsWorld}} on, the server runs those areas itself. {{key Mode}} sets how much: `SharedFar` runs only areas
nobody is standing in, `FarOrShared` (the default) runs everything except what players handle directly, and `All`
also takes chests, carts, stands and ground items. Moving an object to the server only changes which machine sends
its updates; nothing a player sees happen to it changes.

</details>

---

{{rune ᛖ | II | EVERY PLAYER AT THEIR OWN SPEED | c9a227}}

**A fast connection isn't held to a slow one's pace.**

| | |
|---|---|
| 🔹 **Adaptive rate** | Each connection starts at vanilla's rate and climbs while it stays clean, up to {{key MaxSendRatePerPlayerKiB}}. |
| 🔹 **Backs off by itself** | Packet loss or a rising ping slows that one player down, and nobody else. |
| 🔹 **Deeper queues for far players** | A player far from the server can get the same throughput as a nearby one. |
| 🔹 **Smaller updates** | When both ends run the mod, world updates are compressed. |

<details>
<summary>📖 <b>Read the saga</b> — how the rate is chosen</summary>

Every second, the server reads Steam's own numbers for each connection: how much is delivered, the ping against
that player's recent best, and how much is waiting to be sent. A connection that's keeping up and has more to send
is raised; one that drops packets or whose ping swells is lowered. A server-wide cap ({{key ServerUploadLimitMiB}}) stops
the total from swamping your server's upload. With {{key ClientUploadBoost}}, a modded player's own upload gets the same
treatment, so everyone else sees them sooner.

</details>

---

{{rune ᛇ | III | EMPTY AREAS DON'T ROT | c9a227}}

**What you leave behind is still there when you come back.**

| | |
|---|---|
| 🔹 **No decay with nobody near** | Weather and structural damage pause in areas the server runs with no player in them. |
| 🔹 **No vanishing drops** | Dropped items don't despawn there. |
| 🔹 **No surprise fights** | Wildlife doesn't attack your tames or builds there. |
| 🔹 **Doors close** | Player-built doors left open are closed (keyed and dungeon doors never). |

---

{{rune ᚨ | IV | THE STATUS PANEL | c9a227}}

**Press F6 and see who runs the world around you.**

| | |
|---|---|
| 🔹 **Basic** | Who runs the objects near you (server, you, other players), your ping, upload, download and limits. |
| 🔹 **Detailed** | Your upload and download against their limits, who runs each of the nine zones around you, and this client's features. |
| 🔹 **Anywhere** | Works on any server, modded or vanilla. Drag to move, drag the corner to resize; it remembers where you left it. |

<details>
<summary>📖 <b>Read the saga</b> — the client extras</summary>

Installing the mod on your own game also shortens vanilla's 2-second guess when updates stall, so other players and
creatures stop sliding and snapping back sooner ({{key ShortExtrapolation}}). A smoother buffered mode exists too
({{key BufferedSmoothing}}), but it's off by default: it's smoother most of the time and worse than vanilla in the worst
case.

</details>

---

{{rune ᛃ | THE LEDGER | DEFAULTS AND LIMITS | 3d3d3d}}

**What you get out of the box.**

{{gen ledger}}

---

{{rune ᚠ | THE TOOLBOX | QUICK START · KEYS · HOW-TO | 1b1b1b | 8b1e1e | e8c35a}}

**First ten minutes:** install BepInExPack on the server → drop `NoodlesMcDoodles.dll` in `BepInEx/plugins/` → start the server. The defaults are already tuned.

| Key | | Command | |
|---|---|---|---|
| **F6** | status panel: Basic → Detailed → hidden | `noodles status` | what's on, what's off, and why |
| | | `noodles disable` / `enable` | everything to vanilla and back, no restart |
| | | `noodles clear <feature>` | turn a feature that switched itself off back on |

Commands work in the F5 console for server admins, or in the server console.

<details>
<summary>🛠️ <b>Players still lag?</b></summary>

Look for the server's status line in `BepInEx/LogOutput.log`:

`status: 3 players (2 modded) · sending 52 KiB/s · rate 150-256 KiB/s per player, 1 at vanilla · frame 33 ms avg / 298 ms max · …`

- Players at the top of the rate range while lagging → raise {{key MaxSendRatePerPlayerKiB}}.
- "sending" close to {{key ServerUploadLimitMiB}} → raise that, if your line can take it.
- A high frame max → the server itself is struggling, not the network.
- On a modded client, **F6 → Detailed** shows your own limits against what's actually in use.

</details>

<details>
<summary>🛠️ <b>Reporting a bug</b></summary>

Set `LogLevel = Verbose`, make it happen again, then send `BepInEx/LogOutput.log` and
`BepInEx/NoodlesMcDoodles/detail.log` on the Discord below. The detail log always holds what the main log leaves
out, and is capped at about 20 MB.

</details>

<details>
<summary>🛠️ <b>Uninstalling</b></summary>

Delete `NoodlesMcDoodles.dll` and restart. The mod never changes the world save format.

</details>

---

{{rune ᚷ | MULTIPLAYER | WHO NEEDS IT | 1f4e79}}

| Works with vanilla players | Needs it on the server | Needs it on both ends |
|---|---|---|
| Server-run areas, adaptive rates, empty-area care | Everything in chapters I to III | Compressed updates, the F6 download numbers |

Players with and without the mod can share a server. The F6 panel and the client extras also work on a vanilla
server. Players and servers on older versions of NoodlesMcDoodles still work together with this one.

---

{{rune ᛗ | COMPATIBILITY | PLAYS WELL | 2e5e3a}}

| Mod | How they get on |
|---|---|
| Mods that keep refusing the server's claims | The server falls back to running only empty areas until you run `noodles clear ModeQuarantine`. |
| Mods that hold items or doors on the server on purpose | ✅ Their refusals are respected and never trip the safety net. |
| LetItGrow | ✅ Both stay fully on. |
| Mods that use ServerSync | ✅ Rates are managed on the Steam connection underneath. |
| Crossplay (PlayFab) players | ✅ Welcome; their connection always keeps vanilla's own send limits and 90-second timeout. |

---

{{rune ᛚ | SETTINGS | ONE SHORT FILE | b8860b}}

Settings live in `BepInEx/config/wubarrk.noodlesmcdoodles.cfg`. Edit it while the server runs: most changes apply
within a few seconds. Expert tuning is in `wubarrk.noodlesmcdoodles.advanced.cfg`; you shouldn't need it.

<details>
<summary>🔒 <b>Server</b> — set on the server</summary>

| Section | Setting | What it does |
|---|---|---|
| 1 - General | {{key Enabled}} | Master switch. `false` = plain vanilla, at once. |
| 1 - General | {{key LogLevel}} | `Quiet`, `Normal` (a status line every 10 min) or `Verbose`. |
| 2 - Network | {{key MaxSendRatePerPlayerKiB}} | Top send rate per player, in KiB/s. Default 256 (vanilla is a fixed 150). |
| 2 - Network | {{key ServerUploadLimitMiB}} | Total the server sends to everyone, in MiB/s. Default 10. Keep it under your real upload. |
| 2 - Network | {{key AdaptiveRate}} | Climb while a link is clean, back off when it isn't. Off = everyone at the top rate. |
| 2 - Network | {{key CompressWorldSync}} | Compress updates to modded players. Sent to them from the server. |
| 3 - Server World | {{key ServerRunsWorld}} | The server runs the world instead of the first player there. |
| 3 - Server World | {{key Mode}} | `SharedFar`, `FarOrShared` (default) or `All`. See chapter I. |
| 3 - Server World | {{key BestPingOwnsSharedObjects}} | Calm creatures near several players go to the one with the best ping. |
| 3 - Server World | {{key ServerHoldsForFarPlayers}} | **Experimental.** When everyone near an object has a high ping, the server keeps it. |
| 3 - Server World | {{key PreserveEmptyAreas}} | No decay, despawns or fights where the server runs an empty area. |
| 3 - Server World | {{key DoorAutoClose}} | Close player-built doors left open. |
| 5 - Safety | {{key AutoStandDown}} | If the mod's own errors pile up, it switches itself off and says why. It never switches itself back on. |

</details>

<details>
<summary>🖥️ <b>Local</b> — your own game</summary>

| Section | Settings |
|---|---|
| 2 - Network | {{key ClientUploadBoost}} (faster upload of your own updates) |
| 4 - Client | {{key ShortExtrapolation}} · {{key BufferedSmoothing}} (experimental) · {{key PanelKey}} (F6) · {{key PanelShowOnStart}} · {{key PanelOpacity}} |

</details>

---

{{rune ᛟ | CREDITS | THANK YOU | 1b1b1b | c9a227 | 1b1b1b}}

**Needs:** BepInExPack Valheim · *Cooked up by Wubarrk.* · Bug reports and ideas are genuinely wanted: [Discord](https://discord.gg/GTTCnGS6Ym) · **License:** MIT, use, change and share freely, keep the copyright notice (`LICENSE.md`).

<details>
<summary>ᛟ <b>The runes on this page</b>: every banner is sealed with one</summary>

{{runes}}

</details>
