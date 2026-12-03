# Horde Super: real Unity bridge acceptance

Executed 2026-11-20 across the persistence, native Play, and nine-wave
preparation sessions documented below. Latest first-wave native Play acceptance
completed at 14:20 UTC (22:20 VM local, UTC+08:00).
Bridge: `http://10.211.55.3:8765`; Unity 2017.4.8f1 in Parallels Windows 11.

Current result: REST persistence, layout identity, carrier, API reload/readback,
and over-allocation rejection passed. Two earlier real native Unity Play
sessions reached HordeSuper activation/preparation and InLevel, with visual
and SDK limitations recorded below. The retained QA is now FOUR ordinary doors
plus ONE super door and NINE identical waves for all 1P-4P configurations;
all queues and compiled arrays were verified. After the main agent's runtime
refresh/start notice, real native Play passed the requested first-wave check:
17 events (normal 15, level2 2, super 0), five unique tier1 spawns with actual
recipeCount=1, ordinary target MaxHealth 100 and super target MaxHealth 300.
No activation/preparation or score serialization error was observed in that
session. Play was stopped promptly; QA is clean in Edit mode with Play/Pause
neutral and all four nine-wave configs retained unchanged.
No full nine-wave clear, export, game deployment, or multiplayer is certified.
HTTP MCP schema was checked live; saves use REST, not HTTP MCP tools/call.

## Safety and scope

- Read `.opencode/AGENTS.md`, architecture and CustomStub skills, backend docs,
  Horde/Dynamic mode guide, MCP scene and native-mode contracts before writes.
  Root `AGENTS.md` and a nested `layout-editor/**/AGENTS.md` were not present.
- First live request was read-only `GET /api/mcp/tools`. It advertised the new
  `hordeSuper`, per-player `superDoorRules`, and per-wave `superEnemyCount` schema.
  No compile, refresh, build, version bump, or export request was made.
- Before any write, used `GET /api/scene/layout` WITHOUT `assetPath`, then
  `GET /api/env/status`. Active scene was
  `Assets/LevelSets/web_tester2/scenes/webtest_horde1.unity`, 568 items, one floor.
  Neither response exposes dirty state.
- Used `prlctl exec ... --current-user powershell.exe` and Windows UI Automation
  read-only enumeration to identify the live Unity window. Non-interactive
  process `MainWindowTitle` was blank; it was not treated as clean evidence.
- Captured the VM display and extracted Hierarchy text with the OCR tool.
  Immediately before level creation, the full Hierarchy showed exactly one
  loaded scene header, `webtest_horde1`, with no dirty `*`, no modal, and inactive
  Play controls. Rechecked after set creation and before opening the QA scene.
  No save keystroke, menu invocation, arbitrary editor execution, or forced save
  of the existing user scene was used.
- `CreateLevel` does auto-save dirty scenes. Creation was allowed only after
  those read-only clean checks. `logs/layout_editor.log` records QA OpenScene,
  ValidateScene, SaveScene, and RestoreSceneManagerSetup with `sceneCount=1`.
  The AutoSave entries found in that log were earlier activity at 14:50 and
  15:26 local, outside this QA execution.
- All scene/config POST targets belong to the newly created QA set. `LevelSets`
  files were only read locally; all asset creation and saves went through Unity
  HTTP. Production source and release artifacts were not edited by this agent.
  Pre-existing worktree changes were left in place.

## Created QA assets

Set: `qa_hordesuper_20261120_1056`.

Level: `horde_super_qa`, native mode `Horde`.

Actual paths were discovered from the level-list GET, not assumed by the client:

```text
Assets/LevelSets/qa_hordesuper_20261120_1056/data/horde_super_qa/LevelInfo_horde_super_qa.asset
Assets/LevelSets/qa_hordesuper_20261120_1056/scenes/horde_super_qa.unity
```

Pre-create set list had ten sets and no matching QA name. QA level list was
empty immediately before `POST /api/level/create`. Post-create list contains
exactly one level, `gameMode=Horde`, `hasScene=true`.

Creation defaults read back: `kitchenHealth=200`; four player configurations,
two waves each, each wave containing exactly three apples at `[0,0,0]`.
Apple identity came from the live enemy directory:
`unbread_c`, GUID `665f525a4078ed6419ad063d67556adc`.

## Actual HTTP execution

Times are UTC on 2026-11-20. A time is request start unless marked completion.
Repeated schema/list/readback GETs are grouped; every listed request was actually
executed against the live Unity bridge, not a mock.

| Time | Method and route | Actual response / readback |
| --- | --- | --- |
| Before 10:55 | GET `/api/mcp/tools` | 200, all three extension schema fields present |
| Before 10:55 | GET `/api/scene/layout` without query | 200, existing user scene identified, no dirty field |
| Before 10:55 | GET `/api/env/status` | 200, schemaVersion 12, no dirty field |
| 10:55:49.692 | GET `/api/mcp/tools` | 200, new schema asserted by script |
| 10:55:49.717 | GET `/api/scene/layout` without query | 200, original user scene, 568 items |
| 10:55:50.089 | GET `/api/env/status` | 200, gameBundles true, gameBundleCount 468 |
| 10:55:50.214 | GET `/api/health` | 200, ok true, schemaVersion 12 |
| 10:55:50.225 | GET `/api/sets` | 200, QA name absent |
| 10:55:50.358 | GET original user's `/api/level/mode-config` | 200, read-only baseline retained |
| 10:56:00.915 | GET `/api/sets` | 200, duplicate-name check passed |
| 10:56:00.970 | POST `/api/set/create` | 200, `{"ok":true}` |
| 10:56:09.528 | GET `/api/sets` | 200, new QA set exactly once, levelCount 0 |
| 10:56:13.742 | GET `/api/scene/layout` without query | 200, original user layout hash unchanged |
| 10:57:22.129 | GET QA `/levels` | 200, `{"levels":[]}` |
| 10:57:22.206 | POST `/api/level/create` | 200, `{"ok":true}`; returned by 10:58:38 |
| 10:58:38.046 | GET QA `/levels` | 200, one Horde level and actual paths |
| 10:58:45.619 | GET QA `/api/level/mode-config` | 200, creation defaults verified |
| 10:59:32.449 | GET QA `/api/scene/layout?assetPath=...` | 200, 22 items, three ordinary Horde doors |
| 10:59:35.954 | POST `/api/scene/layout?snap=0.01` | 200, `{"ok":true,"warnings":[]}` |
| 10:59:50.554 | GET QA layout | 200, 23 items, one super door, three ordinary doors |
| 11:00:09.253 | POST `/api/level/mode-config` | 200, `{"ok":true}` |
| 11:00:10.736 | GET QA mode-config | 200, full writable DTO equals submitted DTO |
| 11:00:22.227 | POST `/api/scene/layout?snap=0.01` | 200, `{"ok":true,"warnings":[]}`; rebake/save carrier |
| 11:00:28.314 | GET QA layout | 200, super door identity and 4x2 preserved |
| 11:00:45.938 | POST mode-config, invalid rule count 4 | 400, exact error below |
| 11:00:46.035/46.141 | GET QA mode-config and layout | 200, both complete responses identical to pre-rejection |
| 11:01:10.573 | POST `/api/reload` with `{}` | 200, `{"ok":true}` |
| 11:01:13.847/18.218 | GET QA mode-config and layout | 200, mode and door identity preserved |
| 11:02:25.515/25.607 | GET QA mode-config and layout | 200; disk sidecar/carrier audit also passed |
| 11:02:32.883 | POST mode-config, invalid first-wave override 4 | 400, exact error below |
| 11:02:32.979/33.060 | GET QA mode-config and layout | 200, both unchanged; all 69 QA disk files unchanged |
| 11:02:49 | GET health and original user's mode-config | 200, health ok; user's complete mode response hash unchanged |
| 11:05:26-27 | GET tools, active layout without query, QA list, mode and layout; read-only disk audit | All 200; final script guard and carrier audit passed, hashes unchanged |

No failed or uncertain write was retried. Two intentional negative POSTs test
different fields: periodic rule count and per-wave override.

## Door and configuration evidence

The new door was deep-cloned from the QA template's real ordinary door:
`Design/Counters/Service_Window (2)`, prefab GUID
`23525467a89357149ac283bdbeb11d1e`.

Retained the complete layout document and all ordinary door stub fields,
including plate-return references and UI offsets. Replaced prefab GUID/path,
created a unique hierarchy/name and `new:hordesuper:20261120_1056` instance ID,
set its catalog footprint to 4x2, and moved the clone +7.2 on X to distinguish it.
No ordinary door was removed. Original top-level layout structures were retained.

GET after both writes and reload returned:

```json
{
  "instanceId": "u:-809138",
  "hierarchyPath": "Design/Counters/QA_Service_Window_Super",
  "prefabGuid": "f61688d8194ca56e88ab50cf69868bce",
  "prefabAssetPath": "Assets/commonW6/prefabs/horde/Service_Window_Super.prefab",
  "footprint": { "cellsX": 4, "cellsZ": 2 },
  "localScale": { "x": 1, "y": 1, "z": 1 }
}
```

Saved explicit `hordeSuper`:

```json
{
  "targetHealth": 300,
  "repairCost": 450,
  "recipeCount": 5,
  "scale": 2,
  "targetDamage": 90,
  "kitchenDamage": 14
}
```

1P `superDoorRules`:

```json
[
  {
    "doorPath": "Design/Counters/QA_Service_Window_Super",
    "firstWave": 1,
    "everyNWaves": 2,
    "count": 2,
    "intervalSeconds": 0
  }
]
```

2P-4P rules remain empty. Four configurations retain two waves each; every wave
has exactly three copies of the apple GUID, `spawnTimes=[0,0,0]`, and
`superEnemyCount=0`. Wave IDs, menu recipe GUIDs and intervalSeconds=5 remain.

Local disk audit is read-only. It asserted that the saved scene references the
super prefab, that its inherited `HordeSuperDoor|` marker exists in that prefab,
and that the serialized helper's parent chain is exactly
`Design/Horde Super/Config`. Exactly one `HordeSuper|` tag was found. URL-decoded
tag JSON and saved sidecar each matched all writable fields of the live GET.
The helper is not an exported layout item, so layout `carriers:[]` alone is not
used as proof of a missing tag. Door-tag evidence is inherited prefab data;
it was not exposed directly as a layout JSON tag field.

## Negative saves and unchanged evidence

Both intentionally invalid requests returned HTTP 400:

```json
{"error":"1P 第 1 波超级敌人需要替换 4 个事件，原有事件只有 3 个；不能增加或截断事件。"}
```

First request changed only the 1P rule count from 2 to 4. Second changed only
1P wave 1 `superEnemyCount` from 0 to 4. Neither was corrected and resubmitted.
After each, complete mode and layout responses were deep-equal to their own
pre-request baselines. The second also compared the filenames and SHA-256 of
every file in the QA set directory, including scene, sidecar, SOs, and metadata:
69 files, zero changes.

Hashes below use SHA-256 of `JSON.stringify(parsedResponse)` unless labeled as
file bytes or disk snapshot. They are evidence from actual execution output.

| Evidence | SHA-256 |
| --- | --- |
| Live tools response | `480b5c51baf1cb059526735203fa8dd0ee2929c608e443b563ca035f64910ece` |
| Live mode-save input schema | `ba99c4951c45a8ac0e5764713cd5510d8d7ea5c33cb243178a1d530d49d0e3bf` |
| Original user layout, initial and after QA set creation | `24dc9e4fce81755ab3f4129f783b9459b26d1aa948a58d1caafeb1fdb46fe0f8` |
| Original user's mode-config, before and final | `2826e4caac95f31ec31a58b4fbed85d5b5cc01ffa816d268e8564be643f85174` |
| New level creation-default mode response | `948e10ff908ede1f6ad5ade074ebf8732ca29365ddd66ae0bca621ec79a742dd` |
| Successful mode-save request | `b2918e1ba675d1fedda7eeb58efab9a9b0cba560b2b079da3a8af6739a3de186` |
| Final mode response, before/after both rejections and reload | `3decd2162d69bafb193cef92b02490c1c9d78f7f8a9eaf9f4da2521cd74d7281` |
| Final layout response, before/after both rejections and reload | `c8e541a4ed7260482501fb9204f457fe5f1fc6c65085a1eec8d3815ef0f41446` |
| Invalid periodic count request | `5889e9b11ad59344778d191908d63c1b2b1ecd95b2d33d54eff7ee33b99059b6` |
| Invalid wave override request | `f20e6e624258339b471cd320aef853f2fbdb4c42a92b65e2d7d01e600205093b` |
| Both rejection responses | `385f281edd016a9ffb64525b4340e4f0791824d65c6659e8c70ceedf2de0fc69` |
| Saved scene file bytes | `0a4664450a2f174e812d79fadba9b9bd8a14607043738a03315a230ba56cc1a4` |
| Super prefab file bytes, read-only | `dd7d4e25d22a5dc20715ab3508095228179d67614893d3790c42d1c7285ad924` |
| QA directory file-hash snapshot | `8fb9abb0c4a885bb6607cdd31df1ef581fa1abdac9f4bab1fcf659b7fcb6eba0` |

## Limits and final state

- `/api/reload` invokes the existing pseudo-asset reload. Readback passed, but
  this is NOT claimed as a full close/reopen of the scene from disk. Disk bytes
  and carrier were separately verified read-only. This distinction is explicit
  in the script output as `diskReopen:false`.
- During this initial persistence phase, no Play was attempted. The later native
  Play sessions are recorded below; no invented endpoint or Editor injection
  was used in any phase.
- Three screenshots showed six pre-existing Console errors, including
  `The AssetBundle 'Windows' can't be loaded because another AssetBundle with
  the same files is already loaded.` Final visible error count was still six.
  This report does not certify a clean Console or validate runtime behavior.
- Final visible loaded scene is the saved `horde_super_qa`, with no dirty star
  in the Hierarchy and no modal. The original user scene was not saved for QA.
  Its final complete mode GET still matches the initial response hash.
- QA assets are retained for further testing. No existing QA set was reused.

## Verification script

`verify-live.mjs` was created with `apply_patch` and actually executed for
`probe`, `create-set`, `create-level`, `place-door`, `save-mode`, `reject-excess`,
`reload`, `audit-disk`, and `reject-override` actions. All completed with exit 0.
It logs actual HTTP statuses, timestamps, response summaries and hashes to
stdout; it does not write asset files. Disk audits only read QA files.
The final script also refuses save/reload/audit actions if a different scene is
active, preventing an accidental scene switch when rerunning an audit.
`node --check` and `git diff --no-index --check /dev/null <file>` passed for the
script and report as applicable. The final `audit-disk` run exited 0 and retained
the same 69-file snapshot hash.

Creation and placement actions require an explicit
`all-loaded-scenes-clean` argument. That argument records an external safety
check; the script cannot establish dirty state itself. Never supply it without
a fresh read-only check of ALL loaded scenes. Do not rerun creation on an
existing QA name or replay a timed-out POST. Read lists/config/layout first.

Read-only follow-up:

```sh
node layout-editor/reports/horde-super/verify-live.mjs audit-disk qa_hordesuper_20261120_1056
```

Negative-save follow-up, writes only an intentionally rejected QA request:

```sh
node layout-editor/reports/horde-super/verify-live.mjs reject-override qa_hordesuper_20261120_1056
```

## Appended: actual native Unity Play verification

Executed 2026-11-20 19:06-19:26 VM local time (UTC+08:00), following explicit
authorization to use the native Unity UI. This section supersedes the earlier
statement that Play was not attempted. It does not turn unobserved gameplay
properties into passing checks.

### Outcome

PARTIAL PASS: two real Unity Play sessions reached `RunKitchen/InLevel` with
successful HordeSuper activation and pre-scan preparation. Both sessions were
stopped and their existing log capture confirmed return to Edit mode. No
HordeSuper activation failure, pre-scan preparation failure, or wave-coroutine
failure message was found in either session log. Second session has no
`[Error]` or `[Exception]` entries. First session has the unrelated-looking
outro errors quoted below; their causal relationship was not established.

NOT VERIFIED: two super apples actually appearing at the super door, relative
2x enemy model scale, live initial door health 300, feeding five orders, repair,
and damage values. We did not inspect these values through injected editor
code. A config/default or a `Prepared` message is not substituted for them.

### Preconditions and UI method

19:06:44 GET `/api/scene/layout` without assetPath returned this QA scene,
23 items, one 4x2 super door at `(12,0,2.3999999)` and three ordinary doors.
GET `/api/set/stub/status?set=qa_hordesuper_20261120_1056` returned:

```json
{"ok":true,"configured":true,"drifted":false,"dllState":"fresh","asmName":"WebCustomStubRuntime"}
```

VM has three displays. Initial Parallels captures missed Unity; Windows UI
Automation located its actual `UnityContainerWndClass` window, process 2948,
HWND 1246798. Moving/resizing the native window made the Hierarchy capturable.
OCR of `horde-super-before-play-hierarchy.png` in the pre-approved temporary
directory transcribed `horde_super_qa` without a dirty star; only that scene
header was visible, and there was no modal. Play controls were neutral.

19:11:26 attempted WScript AppActivate + Ctrl+P. This did not enter Play:
there was no new Play log, and native Edit/Play menu state remained unchecked.
It is recorded as an unsuccessful keyboard attempt, not a Play success.
The external command terminal reclaimed focus.

Read-only Win32 menu enumeration identified the existing native
`Edit/Play\tCtrl+P` menu item, command ID 50000. At 19:13:28.966 posted
WM_COMMAND 50000 to that Unity window. This is native menu interaction; no
Editor code injection, added API, custom MenuItem, or arbitrary execution
endpoint was used. Entering Play generated the existing capture file:

```text
logs/playmode_20261120_191328.log
```

The menu check bits later proved stale while the menu had not been opened;
they were not used to deny the positive runtime log evidence. Windows
`System.Drawing.Graphics.CopyFromScreen` produced the usable screenshot
`play-native-screen.png`, whose analysis confirmed blue Play controls and the
`HORDE SUPER QA` game banner with the Onion King. No enemy or health value was
visible in that late frame; it appears to show the outro/title-style UI.
An external terminal partially occludes the screen. Other Parallels Play
captures were black, and later image analysis calls repeatedly timed out.
Screenshots remain evidence artifacts, not assertions that monsters/HP passed.

### Session 1: original configuration

Original saved data has only a 1P super-door rule. This editor host actually
selected the native 4P variant during Play. Read-only source inspection explains
the selection: `Assets/Scripts/LevelEditor/PseudoPrefabManager.cs:104` calls
`GetSceneVarient(4)` when initializing the editor session. That source was not
modified. The runtime correctly reported the actual selected variant:

```text
19:13:46.585 [Log] [19:13:46.584][Stub:WebCustomStubRuntime] [HordeSuper] Config activated; native menu, timing and network messages retained
19:13:52.089 [Log] [19:13:52.087][Stub:WebCustomStubRuntime] [HordeSuper] Prepared before scan: 4P, super doors=1, prefabs=1+1, template root excluded from scan
19:13:56.248 [Log] [flow-probe] t=21.1s | server=RunKitchen client=InLevel | loaderMgr=started=(no-field) conn=Complete | users=1[InLevel] | chefs=2(child=2,active=2) | scan=idle/idle entities=38 | serverFlow=MISSING clientFlow=MISSING | session=horde_super_qa
19:13:58.273 [Log] [flow-probe] t=23.1s | server=RunKitchen client=InLevel | loaderMgr=started=(no-field) conn=Complete | users=1[InLevel] | chefs=2(child=2,active=2) | scan=idle/idle entities=41 | serverFlow=MISSING clientFlow=MISSING | session=horde_super_qa
```

`serverFlow=MISSING/clientFlow=MISSING` are the probe's own diagnostics; this
report does not silently remove them. They coexist with RunKitchen/InLevel and
the separate HordeSuper preparation success log.

At 19:17:37.744 native Play menu command stopped the session. Log lines 2337
and 3163 respectively record `退出 Play 模式` and
`回到编辑模式，日志捕获结束`.

### Session 2: temporary QA-only 4P rule

To exercise the rule under the editor's actual selected variant, while outside
Play, copied the existing 1P rule into QA `hordeConfigs[3].superDoorRules`.
No other player, wave, position, or user level was changed.

| UTC time | Actual HTTP operation | Result |
| --- | --- | --- |
| 11:18:36.100 | POST QA `/api/level/mode-config` | 200 ok; temporary 4P rule |
| 11:18:38.033 | GET QA mode-config | 200, full submitted config equal |
| 11:18:49.134 | POST QA `/api/scene/layout?snap=0.01` | 200, warnings empty; carrier saved |
| 11:25:28.069 | POST QA `/api/level/mode-config` | 200 ok; 4P rules restored to empty |
| 11:25:30.144 | GET QA mode-config | 200, original pre-Play response hash restored |
| 11:25:30.448 | POST QA layout | 200, warnings empty; original carrier rebaked |
| 11:26:09-10 | GET layout/mode and read-only disk audit | Passed; all baseline hashes restored |

Temporary mode response hash:
`6928c11c5c8d0c03930d5a09c062d95882486da4eb8b045b97a15011f2f1dec5`.
Temporary save request hash:
`9913ae78fda2d8ac8493b5573711dcb5550820dbe33ca645d3ff05cfc35f7485`.

19:19:12.280 native Edit/Play began session 2. Existing capture:

```text
logs/playmode_20261120_191912.log
```

Actual session evidence:

```text
19:19:29.083 [Log] [19:19:29.082][Stub:WebCustomStubRuntime] [HordeSuper] Config activated; native menu, timing and network messages retained
19:19:34.426 [Log] [19:19:34.425][Stub:WebCustomStubRuntime] [HordeSuper] Prepared before scan: 4P, super doors=1, prefabs=1+1, template root excluded from scan
19:19:38.450 [Log] [flow-probe] t=23.0s | server=RunKitchen client=InLevel | loaderMgr=started=(no-field) conn=Complete | users=1[InLevel] | chefs=2(child=2,active=2) | scan=idle/idle entities=38 | serverFlow=MISSING clientFlow=MISSING | session=horde_super_qa
19:19:40.498 [Log] [flow-probe] t=25.0s | server=RunKitchen client=InLevel | loaderMgr=started=(no-field) conn=Complete | users=1[InLevel] | chefs=2(child=2,active=2) | scan=idle/idle entities=40 | serverFlow=MISSING clientFlow=MISSING | session=horde_super_qa
```

Native Pause was posted at approximately 19:21:02 to retain the scene while
image analysis was unavailable. Later heartbeats continued reporting InLevel;
these alone do not prove unpaused simulation. Native Play/Stop at
19:23:38.211 ended the session. Log lines 2251 and 3077 confirm exit and return
to Edit mode. The restore command initially timed out at its first schema GET,
before any POST. Both VM localhost and host health recovered; then a fresh
read confirmed the temporary config and one restore POST was made successfully.

### Exact SDK/reflection feedback for the main agent

Both real sessions reported the same warning, not a mock/test substitute:

```text
[GameApi] 反射自检: 383 项中 7 项未命中: ServerPrepHandlePlacementMethod, PilotRigidbodyMotionProperty, GridNearestPositionMethod, TriggerTimerCookingUiField, ClientInteractableCanInteractMethod, ServerInteractableCanInteractMethod, ServerSessionInteractableCanInteractMethod
```

Stack from session 1, lines 2202-2207:

```text
UnityEngine.Debug:LogWarning(Object)
CustomStub.StubLog:Bridge(String, Boolean) (at Assets/WebCustomStubRuntime/core/StubLog.cs:190)
CustomStub.StubLog:LogWarn(String) (at Assets/WebCustomStubRuntime/core/StubLog.cs:121)
CustomStub.GameApi:DumpReflectionSelfCheck() (at Assets/WebCustomStubRuntime/core/GameApi.cs:1855)
CustomStub.EntryPoint:Install() (at Assets/WebCustomStubRuntime/core/EntryPoint.cs:547)
CustomStub.EntryPoint:AutoInstall() (at Assets/WebCustomStubRuntime/core/EntryPoint.cs:475)
```

Both also reported namespace fallback hits:

```text
[GameApi] 以下类型靠【简单名暴力扫描】兜底命中（请把命名空间补进 NamespaceCandidates）: InteractionObjects→PlayerControls+InteractionObjects, PostProcessingBehaviour→UnityEngine.PostProcessing.PostProcessingBehaviour
```

This warning's self-check call is at `GameApi.cs:1858`. None of these runtime
source files was changed in this QA task.

### Other actual warnings/errors

Both logs contain existing-asset missing-script warnings during
`LayoutEditorDependencyRepair.LoadSharedBundlesPostfix` /
`EditorUtility.CollectDependencies`, naming examples `PFX_Dash_Impact`,
`PFX_Catch_01`, `stars`, `RespawnCounterUI`, and `ChefModelTemplate`.
They are not hidden by the HordeSuper success messages.

Session 1 outro errors (session log lines 2319-2328):

```text
19:17:02.804 [Error] Material doesn't have a texture property '_MainTex'
UnityEngine.Canvas:SendWillRenderCanvases()
19:17:03.818 [Exception] NullReferenceException: Object reference not set to an instance of an object
AssetBundles.AssetBundleManager.RemapVariantName (System.String assetBundleName) (at Assets/Scripts/Assembly-CSharp/AssetBundles/AssetBundleManager.cs:206)
AssetBundles.AssetBundleManager.LoadLevel (System.String assetBundleName, System.String levelName, Boolean isAdditive) (at Assets/Scripts/Assembly-CSharp/AssetBundles/AssetBundleManager.cs:374)
LoadingScreenFlow+<LoadScene>c__AnonStorey0.<>m__0 () (at Assets/Scripts/Assembly-CSharp/LoadingScreenFlow.cs:114)
ScreenTransitionManager+<TransitionUp>c__Iterator0.MoveNext () (at Assets/Scripts/Assembly-CSharp/ScreenTransitionManager.cs:211)
ScreenTransitionManager.Update () (at Assets/Scripts/Assembly-CSharp/ScreenTransitionManager.cs:117)
```

The globally installed JiaMap callbacks also ran on this non-JiaMap scene:
session 1 lines 2187-2196 report `存档读取异常: Argument cannot be null.
Parameter name: path1`; line 2229 reports a Play debug save to
`jiamap_saves/editor_play_progress.txt`. This is observed automatic existing
runtime behavior, not a save initiated or a file edited by this QA agent.
No attempt was made to repair unrelated source or roll back that runtime file.

### Final state and saved evidence

Both sessions ended in Edit mode. GET still identifies this QA scene.
Temporary 4P settings are removed, 1P original rule remains. The 19:26 read-only
audit confirms the same complete mode/layout hashes, same scene bytes, and
same 69-file QA snapshot hash as before any Play. Staging status remains fresh.
No layout repositioning, export, build, release version edit, new API, or
user-level write was performed.

Evidence screenshots in this report directory:

- `play-native-screen.png`: session 1 late frame, visually confirmed active
  Play and QA game banner; not usable for monster/health claims.
- `play-4p-early.png`: native capture at 19:19:40; retained, but image analysis
  timed out, so no monster/HP assertion is based on it.
- `play-4p-paused.png`: native capture at 19:21:03 after Pause request; retained,
  image analysis unavailable.
- `after-play-edit.png`: final native capture after restoration; logs and HTTP
  independently confirm Edit return and original QA state.

The existing HTTP verification script gained only two bounded QA actions,
`play-4p-rule` and `restore-4p-rule`, to apply and undo the temporary config.
They do not execute Editor code or enter Play; their `playExecuted:false`
output describes those HTTP commands, not the separate native UI sessions.

### Final follow-up observations (19:27-19:30)

Image analysis eventually succeeded on the retained `play-4p-early.png`:
visible scene props, wooden/lattice structures and two chefs, but no clearly
identifiable apple enemy, numeric health, or wave HUD. The analyst described a
pressed Pause control in that frame. Consequently even the early frame does
not substantiate monster count, 2x scale, or HP 300. The native screenshot
timestamp is established by the capture command output, not text within the
image. The earlier image-service timeouts are retained in this report as part
of the actual workflow; this later observation supersedes "unavailable" for
that specific early frame only.

Analysis of `after-play-edit.png` confirmed Play neutral, scene header
`horde_super_qa` without dirty star and no save dialog. Pause was still pressed
after leaving Play. At 19:29:03.549 posted the existing native Edit/Pause command
50001 once to clear that retained UI toggle in Edit mode. Saved final capture
`after-play-unpaused-edit.png` at 19:29:18; its analysis request timed out, so
the unpressed Pause appearance is not visually certified. No further Play
command was sent, and both completed Play logs independently retain their
return-to-Edit markers.

At 19:27:27, a final read-only GET of the original user's mode config returned
200 and the same original SHA-256
`2826e4caac95f31ec31a58b4fbed85d5b5cc01ffa816d268e8564be643f85174`.
Final script syntax and report whitespace checks passed. Production source
and release versions were not modified.

## Appended: retained nine-wave QA preparation, 22:00-22:08

State at the end of this preparation phase: HTTP save and verification COMPLETE;
nine-wave runtime Play was pending the main agent's start notification. The
subsequent actual first-wave Play is recorded in the next appended section.
Earlier two-wave Play results are historical and
are not presented as proof of the new queue runtime behavior or 363-kill limit.

### Baseline, refresh, and production preset

At 14:00-14:01 UTC, read-only GETs confirmed the active QA and exact prior
layout/config hashes, with three ordinary doors and one super door. No foreign
scene switch or content drift was found. Runtime staging initially read
`stale`; online tools still lacked `doorQueues`.

The new bounded HTTP client `verify-nine-wave.mjs` uses the SAME loading method
as `web/tests/horde-super.test.mjs`: TypeScript `transpileModule` to CommonJS,
then a local Node VM context. It loads and executes the actual frontend
`web/src/hordeModeLogic.ts` `nineWaveHordePreset`, `sceneHordeDoors`,
`compileHordeDoorQueues`, and default settings. This is local client code, not
Unity/Editor injection. No handwritten alternative preset table is used.

Frontend source SHA-256 at execution:
`e81f0a4470f188d60ddedeaabc5cfa72d3b4a7f40f291d655e4940961a8ab33d`.
`node --test layout-editor/web/tests/horde-super.test.mjs` passed 15/15,
including the production nine-wave exact totals and timing test.

Authorized refresh: initial curl POST `/api/compile` without a body received
`Length Required` from HTTP.sys and did not reach the bridge handler. Retried
with explicit JSON `{}` body; response `{"ok":true,"reloading":true}`.
Only this one accepted refresh request was sent. Bounded read-only polling
observed old schema, temporary timeouts, then health recovery. At
14:03:33.553 UTC, live tools advertised `doorQueues` and all six required row
fields. No data POST was sent before that schema confirmation.

After minimizing the external terminal, the 22:04:39 native screen capture
`nine-wave-before-save-visible.png` showed the sole QA scene header without a
dirty star, neutral Play control, and no modal. Pause appeared highlighted;
no runtime Play was initiated or assumed from that UI state.

### Fourth ordinary door

At 14:05:49.096 UTC, layout POST returned 200 with `warnings:[]`. The entire
existing layout was preserved and one ordinary door was deep-cloned from
`Design/Counters/Service_Window`. New identity:

```text
instanceId request: new:horde-nine-wave:20261120_fourth
instanceId readback: u:-1109316
hierarchyPath: Design/Counters/QA_Service_Window_Fourth
prefabGuid: 23525467a89357149ac283bdbeb11d1e
position: (-4.7999997, 0, 2.3999999)
footprint: 2x1
```

GET 14:05:56.262 confirmed 24 items, four ordinary doors and one super door.
The clone's complete `servingStation` equals its source, including
`plateReturnInstanceId=u:-793644`, `plateReturnInstanceIds=[u:-793644]`,
`orderUIOffset=(0,1.5,0)`, and `healthUIOffset=(0,0,0)`; scale also preserved.

Actual ordinary bindings in ordinal order:

```text
Design/Counters/QA_Service_Window_Fourth
Design/Counters/Service_Window
Design/Counters/Service_Window (1)
Design/Counters/Service_Window (2)
```

Super binding: `Design/Counters/QA_Service_Window_Super`.

### Nine-wave POST and readbacks

Inherited every wave's menu from the original QA first wave:
`["5f0dafdeee03521408c2363448b9fd98"]`. Used frontend preset's default inter-wave
interval 5 seconds; per-door intervals are the production preset values below.
`hordeSuper` is the explicit six-field default, all `superEnemyCount=0`, and
periodic `superDoorRules=[]` because queues fully control each wave.
1P-4P whole player configs are identical and independently cloned.

| UTC request start | Operation | Actual response |
| --- | --- | --- |
| 14:06:09.039 | POST QA `/api/level/mode-config` | 200 `{"ok":true}` |
| After mode POST | GET QA mode-config | 200; all writable fields equal expected production preset |
| 14:06:58.430 | POST QA layout to persist carrier | 200, warnings empty |
| 14:07:05.225 | POST `/api/reload` | 200 ok |
| After reload | GET QA layout + mode | 200; unchanged five bindings, queues, arrays and scalars |
| 14:08:00 | Read-only scene tag and sidecar audit | Full decoded carrier and sidecar equal GET |
| After save | GET QA stub status | configured true, drifted false, dllState fresh |

The mode POST deliberately OMITTED each queue wave's `enemyGuids` and
`spawnTimes` to exercise server auto-compilation. GET returned both arrays;
they exactly equal production `compileHordeDoorQueues` output, preserving
ordinal door order and within-door normal -> level2 -> super sequence.
Each of four players has 9 waves and 45 queue rows (180 rows across players).
All six row fields, menu, enemy GUID identity, every spawn time and wave ID
were compared, both after save and after API reload.

| Wave | Ordinary door normal/level2 (each of four) | Super door normal/level2/super | Ordinary interval | Super interval | Enemies | Deliveries |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 3/0 | 3/2/0 | 10 | 10 | 17 | 19 |
| 2 | 3/1 | 3/3/0 | 9 | 9 | 22 | 29 |
| 3 | 4/1 | 4/4/1 | 8 | 8 | 29 | 41 |
| 4 | 5/1 | 4/3/0 | 8 | 8 | 31 | 38 |
| 5 | 5/2 | 3/4/0 | 7 | 7 | 35 | 47 |
| 6 | 6/2 | 4/5/2 | 8 | 7 | 43 | 64 |
| 7 | 8/3 | 4/4/2 | 8 | 6 | 54 | 78 |
| 8 | 10/4 | 3/5/3 | 6 | 8 | 67 | 100 |
| 9 | 0/15 | 0/0/5 | 5 | 10 | 65 | 145 |

Every queue `startTimeSeconds=0`. Total planned enemies across waves = 363.
This verifies saved data only, not the runtime/network kill-counter width.

### Current evidence hashes and retained state

| Evidence | SHA-256 |
| --- | --- |
| New online tools response | `f501cb4b2b412845d16c50a2e319bf51d80f4ea91fbfb3ce8ed62f81ab8f7a47` |
| Fourth-door layout POST | `500eff8631ebca2713577c777733ed97cb2ad142dec2239e9f5bd098ae7ce3d2` |
| Five-door layout GET / carrier-save request | `db2d5c590795a6048b232b9753a032d13186c929d3b0fa3e305e5d6d7d4e9f1a` |
| Nine-wave mode POST, native arrays omitted | `c01969fc2fcae69402782e5edffecdefa0ce97beced826a37acbb2c0c964a1bf` |
| Writable compiled config after save/reload | `4f014d93f4e3cdf1ac817736c32e4d8d6b3ede4a3688a9554c6d986118054895` |
| Saved mode sidecar file bytes | `145c3ebefe7bb98898434a9a7482763739389a53789df824c67fba8d4dfccf6c` |
| Scene file bytes | `4b373e9f6ada4f6b861347691194883bafce263692d9fc1b2632d58a8560d441` |
| Current QA 230-file snapshot | `91cc3dd796ae936a7dcbe8608dc44441f0e34adc79aacbf4da68e841fe1f24ad` |

Old two-wave and three-ordinary-door hashes above remain historical evidence.
They are intentionally NOT the final target and will not be restored.
The saved QA scene stays open in Edit mode for the user and subsequent limited
Play acceptance. Do not invoke the older `save-mode`/`restore-4p-rule` actions:
they describe the superseded two-wave fixture.

The preparation-phase handoff required the main agent's notification before
the following bounded runtime procedure: confirm QA/Edit state and staging,
enter native Play, inspect
`Begin wave` and `Tier spawned` logs for all five first spawns and subsequent
level2 recipeCount=2 where observable, then STOP promptly. Do not claim all
nine waves cleared without feeding/defeating enemies, and do not wait twenty
minutes for wave progression. No new Editor execution API is needed or allowed.

## Appended: first-wave acceptance after ScoreCodec refresh, 22:16-22:20

Result: PASS for the requested bounded first-wave native Play checks. This
section supersedes the pending runtime status in the preparation section above.
No full wave completion, tier2 feeding, tier3 spawn, multiplayer session, or
363-defeated counter roundtrip was attempted or certified.

### Preflight and native UI execution

Initial host health/stub GETs timed out; no Play command was sent then. VM
localhost health and host health subsequently both returned ok/schemaVersion 12.
Pre-Play staging GET returned configured true, drifted false, dllState fresh.
At 14:16:35 UTC, active layout GET identified only the expected QA path with
24 items/five doors. Mode GET confirmed 1P-4P each nine waves, 45 queue rows and
the exact counts `[17,22,29,31,35,43,54,67,65]`.

Preflight screenshot `scorecodec-preplay.png` showed QA without dirty star,
Play neutral and Pause pressed. Existing native Edit/Pause command 50001 was
posted once to clear Pause, then existing Edit/Play command 50000 was posted
at 22:18:04.698 local. No Editor API injection or runtime code was added.

Existing capture file:

```text
logs/playmode_20261120_221804.log
```

Its header names the expected QA scene. Actual native Edit/Play Stop command
was posted at 22:18:57.065, approximately 52 seconds after Play request and
20 seconds after the five spawns. No waiting for kills or further waves.

### Actual first-wave logs

```text
22:18:23.645 [Log] [22:18:23.644][Stub:WebCustomStubRuntime] [HordeSuper] Config activated; native menu, timing and network messages retained
22:18:30.449 [Log] [22:18:30.448][Stub:WebCustomStubRuntime] [HordeSuper] Prepared before scan: 4P, super doors=1, prefabs=1+1, template root excluded from scan
22:18:34.593 [Log] [22:18:34.592][Stub:WebCustomStubRuntime] [HordeSuper] Begin wave=1 events=17 normal=15 level2=2 super=0
22:18:37.625 [Log] [22:18:37.624][Stub:WebCustomStubRuntime] [HordeSuper] Tier spawned wave=1 tier=1 door=Design/Counters/QA_Service_Window_Fourth recipeCount=1 scale=(1,1,1) HP=100
22:18:37.633 [Log] [22:18:37.633][Stub:WebCustomStubRuntime] [HordeSuper] Tier spawned wave=1 tier=1 door=Design/Counters/QA_Service_Window_Super recipeCount=1 scale=(1,1,1) HP=300
22:18:37.639 [Log] [22:18:37.639][Stub:WebCustomStubRuntime] [HordeSuper] Tier spawned wave=1 tier=1 door=Design/Counters/Service_Window recipeCount=1 scale=(1,1,1) HP=100
22:18:37.645 [Log] [22:18:37.644][Stub:WebCustomStubRuntime] [HordeSuper] Tier spawned wave=1 tier=1 door=Design/Counters/Service_Window (1) recipeCount=1 scale=(1,1,1) HP=100
22:18:37.650 [Log] [22:18:37.649][Stub:WebCustomStubRuntime] [HordeSuper] Tier spawned wave=1 tier=1 door=Design/Counters/Service_Window (2) recipeCount=1 scale=(1,1,1) HP=100
```

These are log lines 2198, 2233, 2236 and 2238-2242. Automated read-only Node
assertions checked the exact Begin-wave counts, exactly five Tier-spawn lines,
all five distinct expected paths, tier=1/recipeCount=1/scale=(1,1,1), ordinary
HP=100 and super-door HP=300. The production diagnostic reads actual spawned
`HordeEnemy.m_recipeCount`, actual object localScale, and target `MaxHealth`.
Thus HP here means the live target's maximum/initial configuration at spawn,
not a separately read current `Health` property or health bar screenshot.
The super door correctly spawns tier1 here; no 2x tier3 model is expected in
these first five events. The two tier2 events are scheduled later, and were
not observed because no enemies were fed/defeated to free the door slots.

Actual flow transitions include RunLevelIntro, InLevel and entity count 39->44.
`serverFlow=MISSING/clientFlow=MISSING` persisted in the general flow probe,
but actual Horde BeginWave and five spawns demonstrate the Horde controller
ran. Those probe fields are not reported as a controller-binding bug.

### ScoreCodec and error scope

Read-only source inspection of the refreshed runtime shows
`InstallScoreCodec()` at `HordeSuperRuntime.cs:103`, before the activation
success log at line 119. The installer initializes the typed dynamic codec,
Harmony-patches Serialise and Deserialise, then enables the codec
(`HordeSuperRuntime.cs:237-244`). Successful activation plus subsequent
BeginWave/InLevel and absence of activation/serialization exceptions supports
successful installation on the real Unity host. There is no dedicated codec
installation log and no injected introspection, so this is explicitly the
startup-path inference, not direct enumeration of Harmony's patch registry.

The entire completed session log contains no `[Error]` or `[Exception]`,
`Activation failed`, `Pre-scan preparation failed`, or `Wave coroutine suspended`
entry. No score/Serialise/Deserialise/InvalidProgram/Harmony exception appeared.
No 256/363 counter-boundary gameplay was performed; this short run cannot
certify those high-count roundtrips.

The same seven GameApi reflection misses and two namespace fallback warnings
listed in the earlier SDK-feedback section remain, now at 22:18:23.877 and
22:18:23.879. Existing missing-script asset warnings and automatic JiaMap
callback warning also recur. "No errors" above does not mean zero warnings.

### Return to Edit and unchanged nine-wave state

Session log line 2245 records `退出 Play 模式`; line 3071 records
`回到编辑模式，日志捕获结束`. Final screenshot `scorecodec-returnedit.png`
confirmed Play/Pause/Step neutral, QA header without dirty star, no Unity modal.
An external terminal overlaps the lower screen but not those state indicators.
Host health briefly timed out during exit/domain recovery, then recovered.

14:20:03-04 UTC final GETs:

- Active scene remains the QA, 24 items/five doors; layout response SHA-256
  `db2d5c590795a6048b232b9753a032d13186c929d3b0fa3e305e5d6d7d4e9f1a`,
  identical to the pre-Play response.
- Complete mode response SHA-256
  `76a168bc1bbcbcd1b5f088d51ffa28bbe9b3a0ac20f93334cb1806b576d19a09`,
  identical to this run's pre-Play response. All four whole player configs
  are equal, with nine waves/45 queue rows each and exact prescribed counts.
- Staging remains `configured:true, drifted:false, dllState:fresh`.

Completed session log file SHA-256:
`e0ce283fcc9d220d13c06c4eb8891592390d31dbb791e63e1f01ffdcd7a5c2ed`.
No scene/config POST, export, compile, source change, user-asset save or
release-version change was performed during this first-wave Play acceptance.
