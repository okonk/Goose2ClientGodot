using System.Linq;
using Godot;
using Goose2Client.Map;
using MapEditor.Core;

namespace Goose2Client;

internal static class ParticlesSelfTest
{
    // Bodies 1/124 have pipeline art in a real checkout; where they don't (e.g. a worktree
    // with generated assets missing) self-contained SpriteFrames are installed instead, the
    // same pattern as CharacterIconSelfTest's body 999998. Expected heights are read from
    // Character.Height (the same source the client uses), so the check holds against both
    // the runner's AnimationHeights fixture lines (stub heights file) and real files.
    private const int BodyA = 1;
    private const int BodyB = 51;

    public static async System.Threading.Tasks.Task Run(GameManager gm)
    {
        // In-product gate behind a project arg; production with no arg never reaches this.
        await gm.ToSignal(gm.GetTree(), SceneTree.SignalName.ProcessFrame);
        bool failed = false;
        try
        {
            await SelfTestBody(gm);
            GD.Print("[particles_selftest] PASS");
        }
        catch (System.Exception e)
        {
            failed = true;
            GD.PrintErr($"ERR_particles_selftest: {e.Message}");
        }
        gm.GetTree().Quit(failed ? 1 : 0);
    }

    private static async System.Threading.Tasks.Task SelfTestBody(GameManager gm)
    {
        var tree = gm.GetTree();

        async System.Threading.Tasks.Task Frame() => await gm.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

        async System.Threading.Tasks.Task WaitMs(long ms)
        {
            ulong start = Time.GetTicksMsec();
            while ((long)(Time.GetTicksMsec() - start) < ms)
                await Frame();
        }

        async System.Threading.Tasks.Task WaitFor(System.Func<bool> cond, long timeoutMs, string what)
        {
            ulong start = Time.GetTicksMsec();
            while (!cond())
            {
                if ((long)(Time.GetTicksMsec() - start) > timeoutMs)
                    throw new System.InvalidOperationException($"timeout waiting for: {what}");
                await Frame();
            }
        }

        void Assert(bool cond, string msg)
        {
            if (!cond)
                throw new System.InvalidOperationException(msg);
        }

        int Count<T>(Node root) where T : Node
        {
            int n = 0;
            foreach (var child in root.GetChildren())
            {
                if (child is T) n++;
                n += Count<T>(child);
            }
            return n;
        }

        System.Collections.Generic.List<T> FindAll<T>(Node root) where T : Node
        {
            var found = new System.Collections.Generic.List<T>();
            foreach (var child in root.GetChildren())
            {
                if (child is T t) found.Add(t);
                found.AddRange(FindAll<T>(child));
            }
            return found;
        }

        Node? FindOne(Node root, string name)
        {
            foreach (var child in root.GetChildren())
            {
                if (child.Name == name) return child;
                var deeper = FindOne(child, name);
                if (deeper != null) return deeper;
            }
            return null;
        }

        Texture2D MakeTexture(int w, int h, Color c)
        {
            var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
            img.Fill(c);
            return ImageTexture.CreateFromImage(img);
        }

        void EnsureFixtureBody(int id)
        {
            if (ResourceLoader.Exists($"res://Assets/Sprites/Bodies/{id}/animations.tres"))
                return;
            Assert(DirAccess.MakeDirRecursiveAbsolute($"res://Assets/Sprites/Bodies/{id}") == Error.Ok,
                $"could not create the fixture body directory {id}");
            var frames = new SpriteFrames();
            frames.AddAnimation("idle-down");
            frames.SetAnimationSpeed("idle-down", 1f);
            frames.AddFrame("idle-down", MakeTexture(32, 48, new Color(0, 1, 0)));
            Assert(ResourceSaver.Save(frames, $"res://Assets/Sprites/Bodies/{id}/animations.tres") == Error.Ok,
                $"fixture body {id} save failed");
        }

        // Layered CHP: <loginId>,<bodyId>,<r>,<g>,<b>,<a>,<state>,<hairId>,6x(0,*),
        // <hairR>,<hairG>,<hairB>,<hairA>,<invisible>,<faceId>,<moveSpeed>,mount(0,*)[,<respawn>]
        string Chp(int loginId, int body, int invisible = 0, int respawn = 0)
            => $"CHP{loginId},{body},255,0,0,255,3,0,0,*,0,*,0,*,0,*,0,*,0,*,255,0,0,255,{invisible},0,255,0,*"
               + (respawn > 0 ? $",{respawn}" : "");

        const string Mkc7 = "MKC7,1,Mon,,,,1,1,3,100,1,255,0,0,255,3,0,0,*,0,*,0,*,0,*,0,*,0,*,255,0,0,255,0,0,0,255,0,0,*";
        const string Mkc8 = "MKC8,1,Mon2,,,,6,6,3,100,1,255,0,0,255,3,0,0,*,0,*,0,*,0,*,0,*,0,*,255,0,0,255,0,0,0,255,0,0,*";

        var doc = MapDocument.Create(32, 32);
        gm.CurrentMap = doc;
        var mapScene = GD.Load<PackedScene>("res://Scenes/Map.tscn").Instantiate<SubViewport>();
        tree.Root.AddChild(mapScene);
        await Frame();
        var mm = gm.CurrentMapManager;
        Assert(mm != null, "MapManager did not register");
        Assert(mapScene.Size.X > 0 && mapScene.Size.Y > 0, "map sub-viewport has no size");

        var effects = mapScene.GetNode<Node2D>("World/Effects");
        int particleBaseline = Count<CpuParticles2D>(tree.Root);
        int lightBaseline = Count<Goose2Client.Map.WorldLight>(tree.Root);
        GD.Print($"[particles_selftest] OK baseline: {particleBaseline} CpuParticles2D, {lightBaseline} WorldLight, viewport {mapScene.Size}");

        EnsureFixtureBody(BodyA);
        EnsureFixtureBody(BodyB);

        gm.PacketManager.Handle(Mkc7);
        gm.PacketManager.Handle("SUC7");
        await Frame();
        var player = mm!.GetCharacter(7);
        Assert(player != null, "MKC did not spawn the local player");
        Assert(player!.X == 0 && player.Y == 0, $"local player at ({player.X},{player.Y}) != (0,0)");
        Assert(mm.MyLoginId == 7, $"MyLoginId {mm.MyLoginId} != 7");
        Assert(Count<Goose2Client.Map.WorldLight>(tree.Root) == lightBaseline + 1, "local player light missing after SUC");

        int charsAfterSpawn = mm.Characters.Count();
        int lightsAfterSpawn = Count<Goose2Client.Map.WorldLight>(tree.Root);
        gm.PacketManager.Handle(Mkc7);
        await Frame();
        player = mm.GetCharacter(7);
        Assert(player is { } && GodotObject.IsInstanceValid(player!), "duplicate MKC dropped the character");
        Assert(mm.Characters.Count() == charsAfterSpawn, $"duplicate MKC left {mm.Characters.Count()} characters (want {charsAfterSpawn})");
        Assert(Count<Goose2Client.Map.WorldLight>(tree.Root) == lightsAfterSpawn, "duplicate MKC changed the light count");
        GD.Print("[particles_selftest] OK local player established; duplicate MKC leaves one character");

        var ground = player!.GetNode<Node2D>("ParticleGround");
        Assert(ground.ZIndex == 13 && !ground.ZAsRelative, "character ParticleGround is not absolute z 13");
        var tileGround = FindOne(mapScene, "TileParticleGround");
        Assert(tileGround is Node2D tg && tg.ZIndex == 13 && !tg.ZAsRelative, "shared TileParticleGround is not absolute z 13");
        GD.Print("[particles_selftest] OK ground layer is absolute z 13 on both hosts");

        void AssertSortOrder()
        {
            var anchor = player.GetNode<Node2D>("SortAnchor");
            int idx(string name)
            {
                var children = anchor.GetChildren();
                for (int i = 0; i < children.Count; i++)
                    if (children[i].Name == name) return i;
                return -1;
            }
            int ib = idx("ParticleBehind"), iv = idx("Visual"), ifr = idx("ParticleFront");
            Assert(ib >= 0 && iv >= 0 && ifr >= 0, "sort anchor lost its particle/body children");
            Assert(ib < iv && iv < ifr, $"sort anchor order behind({ib}) < visual({iv}) < front({ifr}) broken");
        }
        AssertSortOrder();
        gm.PacketManager.Handle("CHH7,2");
        await Frame();
        AssertSortOrder();
        GD.Print("[particles_selftest] OK behind/body/front order survives a facing change");

        foreach (var (name, supports) in new[]
        {
            ("burning", new[] { Goose2Client.Particles.ParticleTargets.Characters, Goose2Client.Particles.ParticleTargets.Tiles }),
            ("poison", new[] { Goose2Client.Particles.ParticleTargets.Characters }),
            ("aura", new[] { Goose2Client.Particles.ParticleTargets.Characters, Goose2Client.Particles.ParticleTargets.Tiles }),
            ("campfire", new[] { Goose2Client.Particles.ParticleTargets.Tiles }),
            ("arcane", new[] { Goose2Client.Particles.ParticleTargets.Characters }),
            ("steam", new[] { Goose2Client.Particles.ParticleTargets.Tiles }),
            ("firewall", new[] { Goose2Client.Particles.ParticleTargets.Tiles }),
            ("firewarning", new[] { Goose2Client.Particles.ParticleTargets.Tiles }),
        })
        {
            Assert(Goose2Client.Particles.ParticleName.IsValid(name), $"scene name '{name}' is invalid");
            var packed = GD.Load<PackedScene>($"res://Effects/Particles/{name}.tscn");
            Assert(packed != null, $"scene {name}.tscn did not load");
            var root = packed!.Instantiate();
            if (root is not Goose2Client.Particles.ParticleEffect effect)
            {
                root.Free();
                throw new System.InvalidOperationException($"scene {name} root is not a ParticleEffect");
            }
            var top = root.GetChildren().Select(c => c.Name).ToList();
            Assert(top.All(n => n == "Ground" || n == "Behind" || n == "Front" || n == "Light"),
                $"scene {name} has disallowed top-level children [{string.Join(",", top)}]");
            Assert(effect.Targets != 0, $"scene {name} has no targets");
            Assert(top.Any(n => n == "Ground" || n == "Behind" || n == "Front"), $"scene {name} has no particle target layer");
            var emitters = FindAll<CpuParticles2D>(root);
            Assert(emitters.Count > 0, $"scene {name} has no emitters");
            Assert(emitters.TrueForAll(p => !p.OneShot), $"scene {name} has a one-shot emitter");
            Assert(emitters.Sum(p => p.Amount) <= 100, $"scene {name} has {emitters.Sum(p => p.Amount)} particles (> 100)");
            Assert(FindAll<Goose2Client.Map.WorldLight>(root).Count <= 1, $"scene {name} has more than one light");
            if (effect.Anchor == Goose2Client.Particles.ParticleAnchor.HpBar)
                Assert((effect.Targets & Goose2Client.Particles.ParticleTargets.Tiles) == 0,
                    $"HP-bar scene {name} supports tiles");
            root.Free();
            foreach (var t in new[] { Goose2Client.Particles.ParticleTargets.Characters, Goose2Client.Particles.ParticleTargets.Tiles })
            {
                var inst = Goose2Client.Particles.ParticleEffectLibrary.Instantiate(name, t);
                if (supports.Contains(t))
                    Assert(inst != null, $"library instantiate {name} for {t} returned null");
                else
                    Assert(inst == null, $"library instantiate {name} for {t} was not rejected");
                inst?.Free();
            }
        }
        GD.Print("[particles_selftest] OK scene checklist: names, ParticleEffect root, targets, child names, looping emitters, <=100 particles, <=1 light, HP-bar has no tiles");

        gm.PacketManager.Handle("APM1,1,campfire,-1");
        await Frame();
        var campFront = effects.GetNode<Node2D>("TileFront(0,0)");
        var campBehind = effects.GetNode<Node2D>("TileBehind(0,0)");
        var camp0 = FindAll<CpuParticles2D>(campFront);
        camp0.AddRange(FindAll<CpuParticles2D>(campBehind));
        Assert(camp0.Count == 3, $"campfire emitter count {camp0.Count} != 3");
        Assert(camp0.TrueForAll(p => p.Preprocess == p.Lifetime && p.Emitting),
            "pre-DSM campfire not pre-warmed (Preprocess == Lifetime)");
        Assert(FindAll<Goose2Client.Map.WorldLight>(effects).Count == 1, "campfire light not under Effects");
        Assert(Count<Goose2Client.Map.WorldLight>(tree.Root) == lightBaseline + 2, "tree light count wrong after campfire");
        GD.Print("[particles_selftest] OK pre-DSM campfire starts pre-warmed (initial map state, already running)");

        gm.PacketManager.Handle("APC7,burning,250");
        await Frame();
        var behind = (Node2D)FindOne(player, "ParticleBehind")!;
        var front = (Node2D)FindOne(player, "ParticleFront")!;
        var burn = new System.Collections.Generic.List<CpuParticles2D>();
        burn.AddRange(FindAll<CpuParticles2D>(behind));
        burn.AddRange(FindAll<CpuParticles2D>(front));
        Assert(burn.Count == 2, $"burning emitter count {burn.Count} != 2");
        Assert(burn.TrueForAll(p => p.Preprocess == p.Lifetime && p.Emitting),
            "early-arrival burning not pre-warmed (Preprocess == Lifetime)");
        var burnLights = FindAll<Goose2Client.Particles.ParticleLight>(player);
        Assert(burnLights.Count == 1, "burning light missing on the character");
        Assert(burnLights[0].GetParent() == front, "burning light not moved into the Front layer at attach");
        GD.Print("[particles_selftest] OK early-arrival burning starts pre-warmed; light attached to the Front layer");

        gm.PacketManager.Handle("APC7,burning,900");
        await Frame();
        var burnAgain = new System.Collections.Generic.List<CpuParticles2D>();
        burnAgain.AddRange(FindAll<CpuParticles2D>(behind));
        burnAgain.AddRange(FindAll<CpuParticles2D>(front));
        Assert(burn.Count == 2 && burn.TrueForAll(p => burnAgain.Contains(p)), "repeated add replaced the node");
        await WaitMs(350);
        Assert(burn.TrueForAll(p => GodotObject.IsInstanceValid(p) && p.Emitting),
            "repeated add did not reset the timer (250 ms deadline still fired)");
        GD.Print("[particles_selftest] OK repeated add keeps the node and resets the timer");

        await WaitFor(() => burn.TrueForAll(p => GodotObject.IsInstanceValid(p) && !p.Emitting), 1500, "burning expiry");
        gm.PacketManager.Handle("APC7,burning,-1");
        await Frame();
        var all = new System.Collections.Generic.List<CpuParticles2D>();
        all.AddRange(FindAll<CpuParticles2D>(behind));
        all.AddRange(FindAll<CpuParticles2D>(front));
        Assert(all.Count == 4, $"emitter count after re-add {all.Count} != 4 (second copy)");
        Assert(burn.TrueForAll(p => GodotObject.IsInstanceValid(p) && !p.Emitting), "first copy not fading after expiry");
        var second = all.Where(p => !ReferenceEquals(p, burn[0]) && !ReferenceEquals(p, burn[1])).ToList();
        Assert(second.Count == 2 && second.TrueForAll(p => p.Emitting), "second copy not emitting");
        Assert(FindAll<Goose2Client.Particles.ParticleLight>(player).Count == 2, "re-add did not build a second light");
        GD.Print("[particles_selftest] OK re-add during the fade makes a second copy");

        gm.PacketManager.Handle("RPC7,burning");
        await Frame();
        Assert(second.TrueForAll(p => GodotObject.IsInstanceValid(p) && !p.Emitting), "removal did not stop emission");
        await WaitFor(() => all.TrueForAll(p => !GodotObject.IsInstanceValid(p)), 3000, "burning fade frees");
        Assert(Count<Goose2Client.Map.WorldLight>(tree.Root) == lightBaseline + 2, "burning lights not freed after the fade");
        GD.Print("[particles_selftest] OK expiry and removal stop emission, then free");

        gm.PacketManager.Handle("DSM");
        await WaitMs(650);
        gm.PacketManager.Handle("APM3,1,campfire,300");
        await Frame();
        var coldFront = effects.GetNode<Node2D>("TileFront(2,0)");
        var coldBehind = effects.GetNode<Node2D>("TileBehind(2,0)");
        var cold = FindAll<CpuParticles2D>(coldFront);
        cold.AddRange(FindAll<CpuParticles2D>(coldBehind));
        Assert(cold.Count == 3, $"post-DSM campfire emitter count {cold.Count} != 3");
        Assert(cold.TrueForAll(p => p.Preprocess == 0.0 && p.Emitting),
            "post-DSM campfire pre-warmed (Preprocess should be 0)");
        await WaitFor(() => cold.TrueForAll(p => GodotObject.IsInstanceValid(p) && !p.Emitting), 1500, "post-DSM campfire expiry");
        GD.Print("[particles_selftest] OK a post-DSM tile effect starts cold (Preprocess 0)");

        // Effective height is the declared height clamped by frame content (min(h, content+4)),
        // so which alternate body yields an observable change depends on the checkout's art
        // (CHP only takes the layered parse layout, so candidates must be layered bodies);
        // try until one does.
        gm.PacketManager.Handle("APC7,poison,-1");
        await Frame();
        int hBefore = player.Height;
        Assert(hBefore > 0, $"body {BodyA} height {hBefore} <= 0 — art or heights missing");
        var bubbles = FindOne(player, "Bubbles") as CpuParticles2D;
        Assert(bubbles != null && bubbles.Emitting, "poison not live on the HP-bar anchor");
        var poisonFront = bubbles!.GetParent() as Node2D;
        Assert(poisonFront != null, "poison Front layer missing");
        Assert(poisonFront!.Position.Y == -hBefore, $"poison Front Y {poisonFront.Position.Y} != {-hBefore}");
        int hAfter = hBefore;
        foreach (var alt in new[] { BodyB, 221 })
        {
            gm.PacketManager.Handle(Chp(7, alt));
            await Frame();
            hAfter = player.Height;
            if (hAfter > 0 && hAfter != hBefore) break;
        }
        Assert(hAfter > 0 && hAfter != hBefore,
            "no alternate body produced an observable height change");
        var bubbles2 = FindOne(player, "Bubbles") as CpuParticles2D;
        Assert(ReferenceEquals(bubbles, bubbles2), "poison restarted on the body change");
        Assert(bubbles2!.Emitting, "poison stopped on the body change");
        Assert(poisonFront.Position.Y == -hAfter, $"poison Front Y {poisonFront.Position.Y} != {-hAfter} after the body change");
        GD.Print("[particles_selftest] OK HP-bar effect moves with height without restarting");

        gm.PacketManager.Handle("APC7,burning,-1");
        await Frame();
        var bl = FindAll<Goose2Client.Particles.ParticleLight>(player);
        Assert(bl.Count == 1, "burning light missing for the presentation check");
        gm.PacketManager.Handle("AMB1000,1000,0,0,0,60000,0");
        await Frame();
        Assert(mm.Ambience.Darkness > 0.5f, $"forced darkness {mm.Ambience.Darkness} <= 0.5");
        float energyFull = 0f;
        for (int i = 0; i < 3; i++)
        {
            await Frame();
            energyFull += bl[0].Energy;
            if (i < 2) await WaitMs(30);
        }
        energyFull /= 3f;
        Assert(energyFull > 0.05f, $"light energy {energyFull} not observable under forced darkness");
        gm.PacketManager.Handle(Chp(7, BodyB, invisible: 1));
        await Frame();
        var flame = FindOne(player, "Flame") as CpuParticles2D;
        Assert(flame != null && Mathf.IsEqualApprox(flame.SelfModulate.A, 0.5f),
            "translucent character emitters alpha != 0.5");
        float energyHalf = 0f;
        for (int i = 0; i < 3; i++)
        {
            await Frame();
            energyHalf += bl[0].Energy;
            if (i < 2) await WaitMs(30);
        }
        energyHalf /= 3f;
        Assert(System.Math.Abs(energyHalf - 0.5f * energyFull) <= 0.25f * energyFull,
            $"light energy {energyHalf} at alpha 0.5 not ~half of {energyFull}");
        gm.PacketManager.Handle(Chp(7, BodyB));
        await Frame();
        gm.PacketManager.Handle("RPC7,burning");
        await WaitFor(() => FindAll<Goose2Client.Particles.ParticleLight>(player).Count == 0, 3000, "burning light fade free");
        GD.Print($"[particles_selftest] OK translucent: emitter alpha 0.5, light energy {energyFull} -> {energyHalf} at forced darkness");

        int charsBefore8 = mm.Characters.Count();
        int lightsBefore8 = Count<Goose2Client.Map.WorldLight>(tree.Root);
        gm.PacketManager.Handle(Mkc8);
        await Frame();
        var c8 = mm.GetCharacter(8);
        Assert(c8 != null, "second MKC did not spawn");
        gm.PacketManager.Handle(Mkc8);
        await Frame();
        c8 = mm.GetCharacter(8);
        Assert(c8 is { } && GodotObject.IsInstanceValid(c8), "duplicate MKC8 dropped the character");
        Assert(mm.Characters.Count() == charsBefore8 + 1, $"duplicate MKC8 left {mm.Characters.Count()} characters");
        gm.PacketManager.Handle("APC8,burning,-1");
        await Frame();
        var c8Parts = FindAll<CpuParticles2D>(c8!);
        Assert(c8Parts.Count == 2 && c8Parts.TrueForAll(p => p.Emitting), "burning not live on character 8");
        var c8Light = FindAll<Goose2Client.Particles.ParticleLight>(c8!);
        Assert(c8Light.Count == 1, "burning light missing on character 8");
        gm.PacketManager.Handle(Chp(8, BodyA, invisible: 1));
        await Frame();
        Assert(!c8!.Visible, "non-party invisible character not hidden");
        Assert(c8Parts.Select(p => p.GetParent()).Distinct().All(l => !((CanvasItem)l).Visible), "hidden character's layers still visible");
        Assert(!c8Light[0].Visible, "hidden character's light still visible");
        gm.PacketManager.Handle("ERC8");
        await Frame();
        Assert(mm.GetCharacter(8) == null, "ERC did not erase the character");
        Assert(mm.Characters.Count() == charsBefore8, "character count not back to baseline after ERC");
        Assert(Count<Goose2Client.Map.WorldLight>(tree.Root) == lightsBefore8, "light count not back to baseline after ERC");
        gm.PacketManager.Handle("APC8,burning,-1");
        gm.PacketManager.Handle("APC8,poison,100");
        await Frame();
        Assert(Count<Goose2Client.Map.WorldLight>(tree.Root) == lightsBefore8, "late particle packets for an erased character created nodes");
        GD.Print("[particles_selftest] OK hidden character hides layers and light; duplicate MKC leaves one character; ERC frees everything and later packets no-op");

        int partsJ = Count<CpuParticles2D>(tree.Root);
        int lightsJ = Count<Goose2Client.Map.WorldLight>(tree.Root);
        gm.PacketManager.Handle("APC7,nope,100");
        gm.PacketManager.Handle("APC7,campfire,100");
        gm.PacketManager.Handle("APM33,1,campfire,100");
        gm.PacketManager.Handle("APC999,burning,100");
        gm.PacketManager.Handle("APC7,burning,-2");
        await Frame();
        Assert(Count<CpuParticles2D>(tree.Root) == partsJ && Count<Goose2Client.Map.WorldLight>(tree.Root) == lightsJ
               && mm.Characters.Count() == 1, "bad inputs changed node counts");
        GD.Print("[particles_selftest] OK bad inputs (unknown name, wrong target, OOB tile, unknown character, duration -2) create nothing");

        gm.PacketManager.Handle("APC7,aura,-1");
        await Frame();
        var sparkles = FindOne(player, "Sparkles") as CpuParticles2D;
        Assert(sparkles != null && sparkles.Emitting, "aura not live");
        var auraFront = (CanvasItem)sparkles!.GetParent();
        Assert(auraFront.Visible, "aura Front layer not visible while alive");
        gm.PacketManager.Handle(Chp(7, BodyB, respawn: 10));
        await Frame();
        Assert(player.IsDead, "CHP respawn token did not kill the character");
        Assert(!auraFront.Visible, "dead character's effect not hidden");
        Assert(sparkles.Emitting, "dead presentation must not stop emission");
        gm.PacketManager.Handle("APC7,burning,250");
        await Frame();
        var deadSmoke = FindAll<CpuParticles2D>(behind);
        Assert(deadSmoke.Count == 1 && deadSmoke[0].Emitting, "burning not added on the dead character");
        var deadLight = FindAll<Goose2Client.Particles.ParticleLight>(player);
        Assert(deadLight.Count == 1 && !deadLight[0].Visible, "dead character's burning light visible");
        await WaitFor(() => !deadSmoke[0].Emitting && !(FindOne(player, "Flame") is CpuParticles2D f && f.Emitting), 1500,
            "burning expiry while dead");
        gm.PacketManager.Handle(Chp(7, BodyB));
        await Frame();
        Assert(!player.IsDead, "revive CHP did not clear the dead state");
        Assert(ReferenceEquals(FindOne(player, "Sparkles"), sparkles) && sparkles.Emitting && auraFront.Visible,
            "still-active aura did not reappear after revive");
        Assert(FindAll<Goose2Client.Particles.ParticleLight>(player).Count == 1, "revive built nodes");
        Assert(FindOne(player, "Flame") is not CpuParticles2D { Emitting: true }, "revive brought back the expired effect");
        await WaitFor(() => FindOne(player, "Flame") == null && FindAll<Goose2Client.Particles.ParticleLight>(player).Count == 0,
            3000, "burning fade free after revive");
        gm.PacketManager.Handle("RPC7,aura");
        await Frame();
        GD.Print("[particles_selftest] OK a timer runs out while dead and a revive does not bring it back; the still-active aura reappears after revive");

        gm.PacketManager.Handle("APM1,1,campfire,-1");
        await Frame();
        var tupFront = effects.GetNode<Node2D>("TileFront(0,0)");
        var tupBehind = effects.GetNode<Node2D>("TileBehind(0,0)");
        var tupCamp = FindAll<CpuParticles2D>(tupFront);
        tupCamp.AddRange(FindAll<CpuParticles2D>(tupBehind));
        Assert(tupCamp.Count == 3 && tupCamp.TrueForAll(p => p.Emitting), "TUP campfire not live");
        var bottom = MapCoords.TileBottomCenter(0, 0);
        Assert(tupFront.Position == bottom, $"TileFront(0,0) at {tupFront.Position} != {bottom}");
        Assert(tupBehind.Position == bottom - new Vector2(0, 1), $"TileBehind(0,0) at {tupBehind.Position} != {bottom - new Vector2(0, 1)}");
        gm.PacketManager.Handle("TUP1,1,0,0,0,0,0,0,0,0,0,0,0");
        await Frame();
        var tupAfter = FindAll<CpuParticles2D>(tupFront);
        tupAfter.AddRange(FindAll<CpuParticles2D>(tupBehind));
        Assert(tupAfter.Count == 3 && tupCamp.TrueForAll(p => tupAfter.Contains(p)) && tupAfter.TrueForAll(p => p.Emitting),
            "TUP rebuilt the tile effect");
        Assert(tupFront.Position == bottom && tupBehind.Position == bottom - new Vector2(0, 1),
            "TUP moved the tile containers");
        gm.PacketManager.Handle("RPM1,1,campfire");

        gm.PacketManager.Handle("APM1,1,firewall,-1");
        await Frame();
        var fireSheet = FindAll<Goose2Client.Particles.FlameSheet>(tupFront).SingleOrDefault();
        Assert(fireSheet is { Dying: false, Heat: < 1f }, "new firewall did not start growing from low heat");
        await WaitFor(() => fireSheet!.Heat == 1f, 2000, "firewall ignite");
        gm.PacketManager.Handle("RPM1,1,firewall");
        await Frame();
        Assert(GodotObject.IsInstanceValid(fireSheet) && fireSheet!.Dying, "removed firewall did not die down");
        await WaitFor(() => !GodotObject.IsInstanceValid(fireSheet), 3000, "firewall freed after dying down");
        GD.Print("[particles_selftest] OK firewall grows when lit and dies down when removed");

        GD.Print("[particles_selftest] OK tile effect survives TUP and sorts around the standing occupant");

        // ~256 px cull margin around the viewport (ParticleDirector), so stay a buffer inside it.
        int cullX = (int)System.Math.Clamp((mapScene.Size.X / 2f + 256f - 96f) / 32f, 1f, 30f);
        gm.PacketManager.Handle($"APM{cullX + 1},1,campfire,-1");
        await Frame();
        var cullFront = effects.GetNode<Node2D>($"TileFront({cullX},0)");
        var cullBehind = effects.GetNode<Node2D>($"TileBehind({cullX},0)");
        var cullCamp = FindAll<CpuParticles2D>(cullFront);
        cullCamp.AddRange(FindAll<CpuParticles2D>(cullBehind));
        Assert(cullCamp.Count == 3, "cull campfire emitters missing");
        var cullLayers = cullCamp.Select(p => (CanvasItem)p.GetParent()).Distinct().ToList();
        Assert(cullLayers.All(l => l.Visible), "far campfire not visible from (0,0)");
        player.TeleportTo(31, 31);
        await Frame();
        Assert(cullLayers.All(l => !l.Visible), "off-screen campfire not culled");
        // (x,y,name) is the dedupe key, so the timed copy gets its own tile — also off-screen.
        int CullCount(Node2D tf, Node2D tb) => FindAll<CpuParticles2D>(cullFront).Count + FindAll<CpuParticles2D>(cullBehind).Count
                                           + FindAll<CpuParticles2D>(tf).Count + FindAll<CpuParticles2D>(tb).Count;
        gm.PacketManager.Handle($"APM{cullX + 1},2,campfire,300");
        await Frame();
        var timedFront = effects.GetNode<Node2D>($"TileFront({cullX},1)");
        var timedBehind = effects.GetNode<Node2D>($"TileBehind({cullX},1)");
        Assert(CullCount(timedFront, timedBehind) == 6, $"cull-tile emitter count {CullCount(timedFront, timedBehind)} != 6");
        await WaitMs(400);
        Assert(CullCount(timedFront, timedBehind) == 6, "off-screen timed campfire freed too early");
        var timedAll = FindAll<CpuParticles2D>(timedFront);
        timedAll.AddRange(FindAll<CpuParticles2D>(timedBehind));
        Assert(timedAll.TrueForAll(p => GodotObject.IsInstanceValid(p) && !p.Emitting),
            "off-screen timed campfire kept emitting past its lifetime");
        await WaitFor(() => CullCount(timedFront, timedBehind) == 3, 3000, "off-screen timed campfire free");
        var cullRemain = FindAll<CpuParticles2D>(cullFront);
        cullRemain.AddRange(FindAll<CpuParticles2D>(cullBehind));
        Assert(cullRemain.Count == 3 && cullRemain.TrueForAll(p => p.Emitting), "persistent cull campfire disturbed");
        player.TeleportTo(0, 0);
        await Frame();
        Assert(cullLayers.All(l => l.Visible), "campfire not restored when back on-screen");
        gm.PacketManager.Handle($"RPM{cullX + 1},1,campfire");
        GD.Print($"[particles_selftest] OK off-screen effects hide, come back, and still expire (tile {cullX},0)");

        await WaitFor(() => tree.GetNodesInGroup(Goose2Client.Particles.ParticleLight.Group).Count == 0, 4000,
            "all campfire lights freed before the budget check");

        // Zones hide on tiles without a floor graphic, and this map is blank.
        foreach (var (x, y) in new[] { (0, 0), (1, 0), (0, 1) })
            doc.SetLayer(x, y, 0, new MapTileLayer(1, 1));
        gm.PacketManager.Handle("ZADD900,0,0,lava,60000,1,1,2,1,1,2");
        gm.PacketManager.Handle("ZADD901,0,0,heal,60000,4,4");
        await Frame();
        var lavaFloors = FindAll<Goose2Client.Map.LavaFloor>(mm!.GroundZones);
        Assert(lavaFloors.Count == 1, $"lava floor count {lavaFloors.Count} != 1");
        Assert(lavaFloors[0].Material is ShaderMaterial { Shader: not null }, "lava shader did not load");
        Assert(FindAll<Goose2Client.Particles.ParticleLight>(lavaFloors[0]).Count == 1, "lava zone should share one light");
        gm.PacketManager.Handle("ZDEL900");
        gm.PacketManager.Handle("ZDEL901");
        await WaitFor(() => tree.GetNodesInGroup(Goose2Client.Particles.ParticleLight.Group).Count == 0, 2000,
            "lava light freed with its zone");
        GD.Print("[particles_selftest] OK a lava zone draws a molten floor with one shared light and frees both");
        var cluster = new System.Collections.Generic.List<(int, int)>();
        for (int y = 0; y < 5 && cluster.Count < 40; y++)
            for (int x = 0; x < 10 && cluster.Count < 40; x++)
                if ((x, y) != (0, 0))
                    cluster.Add((x, y));
        Assert(cluster.Count == 40, "cluster layout did not yield 40 tiles");
        foreach (var (x, y) in cluster)
            gm.PacketManager.Handle($"APM{x + 1},{y + 1},campfire,-1");
        await Frame();
        var budgetLights = FindAll<Goose2Client.Particles.ParticleLight>(mapScene);
        Assert(budgetLights.Count == 40, $"campfire light count {budgetLights.Count} != 40");
        int enabled = budgetLights.Count(l => l.Enabled);
        int disabled = budgetLights.Count(l => !l.Enabled);
        Assert(enabled == 32 && disabled == 8,
            $"light budget: {enabled} enabled (want 32), {disabled} disabled (want 8)");
        foreach (var (x, y) in cluster)
            gm.PacketManager.Handle($"RPM{x + 1},{y + 1},campfire");
        GD.Print("[particles_selftest] OK only 32 lights are enabled with 40 campfires");

        // Map-transition overlap: a second map instance coexists with the first, so both
        // directors run in the same frames and must each budget only their own map's lights.
        await WaitFor(() => tree.GetNodesInGroup(Goose2Client.Particles.ParticleLight.Group).Count == 0, 4000,
            "budget campfires freed before the overlap check");
        var secondMap = GD.Load<PackedScene>("res://Scenes/Map.tscn").Instantiate<SubViewport>();
        tree.Root.AddChild(secondMap);
        await Frame();
        var secondMm = secondMap.GetNode<MapManager>("World");
        Assert(secondMm != null, "second map has no MapManager");
        foreach (var (x, y) in cluster)
            gm.PacketManager.Handle($"APM{x + 1},{y + 1},campfire,-1");
        await Frame();
        var firstLights = FindAll<Goose2Client.Particles.ParticleLight>(mapScene);
        var secondLights = FindAll<Goose2Client.Particles.ParticleLight>(secondMap);
        Assert(firstLights.Count == 40 && secondLights.Count == 40,
            $"overlap light counts {firstLights.Count}/{secondLights.Count} != 40/40");
        int firstEnabled = firstLights.Count(l => l.Enabled);
        int secondEnabled = secondLights.Count(l => l.Enabled);
        Assert(firstEnabled == 32 && secondEnabled == 32,
            $"overlap budget: first {firstEnabled}, second {secondEnabled} enabled (want 32/32 each)");
        secondMap.QueueFree();
        await Frame();
        await Frame();
        Assert(!GodotObject.IsInstanceValid(secondMap), "second map still valid after free");
        var firstAfter = FindAll<Goose2Client.Particles.ParticleLight>(mapScene);
        Assert(firstAfter.Count == 40, $"first map lost campfires when the second map freed ({firstAfter.Count} != 40)");
        var groupAfter = tree.GetNodesInGroup(Goose2Client.Particles.ParticleLight.Group);
        Assert(groupAfter.Count == 40 && groupAfter.All(firstAfter.Contains),
            "second map lights survived its free");
        foreach (var (x, y) in cluster)
            gm.PacketManager.Handle($"RPM{x + 1},{y + 1},campfire");
        await WaitFor(() => tree.GetNodesInGroup(Goose2Client.Particles.ParticleLight.Group).Count == 0, 4000,
            "overlap campfires freed before the map-free check");
        GD.Print("[particles_selftest] OK overlapping maps each budget only their own 40 campfires");

        mapScene.QueueFree();
        await Frame();
        await Frame();
        Assert(gm.CurrentMapManager == null, "MapManager back-reference not cleared on free");
        Assert(!GodotObject.IsInstanceValid(mapScene), "map scene still valid after free");
        Assert(Goose2Client.Particles.ParticleEffectLibrary.SceneCount == 0,
            $"scene cache count {Goose2Client.Particles.ParticleEffectLibrary.SceneCount} != 0 after map exit");
        Assert(Count<CpuParticles2D>(tree.Root) == particleBaseline,
            $"particle count {Count<CpuParticles2D>(tree.Root)} != baseline {particleBaseline}");
        Assert(Count<Goose2Client.Map.WorldLight>(tree.Root) == lightBaseline,
            $"light count {Count<Goose2Client.Map.WorldLight>(tree.Root)} != baseline {lightBaseline}");
        Assert(FindOne(tree.Root, "TileParticleGround") == null, "TileParticleGround survived map exit");
        GD.Print("[particles_selftest] OK map exit: cache empty, counts at baseline, no TileParticleGround");

        // Let the attachments' deferred-free timers (armed at the 2 s smoke lifetime) fire
        // into the dead tree; reaching the PASS print is the assertion.
        var waitStart = Time.GetTicksMsec();
        while (Time.GetTicksMsec() - waitStart < 3000)
            await Frame();
        GD.Print("[particles_selftest] OK deferred frees after map exit did not throw");
    }
}
