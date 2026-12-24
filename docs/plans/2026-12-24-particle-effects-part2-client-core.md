# Particle Effects Part 2 (Client Core) Implementation Plan

**Goal:** Receive particle packets and show effect scenes on characters and tiles with correct timing, sorting,
visibility and cleanup.

**Architecture:** Pure classes hold the timing and naming rules. `ParticleAttachment` splits one effect scene
into its ground, behind and front layers. `CharacterParticleHost` and `TileParticleLayer` own attachments, and
`ParticleDirector` handles off-screen culling and, in Part 3, the light budget.

**Tech Stack:** Godot 4.8 C#, .NET 11, xUnit.

Part 2 of 3. Design: `2026-12-24-particle-effects-design.md`. Follow `AGENTS.md`: no comments unless the reason
is non-obvious.

## APIs verified

| API | Where |
|---|---|
| Prefix lookup tries the shortest prefix first; `APC`, `APM`, `RPC`, `RPM` clash with nothing registered | `Scripts/Network/PacketManager.cs:43` |
| Parse exceptions are caught; **observer exceptions are not** | `Scripts/Network/PacketManager.cs:55-65` |
| `PacketParser.GetInt32/GetInt64/GetString` | `Scripts/Network/PacketParser.cs` |
| Closest existing pattern: `ZoneBook`, `GroundZoneLayer` | `Scripts/Map/` |
| Duplicate `MKC` frees the old node and builds a new one | `Scripts/MapManager.cs:212` |
| `_sortAnchor` holds `_visual`; `UpdateSortAnchor` offsets them by `dy` and `-dy` | `Scripts/Character/Character.cs` |
| `ApplyDrawOrder` moves slot sprites to child indexes `0..n-1` of `_visual` | `Scripts/Character/Character.cs` |
| `RepositionOverlays` runs from `PlayCurrent` and both `SetAppearance` overloads | `Scripts/Character/Character.cs` |
| `Character.Height` can be 0; the bars fall back to 48 | `Scripts/Overlays/BridgedVitalsBars.cs:43` |
| `ApplyInvisibility` sets `Visible` on the character and alpha per slot sprite | `Scripts/Character/Character.cs` |
| `DoneSendingMapPacket` (`DSM`) exists and has no listener | `Scripts/Network/Packets/DoneSendingMapPacket.cs` |
| `Effects` node: z 15, Y-sorted, after `Characters` | `Scenes/Map.tscn:26` |
| `MapManager` runs at process priority 50 and moves the camera | `Scripts/MapManager.cs:69` |
| Unit tests compile `Scripts/**` without the engine, so they can't create nodes | `tests/Goose2Client.Tests/Goose2Client.Tests.csproj` |

Known baseline: in a worktree, `StylistCatalogTests.EveryCatalogId_HasAnimationAsset` fails because generated
sprites are not in git. All 1973 others pass.

---

### Task 1: Packets and pure rules

**Files:**
- Create: `Scripts/Network/Packets/{CharacterParticleAddPacket,CharacterParticleRemovePacket,TileParticleAddPacket,TileParticleRemovePacket}.cs`
- Create: `Scripts/Particles/ParticleBook.cs`, `Scripts/Particles/ParticleName.cs`
- Test: `tests/Goose2Client.Tests/{ParticlePacketTests,ParticleBookTests,ParticleNameTests}.cs`

Tiles become zero-based in `Parse`. `RemainingMs` is a `long`.

```csharp
public sealed class ParticleBook<TKey> where TKey : notnull
{
    public const long Persistent = -1;
    public bool Set(TKey key, ulong nowMs, long remainingMs);
    public bool Remove(TKey key);
    public List<TKey> TakeExpired(ulong nowMs);
}
```

- `Set` returns true for a new key and false for a refresh. A refresh replaces the deadline in both directions,
  including persistent to timed.
- Deadline addition saturates at `ulong.MaxValue`.
- `ParticleName.IsValid` uses the server's rule. It also stops path traversal, since names become paths.

Tests: all four packets; missing duration throws in `Parse`; `-1` never expires; `0` expires at once;
`long.MaxValue` does not wrap; refresh shortens and lengthens; names are case-sensitive keys; `../x`, `a/b`,
empty and `a,b` are invalid.

Commit: `feat(particles): add packets and timing rules`

---

### Task 2: Effect scenes and attachments

**Files:**
- Create: `Scripts/Particles/{ParticleEffect,ParticleEffectLibrary,ParticleAttachment}.cs`
- Create: `Effects/Particles/burning.tscn`: a minimal version with one looping `CPUParticles2D` in `Front`
  and one in `Behind`, finished in Part 3

```csharp
[Flags] public enum ParticleTargets { Characters = 1, Tiles = 2 }
public enum ParticleAnchor { Feet, HpBar }

public partial class ParticleEffect : Node2D
{
    [Export(PropertyHint.Flags, "Characters,Tiles")] public ParticleTargets Targets { get; set; }
    [Export] public ParticleAnchor Anchor { get; set; }
}
```

**`ParticleEffectLibrary.Instantiate(string name, ParticleTargets target)`** returns null for an invalid name,
a missing scene, a wrong root type or an unsupported target. Log each bad name once. Cache scenes per map, so
nothing outlives it. Free the instance if it is rejected after creation.

**`ParticleAttachment`** owns one live copy:

```csharp
public static ParticleAttachment Attach(ParticleEffect effect, Node2D ground, Node2D behind, Node2D front, bool alreadyRunning);
public void SetAnchorHeight(float height);
public void SetPresentation(bool visible, float alpha);
public void Release();
public void Free();
```

- Move `Ground`, `Behind`, `Front` and `Light` (into the front layer) out of the scene root, clear `Owner`
  before moving, then free the root. Missing layers are fine.
- Set `Preprocess` **before** nodes enter the tree: `Lifetime` when `alreadyRunning`, otherwise 0.
- `SetAnchorHeight` moves only the behind and front layers, and only for `HpBar` scenes. It must not restart
  emission.
- `Release` sets `Emitting = false`, then frees after the longest `Lifetime / SpeedScale`. It can be called twice.
- `Free` queues every layer for deletion immediately and is safe if the parent is already gone.

These need the engine, so Part 3's self-test covers them. For this task, build and run `run_ambience.sh` to show
nothing regressed.

Commit: `feat(particles): load and attach effect scenes`

---

### Task 3: Character effects

**Files:**
- Create: `Scripts/Particles/CharacterParticleHost.cs`
- Modify: `Scripts/Character/Character.cs`, `Scripts/MapManager.cs`

`CharacterParticleHost` owns three containers, a `ParticleBook<string>` and a dictionary of live attachments.
The character exposes `AddParticle(name, remainingMs)` and `RemoveParticle(name)`.

**Containers**

| Container | Parent | Settings |
|---|---|---|
| Ground | the character | `ZIndex = 13`, `ZAsRelative = false` |
| Behind | `_sortAnchor`, before `_visual` | position set with `_visual` in `UpdateSortAnchor` |
| Front | `_sortAnchor`, after `_visual` | same |

Behind and front must not go inside `_visual`: `ApplyDrawOrder` would push them above the body. A negative z
is also wrong, since it would put them behind trees and walls.

**Behaviour**
- `AddParticle`: ignore durations below `-1`. A live name only resets its deadline. Otherwise instantiate first
  and record it in the book only on success, so a bad name leaves no state.
- `alreadyRunning` is true within 500 ms of the character's spawn.
- Expiry is checked every frame, including while hidden or dead.
- An attachment being released leaves the dictionary at once, so a re-add starts a fresh copy.
- `RepositionOverlays` passes the height: `Height <= 0 ? 48 : Height`.
- Dead means not visible. Translucent means alpha 0.5. Update from `ApplyInvisibility` and `ApplyDeadState`;
  `SetAppearance(UpdateCharacterPacket)` changes both, so the final state must be right after it returns.
- Freeing the character frees everything with it.

`MapManager` listens for both packets, removes both listeners in `_ExitTree`, and ignores unknown login ids.

Commit: `feat(particles): show effects on characters`

---

### Task 4: Tile effects and culling

**Files:**
- Create: `Scripts/Particles/TileParticleLayer.cs`, `Scripts/Particles/ParticleDirector.cs`
- Modify: `Scripts/MapManager.cs`

**Tile placement**
- Key is `(x, y, name)`. Reject tiles outside the map; empty tiles are valid.
- Front goes under `Effects` at `MapCoords.TileBottomCenter(x, y)`. `Effects` comes after `Characters`, so it
  wins the tie with someone on that tile.
- Behind goes under `Effects` 1px higher, with its content moved 1px down. It sorts behind someone on the tile
  but in front of the row to the north.
- Ground goes under a map-level node at z 13.
- `TileUpdatePacket` handling must not touch these.
- `alreadyRunning` is true within 500 ms of `DSM`. Listen for `DoneSendingMapPacket` in `MapManager`. Using the
  scene's ready time is wrong, because effects arrive a round trip later.

**`ParticleDirector`**
- Runs after the camera (process priority above 50).
- Hides attachments outside the visible world rect grown by 256px, which also stops `CPUParticles2D`
  simulation. Expiry must live in the owners, not in hidden nodes.
- Culling combines with dead, hidden and alpha state; neither may overwrite the other.

Leaving the map frees everything. Nothing static may hold nodes.

Commit: `feat(particles): show effects on tiles and cull off-screen ones`

---

### Task 5: Check

```bash
dotnet test tests/Goose2Client.Tests
tools/tests/run_ambience.sh
tools/tests/run_character_icon.sh
```

Run the test suite first, then the two scripts one after the other, since each rebuilds the same project.
Expect only the known baseline failure.
