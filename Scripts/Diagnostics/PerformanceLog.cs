using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Godot;

namespace Goose2Client.Diagnostics;

// Never log character names, chat or addresses here: players are asked to send this file to us.
public partial class PerformanceLog : Node
{
    private const string UserPath = "user://client-performance.log";
    private const long MaxBytes = 2 * 1024 * 1024;
    private const double WindowMs = 5000d;
    private const double BaselineMs = 60000d;
    private const double ContextMs = 50d;
    private const double HitchMs = 250d;
    private const ulong HitchIntervalUsec = 1_000_000;

    private readonly DiagnosticFile _file = new(ProjectSettings.GlobalizePath(UserPath), MaxBytes);
    private readonly FrameWindow _window = new();
    private List<string> _packets = new();
    private List<string> _previousPackets = new();
    private ulong _lastFrameUsec;
    private ulong _nextHitchUsec;
    private double _sinceReportMs = BaselineMs;
    private string _worstContext = "";
    private string _display = "";
    private Rid _measuredWorld;

    public override void _Ready()
    {
        _file.Write(SessionLine());
        // Querying the driver can take seconds on Windows.
        Task.Run(() =>
        {
            try
            {
                _file.Write($"DRIVER {string.Join(' ', OS.GetVideoAdapterDriverInfo())}");
            }
            catch (Exception e)
            {
                _file.Write($"DRIVER unavailable: {e.Message}");
            }
        });
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
    }

    public override void _ExitTree()
    {
        _file.Write("SESSION END");
        _file.Flush(TimeSpan.FromSeconds(1));
    }

    public void NotePacket(string prefix) => _packets.Add(prefix);

    public override void _Process(double delta)
    {
        ulong now = Time.GetTicksUsec();
        double frameMs = _lastFrameUsec == 0 ? 0d : (now - _lastFrameUsec) / 1000d;
        _lastFrameUsec = now;

        MeasureWorld();
        if (frameMs > 0d && GetWindow().Mode != Window.ModeEnum.Minimized)
            Record(frameMs);

        (_packets, _previousPackets) = (_previousPackets, _packets);
        _packets.Clear();
    }

    private void Record(double frameMs)
    {
        if (_window.Add(frameMs) && frameMs >= ContextMs)
            _worstContext = $" worst_at=[{Context()} packets={PacketCounts()}]";
        // Written immediately: a player who force-quits a frozen client would lose the open window.
        if (frameMs >= HitchMs && _lastFrameUsec >= _nextHitchUsec)
        {
            _nextHitchUsec = _lastFrameUsec + HitchIntervalUsec;
            _file.Write(string.Create(CultureInfo.InvariantCulture, $"HITCH ms={frameMs:F0} {Context()} packets={PacketCounts()}"));
        }
        if (_window.TotalMs < WindowMs) return;

        LogDisplayChange();
        _sinceReportMs += _window.TotalMs;
        var summary = _window.Take();
        if (summary.IsSlow || _sinceReportMs >= BaselineMs)
        {
            _sinceReportMs = 0d;
            _file.Write(string.Create(CultureInfo.InvariantCulture,
                $"PERF {(summary.IsSlow ? "SLOW" : "OK")} fps={summary.AverageFps:F0} worst_ms={summary.WorstMs:F0} over_50ms={summary.Over50Ms}/{summary.Frames} {Timings()} {Context()}{_worstContext}"));
        }
        _worstContext = "";
    }

    private void MeasureWorld()
    {
        var world = GameManager.Instance.WorldViewport.Current;
        var rid = world != null && IsInstanceValid(world) ? world.GetViewportRid() : default;
        if (rid == _measuredWorld) return;
        _measuredWorld = rid;
        if (rid.IsValid)
            RenderingServer.ViewportSetMeasureRenderTime(rid, true);
    }

    private string Timings()
    {
        var root = GetViewport().GetViewportRid();
        double cpu = RenderingServer.GetFrameSetupTimeCpu() + RenderingServer.ViewportGetMeasuredRenderTimeCpu(root);
        double gpu = RenderingServer.ViewportGetMeasuredRenderTimeGpu(root);
        if (_measuredWorld.IsValid)
        {
            cpu += RenderingServer.ViewportGetMeasuredRenderTimeCpu(_measuredWorld);
            gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(_measuredWorld);
        }
        return string.Create(CultureInfo.InvariantCulture,
            $"cpu_probe_us={CpuProbe():F0} process_max_ms={Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000d:F1} render_cpu_ms={cpu:F1} render_gpu_ms={gpu:F1} draws={Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame):F0} nodes={Performance.GetMonitor(Performance.Monitor.ObjectNodeCount):F0} vram_mb={Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / 1048576d:F0} managed_mb={GC.GetTotalMemory(false) / 1048576d:F0} gc={GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}");
    }

    // Fixed integer work: a jump in this number means the CPU itself is throttled, not that the client got slower.
    [MethodImpl(MethodImplOptions.AggressiveOptimization | MethodImplOptions.NoInlining)]
    private static double CpuProbe()
    {
        double best = double.MaxValue;
        for (int run = 0; run < 3; run++)
        {
            long start = Stopwatch.GetTimestamp();
            uint x = 2463534242u;
            for (int i = 0; i < 50_000; i++)
            {
                x ^= x << 13;
                x ^= x >> 17;
                x ^= x << 5;
            }
            double us = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            if (x != 0) best = Math.Min(best, us);
        }
        return best;
    }

    private string Context()
    {
        var gm = GameManager.Instance;
        string focus = GetWindow().HasFocus() ? "yes" : "no";
        if (gm.CurrentMapManager is not { } map || !IsInstanceValid(map))
            return $"map=none focus={focus}";
        return string.Create(CultureInfo.InvariantCulture,
            $"map=\"{gm.CurrentMapName}\" loading={(gm.IsLoadingMap ? "yes" : "no")} weather={map.Ambience?.CurrentWeather} darkness={map.Ambience?.Darkness:F2} zones={map.GroundZones?.ZoneCount ?? 0} characters={map.Characters.Count()} lights={map.MapLights?.Lights.Count ?? 0} focus={focus}");
    }

    private string PacketCounts()
    {
        var counts = _previousPackets.Concat(_packets)
            .GroupBy(p => p)
            .OrderByDescending(g => g.Count())
            .Select(g => $"{g.Key}:{g.Count()}");
        string joined = string.Join(',', counts);
        return joined.Length > 0 ? joined : "none";
    }

    private void LogDisplayChange()
    {
        var window = GetWindow();
        int screen = window.CurrentScreen;
        string display = string.Create(CultureInfo.InvariantCulture,
            $"DISPLAY window={window.Size.X}x{window.Size.Y} mode={window.Mode} screen={DisplayServer.ScreenGetSize(screen)} refresh={DisplayServer.ScreenGetRefreshRate(screen):F0} vsync={DisplayServer.WindowGetVsyncMode()} max_fps={Engine.MaxFps} world_scale={GameManager.Instance.WorldViewport.ResolvedScale}");
        if (display == _display) return;
        _display = display;
        _file.Write(display);
    }

    private static string SessionLine()
    {
        double memoryGb = OS.GetMemoryInfo()["physical"].AsDouble() / (1024d * 1024d * 1024d);
        return string.Create(CultureInfo.InvariantCulture,
            $"SESSION START build={BuildInfo.Id} godot={Engine.GetVersionInfo()["string"]} dotnet={RuntimeInformation.FrameworkDescription} os=\"{OS.GetDistributionName()} {OS.GetVersion()}\" cpu=\"{OS.GetProcessorName()}\" cores={OS.GetProcessorCount()} ram_gb={memoryGb:F1} gpu=\"{RenderingServer.GetVideoAdapterName()}\" gpu_type={RenderingServer.GetVideoAdapterType()} renderer={RenderingServer.GetCurrentRenderingMethod()}/{RenderingServer.GetCurrentRenderingDriverName()} api={RenderingServer.GetVideoAdapterApiVersion()}");
    }
}
