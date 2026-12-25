using Godot;
using Goose2Client.Map;
using MapEditor.Core;

namespace Goose2Client;

internal static class ParticlesSelfTest
{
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

        var doc = MapDocument.Create(4, 4);
        gm.CurrentMap = doc;
        var mapScene = GD.Load<PackedScene>("res://Scenes/Map.tscn").Instantiate<SubViewport>();
        tree.Root.AddChild(mapScene);
        await Frame();
        var mm = gm.CurrentMapManager;
        Assert(mm != null, "MapManager did not register");

        var effects = mapScene.GetNode<Node2D>("World/Effects");
        int particleBaseline = Count<CpuParticles2D>(tree.Root);
        int lightBaseline = Count<PointLight2D>(tree.Root);
        GD.Print($"[particles_selftest] OK baseline: {particleBaseline} CpuParticles2D, {lightBaseline} PointLight2D");

        foreach (var (name, target) in new[]
        {
            ("burning", Goose2Client.Particles.ParticleTargets.Characters),
            ("poison", Goose2Client.Particles.ParticleTargets.Characters),
            ("aura", Goose2Client.Particles.ParticleTargets.Characters),
            ("campfire", Goose2Client.Particles.ParticleTargets.Tiles),
        })
        {
            var instance = Goose2Client.Particles.ParticleEffectLibrary.Instantiate(name, target);
            Assert(instance != null, $"library instantiate {name} returned null");
            instance!.Free();
        }
        GD.Print("[particles_selftest] OK library instantiates all four starter scenes");

        gm.PacketManager.Handle("MKC7,1,Mon,,,0,3,4,1,50,999998,255,0,0,255,0,0,0,999,0");
        gm.PacketManager.Handle("SUC7");
        await Frame();
        var mc = mm!.GetCharacter(7);
        Assert(mc != null, "MKC did not spawn the local player");
        var player = mc!;
        Assert(mm.MyLoginId == 7, $"MyLoginId {mm.MyLoginId} != 7");
        Assert(Count<PointLight2D>(tree.Root) == lightBaseline + 1, "local player light missing after SUC");
        GD.Print("[particles_selftest] OK local player established");

        gm.PacketManager.Handle("APC7,burning,100");
        await Frame();
        var ground = FindOne(player, "ParticleGround");
        var behind = FindOne(player, "ParticleBehind");
        var front = FindOne(player, "ParticleFront");
        Assert(ground != null && behind != null && front != null, "character particle containers missing");
        var burning = new System.Collections.Generic.List<CpuParticles2D>();
        burning.AddRange(FindAll<CpuParticles2D>(behind!));
        burning.AddRange(FindAll<CpuParticles2D>(front!));
        Assert(burning.Count == 2, $"burning container particle count {burning.Count} != 2");
        Assert(burning.TrueForAll(p => p.Emitting), "burning not emitting after APC");
        Assert(Count<CpuParticles2D>(tree.Root) == particleBaseline + 2, "tree particle count did not grow by 2");
        GD.Print("[particles_selftest] OK character attachment: burning live with 2 CpuParticles2D");

        // Timed effect (100 ms): the host's per-frame Tick expires it via Release — emission stops
        // and a deferred free is armed for the 1.5 s lifetime, which outlives the map free below.
        bool AllExpired() => burning.TrueForAll(p => GodotObject.IsInstanceValid(p) && !p.Emitting);

        int expiryFrames = 0;
        while (expiryFrames < 1200)
        {
            bool anyEmitting = false;
            foreach (var p in burning)
                if (GodotObject.IsInstanceValid(p) && p.Emitting) { anyEmitting = true; break; }
            if (!anyEmitting) break;
            await Frame();
            expiryFrames++;
        }
        Assert(AllExpired(), "burning did not expire to emitting-off within 1200 frames");
        Assert(Count<CpuParticles2D>(tree.Root) == particleBaseline + 2, "expired burning freed instead of deferring its free");
        GD.Print($"[particles_selftest] OK expiry: Release stopped emission at frame {expiryFrames}, attachment still fading");

        gm.PacketManager.Handle("RPC1,1,campfire,-1");
        await Frame();
        Assert(FindAll<CpuParticles2D>(effects).Count == 3, "campfire particles not under Effects (want 3)");
        Assert(FindAll<PointLight2D>(effects).Count == 1, "campfire light not under Effects");
        // +3: local player, campfire, and the burning light still fading out on its deferred free.
        Assert(Count<PointLight2D>(tree.Root) == lightBaseline + 3, "tree light count did not grow for campfire");
        Assert(mapScene.GetNode<Node2D>("World").GetNodeOrNull("TileParticleGround") != null,
            "shared TileParticleGround missing under MapManager");
        Assert(Goose2Client.Particles.ParticleEffectLibrary.SceneCount == 4,
            $"scene cache count {Goose2Client.Particles.ParticleEffectLibrary.SceneCount} != 4");
        GD.Print("[particles_selftest] OK tile attachment: campfire particles+light live, cache holds all four scenes");

        mapScene.QueueFree();
        await Frame();
        await Frame();
        Assert(gm.CurrentMapManager == null, "MapManager back-reference not cleared on free");
        Assert(!GodotObject.IsInstanceValid(mapScene), "map scene still valid after free");
        Assert(Goose2Client.Particles.ParticleEffectLibrary.SceneCount == 0,
            $"scene cache count {Goose2Client.Particles.ParticleEffectLibrary.SceneCount} != 0 after map exit");
        Assert(Count<CpuParticles2D>(tree.Root) == particleBaseline,
            $"particle count {Count<CpuParticles2D>(tree.Root)} != baseline {particleBaseline}");
        Assert(Count<PointLight2D>(tree.Root) == lightBaseline,
            $"light count {Count<PointLight2D>(tree.Root)} != baseline {lightBaseline}");
        Assert(FindOne(tree.Root, "TileParticleGround") == null, "TileParticleGround survived map exit");
        GD.Print("[particles_selftest] OK map exit: cache empty, counts at baseline, no TileParticleGround");

        // Let the attachments' deferred-free timers (armed at the 1.5 s particle lifetime) fire
        // into the dead tree; reaching the PASS print is the assertion.
        var waitStart = Time.GetTicksMsec();
        while (Time.GetTicksMsec() - waitStart < 3000)
            await Frame();
        GD.Print("[particles_selftest] OK deferred frees after map exit did not throw");
    }
}
