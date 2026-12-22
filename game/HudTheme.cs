using Godot;

namespace Samjae.Client;

/// <summary>Colours, fonts and boxes of the whole HUD, following the design's tokens.</summary>
public static class HudTheme
{
    public static readonly Color Wood = new("2a1c12");
    public static readonly Color WoodDeep = new("16100a");
    public static readonly Color Slot = new("1e150d");
    public static readonly Color SlotFilled = new("3a2a1a");
    public static readonly Color SlotActive = new("6a4a1c");
    public static readonly Color SlotBorder = new("3a2c1c");
    public static readonly Color Gold = new("c9a85a");
    public static readonly Color GoldBright = new("f2d58a");
    public static readonly Color Paper = new("e8dfc6");
    public static readonly Color Ink = new("2a2118");
    public static readonly Color InkSoft = new("5a4c38");
    public static readonly Color Good = new("7fb069");
    public static readonly Color Bad = new("e2604a");
    public static readonly Color Muted = new("a89878");

    private static readonly SystemFont BodyFont = new()
    {
        FontNames = new[] { "Apple SD Gothic Neo", "Malgun Gothic", "Noto Sans CJK KR", "Noto Sans KR" },
    };

    private static readonly SystemFont DisplayFont = new()
    {
        FontNames = new[] { "AppleMyungjo", "Batang", "Noto Serif CJK KR", "Noto Serif KR" },
        FontWeight = 700,
    };

    public static Theme Create()
    {
        var theme = new Theme { DefaultFont = BodyFont, DefaultFontSize = 14 };
        theme.SetStylebox("normal", "Button", Box(SlotFilled, Gold));
        theme.SetStylebox("hover", "Button", Box(SlotFilled.Lightened(0.1f), GoldBright));
        theme.SetStylebox("pressed", "Button", Box(SlotActive, GoldBright));
        theme.SetStylebox("focus", "Button", new StyleBoxEmpty());
        theme.SetColor("font_color", "Button", Paper);
        theme.SetStylebox("background", "ProgressBar", Box(Ink, Ink, 0, 1, 0));
        theme.SetStylebox("fill", "ProgressBar", Box(Good, Good, 0, 1, 0));
        return theme;
    }

    public static StyleBoxFlat Box(Color fill, Color border, int width = 1, int radius = 3, int margin = 6)
    {
        var box = new StyleBoxFlat { BgColor = fill, BorderColor = border, AntiAliasing = true };
        box.SetBorderWidthAll(width);
        box.SetCornerRadiusAll(radius);
        box.SetContentMarginAll(margin);
        return box;
    }

    public static PanelContainer Panel(Color fill, Color border, int margin = 6)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Pass };
        panel.AddThemeStyleboxOverride("panel", Box(fill, border, 1, 3, margin));
        return panel;
    }

    /// <summary>Labels clip rather than grow, so text never changes the size of a panel.</summary>
    public static Label Text(string text, int size, Color color, bool display = false)
    {
        var label = new Label { Text = text, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        if (display)
        {
            label.AddThemeFontOverride("font", DisplayFont);
        }

        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    public static Label FixedText(int size, Color color, float width, bool display = false)
    {
        Label label = Text("", size, color, display);
        label.CustomMinimumSize = new Vector2(width, size + 6);
        label.ClipText = true;
        label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        return label;
    }

    /// <summary>Buttons never take keyboard focus, or Space and the arrows would press them instead of playing.</summary>
    public static Button PlainButton(string text, System.Action pressed)
    {
        var button = new Button { Text = text, FocusMode = Control.FocusModeEnum.None };
        button.Pressed += pressed;
        return button;
    }

    public static TextureRect Picture(Vector2 size) => new()
    {
        CustomMinimumSize = size,
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };
}
