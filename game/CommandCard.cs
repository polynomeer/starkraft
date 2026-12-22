using Godot;
using Samjae.Game;

namespace Samjae.Client;

/// <summary>The fixed grid of command buttons with one hint line above it. Clicking performs the same action as the key.</summary>
public partial class CommandCard : VBoxContainer
{
    private const float ButtonWidth = 96f;
    private const float ButtonHeight = 46f;
    private const int Gap = 5;

    private readonly CommandSlot[] _slots = new CommandSlot[CommandPanel.Slots];
    private readonly Label _hint = HudTheme.FixedText(13, HudTheme.GoldBright, ButtonWidth * CommandPanel.Columns);
    private CommandPanel _panel = null!;
    private InputController _input = null!;

    public void Build(CommandPanel panel, InputController input)
    {
        _panel = panel;
        _input = input;
        AddChild(_hint);
        var grid = new GridContainer { Columns = CommandPanel.Columns };
        grid.AddThemeConstantOverride("h_separation", Gap);
        grid.AddThemeConstantOverride("v_separation", Gap);
        AddChild(grid);
        for (int i = 0; i < _slots.Length; i++)
        {
            _slots[i] = new CommandSlot { CustomMinimumSize = new Vector2(ButtonWidth, ButtonHeight) };
            _slots[i].Build(input);
            grid.AddChild(_slots[i]);
        }

        Refresh();
    }

    public Control? ButtonFor(GameAction action)
    {
        foreach (CommandSlot slot in _slots)
        {
            if (slot.Shown?.Action == action)
            {
                return slot;
            }
        }

        return null;
    }

    public void Refresh()
    {
        PanelButton?[] buttons = _panel.Buttons();
        PanelButton? hovered = null;
        for (int i = 0; i < _slots.Length; i++)
        {
            _slots[i].Show(buttons[i]);
            hovered = _slots[i].IsHovered() ? buttons[i] : hovered;
        }

        _hint.Text = hovered != null ? Texts.Hint(hovered) : Texts.ModeHint(_input.Armed, _input.BuildTypeId);
    }

    private sealed partial class CommandSlot : Button
    {
        private readonly Label _key = HudTheme.Text("", 11, HudTheme.GoldBright);
        private readonly Label _name = HudTheme.Text("", 14, HudTheme.Paper);

        public PanelButton? Shown { get; private set; }

        public void Build(InputController input)
        {
            FocusMode = FocusModeEnum.None;
            AddThemeStyleboxOverride("disabled", HudTheme.Box(HudTheme.Slot, HudTheme.SlotBorder));
            _key.Position = new Vector2(7, 3);
            _name.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            _name.OffsetTop = 10;
            _name.HorizontalAlignment = HorizontalAlignment.Center;
            _name.ClipText = true;
            AddChild(_key);
            AddChild(_name);
            Disabled = true;
            Pressed += () =>
            {
                if (Shown != null)
                {
                    input.Perform(Shown.Action);
                }
            };
        }

        public void Show(PanelButton? button)
        {
            if (button == Shown)
            {
                return;
            }

            Shown = button;
            Disabled = button == null;
            _key.Text = Texts.Key(button?.Key);
            _name.Text = button == null ? "" : Texts.Name(button.Action);
            float strength = button?.Blocked == InputNotice.None ? 1f : 0.42f;
            _key.Modulate = new Color(1f, 1f, 1f, strength);
            _name.Modulate = new Color(1f, 1f, 1f, strength);
            if (button?.Active == true)
            {
                AddThemeStyleboxOverride("normal", HudTheme.Box(HudTheme.SlotActive, HudTheme.GoldBright, 2));
            }
            else
            {
                RemoveThemeStyleboxOverride("normal");
            }
        }
    }
}
