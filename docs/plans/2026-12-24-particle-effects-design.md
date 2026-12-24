# Particle Effects — Design

The server attaches named, looping particle effects to characters and map tiles. The client owns what each
name looks like: one Godot scene per effect, optionally with a light. Buffs, equipment, scripts and a GM
command can turn effects on.

Plans: server `illutiagooseserver/docs/plans/2026-12-24-particle-effects-part1-server.md`; client
`2026-12-24-particle-effects-part2-client-core.md` and `2026-12-24-particle-effects-part3-scenes.md`.

## Decisions

| Topic | Decision |
|---|---|
| Visual definition | One `.tscn` per effect at `res://Effects/Particles/<name>.tscn`. The file name is the effect name. Not under `Assets/`, which git ignores. |
| Names | Case-sensitive, `[A-Za-z0-9_.-]+`. |
| Duration | Remaining milliseconds. `-1` persistent, `0` already expired. |
| Sources (v1) | Buffs/spell effects, equipment, scripts and GM command. |
| Overlapping sources | One visible effect per name and target. Longest remaining time wins; persistent beats timed. |
| Server state | Derived from current buffs, gear and script entries, then diffed against the last known set. No per-source keys, because recasts swap a buff's spell in place and NPC respawn replaces the buff list. |
| Looping only | One-off bursts stay with the existing spell animations. |
| Lights | Part of the effect scene. The server's `LGT` system is unchanged and the two add together. |

## 1. Packets

```text
APC<loginId>,<name>,<remainingMs>      RPC<loginId>,<name>
APM<x>,<y>,<name>,<remainingMs>        RPM<x>,<y>,<name>
```

Tiles are 1-based on the wire. Clients ignore unknown prefixes, so either side can ship first.

## 2. Server

**Character effects.** The active set is the union of:
- buffs whose spell effect has a `particle` property. Normal timed buffs use their remaining time; item
  buffs, ground-zone buffs and buffs without a duration are persistent until removed;
- equipped items whose template has a `particle` property (persistent). An item whose equip spell has a
  particle also works, through its item buff;
- script entries, persistent or timed.

After any buff, gear or script change the active set is compared with the last known set, and only
differences are sent (`RPC` for gone, `APC` for new or changed expiry) to the character and everyone in range.
The known set is updated even when nothing may be sent (loading, dead, hidden), otherwise a later identical
add would be skipped.

Spawn packets (`MKC`) carry the active set the way they carry `LGT`. The Aspereta script replaces the spawn
packet functions and carries neither.

A hidden GM's particle updates go only to that GM. Existing GM-visibility leaks in other packets are out of
scope and handled separately.

**Tile effects.** Stored per map, set by scripts or the GM command. Re-adding a name on a tile replaces it.
Sent to the whole map on change, and to a player in `Map.AddPlayer` right after ground zones.

**Lifetime.** Timed script and tile effects end on the client by themselves; the server drops expired ones
the next time it reads or changes them. Script effects on players survive map changes but not logout; on NPCs
they clear at respawn. Tile effects clear on restart.

**Data.** `spell_effects` gains a JSON `properties` column, like items and NPCs, with `{"particle":"burning"}`.
Unreadable JSON is logged and treated as empty. Invalid names are logged at load and ignored. The sheet
importer reads columns by position, so `properties` is the last column; empty cells use the default.

**GM command**

```text
/particle <name> [seconds]
/particle off <name>
/particle tile <x> <y> <name> [seconds]
/particle tile <x> <y> off <name>
```

## 3. Client

**Scene contract.** The root has the `ParticleEffect` script:
- `Targets`: characters, tiles or both;
- `Anchor`: feet, or HP-bar height (character-only scenes).

Optional children `Ground`, `Behind` and `Front` hold any number of `CPUParticles2D` nodes, and an optional
`Light` holds radius, intensity, colour and flicker. The scene origin is the anchor point, so offsets are made
by moving nodes. The feet origin is the bottom centre of the tile, and tile effects use that same point, so a
scene used for both lines up the same way.

| Layer | Draws |
|---|---|
| `Ground` | z 13: above ground zones (12), below dropped items (14), objects and characters (15) |
| `Behind` | just behind this character, or behind someone standing on the tile |
| `Front` | just in front of them |

`Ground` exists because a wide aura in `Behind` would sort at the character's row and cover the feet of
people standing to the north.

**HP-bar height** is `Character.Height` with the bars' 48px fallback. It is refreshed in
`RepositionOverlays()`, which already runs on facing, pose, mount and appearance changes.

**Visibility.** Effects are hidden on hidden or dead characters and drawn at the same reduced alpha on
translucent ones, lights included. Timers keep running. Off-screen effects are hidden, which also stops their
simulation.

**Timing**
- A repeated add only resets the timer.
- On expiry or removal, emission stops and particles and light fade out.
- A re-add during the fade starts a fresh copy.
- Character removal and map changes clean up at once.
- An effect arriving within 500 ms of the character's spawn, or of the server's `DSM` for tiles, starts
  mid-animation. `DSM` is used because effects arrive one round trip after the map scene is ready.

**Failures.** Unknown names, wrong targets, out-of-bounds tiles, unknown characters and negative durations
other than `-1` are ignored. Bad names are logged once each.

**Limits.** 100 particles per scene (self-test) and 32 enabled effect lights nearest the camera. Godot also
applies at most 16 lights to each 64px light-map cell. These are starting numbers, to be tuned on mobile.

## 4. Starter effects

| Name | Contents |
|---|---|
| `burning` | front flames, smoke behind, flickering light |
| `poison` | bubbles at HP-bar height |
| `aura` | wide ground circle, rising sparkles |
| `campfire` | tile-only fire with a light |

Textures are generated gradients inside the scenes.

## Deferred

- NPC template effects and map-placed effects
- Map editor previews: a Godot tool can export each scene as a looping image sheet for the editor to play
- Server-controlled tile lights and buff lights
- A player setting to turn effects off
- A custom effect editor
- Server-side checking that a name exists in the client
- Choosing which existing spells and items use effects
