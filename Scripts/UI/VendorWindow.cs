using System;
using Godot;
using Goose2Client;
using Goose2Client.Network.Packets;

namespace Goose2Client.UI;

/// <summary>
/// Vendor window — 30-slot server-spawned shop grid.
/// Hidden until a MakeWindow/EndWindow pair for this frame arrives.
/// </summary>
public partial class VendorWindow : BaseWindow, IWindow, INpcWindow
{
    protected override bool DefaultVisible => false;

    public const int VendorSlots = 30;

    private static readonly PackedScene SlotScene = GD.Load<PackedScene>("res://Scenes/UI/ItemSlot.tscn");

    private ItemSlot[] _slots = Array.Empty<ItemSlot>();
    private Button _closeButton = null!;
    private bool _listenersRegistered;

    public int WindowId { get; private set; }
    public WindowFrames WindowFrame => WindowFrames.Vendor;
    public int NpcId { get; private set; }

    public override void _Ready()
    {
        base._Ready();

        // Server-spawned — hidden until a MakeWindow/EndWindow for this frame arrives.
        Visible = false;

        // Bottom Close — shown only when MakeWindow.Buttons enables Close.
        _closeButton = GetNode<Button>("Content/CloseButton");
        _closeButton.Visible = false;
        _closeButton.Pressed += OnClosePressed;

        _slots = new ItemSlot[VendorSlots];
        var grid = GetNode<GridContainer>("Content/SlotGrid");

        for (int i = 0; i < VendorSlots; i++)
        {
            var slot = SlotScene.Instantiate<ItemSlot>();
            grid.AddChild(slot);
            slot.SlotNumber = i;
            slot.Window = this;
            slot.OnDoubleClick = BuyItem;
            slot.OnDropItem = DropItem;
            _slots[i] = slot;
        }

        GameManager.Instance.PacketManager.Listen<MakeWindowPacket>(OnMakeWindow);
        GameManager.Instance.PacketManager.Listen<EndWindowPacket>(OnEndWindow);
        GameManager.Instance.PacketManager.Listen<VendorSlotPacket>(OnVendorSlot);
        GameManager.Instance.PacketManager.Listen<ClearVendorPacket>(OnClearVendor);
        _listenersRegistered = true;

        UiScaleApplier.Instance!.ApplyFontSize(GetNode<Label>("TitleBar/TitleLabel"), 10);
        ScaleRegister();
    }

    public override void _ExitTree()
    {
        if (!_listenersRegistered) return;
        GameManager.Instance.PacketManager.Remove<MakeWindowPacket>(OnMakeWindow);
        GameManager.Instance.PacketManager.Remove<EndWindowPacket>(OnEndWindow);
        GameManager.Instance.PacketManager.Remove<VendorSlotPacket>(OnVendorSlot);
        GameManager.Instance.PacketManager.Remove<ClearVendorPacket>(OnClearVendor);
    }

    private void OnMakeWindow(object o)
    {
        var p = (MakeWindowPacket)o;
        if (p.WindowFrame != WindowFrames.Vendor) return;
        NpcId = p.NpcId;
        Title = p.Title;
        WindowId = p.WindowId;

        // Bottom Close visibility comes from MakeWindow.Buttons (Goose2 enum).
        // Typical vendor shop: Close only (e.g. 0,1,0,0,0).
        _closeButton.Visible = WindowButtonFlags.IsEnabled(p.Buttons, WindowButtons.Close);
    }

    private void OnEndWindow(object o)
    {
        var p = (EndWindowPacket)o;
        if (p.WindowId == WindowId) Visible = true;
    }

    private void OnVendorSlot(object o)
    {
        var p = (VendorSlotPacket)o;
        if (p.SlotNumber < 0 || p.SlotNumber >= _slots.Length) return;
        _slots[p.SlotNumber].SetItem(ItemStats.FromPacket(p));
    }

    private void OnClearVendor(object o)
    {
        foreach (var s in _slots) s.ClearItem();
    }

    public void BuyItem(ItemStats stats)
    {
        GameManager.Instance.NetworkClient.VendorPurchaseItem(NpcId, stats.SlotNumber);
    }

    public void SellItem(int fromSlot, int stackSize)
    {
        GameManager.Instance.NetworkClient.VendorSellItem(
            NpcId, fromSlot, Helpers.GetStackSplitAmount(stackSize));
    }

    private void DropItem(IWindow fromWindow, int fromSlot, int toSlot)
    {
        if (fromWindow is InventoryWindow inv && inv.GetSlot(fromSlot) is { } fromItem)
        {
            SellItem(fromSlot, fromItem.StackSize);
        }
    }

    protected override void OnClosePressed()
    {
        GameManager.Instance.NetworkClient.WindowButtonClick(WindowButtons.Close, WindowId, NpcId);
        Hide();
    }

    protected override bool AcceptsItemDrops => true;

    protected override bool AcceptsItemDropSource(ItemSlot source) => source.Window is InventoryWindow;

    protected override void OnItemDropOnWindow(ItemSlot source, Vector2 globalPosition)
        => DropItem(source.Window, source.SlotNumber, -1);
}
