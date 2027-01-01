using System.Collections.Generic;
using System.Threading;
using Godot;
using Goose2Client.Diagnostics;
using Goose2Client.InputBindings;
using Goose2Client.Map;
using Goose2Client.Network;
using Goose2Client.Network.Packets;
using Goose2Client.UI;
using MapEditor.Core;

namespace Goose2Client
{
    public partial class GameManager : Node
    {
        private static GameManager instance = null!;
        public static GameManager Instance => instance;

        public NetworkClient NetworkClient { get; private set; } = null!;
        public PacketManager PacketManager { get; private set; } = null!;

        public InputBindingService InputBindings { get; private set; } = null!;

        public string InputBindingsPath { get; private set; } = null!;

        private const string KeyBindingsSelfTestArg = "+selftest=key_bindings";

        private static readonly GodotInputReleaseState InputReleaseState = new();

        private PausablePacketQueue _packetQueue = null!;
        private MainThreadStallMonitor _stallMonitor = null!;
        private readonly PerformanceLog _performanceLog = new() { Name = "PerformanceLog" };
        private const int MaxNetworkPacketsPerFrame = 64;
        private const ulong NetworkPacketBudgetUsec = 4000;

        /// <summary>Persistent CanvasLayer that survives scene swaps. HUD windows attach here.</summary>
        public CanvasLayer UiLayer { get; private set; } = null!;

        /// <summary>Shown when the server drops the connection in-game; offers a return-to-login path.</summary>
        public UI.DisconnectOverlay DisconnectOverlay { get; private set; } = null!;

        /// <summary>Per-character settings (hotkeys, window positions, options).</summary>
        public CharacterSettings CharacterSettings { get; set; } = null!;

        /// <summary>Class ID → class name lookup, populated by ClassUpdatePacket.</summary>
        public Dictionary<int, string> Classes { get; } = new();

        /// <summary>The parsed map for the scene currently being entered. Set in ChangeMap, read by MapManager._Ready.</summary>
        public MapDocument? CurrentMap { get; set; }
        public string CurrentMapName { get; private set; } = "";

        /// <summary>Shared UI/icon sprite cache used by HUD windows.</summary>
        public SpriteCache Sprites { get; private set; } = null!;

        /// <summary>Tracks per-slot spell cooldown timers.</summary>
        public SpellCooldownManager SpellCooldownManager { get; } = new();

        /// <summary>Manages on-screen spell targeting (stub until step 8).</summary>
        public SpellTargetManager SpellTargetManager { get; private set; } = null!;

        /// <summary>Whether the player is currently in spell-targeting mode.</summary>
        public bool IsTargeting => SpellTargetManager?.IsTargeting ?? false;

        public bool IsLoadingMap => NetworkClient.LoadingMap;

        public bool IsLocalPlayerDead => CurrentMapManager?.LocalPlayer?.IsDead == true;

        /// <summary>Map spell gate. False also emits the rejection message, so callers that must
        /// stay silent have to check CurrentMapFlags themselves. The dead-player gate returns
        /// false silently.</summary>
        public bool CanCastSpellsHere()
        {
            if (IsLocalPlayerDead) return false;
            var lp = CurrentMapManager?.LocalPlayer;
            if (CurrentMapFlags.Value.SpellsEnabled || lp?.IsGM == true) return true;
            Hud?.Chat?.AddChatLine("You can't cast spells in this map.", ChatType.Server);
            return false;
        }

        public bool CanSeeInvisible { get; set; }

        public Goose2Client.Character.NameDisplayMode NameDisplay { get; set; } =
            Goose2Client.Character.NameDisplayMode.PlayersOnly;

        public bool CombineBattleText { get; set; } = true;

        public bool CharacterShadows { get; set; } = true;

        public bool MapShadows { get; set; } = true;

        private readonly HashSet<int> _partyIds = new();
        private readonly int[] _partySlots = new int[PartyWindow.MaxMembers];

        public bool IsInParty(int loginId) => _partyIds.Contains(loginId);

        /// <summary>The active MapManager node, set/cleared by MapManager itself.</summary>
        public MapManager? CurrentMapManager { get; set; }

        /// <summary>Owns the world sub-viewport and its display texture; map scenes attach here.</summary>
        public WorldViewport WorldViewport { get; private set; } = null!;

        public WorldTextBridge WorldTextBridge { get; private set; } = null!;

        /// <summary>The persistent HUD root, instantiated once under UiLayer.</summary>
        public GameHud? Hud { get; private set; }

        public event System.Action<Character.Character>? CharacterUpdated;
        public void OnCharacterUpdated(Character.Character c) => CharacterUpdated?.Invoke(c);

        // User signal (not a [Signal] delegate — the tests project compiles this file without
        // the Godot source generator): one-shot winner of the ChangeMap render race, emitted
        // when the new map's first render pass has completed (frame_post_draw) — or one frame
        // elapses in a headless run, where frame_post_draw is never emitted.
        private const string RenderRaceSignal = "world_transition_render_done";

        // ChangeMap re-entrancy guard (async void): two SendCurrentMap packets drained in the
        // same flush would otherwise start two concurrent transitions, and the first one's map
        // would be superseded by the second Attach while no transition is left to free it.
        private bool _changingMap;

        public override void _EnterTree()
        {
            instance = this;
            GetWindow().Title = "Goose2 Client";
            UI.TouchControls.Configure();
            ScreenOrientationSetting.Apply(ScreenOrientationSetting.Load());

            // The self-test must never read or write the user's production binding file,
            // so it is pointed at a process-unique temporary path chosen before the service exists.
            InputBindingsPath = System.Array.IndexOf(OS.GetCmdlineUserArgs(), KeyBindingsSelfTestArg) >= 0
                ? $"user://input-bindings-selftest-{OS.GetProcessId()}.json"
                : "user://input-bindings.json";
            InputBindings = new InputBindingService(
                new GodotInputMapAdapter(new GodotInputMapSurface()),
                new InputBindingFileStore(ProjectSettings.GlobalizePath(InputBindingsPath)),
                SynchronizationContext.Current
                    ?? throw new System.InvalidOperationException("Godot synchronization context is unavailable."));
            var bindingLoad = InputBindings.Initialize();
            if (bindingLoad.Warning is { } warning)
                GD.PushWarning(warning);
            InputBindings.FailureLogger = GD.PushError;

            PacketManager = new PacketManager();
            NetworkClient = new NetworkClient();
            _stallMonitor = new MainThreadStallMonitor(
                ProjectSettings.GlobalizePath("user://client-stalls.log"),
                () => NetworkClient.PendingPacketCount);
            NetworkClient.StallMonitor = _stallMonitor;
            _packetQueue = new PausablePacketQueue(() => NetworkClient.Pause, PacketManager.Handle);
        }

        public override void _Process(double delta)
        {
            InputBindings.ProcessSuppression(InputReleaseState);
            _stallMonitor.Heartbeat("frame-start");
            try
            {
                if (NetworkClient.Pause)
                    return;

                ulong deadline = Time.GetTicksUsec() + NetworkPacketBudgetUsec;
                bool HasBudget() => Time.GetTicksUsec() < deadline;
                int processed = _packetQueue.Drain(MaxNetworkPacketsPerFrame, HasBudget);

                if (NetworkClient.Pause || processed >= MaxNetworkPacketsPerFrame || !HasBudget())
                    return;
                if (_packetQueue.Count > 0)
                    return;

                NetworkClient.DrainPackets(
                    MaxNetworkPacketsPerFrame - processed,
                    () => !NetworkClient.Pause && HasBudget(),
                    HandlePacket);
            }
            finally
            {
                _stallMonitor.SetActivity(StallFrameActivity());
            }
        }

        private string StallFrameActivity()
        {
            var window = GetWindow();
            if (window == null)
                return "frame-complete-no-window";
            if (window.Mode == Window.ModeEnum.Minimized)
                return "frame-complete-minimized";
            return window.HasFocus()
                ? "frame-complete-focused"
                : "frame-complete-unfocused";
        }

        public override void _Input(InputEvent @event)
        {
            if (GetTree().Root.GuiGetFocusOwner() is LineEdit)
                return;
            if (@event.IsActionPressed("ToggleFullscreen", exactMatch: true))
                ToggleFullscreen();
        }

        public void ToggleFullscreen()
        {
            var window = GetWindow();
            window.SetMode(window.Mode == Window.ModeEnum.Fullscreen
                ? Window.ModeEnum.Windowed
                : Window.ModeEnum.Fullscreen);
        }

        public override void _Ready()
        {
            if (_stallMonitor.IsEnabled)
                GD.Print($"[stall] watchdog log: {_stallMonitor.LogPath}");
            else
                GD.PushWarning($"Stall watchdog disabled: {_stallMonitor.InitializationError}");

            UiScaleApplier.Instance = new UiScaleApplier();
            var startupCanvas = (Vector2I)GetTree().Root.GetVisibleRect().Size;
            UiScaleApplier.Instance.Apply(UiScale.AutoFactor(startupCanvas), ApplyReason.Startup);

            // World sub-viewport display — must be added before UiLayer so the root Controls of
            // Login/LoadingMap scenes draw above the world texture (tree order).
            WorldViewport = new WorldViewport();
            WorldViewport.Name = "WorldViewport";
            AddChild(WorldViewport);

            // Between the world texture and the HUD in tree order — draws above the world, below the HUD.
            WorldTextBridge = new WorldTextBridge();
            WorldTextBridge.Name = "WorldTextBridge";
            AddChild(WorldTextBridge);
            WorldTextBridge.Attach(WorldViewport);

            AddChild(_performanceLog);

            // Persistent UI CanvasLayer — lives in the autoload tree so it survives ChangeSceneToPacked.
            UiLayer = new CanvasLayer();
            UiLayer.Name = "UiLayer";
            AddChild(UiLayer);

            // Re-anchor HUD windows onto the (new) window edges when the OS window resizes
            // (e.g. windowed → fullscreen), so a live resize yields the same layout as a
            // restart at the new size. Coexists on the same signal with WorldViewport's own
            // SizeChanged handler, which only re-lays out the world.
            var window = GetWindow();
            if (window != null)
                window.SizeChanged += OnWindowResized;

            // Always-on-top build stamp. Its own CanvasLayer at 128 so HUD windows on
            // UiLayer can never draw over it. Added first on purpose: anything below can
            // throw (asset loading did), and a stamp that vanishes exactly when startup
            // breaks is useless for identifying which build broke.
            AddChild(new UI.BuildStampOverlay());

            DisconnectOverlay = new UI.DisconnectOverlay();
            AddChild(DisconnectOverlay);

            // Listen for class table updates for the lifetime of the app.
            PacketManager.Listen<ClassUpdatePacket>(OnClassUpdate);
            PacketManager.Listen<GroupUpdatePacket>(OnGroupUpdate);
            // GameManager persists across scene swaps and owns ChangeMap.
            // SendCurrentMapPacket drives warp / door / death-recall map transitions
            // that arrive after login — login scene is freed and would drop them.
            PacketManager.Listen<SendCurrentMapPacket>(OnSendCurrentMap);
            PacketManager.Listen<MapFlagsPacket>(OnMapFlags);
            PacketManager.Listen<SpellCooldownPacket>(OnSpellCooldown);
            PacketManager.Listen<SpellbookSlotPacket>(OnSpellbookSlot);

            // Nothing else observes a dropped connection after login; without this it
            // is invisible (the game just sits frozen on a dead socket).
            NetworkClient.Disconnected += OnDisconnected;
            NetworkClient.SocketError += OnSocketError;

            Sprites = new SpriteCache();
            SpellTargetManager = new SpellTargetManager();
            AddChild(SpellTargetManager);

            if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "+selftest=ui_scale") >= 0)
                _ = UiScaleSelfTest.Run(this);
            if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "+selftest=character_icon") >= 0)
                _ = CharacterIconSelfTest.Run(this);
            if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "+selftest=ambience") >= 0)
                _ = AmbienceSelfTest.Run(this);
            if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "+selftest=particles") >= 0)
                _ = ParticlesSelfTest.Run(this);
            if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "+selftest=drag_tint") >= 0)
                _ = DragTintSelfTest.Run(this);
            if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "+selftest=item_glow") >= 0)
                _ = ItemGlowSelfTest.Run(this);
            if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "+selftest=log_viewer") >= 0)
                _ = LogViewerSelfTest.Run(this);
            if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), KeyBindingsSelfTestArg) >= 0)
                _ = KeyBindingsSelfTest.Run(this);
            if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "+selftest=crowd") >= 0)
                _ = CrowdBenchSelfTest.Run(this);
        }

        public void HandlePacket(string packet)
        {
            string prefix = PacketManager.IdentifyPrefix(packet);
            _stallMonitor.SetActivity($"packet {prefix}");
            _performanceLog.NotePacket(prefix);
            try
            {
                _packetQueue.Handle(packet);
            }
            finally
            {
                _stallMonitor.SetActivity("frame");
            }
        }

        public void SetPaused(bool paused)
        {
            NetworkClient.Pause = paused;
        }

        /// <summary>
        /// Full scene transition: Login → LoadingMap → Map.
        /// Pauses gameplay packets during the swap, then drains them on resume.
        /// </summary>
        public async void ChangeMap(string mapFile, string mapName)
        {
            // Re-entrancy guard (blocking): a second transition started inside the first would
            // attach a second map whose Attach supersedes the first's pending present handler,
            // orphaning the first map (never freed, rendering forever in UpdateMode.Always,
            // running a live-but-invisible MapManager). Clear in the finally on EVERY exit
            // path — including the missing-map early return and exceptions.
            if (_changingMap) return;
            _changingMap = true;
            NetworkClient.LoadingMap = true;

            // Loading overlay: added to root directly, NOT set as a current scene — freed manually.
            LoadingMapScene? loading = null;
            try
            {
                // Unity clears/unfocuses the chat input on every map load (LoadingMapScene.cs:50-52).
                // Deliberately not replicated: warping mid-message threw away a draft in progress.
                SetPaused(true);
                _stallMonitor.SetActivity("map-loading-overlay");

                // Previous world, tracked explicitly (I7) — scene reassignment never frees it:
                //  - previousMap: the currently attached map (later entries). CurrentScene never
                //    points at the map: set_current_scene requires a direct root child (Godot 4.7
                //    scene_tree.cpp:1665), and the map lives under WorldViewport.
                //  - previousScene: the previous current scene — Login on first entry (main scene),
                //    null on later entries (the engine nulls it when the freed scene leaves the tree).
                var previousMap = WorldViewport.Current;
                var previousScene = GetTree().CurrentScene;

                loading = GD.Load<PackedScene>("res://Scenes/LoadingMap.tscn").Instantiate<LoadingMapScene>();
                GetTree().Root.AddChild(loading);
                // Hide the bridge for the transition: it's a root CanvasLayer that draws ABOVE the loading
                // UI, and old-map characters (names/bubbles/battle text) stay alive until the new map's first frame.
                WorldTextBridge.Visible = false;
                _stallMonitor.SetActivity("map-wait-frame");
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                loading.SetMapName(mapName);

                _stallMonitor.SetActivity("map-load-file");
                var nextMap = LoadMap(mapFile);
                if (nextMap == null)
                {
                    FailMapLoad(mapFile, mapName);
                    return;
                }
                CurrentMap = nextMap;
                CurrentMapName = mapName ?? "";

                // The Map scene IS its own SubViewport; attaching it to WorldViewport puts it in
                // the tree, forces its first render, and sizes it (RefreshFromSettings). The
                // display-texture swap is DEFERRED inside Attach to the completion of the next
                // render pass (RenderingServer.frame_post_draw — this engine's successor to the
                // old Viewport 'rendered' signal): a fresh sub-viewport's buffer is undefined
                // before its first render (garbage flash), and WorldTexture still shows the
                // previous map until the swap (no black flash). MapManager._Ready (fired inside
                // Attach's AddChild) has already registered CurrentMapManager by the time
                // DoneLoadingMap drains packets below.
                _stallMonitor.SetActivity("map-instantiate-scene");
                var mapScene = GD.Load<PackedScene>("res://Scenes/Map.tscn").Instantiate<SubViewport>();
                _stallMonitor.SetActivity("map-attach-scene");
                WorldViewport.Attach(mapScene);

                // Present the new map's first clean frame before removing the old world:
                // WorldTexture still displays the previous map (or black pre-first-map) until
                // the next render pass completes; freeing the old world earlier would yank the
                // texture source out from under the display (black flash), and the fresh
                // sub-viewport's buffer is undefined before its first render (garbage flash).
                // ProcessFrame is the headless fallback — frame_post_draw is not emitted in
                // a headless build, so that leg never fires and the frame must carry the
                // transition (in a real run frame_post_draw fires first: rendering completes
                // later in the same frame, before the next process_frame). This GodotSharp
                // has no multi-signal ToSignal, so the race is wired by hand: the first leg
                // to fire emits the RenderRaceSignal user signal, which is awaited below.
                // LOAD-BEARING TIMING INVARIANT: the loading-overlay await above forces this
                // Attach to land in the NEXT mid-frame flush — i.e. AFTER the attach frame's
                // own process_frame emission. The process_frame race leg therefore cannot win
                // on the attach frame; if it did, the old world would be freed+destroyed
                // before that frame's render, bringing the flash back. DO NOT remove/hoist
                // the loading await without re-deriving this ordering.
                var tree = GetTree();   // captured so FinishRace can detach without touching `this`
                bool raceDone = false;
                System.Action? onPostDraw = null;
                System.Action? onFrame = null;
                void FinishRace()
                {
                    // A freed GameManager must not throw inside the FramePostDraw callback
                    // (and leave a no-op delegate firing every frame): detach both legs via
                    // the captured tree (no `this` access beyond this validity check) and stop.
                    if (!GodotObject.IsInstanceValid(this))
                    {
                        raceDone = true;
                        if (onPostDraw != null) { RenderingServer.FramePostDraw -= onPostDraw; onPostDraw = null; }
                        if (onFrame != null) { tree.ProcessFrame -= onFrame; onFrame = null; }
                        return;
                    }
                    if (raceDone) return;
                    raceDone = true;
                    RenderingServer.FramePostDraw -= onPostDraw;
                    tree.ProcessFrame -= onFrame;
                    EmitSignal(RenderRaceSignal);
                }
                if (!HasUserSignal(RenderRaceSignal))
                    AddUserSignal(RenderRaceSignal);
                onPostDraw = FinishRace;
                onFrame = FinishRace;
                RenderingServer.FramePostDraw += onPostDraw;
                tree.ProcessFrame += onFrame;
                _stallMonitor.SetActivity("map-wait-render");
                await ToSignal(this, RenderRaceSignal);

                // Explicit lifecycle ownership: free the previous world only after the new map
                // has rendered its first (now-presented) frame; failure before the await keeps
                // the old world live.
                _stallMonitor.SetActivity("map-cleanup");
                if (previousScene != null && previousScene != mapScene && GodotObject.IsInstanceValid(previousScene))
                    previousScene.QueueFree();
                if (previousMap != null && previousMap != mapScene && GodotObject.IsInstanceValid(previousMap))
                    previousMap.QueueFree();

                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);   // let the frees run

                NetworkClient.DoneLoadingMap();   // "DLM" — tells the server we are in the world
            }
            finally
            {
                _changingMap = false;   // release on every exit path (early return, throw, normal)
                NetworkClient.LoadingMap = false;
                if (loading != null && GodotObject.IsInstanceValid(loading))
                    loading.QueueFree();   // no leaked full-window Control
                WorldTextBridge.Visible = true;
                SetPaused(false);
            }
        }

        /// <summary>Load (or create default) settings for the given character.</summary>
        public void LoadSettings(string characterName)
        {
            CharacterSettings = new CharacterSettings(characterName);
            int nd = CharacterSettings.GetOption<int>(Options.NameDisplay, (int)Goose2Client.Character.NameDisplayMode.PlayersOnly);
            NameDisplay = System.Enum.IsDefined(typeof(Goose2Client.Character.NameDisplayMode), nd)
                ? (Goose2Client.Character.NameDisplayMode)nd
                : Goose2Client.Character.NameDisplayMode.PlayersOnly;
            CombineBattleText = CharacterSettings.GetOption<bool>(Options.CombineBattleText, true);
            CharacterShadows = CharacterSettings.GetOption<bool>(Options.CharacterShadows, true);
            MapShadows = CharacterSettings.GetOption<bool>(Options.MapShadows, true);
            var applier = UiScaleApplier.Instance!;
            var mode = UiScale.NormalizeMode(CharacterSettings.GetOption<int>(Options.UiScaleMode, (int)UiScaleMode.Auto));
            var saved = CharacterSettings.GetOption<float>(Options.UiScaleValue, 1f);
            var canvas = (Vector2I)GetTree().Root.GetVisibleRect().Size;
            applier.Mode = mode;
            applier.Apply(UiScale.Resolve(mode, saved, Mathf.Min(canvas.X, canvas.Y)), ApplyReason.Startup);
        }

        private void OnDisconnected()
        {
            GD.Print($"[net] DISCONNECTED, server closed the socket (tick {Time.GetTicksMsec()}) {System.DateTime.UtcNow:HH:mm:ss}");
            // In-game only: at the login screen the LoginScene handles its own connection errors.
            if (CurrentMapManager != null)
                DisconnectOverlay.ShowDisconnect();
        }

        private void OnSocketError(System.Exception e)
            => GD.Print($"[net] SOCKET ERROR (tick {Time.GetTicksMsec()}) {System.DateTime.UtcNow:HH:mm:ss}: {e.GetType().Name}: {e.Message}");

        private void OnSendCurrentMap(object packetObj)
        {
            var p = (SendCurrentMapPacket)packetObj;
            ChangeMap(p.MapFileName, p.MapName);
        }

        private void OnMapFlags(object packetObj)
        {
            var p = (MapFlagsPacket)packetObj;
            CurrentMapFlags.Value = new MapFlags(p.PvPEnabled, p.ItemsEnabled, p.SpellsEnabled);
        }

        private void OnClassUpdate(object packetObj)
        {
            var packet = (ClassUpdatePacket)packetObj;
            Classes[packet.ClassId] = packet.Name;
        }

        private void OnGroupUpdate(object packetObj)
        {
            var p = (GroupUpdatePacket)packetObj;
            if (p.LineNumber < 0 || p.LineNumber >= _partySlots.Length) return;
            int oldId = _partySlots[p.LineNumber];
            _partySlots[p.LineNumber] = p.LoginId;
            if (oldId != 0) _partyIds.Remove(oldId);
            if (p.LoginId != 0) _partyIds.Add(p.LoginId);
            ReapplyInvisibility(oldId);
            ReapplyInvisibility(p.LoginId);
        }

        private void OnSpellCooldown(object packetObj)
        {
            var p = (SpellCooldownPacket)packetObj;
            SpellCooldownManager.Sync(p.SlotNumber, System.TimeSpan.FromMilliseconds(p.RemainingMilliseconds));
        }

        private void OnSpellbookSlot(object packetObj)
        {
            var p = (SpellbookSlotPacket)packetObj;
            SpellCooldownManager.Sync(p.SlotNumber, System.TimeSpan.FromMilliseconds(p.CooldownRemainingMs));
        }

        private void ReapplyInvisibility(int loginId)
        {
            if (loginId == 0) return;
            CurrentMapManager?.GetCharacter(loginId)?.ApplyInvisibility();
        }

        public override void _Notification(int what)
        {
            if (what == NotificationWMCloseRequest)
            {
                CharacterSettings?.Save();
                NetworkClient?.Quit();         // notify the server with a graceful QUIT (mirrors Unity OnApplicationQuit)
                NetworkClient?.Disconnect();   // then tear down the socket + join the receive thread
            }
        }

        private void FailMapLoad(string mapFile, string? mapName)
        {
            NetworkClient.Disconnect();
            DisconnectOverlay.ShowDisconnect(
                $"Could not load map {mapName ?? mapFile} ({mapFile}).\nYour client may be out of date.");
        }

        private MapDocument? LoadMap(string mapFile)
        {
            // The server's MapFileName carries the ".map" extension (e.g. "Map2.map");
            // normalize to the basename in case the wire name ever differs in extension.
            var name = System.IO.Path.GetFileNameWithoutExtension(mapFile);
            var path = $"res://Assets/Maps/{name}.map";
            using var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
            if (f == null)
            {
                GD.PushError($"LoadMap: cannot open {path} (err {Godot.FileAccess.GetOpenError()})");
                return null;
            }
            try
            {
                return MapCodec.Decode(f.GetBuffer((long)f.GetLength()));
            }
            catch (MapFormatException e)
            {
                GD.PushError($"LoadMap: malformed map {path} ({e.Error}): {e.Message}");
                return null;
            }
        }

        /// <summary>Quit the game (used by Toolbar Exit button).</summary>
        public void Quit() => GetTree().Quit();

        /// <summary>Tears down the in-game state and returns to the login screen. Used by the
        /// disconnect overlay after the server drops the connection.</summary>
        public void ReturnToLogin()
        {
            NetworkClient.Disconnect();
            _packetQueue.Clear();
            SetPaused(false);
            WorldViewport.Detach();
            WorldTextBridge.Clear();
            SpellTargetManager.ClearLastSpell();
            foreach (var child in UiLayer.GetChildren())
                child.QueueFree();
            Hud = null;
            GetTree().ChangeSceneToFile("res://Scenes/Login.tscn");
        }

        /// <summary>Instantiate the persistent HUD under the UI layer once; survives map swaps.</summary>
        public void EnsureHud()
        {
            if (Hud != null && GodotObject.IsInstanceValid(Hud)) return;
            Hud = GD.Load<PackedScene>("res://Scenes/UI/GameHud.tscn").Instantiate<GameHud>();
            UiLayer.AddChild(Hud);
        }

        /// <summary>
        /// OS-window resize handler: re-runs each HUD window's placement against the new canvas
        /// so edge-stuck windows (e.g. the hotbar) stay stuck to the window edges. Returns
        /// silently pre-HUD (UiLayer null) or before the root canvas has a real size. Windows
        /// created lazily later (quest/info dialogs) are picked up on the next resize; they also
        /// get the correct canvas at creation via BaseWindow._Ready.
        /// </summary>
        private void OnWindowResized()
        {
            if (UiLayer == null)
                return;
            var tree = GetTree();
            if (tree == null)
                return;
            var canvas = (Vector2I)tree.Root.GetVisibleRect().Size;
            if (canvas.X < 2 || canvas.Y < 2)
                return;
            var applier = UiScaleApplier.Instance!;
            if (applier != null && applier.Mode == UiScaleMode.Auto)
            {
                var f = UiScale.AutoFactor(canvas);
                if (f != applier.Factor)
                {
                    applier.Apply(f, ApplyReason.AutoResize);
                    return;
                }
            }
            foreach (var w in CollectBaseWindows(UiLayer))
                w.RepositionFromSaved();
        }

        /// <summary>Every live BaseWindow under the HUD layer (depth-first), for layout-wide
        /// operations such as the options window's reset-to-default.</summary>
        public IEnumerable<BaseWindow> HudWindows()
        {
            if (UiLayer == null) yield break;
            foreach (var w in CollectBaseWindows(UiLayer))
                yield return w;
        }

        /// <summary>Recursive depth-first walk of <paramref name="root"/>'s children collecting every
        /// BaseWindow. The subtree is small (few dozen nodes) and resize events are cheap, so a
        /// plain walk beats a registry; lazily created windows are found on the next walk.</summary>
        private static IEnumerable<BaseWindow> CollectBaseWindows(Node root)
        {
            foreach (var child in root.GetChildren())
            {
                if (child is BaseWindow w)
                    yield return w;
                foreach (var d in CollectBaseWindows(child))
                    yield return d;
            }
        }

        public override void _ExitTree()
        {
            // Unsubscribe the resize handler (mirrors WorldViewport._ExitTree).
            var window = GetWindow();
            if (window != null)
                window.SizeChanged -= OnWindowResized;
            PacketManager.Remove<ClassUpdatePacket>(OnClassUpdate);
            PacketManager.Remove<SendCurrentMapPacket>(OnSendCurrentMap);
            PacketManager.Remove<MapFlagsPacket>(OnMapFlags);
            PacketManager.Remove<SpellCooldownPacket>(OnSpellCooldown);
            PacketManager.Remove<SpellbookSlotPacket>(OnSpellbookSlot);
            NetworkClient.Disconnected -= OnDisconnected;
            NetworkClient.SocketError -= OnSocketError;
            NetworkClient?.Disconnect();
            _stallMonitor?.Dispose();
        }
    }
}
