using Godot;
using Goose2Client.Map;
using MapEditor.Core;

namespace Goose2Client;

internal static class AmbienceSelfTest
{
    public static async System.Threading.Tasks.Task Run(GameManager gm)
    {
        // In-product gate behind a project arg; production with no arg never reaches this.
        await gm.ToSignal(gm.GetTree(), SceneTree.SignalName.ProcessFrame);
        bool failed = false;
        try
        {
            await SelfTestBody(gm);
            GD.Print("[ambience_selftest] PASS");
        }
        catch (System.Exception e)
        {
            failed = true;
            GD.PrintErr($"ERR_ambience_selftest: {e.Message}");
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

        int LightCount(Goose2Client.Character.Character c)
        {
            int n = 0;
            foreach (var child in c.GetChildren())
                if (child is LocalPlayerLight) n++;
            return n;
        }

        var lightMap = MapDocument.Create(4, 4);
        lightMap.Lights.Add(new MapLight(48, 48, 112, 255, 0, 0xFFCF80FFu, MapLightFlags.NightOnly, "camp"));
        lightMap.Lights.Add(new MapLight(80, 80, 64, 255, 0, 0x8FC8FFFFu, MapLightFlags.StartsOff | MapLightFlags.NoShadows, "house1"));
        gm.CurrentMap = lightMap;
        var mapScene = GD.Load<PackedScene>("res://Scenes/Map.tscn").Instantiate<SubViewport>();
        tree.Root.AddChild(mapScene);
        await Frame();
        var mm = gm.CurrentMapManager;
        Assert(mm != null, "MapManager did not register");
        var amb = mm!.Ambience;
        Assert(amb != null, "AmbienceManager missing");
        Assert(ReferenceEquals(amb!.TintNode.GetViewport(), mapScene),
            "tint CanvasModulate is not in the map SubViewport");
        GD.Print("[ambience_selftest] OK tint lives in the map SubViewport");

        Assert(amb.TintNode.Color == Colors.White, $"default tint {amb.TintNode.Color} != white");
        GD.Print("[ambience_selftest] OK default tint is white");

        gm.PacketManager.Handle("AMB700,700,151587327,1321471,0,0,0");
        await Frame();
        Assert(Mathf.Abs(amb.Darkness - 0.7f) < 0.001f, $"cave darkness {amb.Darkness} != 0.7");
        Assert(amb.TintNode.Color != Colors.White, "cave tint still white");
        GD.Print($"[ambience_selftest] OK cave: darkness {amb.Darkness}, tint {amb.TintNode.Color}");

        gm.PacketManager.Handle("AMB0,700,151587327,1321471,0,1440000,1");
        await Frame();
        Assert(amb.CurrentWeather == WeatherType.Rain, $"weather {amb.CurrentWeather} != Rain");
        Assert(amb._rain!.Emitting && !amb._snow!.Emitting, "rain not emitting exclusively");
        gm.PacketManager.Handle("AMB0,700,151587327,1321471,0,1440000,4");
        await Frame();
        Assert(amb.CurrentWeather == WeatherType.Snow, $"weather {amb.CurrentWeather} != Snow");
        Assert(amb._snow!.Emitting && !amb._rain!.Emitting && !amb._blizzard!.Emitting, "snow not emitting exclusively");
        gm.PacketManager.Handle("AMB0,700,151587327,1321471,0,1440000,5");
        await Frame();
        Assert(amb.CurrentWeather == WeatherType.Blizzard, $"weather {amb.CurrentWeather} != Blizzard");
        Assert(amb._blizzard!.Emitting && !amb._snow!.Emitting && !amb._rain!.Emitting, "blizzard not emitting exclusively");
        gm.PacketManager.Handle("AMB0,700,151587327,1321471,0,1440000,2");
        var fogStart = Time.GetTicksMsec();
        while (Time.GetTicksMsec() - fogStart < 2200)
            await Frame();
        Assert(Mathf.Abs(amb._fog!.Color.A - 0.3f) < 0.01f, $"fog alpha {amb._fog.Color.A} != 0.3");
        GD.Print($"[ambience_selftest] OK weather: rain/snow/blizzard exclusive, fog alpha {amb._fog.Color.A}");

        gm.PacketManager.Handle("MKC7,1,Mon,,,0,3,4,1,50,999998,255,0,0,255,0,0,0,999,0");
        gm.PacketManager.Handle("SUC7");
        await Frame();
        var mc = mm.GetCharacter(7);
        Assert(mc != null, "MKC did not spawn the character");
        Assert(LightCount(mc!) == 1, $"local player light count {LightCount(mc!)} != 1");
        gm.PacketManager.Handle("SUC7");
        await Frame();
        Assert(LightCount(mc!) == 1, $"second SUC added a light ({LightCount(mc!)})");
        gm.PacketManager.Handle("MKC8,1,Mon,,,0,3,4,1,50,999998,255,0,0,255,0,0,0,999,0");
        await Frame();
        var other = mm.GetCharacter(8);
        Assert(other != null, "second MKC did not spawn");
        Assert(LightCount(other!) == 0, "non-local character has a light");
        GD.Print("[ambience_selftest] OK exactly one light on the local player, idempotent, none on others");

        var sun = mapScene.FindChild("SunShadow", true, false) as CanvasItem;
        Assert(sun != null, "sun shadow missing");
        gm.PacketManager.Handle("AMB0,700,151587327,1321471,500000,1440000,0");
        await Frame();
        await Frame();
        Assert(sun!.Visible, "no sun shadow outdoors in the morning");
        gm.PacketManager.Handle("AMB1000,1000,151587327,1321471,500000,1440000,0");
        await Frame();
        await Frame();
        Assert(!sun.Visible, "a cave has a sun shadow");
        GD.Print("[ambience_selftest] OK the sun casts shadows outdoors but not in caves");

        gm.PacketManager.Handle("AMB700,700,151587327,1321471,0,0,0");
        await Frame();
        await Frame();
        var light = mc!.GetNode<LocalPlayerLight>("Light");
        Assert(Mathf.Abs(light.Energy - 0.6f * 0.7f) < 0.001f, $"light energy {light.Energy} != 0.42");
        GD.Print($"[ambience_selftest] OK cave light energy {light.Energy}");

        var mapLights = mm.MapLights.Lights;
        Assert(mapLights.Count == 2, $"map light count {mapLights.Count} != 2");
        Assert(ReferenceEquals(mapLights[0].GetViewport(), mapScene), "map lights are not in the map SubViewport");
        Assert(mapLights[0].Position == new Vector2(48, 48), $"map light position {mapLights[0].Position}");
        Assert(mapLights[0].Radius == 112, $"map light radius {mapLights[0].Radius}");
        Assert(Mathf.Abs(mapLights[0].Energy - 0.7f) < 0.001f, $"night-only light energy {mapLights[0].Energy} != 0.7");
        Assert(!mapLights[1].Enabled, "starts-off light is enabled");
        Assert(!light.CastsShadows, "the player's own glow casts shadows");
        Assert(mapLights[0].CastsShadows, "map lights do not cast shadows");
        Assert(!mapLights[1].CastsShadows && mapLights[1].StopsAtWalls, "no-shadows light casts shadows or passes through walls");
        gm.PacketManager.Handle("MLGhouse1,1");
        gm.PacketManager.Handle("MLGcamp,0");
        await Frame();
        Assert(mapLights[1].Enabled && Mathf.Abs(mapLights[1].Energy - 1f) < 0.001f, $"house1 light energy {mapLights[1].Energy} != 1");
        Assert(!mapLights[0].Enabled, "camp light still on after MLGcamp,0");
        GD.Print("[ambience_selftest] OK map lights: placed, night-only energy, MLG switches groups");

        gm.PacketManager.Handle("LGT7,96,800,4290801919");
        await Frame();
        var entityLight = mc.GetNodeOrNull<EntityLight>(EntityLight.NodeName);
        Assert(entityLight != null, "LGT did not give the local player an entity light");
        Assert(entityLight!.CastsShadows, "a held light does not cast shadows");
        Assert(Mathf.Abs(entityLight.Energy - 0.8f * 0.7f) < 0.001f, $"entity light energy {entityLight.Energy} != 0.56");
        Assert(light.Energy == 0, $"default light still on ({light.Energy}) under a server light");
        gm.PacketManager.Handle("LGT8,64,500,4294967295");
        gm.PacketManager.Handle("LGT7,0,0,0");
        await Frame();
        await Frame();
        Assert(mc.GetNodeOrNull<EntityLight>(EntityLight.NodeName) == null, "LGT radius 0 did not remove the light");
        Assert(Mathf.Abs(light.Energy - 0.42f) < 0.001f, $"default light not restored ({light.Energy})");
        Assert(other!.GetNodeOrNull<EntityLight>(EntityLight.NodeName) != null, "other character has no entity light");
        gm.PacketManager.Handle("LGT999,64,500,1");
        GD.Print("[ambience_selftest] OK entity lights: LGT adds/removes, default light hands off and returns");

        mapScene.QueueFree();
        await Frame();
        await Frame();
        try
        {
            gm.PacketManager.Handle("AMB0,0,151587327,1321471,0,0,3");
        }
        catch (System.Exception e)
        {
            throw new System.InvalidOperationException($"AMB after map free threw: {e.Message}");
        }
        GD.Print("[ambience_selftest] OK AMB after map free does not throw");
    }
}
