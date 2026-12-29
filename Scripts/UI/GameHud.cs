using Godot;

namespace Goose2Client.UI;

/// <summary>
/// Root node for all persistent HUD windows. Instantiates every window, tooltip,
/// world drop target, and multi-window manager in _Ready. Routes input toggles.
/// Attached to GameManager.UiLayer and survives map swaps.
/// </summary>
public partial class GameHud : Control
{
    // --- Typed public accessors (settable private) ---
    public VitalsWindow Vitals { get; private set; } = null!;
    public InventoryWindow Inventory { get; private set; } = null!;
    public CharacterWindow Character { get; private set; } = null!;
    public SpellbookWindow Spellbook { get; private set; } = null!;
    public HotbarWindow Hotbar { get; private set; } = null!;
    public ChatWindow Chat { get; private set; } = null!;
    public PartyWindow Party { get; private set; } = null!;
    public BuffEffectsWindow Buffs { get; private set; } = null!;
    public DebugWindow Debug { get; private set; } = null!;
    public OptionsWindow Options { get; private set; } = null!;
    public VendorWindow Vendor { get; private set; } = null!;
    public BankWindow Bank { get; private set; } = null!;
    public GenericContainerWindow Generic { get; private set; } = null!;
    public CombineBagContainerWindow CombineBag { get; private set; } = null!;
    public CustomWindow Custom { get; private set; } = null!;
    public EnchantWindow Enchant { get; private set; } = null!;
    public StylistWindow Stylist { get; private set; } = null!;
    public HairdyeWindow Hairdye { get; private set; } = null!;
    public LogViewerWindow LogViewer { get; private set; } = null!;
    public KeyBindingsWindow KeyBindings { get; private set; } = null!;
    public AmountWindow Amount { get; private set; } = null!;
    public TextInputWindow TextInput { get; private set; } = null!;
    public ConfirmWindow Confirm { get; private set; } = null!;
    public RespawnWindow Respawn { get; private set; } = null!;
    public MinimapControl Minimap { get; private set; } = null!;
    public NoticeFeed Notices { get; private set; } = null!;
    public QuestWindowManager QuestWindows { get; private set; } = null!;
    public InfoWindowCreator InfoWindows { get; private set; } = null!;
    public OptionListWindowManager OptionListWindows { get; private set; } = null!;

    /// <summary>Instantiate a scene and add it as a child, returning the typed node.</summary>
    private T Add<T>(string path) where T : Node
    {
        var n = GD.Load<PackedScene>(path).Instantiate<T>();
        AddChild(n);
        return n;
    }

    /// <summary>
    /// Restores the movable display windows (Vitals/Party/Buffs — plain Controls, not
    /// BaseWindow) to their default positions. Called after ResetWindowSettings has cleared
    /// their saved entries, so Relayout's reposition finds nothing and falls back to the
    /// design offsets; visibility is left untouched.
    /// </summary>
    public void ResetMovableWindowPositions()
    {
        Vitals.Relayout();
        Party.Relayout();
        Buffs.Relayout();
    }

    public override void _Ready()
    {
        // 1. Fill the screen; ignore mouse so child windows handle their own input.
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        // 2. World drop target FIRST (sits behind windows).
        var drop = new WorldDropTarget();
        drop.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(drop);

        // 3. Tooltips on a dedicated high CanvasLayer so they always render above every
        //    window (mirrors Unity's tooltip Canvas sortingOrder 10000). The HUD itself
        //    sits in GameManager.UiLayer (Layer 1); 100 guarantees tooltips win even over
        //    runtime-created windows (Info/Quest). TooltipManager._Ready still sets Instance.
        var tooltipLayer = new CanvasLayer { Layer = 100 };
        AddChild(tooltipLayer);
        var tooltips = GD.Load<PackedScene>("res://Scenes/UI/Tooltips.tscn").Instantiate<Control>();
        tooltipLayer.AddChild(tooltips);

        // Behind every window so debug/build-info overlays paint on top of it.
        Minimap = new MinimapControl();
        AddChild(Minimap);
        Notices = new NoticeFeed { Minimap = Minimap };
        AddChild(Notices);

        // 4. Instantiate each window scene.
        Vitals = Add<VitalsWindow>("res://Scenes/UI/VitalsWindow.tscn");
        Inventory = Add<InventoryWindow>("res://Scenes/UI/InventoryWindow.tscn");
        Character = Add<CharacterWindow>("res://Scenes/UI/CharacterWindow.tscn");
        Spellbook = Add<SpellbookWindow>("res://Scenes/UI/SpellbookWindow.tscn");
        Hotbar = Add<HotbarWindow>("res://Scenes/UI/HotbarWindow.tscn");
        var toolbar = Add<Control>("res://Scenes/UI/Toolbar.tscn");
        Chat = Add<ChatWindow>("res://Scenes/UI/ChatWindow.tscn");
        Party = Add<PartyWindow>("res://Scenes/UI/PartyWindow.tscn");
        Buffs = Add<BuffEffectsWindow>("res://Scenes/UI/BuffEffectsWindow.tscn");
        Debug = Add<DebugWindow>("res://Scenes/UI/DebugWindow.tscn");
        Options = Add<OptionsWindow>("res://Scenes/UI/OptionsWindow.tscn");
        KeyBindings = Add<KeyBindingsWindow>("res://Scenes/UI/KeyBindingsWindow.tscn");
        Vendor = Add<VendorWindow>("res://Scenes/UI/VendorWindow.tscn");
        Bank = Add<BankWindow>("res://Scenes/UI/BankWindow.tscn");
        Generic = Add<GenericContainerWindow>("res://Scenes/UI/GenericContainerWindow.tscn");
        CombineBag = Add<CombineBagContainerWindow>("res://Scenes/UI/CombineBagContainerWindow.tscn");
        Custom = Add<CustomWindow>("res://Scenes/UI/CustomWindow.tscn");
        Enchant = Add<EnchantWindow>("res://Scenes/UI/EnchantWindow.tscn");
        Stylist = Add<StylistWindow>("res://Scenes/UI/StylistWindow.tscn");
        Hairdye = Add<HairdyeWindow>("res://Scenes/UI/HairdyeWindow.tscn");
        LogViewer = Add<LogViewerWindow>("res://Scenes/UI/LogViewerWindow.tscn");
        Amount = Add<AmountWindow>("res://Scenes/UI/AmountWindow.tscn");
        TextInput = Add<TextInputWindow>("res://Scenes/UI/TextInputWindow.tscn");
        Confirm = Add<ConfirmWindow>("res://Scenes/UI/ConfirmWindow.tscn");
        Respawn = Add<RespawnWindow>("res://Scenes/UI/RespawnWindow.tscn");

        // The fixed party window overlaps the default chat spot; the chat's tab row must
        // win input there.
        MoveChild(Chat, Party.GetIndex() + 1);

        // 5. Multi-window managers (plain Node subclasses, instantiable via new).
        QuestWindows = new QuestWindowManager();
        AddChild(QuestWindows);
        InfoWindows = new InfoWindowCreator();
        AddChild(InfoWindows);
        OptionListWindows = new OptionListWindowManager();
        AddChild(OptionListWindows);
        AddChild(new GridContainerWindowManager());

        // 6. Wire cross-references (after AddChild so each node's _Ready has run).
        Hotbar.InventoryWindow = Inventory;
        Hotbar.SpellbookWindow = Spellbook;

        // Toolbar Options button → OptionsWindow toggle.
        var optionsBtn = toolbar.GetNodeOrNull<ToolbarItem>("OptionsButton");
        if (optionsBtn != null)
            optionsBtn.OnOptions = Options.ToggleWindow;

        Options.OpenKeyBindings = KeyBindings.Open;

        if (TouchControls.Enabled)
            AddChild(new TouchControls());
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        // Spell targeting captures all keyboard input (Unity disables the Player input map).
        if (GameManager.Instance.IsTargeting)
            return;
        // Checked before the LineEdit guard so chat can scroll while a message is being typed.
        if (@event.IsActionPressed("ScrollChatUp", exactMatch: true, allowEcho: true))
        {
            Chat.ScrollPage(-1);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (@event.IsActionPressed("ScrollChatDown", exactMatch: true, allowEcho: true))
        {
            Chat.ScrollPage(1);
            GetViewport().SetInputAsHandled();
            return;
        }
        // Don't toggle windows or refocus while typing in chat.
        if (GetViewport().GuiGetFocusOwner() is LineEdit || Chat.Typing)
            return;

        if (@event is InputEventKey key && key.Pressed && !key.Echo
            && (key.Keycode == Key.Escape || key.PhysicalKeycode == Key.Escape))
        {
            bool closed = QuestWindows.CloseAll();
            closed |= OptionListWindows.CloseAll();
            closed |= InfoWindows.CloseAll();
            if (CombineBag.Visible)
            {
                CombineBag.Close();
                closed = true;
            }
            if (closed)
                GetViewport().SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed("ToggleInventory", exactMatch: true))
            Inventory.Toggle();
        else if (@event.IsActionPressed("ToggleSpellbook", exactMatch: true))
            Spellbook.Toggle();
        else if (@event.IsActionPressed("ToggleCharacterWindow", exactMatch: true))
            Character.Toggle();
        else if (@event.IsActionPressed("ToggleBackpack", exactMatch: true))
            GameManager.Instance.NetworkClient.ToggleBackpack();
        else if (@event.IsActionPressed("CycleHotbarPage", exactMatch: true))
            Hotbar.CyclePage();
        else if (@event.IsActionPressed("CycleHotbarPageReverse", exactMatch: true))
            Hotbar.CyclePageReverse();
        else if (@event.IsActionPressed("ToggleMount", exactMatch: true))
            Hotbar.ToggleMount();
        else if (@event.IsActionPressed("PickUp", exactMatch: true))
            GameManager.Instance.NetworkClient.Pickup();
        else if (@event.IsActionPressed("ToggleChat", exactMatch: true))
            Chat.Toggle();
        else if (@event.IsActionPressed("StartChat", exactMatch: true))
            Chat.FocusChat("");
        else if (@event.IsActionPressed("SlashCommand", exactMatch: true))
            Chat.FocusChat("/");
        else if (@event.IsActionPressed("GuildCommand", exactMatch: true))
            Chat.FocusChat("/guild ");
        else if (@event.IsActionPressed("TellCommand", exactMatch: true))
            Chat.FocusChat("/tell ");
        else if (@event.IsActionPressed("RefreshPosition", exactMatch: true))
            GameManager.Instance.NetworkClient.Command("/refresh");
        else if (@event.IsActionPressed("ReplyCommand", exactMatch: true))
            Chat.FocusChat(Chat.ReplyToName == null ? "/tell " : $"/tell {Chat.ReplyToName} ");
        else if (@event.IsActionPressed("EmoteHeart", exactMatch: true))
            SendEmote(1080, 8);
        else if (@event.IsActionPressed("EmoteQuestion", exactMatch: true))
            SendEmote(1081, 8);
        else if (@event.IsActionPressed("EmoteDots", exactMatch: true))
            SendEmote(1083, 8);
        else if (@event.IsActionPressed("EmotePoop", exactMatch: true))
            SendEmote(1084, 9);
        else if (@event.IsActionPressed("EmoteSurprised", exactMatch: true))
            SendEmote(1085, 9);
        else if (@event.IsActionPressed("EmoteSleep", exactMatch: true))
            SendEmote(1086, 9);
        else if (@event.IsActionPressed("EmoteAnnoyed", exactMatch: true))
            SendEmote(1087, 9);
        else if (@event.IsActionPressed("EmoteSweat", exactMatch: true))
            SendEmote(1088, 10);
        else if (@event.IsActionPressed("EmoteMusic", exactMatch: true))
            SendEmote(1089, 10);
        else if (@event.IsActionPressed("EmoteWink", exactMatch: true))
            SendEmote(1091, 10);
        else if (@event.IsActionPressed("EmoteTrash", exactMatch: true))
            SendEmote(1082, 8);
        else if (@event.IsActionPressed("EmoteDollar", exactMatch: true))
            SendEmote(1090, 10);
    }

    // Animation/graphic id pairs from Unity PlayerController.cs:32-43.
    private static void SendEmote(int animationId, int graphicFile)
        => GameManager.Instance.NetworkClient.Emote(animationId, graphicFile);
}
