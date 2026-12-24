using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Goose2Client;
using Goose2Client.Network.Packets;

namespace Goose2Client.UI;

/// <summary>
/// Hotbar window — 3 pages × 10 slots = 30 slots, XP bar, mount tracking,
/// hotkey polling in _Process, drag-and-drop from inventory/spellbook.
/// </summary>
public partial class HotbarWindow : BaseWindow, IWindow
{
    public const int PageCount = 3;
    public const int SlotsPerPage = 10;
    private const int MountSlotNumber = 44;

    private static readonly PackedScene SlotScene = GD.Load<PackedScene>("res://Scenes/UI/HotbarSlot.tscn");

    private HotbarPage[] _pages = null!;
    private int _pageIndex;
    private Button _backButton = null!;
    private Button _nextButton = null!;
    private TextureProgressBar _xpBar = null!;
    private Label _xpText = null!;
    private string _xpTooltip = "";
    private bool _mounted;
    private readonly Dictionary<int, string> _mountSlots = new();
    private float _repeatTimer;
    private Timer _saveTimer = null!;
    private bool _listenersRegistered;

    public InventoryWindow? InventoryWindow { get; set; }
    public SpellbookWindow? SpellbookWindow { get; set; }

    public int WindowId => (int)WindowFrame;
    public WindowFrames WindowFrame => WindowFrames.Hotbar;

    // The hotbar frame is shaped art (notched paging buttons, XP gutter), not a
    // rectangular window, so it keeps its texture instead of the themed panel.
    protected override bool ThemedChrome => false;
    protected override bool LockableHudWindow => true;

    public override void _Ready()
    {
        base._Ready();

        var pagesContainer = GetNode<Control>("Content/Pages");
        _backButton = GetNode<Button>("Content/BackButton");
        _nextButton = GetNode<Button>("Content/NextButton");
        _xpBar = GetNode<TextureProgressBar>("Content/XpBar");
        _xpBar.MaxValue = 1;
        _xpText = GetNode<Label>("Content/XpText");

        // XP bar tooltip. The XpText label overlaps the bar and (mouse_filter=Pass) eats the
        // hover, so wire the label too — otherwise hovering the number wouldn't show the tooltip.
        _xpBar.MouseEntered += () => TooltipManager.Instance.ShowTextTooltip(_xpTooltip, _xpBar);
        _xpBar.MouseExited += () => TooltipManager.Instance.HideTextTooltip();
        _xpText.MouseEntered += () => TooltipManager.Instance.ShowTextTooltip(_xpTooltip, _xpText);
        _xpText.MouseExited += () => TooltipManager.Instance.HideTextTooltip();

        // Window drag: grab the XP bar. The XpText label sits on top of the bar with
        // MouseFilter=Pass and swallows clicks there, so it needs the same drag wiring.
        MakeDragHandle(_xpBar);
        MakeDragHandle(_xpText);

        // Back / Next buttons
        _backButton.Pressed += OnBackClicked;
        _nextButton.Pressed += OnNextClicked;

        // Save debounce timer
        _saveTimer = new Timer { OneShot = true, WaitTime = 5 };
        AddChild(_saveTimer);
        _saveTimer.Timeout += SaveSlots;

        // Create pages
        _pages = new HotbarPage[PageCount];
        var settings = GameManager.Instance.CharacterSettings.Hotkeys;

        for (int p = 0; p < PageCount; p++)
        {
            var grid = new GridContainer { Columns = SlotsPerPage };
            grid.AddThemeConstantOverride("h_separation", 1);
            grid.AddThemeConstantOverride("v_separation", 1);
            grid.Name = $"Page{p}";
            pagesContainer.AddChild(grid);

            var slots = new HotbarSlot[SlotsPerPage];
            for (int i = 0; i < SlotsPerPage; i++)
            {
                var slot = SlotScene.Instantiate<HotbarSlot>();
                grid.AddChild(slot);
                slot.SlotNumber = i;
                slot.Window = this;
                slot.OnUseSlot = slotIndex => UseSlot(slotIndex);
                slot.OnSaveSlots = SaveSlotsDelayed;
                LoadSlot(slot, settings[p * SlotsPerPage + i]);
                slots[i] = slot;
            }

            _pages[p] = new HotbarPage
            {
                Slots = slots,
                Container = grid
            };

            grid.Visible = (p == _pageIndex);
        }

        // Register packet listeners
        GameManager.Instance.PacketManager.Listen<ExperienceBarPacket>(OnExperienceBar);
        GameManager.Instance.PacketManager.Listen<InventorySlotPacket>(OnInventorySlot);
        GameManager.Instance.PacketManager.Listen<ClearInventorySlotPacket>(OnClearInventorySlot);
        GameManager.Instance.PacketManager.Listen<SpellbookSlotPacket>(OnSpellbookSlot);
        _listenersRegistered = true;

        UpdatePageButtons();

        ScaleRegister();
    }

    public override void _ExitTree()
    {
        if (!_listenersRegistered) return;
        GameManager.Instance.PacketManager.Remove<ExperienceBarPacket>(OnExperienceBar);
        GameManager.Instance.PacketManager.Remove<InventorySlotPacket>(OnInventorySlot);
        GameManager.Instance.PacketManager.Remove<ClearInventorySlotPacket>(OnClearInventorySlot);
        GameManager.Instance.PacketManager.Remove<SpellbookSlotPacket>(OnSpellbookSlot);
        _listenersRegistered = false;
    }

    private void LoadSlot(HotbarSlot slot, HotkeySetting setting)
    {
        if (setting == null || setting.SlotNumber == -1) return;

        if (setting.Type == HotkeySetting.SlotType.Item)
        {
            slot.SetItem(new ItemStats
            {
                SlotNumber = setting.SlotNumber,
                Name = "Loaded slot",
                GraphicId = 3002,
                GraphicFile = 13,
                GraphicR = 1
            });
        }
        else
        {
            slot.SetSpell(new SpellInfo
            {
                SlotNumber = setting.SlotNumber,
                Name = "Loaded slot",
                GraphicId = 3002,
                GraphicFile = 13
            });
        }
    }

    private void SaveSlots()
    {
        var settings = GameManager.Instance.CharacterSettings.Hotkeys;

        for (int p = 0; p < _pages.Length; p++)
        {
            var slots = _pages[p].Slots;

            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];

                HotkeySetting setting;
                if (slot.ItemSlotIndex != -1)
                    setting = new(slot.ItemSlotIndex, HotkeySetting.SlotType.Item);
                else if (slot.SpellSlotIndex != -1)
                    setting = new(slot.SpellSlotIndex, HotkeySetting.SlotType.Spell);
                else
                    setting = new(-1, HotkeySetting.SlotType.Item);

                settings[p * SlotsPerPage + i] = setting;
            }
        }

        GameManager.Instance.CharacterSettings.Save();
    }

    public void SaveSlotsDelayed()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SetMount(string mount)
    {
        if (GameManager.Instance.CharacterSettings.MountName == mount) return;
        GameManager.Instance.CharacterSettings.MountName = mount;
        GameManager.Instance.CharacterSettings.Save();
    }

    private void OnExperienceBar(object o)
    {
        var p = (ExperienceBarPacket)o;

        // Server-provided fill fraction (GetInt32()/100 => 0..1), matching the Unity client.
        _xpBar.Value = p.Percentage;
        _xpText.Text = p.ExperienceToNextLevel.ToString("N0");

        if (p.Percentage == 1 && p.Experience == p.ExperienceToNextLevel)
        {
            _xpTooltip = $"Experience: {p.Experience:N0} / Sold: {p.ExperienceSold:N0}";
        }
        else
        {
            _xpTooltip = $"Experience: {p.Experience:N0} / {p.Experience + p.ExperienceToNextLevel:N0}";
        }
    }

    private void OnInventorySlot(object o)
    {
        var p = (InventorySlotPacket)o;
        var stats = ItemStats.FromPacket(p);

        foreach (var page in _pages)
        {
            foreach (var slot in page.Slots)
            {
                slot.OnInventorySlot(stats);
            }
        }

        if (stats.SlotNumber < 30)
        {
            if (stats.SlotType == ItemSlotType.Mount)
                _mountSlots[stats.SlotNumber] = stats.FullName;
            else
                _mountSlots.Remove(stats.SlotNumber);
        }

        if (stats.SlotNumber == MountSlotNumber)
        {
            _mounted = true;
            SetMount(stats.FullName);
        }
    }

    private void OnClearInventorySlot(object o)
    {
        var p = (ClearInventorySlotPacket)o;

        foreach (var page in _pages)
        {
            foreach (var slot in page.Slots)
            {
                slot.OnClearInventorySlot(p.SlotNumber);
            }
        }

        _mountSlots.Remove(p.SlotNumber);

        if (p.SlotNumber == MountSlotNumber)
            _mounted = false;
    }

    private void OnSpellbookSlot(object o)
    {
        var p = (SpellbookSlotPacket)o;
        var info = SpellInfo.FromPacket(p);

        foreach (var page in _pages)
        {
            foreach (var slot in page.Slots)
            {
                slot.OnSpellbookSlot(info);
            }
        }
    }

    private void UseSlot(int slotNumber, bool heldRepeat = false)
    {
        if (GameManager.Instance.IsTargeting) return;

        var slot = _pages[_pageIndex].Slots[slotNumber];
        if (!slot.CanUse()) return;

        if (slot.ItemStats != null)
            InventoryWindow?.UseItem(slot.ItemStats);
        else if (slot.SpellInfo != null)
            SpellbookWindow?.UseSpell(slot.SpellInfo, heldRepeat);
    }

    public void ToggleMount()
    {
        if (_mounted)
        {
            GameManager.Instance.NetworkClient.ToggleMount();
        }
        else if (_mountSlots.Count > 0)
        {
            var mount = _mountSlots.FirstOrDefault(m => m.Value == GameManager.Instance.CharacterSettings.MountName);
            if (mount.Value == null)
                mount = _mountSlots.First();

            GameManager.Instance.NetworkClient.UseItem(mount.Key);
        }
    }

    public void OnBackClicked()
    {
        ChangePage(Math.Max(0, _pageIndex - 1));
    }

    public void OnNextClicked()
    {
        ChangePage((_pageIndex + 1) % PageCount);
    }

    public void CyclePage() => OnNextClicked();

    public void CyclePageReverse() => ChangePage((_pageIndex - 1 + PageCount) % PageCount);

    private void ChangePage(int newIndex)
    {
        if (_pageIndex == newIndex) return;
        _pages[_pageIndex].Container.Visible = false;
        _pages[newIndex].Container.Visible = true;
        _pageIndex = newIndex;
        UpdatePageButtons();
    }

    private void UpdatePageButtons()
    {
        _backButton.Visible = _pageIndex != 0;
        _nextButton.Visible = _pageIndex != PageCount - 1;
    }

    public override void _Process(double delta)
    {
        base._Process(delta); // window hover opacity — must not be skipped

        _repeatTimer += (float)delta;
        bool repeatTick = _repeatTimer >= 0.25f;
        if (repeatTick) _repeatTimer = 0;

        // Guard against typing in input fields
        if (GetViewport().GuiGetFocusOwner() is LineEdit) return;
        // Spell targeting captures input — don't fire hotkeys while choosing a target.
        if (GameManager.Instance.IsTargeting) return;
        var targetManager = GameManager.Instance.SpellTargetManager;
        if (targetManager != null && targetManager.HotkeyConfirmThisFrame) return;

        for (int i = 0; i < SlotsPerPage; i++)
        {
            string action = i == 9 ? "Hotkey0" : $"Hotkey{i + 1}";
            // exactMatch: Shift+1 must NOT count as Hotkey1 — Shift+digit is the emote layer (Task 4).
            if (Input.IsActionJustPressed(action, exactMatch: true))
            {
                UseSlot(i);
                _repeatTimer = 0;
            }
            else if (repeatTick && Input.IsActionPressed(action, exactMatch: true))
            {
                var repeatSlot = _pages[_pageIndex].Slots[i];
                // heldRepeat: a spell that needs a target only repeats for the press that already
                // hold-cast — a repeat must never reopen targeting on its own.
                if (repeatSlot.SpellInfo != null)
                    UseSlot(i, heldRepeat: true);
            }
        }
    }
}
