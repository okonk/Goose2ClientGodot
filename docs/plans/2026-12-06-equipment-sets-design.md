# Equipment Sets — Design

Save the currently equipped gear on the CharacterWindow as a named set, pick a set from a
dropdown and apply it, and warn about missing items with the option to equip what's possible
or cancel. Client-only: no server or protocol changes.

## Decisions from brainstorming

- **Item identity:** sets remember items by template, matched on the *normalized display name*.
  Enchanting appends `+1`, `+2`… to the item name; the suffix is stripped before matching so a
  set saved as "Broad Sword" still matches "Broad Sword +3".
- **UI placement:** the CharacterWindow grows slightly taller and the set controls live in a
  strip below the equipment/info panels.
- **Apply semantics:** additive. Items currently equipped that the set does not cover stay
  equipped; apply only equips the set's items.
- **Management:** save, apply, delete only. Overwriting a name and deleting both confirm through
  the shared `ConfirmWindow`.
- **Approach:** pure-logic core (Godot-free) plus a thin UI shell; persistence rides the existing
  per-character `CharacterSettings` JSON.

## Data model & persistence

- `EquipmentSet { Name, Entries[] }`; one entry per equipped slot (0–14, the anatomical layout):
  - `SlotIndex` — the slot it was saved from (ordering and dialog labels).
  - `Key` — the match key: display name `Title Name Surname` (trimmed, same join as tooltips)
    with trailing enchant suffixes stripped (`\s*\+\d+\s*$` removed from each field *and* from the
    joined string).
  - `DisplayName` — raw name at save time, shown in dialogs.
  - `GraphicId` — display metadata only, **not** part of the key.
- Matching is name-only on purpose: if enchanting also changes an item's graphic, a name+graphic
  key would silently stop matching enchanted items. Accepted consequence: two distinct items with
  identical display names match interchangeably.
- Persistence: new `List<EquipmentSet> EquipmentSets` field on `CharacterSettings`. The settings
  file is per-character (`user://{char}-settings.json`) and `Save()` serializes the whole instance,
  so sets persist per-character with no new file I/O. `ApplyDefaults` null-guards old files that
  lack the field; `Load()` copies it across. Settings swap only at login (`LoginScene` →
  `GameManager.LoadSettings`), and the HUD rebuilds per login, so the dropdown needs no
  character-change hook.
- Names: unique per character, compared case-insensitively. Overwrite and delete confirm via
  `ConfirmWindow` ("Replace set 'X'?" / "Delete set 'X'?"). Name input trimmed, 1–24 chars
  (LineEdit `MaxLength=24`); empty input cancels. Saving with nothing equipped is refused with a
  chat notice rather than creating an empty set.

## UI

- `CharacterWindow.tscn` design size 400×222 → **400×252**. Both panels stay at their current
  offsets (end at y=214); the strip occupies **y 218–244** (26px tall, x 8–392), preserving the
  8px bottom margin. The window is not resizable and its size derives from tscn × UI-scale factor,
  so every player gets the taller window; saved positions re-clamp through the existing
  `WindowPlacement` math (edge-stick uses the saved size, so the window may sit ~30px differently
  at screen edges — cosmetic only). Nothing outside the tscn pins the old height.
- Strip, left → right:

  | Control | Width | Behavior |
  |---|---|---|
  | `OptionButton` dropdown | ~150 | set names, alphabetical; "(no sets)" + disabled when empty |
  | `Apply` | ~46 | disabled unless a set is selected |
  | `Save as…` | ~64 | enters naming mode (below) |
  | `Delete` | ~52 | disabled unless a set is selected; `ConfirmWindow` delete prompt |

- **Naming mode:** `Save as…` first checks equipment — if nothing is equipped, chat notice
  "Nothing equipped to save." and no mode switch. Otherwise the dropdown/Apply/Delete hide and
  `[LineEdit][Save][Cancel]` appear; Enter = Save, Esc = Cancel. On Save: trim; empty input stays
  in naming mode; a case-insensitive name collision opens `ConfirmWindow` "Replace set 'X'?" and
  overwrites in place. After a successful save the dropdown rebuilds and the new set is selected.
- **Scaling/wiring:** strip controls are code-built in `CharacterWindow._Ready` **before**
  `ScaleRegister()` so `UiScaleLayout.Snapshot` captures them; fonts go through `UiScaleApplier`
  (9–10px) like the rest of the window; the dropdown follows the existing `OptionButton` theme
  pattern from `OptionsWindow`. Apply reads equipment from CharacterWindow's 15 slots (new public
  accessor) and inventory from `InventoryWindow.GetSlot(0..29)` — both are always-live HUD nodes,
  so state is queryable even with the inventory closed.

## Apply flow (ring-aware)

The planner is pure: given the set's entries plus equipment and inventory snapshots
(slot index → normalized key + display name), it returns an **ordered command list**
(unequips first, then equips) and a missing list.

- **Consumption:** a physical item satisfies at most one entry per pass (consumed as planned) —
  this is what makes two identical rings in one set work.
- **Equip commands target inventory slots only.** USE on an equipped slot unequips, so an equipped
  item is never an equip target.
- **Ring rules (revision v2, adopted during plan verification):** ring entries are identified by
  the ring slot indices — 11 = left (x=50), 12 = right (x=118) per `CharacterEquipmentLayout`.
  The server places a ring as: right empty → right; else left empty → left; else replace left.
  1. *Satisfied in either hole:* a ring entry whose item is worn in **either** ring hole counts as
     satisfied — hole identity is cosmetic. (An earlier draft unequipped wrong-hole rings and
     re-equipped them in the same burst; that is impossible — after an unequip USE the item's new
     inventory slot is only known from a server packet that cannot arrive mid-burst.)
  2. *Blocker unequip (the only unequip):* free the right hole (unequip its occupant) when an
     unsatisfied **right-destined** entry has an equip command **and** the right hole holds a ring
     **and** (the left hole is occupied **or** a left-destined entry is unsatisfied). This is the
     single case where a non-set equipped ring is displaced: leaving it would let the server's
     "replace left" rule overwrite a set ring that just landed in the left hole. A lone
     right-destined entry with an empty left hole is *not* unequipped — the ring lands left, worn
     (cosmetic).
  3. *Equip phase, ordered:* right-destined entries equip before left-destined ones, so with both
     holes free each ring lands in its saved hole.
  4. *Accepted limitations:* a left-saved ring with the right hole empty lands right (server
     placement); a ring worn in the "other" hole stays there (satisfied). Forcing exact holes would
     mean placeholder rings or multi-burst re-planning, both worse.
- **Guards** (same semantics as double-click equip, checked once at apply start): dead → silent
  no-op; map with items disabled → chat "You can't use items in this map."
- **Missing dialog:** if the missing list is non-empty → `ConfirmWindow` listing them
  ("Missing: Broad Sword, Mage Hat…", truncated to ~4 names + "…and N more" so it fits the small
  window), OK button text **"Equip what's possible"** → sends the planned USEs; Cancel → nothing
  happens. If nothing is missing → apply silently, no dialog.
- **Command sending:** each planned item sends the identical `NetworkClient.UseItem` path a
  double-click uses (fixed wire slot number). One burst in slot order is safe: inventory slots are
  fixed wire numbers (equip/swap never repacks the inventory), and each USE targets a slot captured
  at plan time.
- **Out of scope:** bank/vendor/stash items are not searched; no placeholder-ring forcing; no retry
  or rollback if a USE fails server-side (level/class restriction) — same as manual double-click;
  no cross-server/cross-device set sync.

## Testing & verification

- The core is Godot-free and operates on plain value snapshots the caller builds, so the planner
  and normalizer are unit-testable with zero engine boot.
- xUnit tests in `tests/Goose2Client.Tests`:
  1. *Normalization:* suffix stripped per-field and joined ("Broad Sword +3", "Sword of X +10",
     stray whitespace); unsuffixed names unchanged; a name merely containing "+" mid-string
     untouched.
  2. *Planner:* missing detection and dialog content; duplicate-key consumption; equipped items
     never an equip target; ring satisfied in either hole; blocker-unequip matrix (right-destined
     unsatisfied with an occupied right hole × {left hole occupied, left hole empty + left-destined
     entry unsatisfied, left hole empty + no left entry}); the overwrite regression (both set rings
     in inventory, non-set ring in the right hole, left hole empty); right-destined equip ordered
     before left-destined; lone-left-ring limitation case; blocker unequip skipped when the
     right-destined entry is missing.
  3. *Set store:* case-insensitive overwrite replaces in place; delete; empty-save refusal input.
- Build/test gate: `dotnet build` + `dotnet test tests/Goose2Client.Tests` in the worktree. The
  clean baseline has one known pre-existing unrelated failure
  (`StylistCatalogTests.EveryCatalogId_HasAnimationAsset`, accepted); the gate is no new failures
  plus the new tests green.
- The UI shell is verified by a manual playtest checklist written into the implementation plan
  (save → apply with missing → ring swaps both orders → wrong-slot ring → delete → overwrite →
  re-login to confirm persistence), since no live server is available in this workspace.

## Gap-check resolutions and accepted items

- Character switch: settings swap only at login; HUD rebuilds; dropdown self-refreshes. No gap.
- Window height: only the tscn pins 222; the +30px is safe.
- Ring right/left mapping: the live server's right/left is verified by the playtest checklist; if
  mirrored vs the window, the equip-order constant is a one-line flip.
- Shared `ConfirmWindow`: a sets confirmation overwrites a pending enchant confirmation (single
  shared window, existing cross-feature behavior).
- The strip stays clickable behind a non-modal `ConfirmWindow`, same as every other window.

## Files touched (scope estimate)

- `Scripts/EquipmentSets.cs` (new, pure core: model, normalization, planner, store rules)
- `Scripts/CharacterSettings.cs` (field + defaults guard + Load copy)
- `Scripts/UI/CharacterWindow.cs` (strip wiring, public slot accessor)
- `Scenes/UI/CharacterWindow.tscn` (design height 222 → 252)
- `tests/Goose2Client.Tests/EquipmentSetsTests.cs` (new)
- `docs/plans/2026-12-06-equipment-sets-design.md` (this doc)