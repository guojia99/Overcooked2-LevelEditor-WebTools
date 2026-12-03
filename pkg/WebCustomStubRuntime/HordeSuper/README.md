# HordeSuper Runtime

Scope: the `hordesuper` manifest feature enables `EntryPoint` to read the existing
`SpecificPseudoPrefabTag` on `Design/Horde Super/Config`. The value is
`HordeSuper|` followed by the URI-escaped complete mode DTO JSON. A missing/null
`hordeSuper` installs no HordeSuper patches. No Loader or release version changes.

The editor exporter maps both `HordeSuper|` and `HordeSuperDoor|` to
`hordesuper`, and refreshes the config carrier after strict preparation and
before feature collection. Exported levels activate only through that manifest
feature gate.

Super door wrappers are identified by `Service_Window_Super` names or the existing
`HordeSuperDoor|` tag. The runtime only reads these tags and never replaces other
tag uses. Marker-based identity survives author renaming on editor/game paths.

The native selected `PlayerCount` chooses the 1P-4P rules. Replacement events keep
their original list indices and spawn time lower bounds. Ordinally sorted rules
consume successive prefixes of that list. `superEnemyCount` is 0 for periodic
inheritance, -1 to disable, or a positive count **per bound door**. Each door's
reserved events stay in order, wait for native `Despawned`/`RemoveDead`, and use
`intervalSeconds` as the minimum interval between spawn starts. Events and free
doors are matched together so a blocked reserved event cannot reserve a different
door indefinitely. Ordinary events may still use super doors. Base wave menus,
intro/interwave timing, native enemy/entry arrays, food delivery and network
messages remain in use.

Each wave can additionally supply `doorQueues` entries with `doorPath`,
`normalCount`, `level2Count`, `superCount`, `intervalSeconds` and
`startTimeSeconds` (all counts/times nonnegative). A nonempty array is the complete
wave event plan, overrides periodic rules without stacking, and requires
`superEnemyCount=0`. Null/empty arrays retain the legacy contract. Any queued wave
causes the selected player configuration to use the replacement coroutine, even
without periodic rules; no queues and no rules leave native RunWaves untouched.
When every wave has explicit queues, unused `superDoorRules` are neither validated
nor compiled. If any wave uses the legacy plan, periodic rule validation remains
in force. Individual queue rows may contain all zero counts and emit no events;
the complete wave must still contain at least one event.

Queue compilation sorts paths ordinally and expands each door in normal, level2,
super order, with at most 256 total events. Native arrays use `unbread_a` bread
for tier 1 and `unbread_c` apple for tiers 2 and 3. Native and mirror spawn times
must equal `startTimeSeconds + doorIndex * intervalSeconds`. Runtime validates
prefab identity and recipe count from native HordeEnemy data. Every tier waits for its door's
previous complete despawn, the previous actual start plus interval, and its
planned time lower bound. Super events on ordinary doors are rejected before
template creation. An independent all-target wrapper-path map routes ordinary
doors while the super-only map retains enhancement identity.

Tier 1 uses the native single-dish bread, including its native attacks. Tier 2
uses the native two-dish apple. Tier 3 uses the existing configurable super apple
variant (defaults five dishes, scale 2, target/kitchen damage 90/14). For older
waves with all-apple native arrays, tier 1 resolves the bread from the loaded
DLC bundle. If unavailable, runtime logs a warning and retains the former
single-dish apple clone for that session. Slot order is native originals, an
optional tier 1 prefab for old waves, then super variants on super doors, using
at most 13 of 16 slots. Both peers need the updated runtime.

State logs use `Begin wave=... events=... normal=... level2=... super=...` and
`Tier spawned wave=... tier=... door=... recipeCount=... scale=... HP=... prefab=...` after
native spawn and Setup succeed. They are not frame logs. Nine-wave schedule
tests use the actual 45-row user table (four identical ordinary-door rows plus
one super-door row in each wave) and verify every door's tier counts, order,
planned times, intervals, full exit and late actual starts without catch-up
bursts. Event totals are `[17,22,29,31,35,43,54,67,65]` and dish totals are
`[19,29,41,38,47,64,78,100,145]`.

Preparation happens synchronously in the `MultiplayerController.ScanEntities`
prefix on both peers. Native spawn order provides a deterministic distinct prefab
order (maximum six). Each super door registers ordinary slots first, then any
additional tier 1 prefab, followed by the corresponding super variants.
Thus each door uses at most 13 of the native 16 prefab slots. Conflicting existing slots fail preparation visibly;
compatible existing prefix registrations/callbacks are preserved. Templates have
an inactive `DontDestroyOnLoad` parent tagged `NetworkStatic`, outside the active
scene scan. Their `activeSelf` stays true so vanilla spawning produces active
enemies without a separate activation patch. Variant data carries super identity
to both peers before native enemy synchronisers initialise.

Each super door owns a cloned native config shared only by its server/client
target synchronisers: default 300 HP and 450 full-repair cost. Shared level config
and ordinary door settings are untouched. The wrapper remains scale 1; the real
child is doubled once. Native movement compares squared distance to `r+r`, so
`m_targetRadius` is multiplied by 4 and the linear spawn radius by 2. Enemy scale
defaults to 2 with 5 recipes, 90 target damage and 14 kitchen damage. Attack
frequencies, including the apple's 10s target / 5s kitchen values, are inherited
from the original prefab. Native damage fields are integers, so floating DTO
damage values are rounded with `Mathf.RoundToInt`.

With `repairCost=0`, five additional scoped prefixes handle server/client
`CanInteract`, server begin/end interaction, and server repair updates. Only a
registered super door whose synchroniser references its owned config clone can
enter this branch. Damaged doors work with zero money on both peers; repair uses
the native speed, time layer, interactor count and threshold. Threshold and
release settlement clamp to maximum health, reset the accumulator, update
interaction suppression, and send the native `HordeTargetMessage.Health` without
calling `SpendMoney`. Ordinary and paid super doors retain native repair logic.

Repeated `Activate` calls from healing are idempotent for the same scene/payload.
Before scanning, a changed config replaces the old hooks; during a prepared or
active level it is retained until reload with one diagnostic. Malformed helpers
found by a later heal cannot tear down live registration/config state. Payload
decoding streams percent bytes through a strict UTF-8 decoder, including across
buffer boundaries, without depending on a single legacy `Uri.UnescapeDataString`
call for long helpers. Percent escapes are decoded once and `+` stays literal.

Scene cleanup removes only this feature's patches and registration suffixes,
restores live config references/geometry, destroys templates/config clones, and
invalidates pending wave coroutines. Pre-scan failures roll back preparation and
log the cause; they do not start a partially configured replacement scheduler.
An unexpected mid-wave exception logs once and suspends the coroutine until
restart/exit, avoiding duplicated events or falsely reporting level completion.

## Score Protocol

The nine waves total 363 enemies. Native `TeamScoreStats` encodes defeated enemies
in 8 bits (363 becomes 107), health in 8 bits, and each money field in 14 bits.
An activated `hordesuper` scene installs two owned prefixes that replace score
serialisation/deserialisation with four 32-bit values in native field order:
`TotalHealth`, `TotalMoneyEarned`, `TotalMoneySpent`, `TotalEnemiesDefeated`.
**Both host and client must install this updated runtime for this level.** Mixing
the extended and native score protocols is incompatible; there is no negotiation.

`ScoreCodec.cs` emits public static methods with an exact host
`ref TeamScoreStats __instance`, the actual target's BitStream parameter type,
and `ref bool __result` for deserialisation (set to true on success). IL uses
`ldfld`/`stfld` directly through the struct byref and calls the exact
`Write(uint, int)` / `ReadUInt32(int)` overloads with width 32. No host compile
reference or boxed struct writeback is required. The generated type is reused
only for the same score Type identity; a different assembly identity is rejected.
The production path uses Mono/.NET 3.5 `AppDomain.DefineDynamicAssembly`.

The generated `s_active` gate returns true immediately when disabled. Activation
enables it only after both patches are installed; scene cleanup disables it
before the existing owned-method list unpatches both methods. Missing/null
HordeSuper settings install neither prefix. Native constants and DLLs are unchanged.

## Offline Checks

From the repository root:

```sh
dotnet run --project Assets/WebCustomStubRuntime/HordeSuper/Checks~/Checks.csproj -- "$PWD"
dotnet build layout-editor/offline-check/WebCustomStubRuntime.Check.csproj --nologo --no-restore -v:q
```

The first command executes production scheduling/reflection/coroutine code with
managed doubles, including zero-wallet free repair, server-to-client health
delivery, native paid-door fallthrough, repeat activation and megabyte helper
decoding, then checks the local host DLL metadata with Cecil. Repair doubles
explicitly dispatch production prefixes around native-equivalent method bodies;
they do not exercise actual Harmony detours. The second
compiles the runtime source set as C# 4 / net35 with installed Unity references.
Score tests compile the unchanged read-only native `TeamScoreStats.cs`, reproduce
363 -> 107 with the original codec, then execute the production emitted IL through
strongly typed ref delegates. Roundtrips cover 255, 256, 363, 1000000 and signed
integer boundaries, all four fields, exact 128-bit consumption, successful result,
inactive native fallthrough, scene cleanup, and assembly-identity rejection.
Only BitStream transport is doubled for these executions; Cecil checks the actual
local host DLL's score fields and exact BitStream call signatures. The net8 managed
harness uses its equivalent `AssemblyBuilder.DefineDynamicAssembly` API; the
separate net35 build checks the production AppDomain API path.
Neither command runs Unity Play, actual Harmony detours, native prefab lifecycle,
network messages or an exported game bundle.

Remaining integration checks: validate the resource wrapper's actual 4x2
colliders/UI/spawn positions in Unity; serve all five meals and wait for complete
despawn; damage/repair a super and ordinary door together; compare host/client
entity fingerprints and prefab slot logs; enter/exit/restart on both peers; then
test staged dependency/level bundles. Native Horde wave messages also retain
their original limited wave-index bit width; this runtime does not widen protocol
fields for the editor's larger wave-count limit.
