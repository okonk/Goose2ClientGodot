# Particle Effects Part 3 (Scenes, Lights, Self-Test) Implementation Plan

**Goal:** Add effect lights, the four starter effects and an in-engine self-test for the whole feature.

**Architecture:** `ParticleLight` is a scene-friendly `PointLight2D` using the same maths as `EntityLight`.
`ParticleDirector` enforces the light limit. The self-test follows `AmbienceSelfTest`.

**Tech Stack:** Godot 4.8 C#, .NET 11, xUnit.

Part 3 of 3; needs Part 2. Design: `2026-12-24-particle-effects-design.md`.

## APIs verified

| API | Where |
|---|---|
| `EntityLight`: texture, scale, rotation, `LightMapOverlay.Target`, energy from `Darkness` and flicker | `Scripts/Map/EntityLight.cs` |
| Lights must target the light map layer; 16 lights per 64px cell | `Scripts/Map/LightMapOverlay.cs:12`, `:28` |
| `MapLightMath.Reach`, `Rotation(seed)`, `FlickerFactor(flicker, time, seed)` | `src/MapEditor.Core/MapLightMath.cs` |
| `MapManager.Ambience`, `AmbienceManager.Darkness` | `Scripts/MapManager.cs`, `Scripts/Map/AmbienceManager.cs:16` |
| Self-test dispatch by `+selftest=<name>` | `Scripts/GameManager.cs:269` |
| Runner script pattern | `tools/tests/run_ambience.sh` |

---

### Task 1: Effect lights

**Files:**
- Create: `Scripts/Particles/ParticleLight.cs`, `Scripts/Particles/ParticleLightBudget.cs`
- Modify: `Scripts/Particles/ParticleAttachment.cs`, `Scripts/Particles/ParticleDirector.cs`
- Test: `tests/Goose2Client.Tests/ParticleLightBudgetTests.cs`

`ParticleLight : PointLight2D` exports `Radius`, `Intensity`, `LightColor` and `Flicker` (0 to 1). It sets up
like `EntityLight`, with a per-instance seed so neighbouring fires don't flicker together.

`Energy = Intensity * Darkness * FlickerFactor * alpha * fade`

- `alpha` and `fade` are multiplied in explicitly, because `Modulate` does not dim a `Light2D`.
- On `Release`, `fade` goes to 0 over the time the particles take to die.
- With no map (for example in the editor) energy is 0 and nothing throws.

```csharp
public static class ParticleLightBudget
{
    public const int MaxLights = 32;
    public static HashSet<int> Nearest(IReadOnlyList<Vector2> positions, Vector2 camera, int max = MaxLights);
}
```

The director considers only visible lights and sets `Enabled`. Ties break by index, so lights don't swap every
frame.

Tests: under the limit all are chosen; over it the nearest are; equal distances are stable; empty input.

Commit: `feat(particles): add lights to effects`

---

### Task 2: Starter scenes

**Files:** `Effects/Particles/{burning,poison,aura,campfire}.tscn`

| Name | Targets | Anchor | Layers | Light |
|---|---|---|---|---|
| `burning` | both | feet | front flames (additive), behind smoke | orange, flicker 0.15 |
| `poison` | characters | HP bar | front green bubbles | none |
| `aura` | both | feet | ground circle about 80px wide, front sparkles | none |
| `campfire` | tiles | feet | front flames and embers, behind smoke | radius 144, flicker 0.2 |

- Textures are `GradientTexture2D` sub-resources inside each scene, so there are no image files to import.
- At most 100 particles per scene in total. No one-shot nodes.
- Smoke and embers use `LocalCoords = false`, so they trail behind a moving character. Flames use `true`.
- `git check-ignore Effects/Particles/burning.tscn` must print nothing.

Commit: `feat(particles): add starter effects`

---

### Task 3: Self-test

**Files:**
- Create: `Scripts/ParticlesSelfTest.cs`, `tools/tests/run_particles.sh`
- Modify: `Scripts/GameManager.cs` (dispatch `+selftest=particles`)

Base the runner on `run_ambience.sh`. Drive everything through `PacketManager.Handle`, as `AmbienceSelfTest`
does. Use timed effects of a few hundred milliseconds, so the run finishes well under a minute.

**Every scene:** valid name; `ParticleEffect` root; at least one target; only the allowed child names; every
emitter loops; 100 particles at most; at most one light; an HP-bar scene does not support tiles.

**Behaviour**

| Invariant | Check |
|---|---|
| Behind, body, front order survives a facing change | child order in the sort anchor after `CHH` |
| Ground layer is absolute z 13 | both hosts |
| HP-bar effect moves with height, without restarting | change body with `CHP`; same node instance |
| Repeated add keeps the node and resets the timer | short add, long add, wait past the first |
| Expiry and removal stop emission, then free | wait past the lifetime |
| Re-add during the fade makes a second copy | immediate `RPC` then `APC` |
| Hidden, dead and translucent states apply, also to the light | `CHP` variants |
| A timer runs out while dead; a revive does not bring it back | short timer |
| Reappears after revive if still active | persistent effect |
| Duplicate `MKC` and `ERC` leave nothing behind | node counts |
| Unknown name, wrong target, bad tile, unknown character and duration `-2` do nothing | no throw, no nodes |
| Tile effect survives `TUP` and sorts around an occupant | positions |
| Early arrival starts mid-animation; a later one does not | `Preprocess` |
| Off-screen effects hide, come back, and still expire | move camera |
| Only 32 lights are enabled | 40 light effects |
| Freeing the map frees everything; later packets don't throw | node counts |

Break one rule on purpose, such as putting `Behind` inside `_visual`, and confirm the self-test fails before
restoring it.

Commit: `test(particles): add in-engine self-test`

---

### Task 4: Full check and manual review

```bash
dotnet test tests/Goose2Client.Tests
tools/tests/run_particles.sh
tools/tests/run_ambience.sh
tools/tests/run_character_icon.sh
```

Run these one after the other, since the scripts rebuild the same project.

**By eye, against a server with Part 1** (use `/particle`):
- each effect on yourself while walking, turning, mounted and dead, and beside trees and roofs
- `aura` with someone standing one tile north
- `burning` and `campfire` at night, alone and in a group of ten
- walking away from a campfire and back: it should already be burning
- frame rate on a phone with several effects on screen

Report what was and wasn't checked by eye.
