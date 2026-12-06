using System;
using System.Collections.Generic;
using Godot;
using Goose2Client;
using Goose2Client.Network.Packets;

namespace Goose2Client.UI;

/// <summary>
/// Character window — 15 equipped-item slots plus stat/level/XP readout.
/// Mirrors Unity CharacterWindow with Godot-specific layout.
/// </summary>
public partial class CharacterWindow : BaseWindow, IWindow
{
    protected override bool DefaultVisible => false;

    public const int EquippedSlotCount = 15;
    private const int FirstSlotNumber = 31;

    private static readonly PackedScene SlotScene = GD.Load<PackedScene>("res://Scenes/UI/ItemSlot.tscn");

    private ItemSlot[] _slots = null!;
    private bool _listenersRegistered;

    // Character info labels
    private Label _nameText = null!;
    private Label _levelClassText = null!;
    private Label _guildText = null!;
    private Label _experienceText = null!;
    private Label _experienceSoldText = null!;

    // Stat labels
    private Label _strengthText = null!;
    private Label _staminaText = null!;
    private Label _intelligenceText = null!;
    private Label _dexterityText = null!;
    private Label _acText = null!;

    // Resist labels
    private Label _fireResistText = null!;
    private Label _waterResistText = null!;
    private Label _earthResistText = null!;
    private Label _airResistText = null!;
    private Label _spiritResistText = null!;

    private OptionButton _setDropdown = null!;
    private Button _applyButton = null!;
    private Button _deleteButton = null!;
    private Button _saveAsButton = null!;
    private LineEdit _nameInput = null!;
    private Button _namingSaveButton = null!;
    private Button _namingCancelButton = null!;

    public int WindowId => (int)WindowFrame;
    public WindowFrames WindowFrame => WindowFrames.Equipped;

    public override void _Ready()
    {
        base._Ready();

        // Resolve labels
        _nameText = GetNode<Label>("Content/NameText");
        _levelClassText = GetNode<Label>("Content/LevelClassText");
        _guildText = GetNode<Label>("Content/GuildText");
        _experienceText = GetNode<Label>("Content/ExperienceText");
        _experienceSoldText = GetNode<Label>("Content/ExperienceSoldText");
        _strengthText = GetNode<Label>("Content/StrengthText");
        _staminaText = GetNode<Label>("Content/StaminaText");
        _intelligenceText = GetNode<Label>("Content/IntelligenceText");
        _dexterityText = GetNode<Label>("Content/DexterityText");
        _acText = GetNode<Label>("Content/ACText");
        _fireResistText = GetNode<Label>("Content/FireResistText");
        _waterResistText = GetNode<Label>("Content/WaterResistText");
        _earthResistText = GetNode<Label>("Content/EarthResistText");
        _airResistText = GetNode<Label>("Content/AirResistText");
        _spiritResistText = GetNode<Label>("Content/SpiritResistText");

        // Create 15 equipped slots — anatomical layout via CharacterEquipmentLayout
        _slots = new ItemSlot[EquippedSlotCount];
        var slotGrid = GetNode<Control>("Content/SlotGrid");

        for (int i = 0; i < EquippedSlotCount; i++)
        {
            var slot = SlotScene.Instantiate<ItemSlot>();
            slotGrid.AddChild(slot);
            slot.Position = CharacterEquipmentLayout.SlotOffset(i);
            slot.SlotNumber = i + FirstSlotNumber;
            slot.Window = this;
            slot.OnDoubleClick = UseItem;
            _slots[i] = slot;
        }

        // Register packet listeners
        GameManager.Instance.PacketManager.Listen<InventorySlotPacket>(OnInventorySlot);
        GameManager.Instance.PacketManager.Listen<ClearInventorySlotPacket>(OnClearInventorySlot);
        GameManager.Instance.PacketManager.Listen<StatusInfoPacket>(OnStatusInfo);
        GameManager.Instance.PacketManager.Listen<ExperienceBarPacket>(OnExperienceBar);
        _listenersRegistered = true;

        // First-login default: closed (toggle with I/C/B). Restore saved visibility if present.
        if (WindowName != null)
        {
            if (GameManager.Instance.CharacterSettings.GetWindowSettings(WindowName)?.Visible is not bool savedVisible)
                Visible = false;
            else
                Visible = savedVisible;
        }

        BuildSetStrip();

        ScaleRegister();
    }

    public override void _ExitTree()
    {
        if (!_listenersRegistered) return;
        GameManager.Instance.PacketManager.Remove<InventorySlotPacket>(OnInventorySlot);
        GameManager.Instance.PacketManager.Remove<ClearInventorySlotPacket>(OnClearInventorySlot);
        GameManager.Instance.PacketManager.Remove<StatusInfoPacket>(OnStatusInfo);
        GameManager.Instance.PacketManager.Remove<ExperienceBarPacket>(OnExperienceBar);
    }

    private void OnInventorySlot(object o)
    {
        var p = (InventorySlotPacket)o;
        int idx = p.SlotNumber - FirstSlotNumber;
        if (idx < 0 || idx >= _slots.Length) return;
        _slots[idx].SetItem(ItemStats.FromPacket(p));
    }

    private void OnClearInventorySlot(object o)
    {
        var p = (ClearInventorySlotPacket)o;
        int idx = p.SlotNumber - FirstSlotNumber;
        if (idx < 0 || idx >= _slots.Length) return;
        _slots[idx].ClearItem();
    }

    public void UseItem(ItemStats stats)
    {
        GameManager.Instance.NetworkClient.UseItem(stats.SlotNumber);
    }

    private void OnStatusInfo(object o)
    {
        var p = (StatusInfoPacket)o;

        var lp = GameManager.Instance.CurrentMapManager?.LocalPlayer;
        if (lp != null)
            _nameText.Text = lp.FullName;

        _levelClassText.Text = $"Level {p.Level} {p.ClassName}";
        _guildText.Text = string.IsNullOrWhiteSpace(p.GuildName) ? "No Guild" : p.GuildName;

        _strengthText.Text = p.Strength.ToString();
        _staminaText.Text = p.Stamina.ToString();
        _intelligenceText.Text = p.Intelligence.ToString();
        _dexterityText.Text = p.Dexterity.ToString();
        _acText.Text = p.ArmorClass.ToString();

        _fireResistText.Text = p.FireResist.ToString();
        _waterResistText.Text = p.WaterResist.ToString();
        _earthResistText.Text = p.EarthResist.ToString();
        _airResistText.Text = p.AirResist.ToString();
        _spiritResistText.Text = p.SpiritResist.ToString();
    }

    private void OnExperienceBar(object o)
    {
        var p = (ExperienceBarPacket)o;
        _experienceText.Text = p.Experience.ToString("N0");
        _experienceSoldText.Text = p.ExperienceSold.ToString("N0");
    }

    public ItemStats? GetSlotStats(int slotIndex) => _slots[slotIndex].Stats;

    private bool HasAnyEquipped()
    {
        for (int i = 0; i < EquippedSlotCount; i++)
        {
            if (GetSlotStats(i) != null)
                return true;
        }

        return false;
    }

    private List<EquipmentSetEntry> BuildSaveEntries()
    {
        var entries = new List<EquipmentSetEntry>();
        for (int i = 0; i < EquippedSlotCount; i++)
        {
            var stats = GetSlotStats(i);
            if (stats == null)
                continue;

            entries.Add(new EquipmentSetEntry
            {
                SlotIndex = i,
                Key = EquipmentSets.NormalizeKey(stats.Title, stats.Name, stats.Surname),
                DisplayName = EquipmentSets.NormalizeDisplay(stats.Title, stats.Name, stats.Surname),
                GraphicId = stats.GraphicId,
            });
        }

        return entries;
    }

    private List<SlotSnapshot> BuildEquippedSnapshots()
    {
        var snapshots = new List<SlotSnapshot>(EquippedSlotCount);
        for (int i = 0; i < EquippedSlotCount; i++)
        {
            var stats = GetSlotStats(i);
            snapshots.Add(stats == null
                ? new SlotSnapshot(i, null, "", 0)
                : new SlotSnapshot(i, EquipmentSets.NormalizeKey(stats.Title, stats.Name, stats.Surname),
                    EquipmentSets.NormalizeDisplay(stats.Title, stats.Name, stats.Surname), stats.GraphicId));
        }

        return snapshots;
    }

    private List<SlotSnapshot> BuildInventorySnapshots()
    {
        var inventory = GameManager.Instance.Hud!.Inventory;
        var snapshots = new List<SlotSnapshot>(InventoryWindow.InventorySize);
        for (int i = 0; i < InventoryWindow.InventorySize; i++)
        {
            var stats = inventory.GetSlot(i);
            snapshots.Add(stats == null
                ? new SlotSnapshot(i, null, "", 0)
                : new SlotSnapshot(i, EquipmentSets.NormalizeKey(stats.Title, stats.Name, stats.Surname),
                    EquipmentSets.NormalizeDisplay(stats.Title, stats.Name, stats.Surname), stats.GraphicId));
        }

        return snapshots;
    }

    private void BuildSetStrip()
    {
        _setDropdown = new OptionButton();
        _setDropdown.Position = new Vector2(8, 218);
        _setDropdown.Size = new Vector2(150, 26);
        _setDropdown.ItemSelected += _ => UpdateSetButtons();
        Content.AddChild(_setDropdown);

        _applyButton = new Button();
        _applyButton.Text = "Apply";
        _applyButton.Position = new Vector2(164, 218);
        _applyButton.Size = new Vector2(46, 26);
        _applyButton.Pressed += OnApplyPressed;
        Content.AddChild(_applyButton);

        _deleteButton = new Button();
        _deleteButton.Text = "Delete";
        _deleteButton.Position = new Vector2(216, 218);
        _deleteButton.Size = new Vector2(52, 26);
        _deleteButton.Pressed += OnDeletePressed;
        Content.AddChild(_deleteButton);

        _saveAsButton = new Button();
        _saveAsButton.Text = "Save as…";
        _saveAsButton.Position = new Vector2(274, 218);
        _saveAsButton.Size = new Vector2(64, 26);
        _saveAsButton.Pressed += OnSaveAsPressed;
        Content.AddChild(_saveAsButton);

        _nameInput = new LineEdit();
        _nameInput.Position = new Vector2(8, 218);
        _nameInput.Size = new Vector2(210, 26);
        _nameInput.MaxLength = 24;
        _nameInput.Visible = false;
        _nameInput.TextSubmitted += _ => OnNamingSavePressed();
        _nameInput.GuiInput += OnNameInputGuiInput;
        Content.AddChild(_nameInput);

        _namingSaveButton = new Button();
        _namingSaveButton.Text = "Save";
        _namingSaveButton.Position = new Vector2(224, 218);
        _namingSaveButton.Size = new Vector2(56, 26);
        _namingSaveButton.Visible = false;
        _namingSaveButton.Pressed += OnNamingSavePressed;
        Content.AddChild(_namingSaveButton);

        _namingCancelButton = new Button();
        _namingCancelButton.Text = "Cancel";
        _namingCancelButton.Position = new Vector2(286, 218);
        _namingCancelButton.Size = new Vector2(64, 26);
        _namingCancelButton.Visible = false;
        _namingCancelButton.Pressed += ExitNamingMode;
        Content.AddChild(_namingCancelButton);

        RebuildSetDropdown();
    }

    private void RebuildSetDropdown(string? selectName = null)
    {
        var sets = GameManager.Instance.CharacterSettings.EquipmentSets;
        _setDropdown.Clear();

        if (sets.Count == 0)
        {
            _setDropdown.AddItem("(no sets)");
            _setDropdown.SetItemDisabled(0, true);
        }
        else
        {
            var names = new List<string>(sets.Count);
            foreach (var set in sets)
                names.Add(set.Name);

            names.Sort((a, b) => string.Compare(a, b, StringComparison.OrdinalIgnoreCase));

            int selectIndex = 0;
            if (selectName != null)
            {
                for (int i = 0; i < names.Count; i++)
                {
                    if (string.Equals(names[i], selectName, StringComparison.OrdinalIgnoreCase))
                    {
                        selectIndex = i;
                        break;
                    }
                }
            }

            foreach (var name in names)
                _setDropdown.AddItem(name);

            _setDropdown.Selected = selectIndex;
        }

        UpdateSetButtons();
    }

    private void UpdateSetButtons()
    {
        bool hasRealSet = _setDropdown.Selected >= 0
            && _setDropdown.Selected < _setDropdown.ItemCount
            && !_setDropdown.IsItemDisabled(_setDropdown.Selected);
        _applyButton.Disabled = !hasRealSet;
        _deleteButton.Disabled = !hasRealSet;
    }

    private void OnSaveAsPressed()
    {
        if (!HasAnyEquipped())
        {
            GameManager.Instance.Hud!.Chat.AddChatLine("Nothing equipped to save.", ChatType.Server);
            return;
        }

        EnterNamingMode();
    }

    private void EnterNamingMode()
    {
        _setDropdown.Visible = false;
        _applyButton.Visible = false;
        _deleteButton.Visible = false;
        _saveAsButton.Visible = false;
        _nameInput.Visible = true;
        _namingSaveButton.Visible = true;
        _namingCancelButton.Visible = true;
        _nameInput.Text = "";
        _nameInput.GrabFocus();
    }

    private void ExitNamingMode()
    {
        _nameInput.Visible = false;
        _namingSaveButton.Visible = false;
        _namingCancelButton.Visible = false;
        _setDropdown.Visible = true;
        _applyButton.Visible = true;
        _deleteButton.Visible = true;
        _saveAsButton.Visible = true;
    }

    private void OnNamingSavePressed()
    {
        string name = _nameInput.Text.Trim();
        if (name.Length == 0)
            return;

        var sets = GameManager.Instance.CharacterSettings.EquipmentSets;
        if (EquipmentSets.FindIndex(sets, name) >= 0)
        {
            GameManager.Instance.Hud!.Confirm.Open("Replace Set?", $"Replace set '{name}'?", "Replace", () => CommitSave(name));
            return;
        }

        CommitSave(name);
    }

    private void CommitSave(string name)
    {
        var sets = GameManager.Instance.CharacterSettings.EquipmentSets;
        EquipmentSets.SaveOrUpdate(sets, name, BuildSaveEntries());
        GameManager.Instance.CharacterSettings.Save();
        RebuildSetDropdown(selectName: name);
        ExitNamingMode();
    }

    private void OnDeletePressed()
    {
        string name = _setDropdown.GetItemText(_setDropdown.Selected);
        GameManager.Instance.Hud!.Confirm.Open("Delete Set?", $"Delete set '{name}'?", "Delete", () =>
        {
            var sets = GameManager.Instance.CharacterSettings.EquipmentSets;
            EquipmentSets.Delete(sets, name);
            GameManager.Instance.CharacterSettings.Save();
            RebuildSetDropdown();
        });
    }

    private void OnApplyPressed()
    {
        if (GameManager.Instance.IsLocalPlayerDead) return;

        if (!CurrentMapFlags.Value.ItemsEnabled)
        {
            GameManager.Instance.Hud!.Chat.AddChatLine("You can't use items in this map.", ChatType.Server);
            return;
        }

        string name = _setDropdown.GetItemText(_setDropdown.Selected);
        var sets = GameManager.Instance.CharacterSettings.EquipmentSets;
        int setIndex = EquipmentSets.FindIndex(sets, name);
        if (setIndex < 0) return;

        var plan = EquipmentSets.Plan(sets[setIndex], BuildEquippedSnapshots(), BuildInventorySnapshots());

        if (plan.MissingNames.Count == 0)
        {
            SendPlan(plan);
            return;
        }

        var shown = plan.MissingNames.GetRange(0, Math.Min(4, plan.MissingNames.Count));
        int extra = plan.MissingNames.Count - shown.Count;
        string prompt = string.Join(", ", shown) + (extra > 0 ? $", …and {extra} more" : "");
        GameManager.Instance.Hud!.Confirm.Open("Missing Items", prompt, "Equip what's possible", () =>
        {
            var liveSets = GameManager.Instance.CharacterSettings.EquipmentSets;
            int liveIndex = EquipmentSets.FindIndex(liveSets, name);
            if (liveIndex < 0) return;
            var fresh = EquipmentSets.Plan(liveSets[liveIndex], BuildEquippedSnapshots(), BuildInventorySnapshots());
            SendPlan(fresh);
        });
    }

    private void SendPlan(ApplyPlan plan)
    {
        // Wire slot numbers never repack on equip/swap, so plan-time numbers stay valid for the whole burst.
        foreach (var cmd in plan.Commands)
        {
            if (cmd.Kind == ApplyCommandKind.Unequip)
                GameManager.Instance.NetworkClient.UseItem(GetSlotStats(cmd.SlotIndex)!.SlotNumber);
            else
                GameManager.Instance.NetworkClient.UseItem(GameManager.Instance.Hud!.Inventory.GetSlot(cmd.SlotIndex)!.SlotNumber);
        }
    }

    private void OnNameInputGuiInput(InputEvent @event)
    {
        if (@event is InputEventKey k && k.Pressed && k.Keycode == Key.Escape)
        {
            ExitNamingMode();
            GetViewport().SetInputAsHandled();
        }
    }
}
