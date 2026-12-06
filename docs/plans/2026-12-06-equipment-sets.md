# Equipment Sets — Implementation Plan (client)

Design: `docs/plans/2026-12-06-equipment-sets-design.md` (ring rules revision v2).
Worktree branch: `equipment-sets`.

Save the equipped gear on the CharacterWindow as a named set; apply from a dropdown; warn about
missing items with "Equip what's possible" / cancel. Client-only, no protocol changes.

## APIs verified (path:line, worktree `equipment-sets` @ 0b93185)

- `CharacterWindow._slots` private `ItemSlot[15]` — `Scripts/UI/CharacterWindow.cs:20`; built in
  `_Ready` with `slot.SlotNumber = i + FirstSlotNumber` (`FirstSlotNumber = 31`,
  `CharacterWindow.cs:16,69-80`); `ScaleRegister()` at `CharacterWindow.cs:99`.
- `ItemSlot.Stats` (`ItemStats?`, public get) — `Scripts/UI/ItemSlot.cs:15`; `HasItem` :16.
- `ItemStats.SlotNumber/GraphicId/Title/Name/Surname` — `Scripts/ItemStats.cs:11-16`.
- `NetworkClient.UseItem(int slot)` — `Scripts/Network/NetworkClient.cs:211`: dead → silent
  return; `!CurrentMapFlags.Value.ItemsEnabled` → one chat line then return; else `USE{slot+1}`
  (:219). Guards read `GameManager.Instance?.IsLocalPlayerDead` (:23) and
  `CurrentMapFlags.Value.ItemsEnabled` (:214).
- `CurrentMapFlags` static class with `Value` (`MapFlags` record, `ItemsEnabled` field) —
  `Scripts/MapFlags.cs:4-6`.
- `CharacterEquipmentLayout.SlotOffset` — `Scripts/UI/CharacterEquipmentLayout.cs`: slot 11
  (Ring1) x=50 = **left**, slot 12 (Ring2) x=118 = **right**.
- `InventoryWindow.InventorySize = 30` — `Scripts/UI/InventoryWindow.cs:13`; slots 0-based
  (`slot.SlotNumber = i`, :38); `GetSlot(int slotNumber) => _slots[slotNumber].Stats` (:116).
- `CharacterSettings` fields block — `Scripts/CharacterSettings.cs:50-58` (`ChatTabs` :58);
  `JsonOptions` :45; `Load()` :81 with field-copy block :104-108; `ApplyDefaults()` :113;
  `FromJson` calls `ApplyDefaults` :151; `Save()` :172 serializes the whole instance.
- `ConfirmWindow.Open(title, prompt, okText, Action onConfirm)` — `Scripts/UI/ConfirmWindow.cs:29`.
- `GameHud` accessors: `Inventory` :14, `Character` :15, `Chat` :18, `Confirm` :35 —
  `Scripts/UI/GameHud.cs`.
- `ChatWindow.AddChatLine(string, ChatType)` — `Scripts/UI/ChatWindow.cs:165`; `ChatType` enum —
  `Scripts/Constants.cs:108`.
- `BaseWindow`: registration deferred via `CallDeferred` so subclass `_Ready` build code runs
  first — `Scripts/UI/BaseWindow.cs:129-131`; `ScaleRegister()` → `UiScaleLayout.Snapshot` +
  `UiScaleApplier.RegisterWindow` (theme/scale applied to registered window nodes) —
  `BaseWindow.cs:283-290`; applier theme `Assets/UI/GameTheme.tres` — `Scripts/UiScaleApplier.cs:24`.
- Test patterns: round-trip via `JsonSerializer.Serialize/Deserialize(x, CharacterSettings.JsonOptions)`
  — `tests/Goose2Client.Tests/CharacterSettingsJsonTests.cs`; `FromJson` null/corrupt guards —
  `tests/Goose2Client.Tests/CharacterSettingsLoadTests.cs`.

## Threading & lifecycle notes

Everything UI-side runs on the Godot main thread (packet listeners and button callbacks). The
planner and store rules are pure functions over value snapshots — no Godot types, no threading
concerns. Snapshots are taken synchronously at apply time from always-live HUD nodes
(`GameHud.Character` / `GameHud.Inventory` are persistent, `GameHud.cs:92` etc.), so there is no
cached-state staleness to invalidate.

---

## Task 1 — Core types + name normalization (TDD)

**Files:** new `Scripts/EquipmentSets.cs`; new `tests/Goose2Client.Tests/EquipmentSetsTests.cs`.

Public surface (Godot-free, `namespace Goose2Client`):

```csharp
public sealed class EquipmentSetEntry
{
    public int SlotIndex;
    public string Key = "";
    public string DisplayName = "";
    public int GraphicId;
}

public sealed class EquipmentSet
{
    public string Name = "";
    public List<EquipmentSetEntry> Entries = new();
}

public static class EquipmentSets
{
    public static string NormalizeKey(string title, string name, string surname);
    public static string NormalizeDisplay(string title, string name, string surname);
}
```

Normalization rules: trim each part. `NormalizeKey`: strip a trailing enchant suffix
(`\s*\+\d+\s*$`, anchored at end) from each part, join non-empty parts with a single space, trim
the result. `NormalizeDisplay`: trim parts, join non-empty parts, trim — no suffix stripping.

**Red→green tests** (write failing first):
1. `"Broad Sword +3"` split across fields → key `"Broad Sword"`, display keeps `" +3"`.
2. Suffix on the joined tail only (`surname = "Sword +10"`) → stripped per-field.
3. Mid-string `+` untouched: `name = "Sword +3 of Ice"` → key unchanged.
4. Empty/whitespace parts dropped from the join; result trimmed.
5. Unsuffixed names round-trip identically through both functions.

**Gate:** `dotnet test tests/Goose2Client.Tests` — new tests green.
**Commit:** `feat(equipment-sets): set model and name normalization`.

## Task 2 — Ring-aware apply planner (TDD)

**File:** extend `Scripts/EquipmentSets.cs`; tests in `EquipmentSetsTests.cs`.

```csharp
public readonly record struct SlotSnapshot(int SlotIndex, string? Key, string DisplayName, int GraphicId);
public enum ApplyCommandKind { Unequip, Equip }
public readonly record struct ApplyCommand(int SlotIndex, ApplyCommandKind Kind);
public sealed class ApplyPlan
{
    public List<ApplyCommand> Commands = new();
    public List<string> MissingNames = new();
}

public static ApplyPlan Plan(EquipmentSet set,
                             IReadOnlyList<SlotSnapshot> equipped,
                             IReadOnlyList<SlotSnapshot> inventory);
```

Algorithm (design doc §3, revision v2), in order:
1. **Claims:** entry satisfied iff `equipped[entry.SlotIndex].Key == entry.Key`, or for a ring
   entry (SlotIndex 11 or 12) also if the *other* ring hole holds `entry.Key` (satisfied-in-either;
   hole identity is cosmetic).
2. **Equips:** remaining entries consume inventory items in command order — ring entries right
   (12) first, then left (11); then non-ring entries by SlotIndex ascending. One physical item per
   entry (consumed as planned). No item found → name goes to `MissingNames`.
3. **Blocker unequip** (at most one command, `Unequip(12)`), appended *before* the equips:
   fires iff (a) the right-destined entry (SlotIndex 12) is unsatisfied **and has an equip
   command**, (b) `equipped[12]` holds a ring, and (c) `equipped[11]` is occupied **or** a
   left-destined entry (SlotIndex 11) is unsatisfied. Without it the server's "replace left" rule
   overwrites a set ring that just landed left.
4. Command list order: `Unequip(12)` (if fired), ring equips (12-destined then 11-destined), other
   equips by slot ascending.

**Red→green tests** (each a `[Fact]`; snapshots built by hand):
1. Missing detection: entry key absent from inventory and equipment → `MissingNames` contains the
   DisplayName; no equip command for it.
2. Duplicate-key consumption: two identical-ring entries, one copy in inventory + one worn in
   either hole → exactly one equip command.
3. Equipped item never an equip target: entry satisfied in its saved slot → no commands at all.
4. Satisfied-in-either: ring entry worn in the *other* ring hole → no commands.
5. **Overwrite regression (adversarial):** right hole = non-set `"Iron Ring"`, left hole empty,
   both set rings in inventory → commands are exactly `[Unequip(12), Equip(rightInv), Equip(leftInv)]`
   in that order, missing empty. A planner without the blocker unequip emits
   `[Equip(rightInv), Equip(leftInv)]` and fails here (server would replace-left onto the landed
   ring).
6. Blocker matrix: right-destined unsatisfied + right occupied + (left occupied | left empty +
   left-destined unsatisfied) → unequip fires; right-destined unsatisfied + right occupied + left
   empty + no left entry → unequip does **not** fire (ring lands left, worn; additive preserved).
7. Right-destined equip ordered before left-destined (index order in `Commands`).
8. Lone-left limitation: left-destined entry, right hole empty, item in inventory → one equip
   command (server places it right; planner does not and cannot prevent this).
9. Blocker skipped when the right-destined entry is missing (no equip command → no point freeing
   the hole).

**Gate:** new tests green. **Commit:** `feat(equipment-sets): ring-aware apply planner`.

## Task 3 — Set store rules (TDD)

**File:** extend `Scripts/EquipmentSets.cs`; tests in `EquipmentSetsTests.cs`.

```csharp
public enum SetSaveResult { Saved, Replaced, InvalidName, Empty }
public static int FindIndex(List<EquipmentSet> sets, string name);   // ordinal-ignore-case, -1 absent
public static SetSaveResult SaveOrUpdate(List<EquipmentSet> sets, string name, List<EquipmentSetEntry> entries);
public static bool Delete(List<EquipmentSet> sets, string name);
```

Rules: trim `name`; empty or >24 chars after trim → `InvalidName`; empty `entries` → `Empty`;
existing case-insensitive index → replace in place (including `Name`) → `Replaced`; else append →
`Saved`. `Delete` removes the case-insensitive match.

**Red→green tests:** case-insensitive overwrite replaces in place (list length unchanged, new name
casing kept); append when absent; delete removes; empty/whitespace/25-char names rejected; empty
entries rejected.

**Gate:** new tests green. **Commit:** `feat(equipment-sets): set store rules`.

## Task 4 — Persistence in CharacterSettings (TDD)

**Files:** `Scripts/CharacterSettings.cs`; new
`tests/Goose2Client.Tests/CharacterSettingsEquipmentSetsTests.cs`.

- Add field after `ChatTabs` (`CharacterSettings.cs:58`):
  `public List<EquipmentSet> EquipmentSets = new();`
- `ApplyDefaults()` (:113): add `if (EquipmentSets == null) EquipmentSets = new();` (old files lack
  the field; `FromJson` relies on this, :151).
- `Load()` copy block (:104-108): add `this.EquipmentSets = deserialized.EquipmentSets ?? new();`
  (a deserialized old file yields null; `Load` does not call `ApplyDefaults`).

**Red→green tests** (pattern: `CharacterSettingsJsonTests.cs` round-trip):
1. Round-trip with two sets (entries incl. `GraphicId`) through
   `JsonSerializer.Serialize/Deserialize(x, CharacterSettings.JsonOptions)` preserves everything.
2. Old-file JSON without the `EquipmentSets` key → `FromJson` → non-null empty list, no throw
   (pattern: `CharacterSettingsLoadTests.cs`).

**Gate:** new tests green. **Commit:** `feat(equipment-sets): persist sets in character settings`.

## Task 5 — CharacterWindow strip UI (shell)

**Files:** `Scenes/UI/CharacterWindow.tscn`; `Scripts/UI/CharacterWindow.cs`.

- tscn: root `Control` `offset_bottom` 222 → **252** (`Scenes/UI/CharacterWindow.tscn:13`). Panels
  end at y=214 (`EquipmentPanel` :54-57, `InfoPanel` :64+); strip occupies y 218–244, x 8–392.
- Public accessor: `public ItemStats? GetSlotStats(int slotIndex) => _slots[slotIndex].Stats;`
  (`_slots` :20; `ItemSlot.Stats` `ItemSlot.cs:15`).
- Build strip controls in `_Ready` (runs before the deferred `ScaleRegister`, `BaseWindow.cs:129-131`;
  registered nodes get theme + scale from `UiScaleApplier.RegisterWindow`, `BaseWindow.cs:283-290`):
  - `OptionButton` (~150 wide): items = set names sorted ordinal-ignore-case; when empty, single
    disabled `"(no sets)"` item and selected = -1.
  - `Apply` (~46) and `Delete` (~52): disabled unless a real set is selected.
  - `Save as…` (~64).
  - Naming row (hidden initially): `LineEdit` (`MaxLength = 24`), `Save`, `Cancel`.
- Enable/disable + naming-mode behavior:
  - `Save as…` with nothing equipped (all 15 `GetSlotStats` null) →
    `GameManager.Instance.Hud.Chat.AddChatLine("Nothing equipped to save.", ChatType.Server)`
    (`ChatWindow.cs:165`, `Constants.cs:108`) and stay put.
  - Otherwise hide dropdown/Apply/Delete, show naming row; Enter = Save, Esc = Cancel.
  - Save: trim; empty input stays in naming mode; collision (`FindIndex >= 0`) →
    `GameManager.Instance.Hud.Confirm.Open("Replace Set?", $"Replace set '{name}'?", "Replace", commit)`
    (`ConfirmWindow.cs:29`, `GameHud.cs:35`); commit = `SaveOrUpdate` (entries built from the 15
    slots: `SlotIndex`, `NormalizeKey(Title,Name,Surname)`, `NormalizeDisplay(...)`, `GraphicId`),
    then rebuild dropdown and select the saved name.
  - `Delete` → `ConfirmWindow.Open("Delete Set?", $"Delete set '{name}'?", "Delete", ...)` →
    `Delete` + rebuild.
  - Rebuild dropdown after every save/delete/overwrite (derived state; single propagation point).
- Snapshot builder helper (used by Task 6 too): equipped snapshots from `GetSlotStats(0..14)`,
  inventory snapshots from `GameManager.Instance.Hud.Inventory.GetSlot(0..29)`
  (`InventoryWindow.cs:116`, `InventorySize = 30` :13); `Key = null` for empty slots.

**Gate:** `dotnet build` green; manual: window opens at the taller size, strip visible below the
panels at every UI-scale factor, no overlap.
**Commit:** `feat(equipment-sets): character window set strip UI`.

## Task 6 — Apply wiring, missing dialog, final gate

**File:** `Scripts/UI/CharacterWindow.cs`.

- Apply handler order:
  1. `if (GameManager.Instance.IsLocalPlayerDead) return;` (mirror of `NetworkClient.cs:23,213`).
  2. `if (!CurrentMapFlags.Value.ItemsEnabled)` → one
     `AddChatLine("You can't use items in this map.", ChatType.Server)` and return (mirror of
     `NetworkClient.cs:214-218`; checked once here so a burst never emits N chat lines).
  3. Build snapshots (Task 5 helper), `Plan(...)`.
  4. If `MissingNames` non-empty → `ConfirmWindow.Open("Missing Items", prompt, "Equip what's
     possible", send)`: prompt lists up to 4 names joined `", "`, then `"…and N more"` when
     truncated; Cancel sends nothing. Else `send(plan)` directly.
  5. `send`: for each command — `Unequip` →
     `NetworkClient.UseItem(GetSlotStats(cmd.SlotIndex)!.SlotNumber)` (equip wire = slot+31,
     `CharacterWindow.cs:77`; `UseItem` adds +1, `NetworkClient.cs:219`); `Equip` →
     `NetworkClient.UseItem(Hud.Inventory.GetSlot(cmd.SlotIndex)!.SlotNumber)`. One burst in plan
     order; inventory slots are fixed wire numbers (equip/swap never repacks), so plan-time slot
     numbers stay valid across the burst.
- **Manual playtest checklist** (no live server in workspace; run against the real server when
  available): save a full set → apply on a character missing one item (dialog lists it; OK equips
  the rest) → ring swap (set rings both in inventory, non-set ring in right hole) → lone ring with
  empty opposite hole → delete with confirm → overwrite with confirm → re-login: sets persist.
- **Final gate:** `dotnet build` + `dotnet test tests/Goose2Client.Tests`. Baseline has one known
  pre-existing unrelated failure (`StylistCatalogTests.EveryCatalogId_HasAnimationAsset`, accepted
  at worktree creation); gate = no new failures and all new tests green.
**Commit:** `feat(equipment-sets): apply wiring and missing-item dialog`.

---

## Red-team review (done at plan time)

- **Threading/lifecycle:** planner pure; UI main-thread; snapshots read live at apply time from
  persistent HUD nodes — no stale cache, no cross-thread state.
- **Persistence:** old settings files lack the field → `ApplyDefaults` + `FromJson` guard and
  `Load` null-coalescing copy cover all three deserialization paths (ctor/Load/FromJson).
- **Failure behavior:** dead player and items-disabled map checked once per apply (single chat
  line); missing items never block the rest of the apply; server-side USE failures are not retried
  (same as manual double-click, by design).
- **Burst safety:** every command targets a fixed wire slot captured at plan time; the only
  state-changing command that could move an item (the blocker unequip) targets an equipment slot
  and its occupant is never re-equipped in the same burst (v2), so no command depends on packet
  feedback.
- **Fixtures:** tests use the real `CharacterSettings`/`ItemStats`-shaped value types and the real
  `JsonOptions`; no mocks of the machinery under test.
- **Excessive detail:** planner algorithm specified as ordered invariants + test matrix, not code;
  UI task specifies behavior and citations, leaving construction to the implementer.

---

## Follow-up amendments (user-approved, 2026-12-06)

Two post-completion changes, approved by the user after the final whole-implementation review.
Where an amendment conflicts with the pinned task text above, the amendment wins.

### Amendment 1 — Blocker covers cross-hole ring-claim displacement (E4 edge)

Final review found the Task 2 blocker (step 3) misses one configuration. Let the set hold a right
ring (entry 12) and a left ring (entry 11). Suppose the right hole holds a non-set ring, the LEFT
hole holds the right entry's ring (so the right entry is satisfied-in-either, claiming it from the
left hole), and the left ring is in inventory. The left entry is then unsatisfied with a pending
equip; the burst sends only `Equip(leftInv)`, and the server's replace-left rule clobbers the left
hole's worn ring into inventory — the exact harm the blocker exists to prevent (design doc, Known
limitations). The blocker's first conjunct (`rightPendingEquip`) is false here, so it never fires.

Refined blocker condition — `Unequip(12)` fires iff `equipped[12]` is occupied AND either:

- (unchanged) the right-destined entry produced a pending equip, and `equipped[11]` is occupied or
  a left-destined entry is unsatisfied; or
- (new) the right-destined entry was satisfied-in-either by claiming its ring from the LEFT hole,
  AND the left-destined entry is unsatisfied with a pending equip.

The new branch keys on the claim signature — the precise E4 harm — rather than any left-destined
pending equip: a lone left-destined entry with the right hole occupied must keep the current
behavior (the pending ring replace-lefts into the left hole, landing correctly). Accepted trade-off:
in the E4 configuration the pending ring lands in the right hole instead — rings mirrored, but both
set rings remain worn, which satisfied-in-either semantics treat as applied (hole identity is
cosmetic, design doc §3); the alternative clobbers a set ring into inventory, breaking the set. Both
outcomes are contrived and recoverable; the configuration is not fully achievable in one burst under
the v2 model (the claimed ring would need an unequip-and-re-equip cycle the planner does not
perform).

Tests: the pinned blocker-matrix fact (Task 2 test 6) must pass UNCHANGED — all three of its cases
are right-destined. Add facts: (a) E4 configuration (entries 12+11; worn left = right-entry key,
worn right = non-set; inventory = left-entry key) → commands exactly `[Unequip(12), Equip(leftInv)]`,
`MissingNames` empty; (b) lone left-destined entry, right hole occupied by a non-set ring, left hole
occupied by a non-set ring, ring in inventory → no blocker, a single `Equip` command (pins the new
branch's precision).

Commit: `fix(equipment-sets): blocker covers cross-hole ring claim displacement`.

### Amendment 2 — Missing-items dialog re-plans at OK (T6-O1 hardening)

The dialog is non-modal and the Task 6 step 5 send loop reads live slots with plan-verbatim `!`
null-forgiveness. If equipment changes between the dialog opening and OK (e.g. the player manually
equips one of the items the dialog would equip), a command's source slot can be empty at OK time →
`NullReferenceException`; Godot logs the error and the burst aborts mid-way (recoverable by re-apply,
but wrong).

Fix: the OK callback re-resolves and re-plans at OK time instead of sending the dialog-time plan.
`OnApplyPressed` already captures the selected set's name; on OK: `FindIndex` that name against the
live store (the same list instance the strip mutates, so a delete/overwrite behind the dialog is
reflected), silent return if absent; rebuild both snapshot lists; `Plan(...)`; `SendPlan(fresh)` —
all synchronously inside the callback, so plan time == send time and the `!` reads are safe by the
same main-thread argument as the direct-send path. The prompt text stays as computed at press time
(the dialog's job is to warn). `SendPlan` itself is unchanged — the plan-verbatim expressions stay.
Guard re-checks at OK are out of scope: `NetworkClient.UseItem` already guards dead (silent) and
items-disabled (chat line) per command (`NetworkClient.cs:23,213-218`). No new unit tests (the
callback is Godot UI wiring, as in Task 6); verify via the manual checklist: open the dialog,
manually equip a listed item, click OK → no error, the rest still equip.

Commit: `fix(equipment-sets): missing-items dialog re-plans at OK`.