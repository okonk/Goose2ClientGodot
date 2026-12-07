using System;
using Godot;

namespace Goose2Client.UI;

public partial class ConfirmWindow : BaseWindow
{
    protected override bool DefaultVisible => false;

    private Label _prompt = null!;
    private Button _okButton = null!;
    private Control _buttons = null!;
    private Action? _onConfirm;

    public override void _Ready()
    {
        base._Ready();

        Visible = false;

        _prompt = GetNode<Label>("Content/Prompt");
        _buttons = GetNode<Control>("Content/Buttons");
        _okButton = GetNode<Button>("Content/Buttons/OkButton");
        _okButton.Pressed += Confirm;
        GetNode<Button>("Content/Buttons/CancelButton").Pressed += Cancel;

        UiScaleApplier.Instance!.ApplyFontSize(GetNode<Label>("TitleBar/TitleLabel"), 9);
        ScaleRegister();
    }

    public void Open(string title, string prompt, string okText, Action onConfirm)
    {
        Title = title;
        _prompt.Text = prompt;
        _okButton.Text = okText;
        _onConfirm = onConfirm;
        Relayout();
        Visible = true;
        Activate();
        _okButton.GrabFocus();
    }

    public override void Relayout()
    {
        base.Relayout();
        float factor = UiScaleApplier.Instance!.Factor;
        int lines = Math.Max(1, _prompt.GetLineCount());
        float textHeight = lines * _prompt.GetLineHeight()
            + (lines - 1) * _prompt.GetThemeConstant("line_spacing");

        float promptBottom = _prompt.OffsetTop + textHeight;
        float buttonsTop = promptBottom + UiScale.ScaleSize(8, factor);
        float buttonsBottom = buttonsTop + UiScale.ScaleSize(22, factor);

        _prompt.OffsetBottom = promptBottom;
        _buttons.OffsetTop = buttonsTop;
        _buttons.OffsetBottom = buttonsBottom;
        Size = new Vector2(Size.X, buttonsBottom + UiScale.ScaleSize(6, factor));
    }

    public void Cancel()
    {
        _onConfirm = null;
        Hide();
    }

    private void Confirm()
    {
        var action = _onConfirm;
        _onConfirm = null;
        Hide();
        action?.Invoke();
    }

    protected override void OnClosePressed()
    {
        Cancel();
    }
}
