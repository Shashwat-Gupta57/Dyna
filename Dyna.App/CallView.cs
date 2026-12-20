using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>The call island. While it rings: who it is, red to decline and green to answer. While talking: a slim line, and its buttons when it is clicked.</summary>
sealed class CallView : Grid, IIslandView
{
    const string Phone = "\uE717", HangUp = "\uE778", Video = "\uE714", Microphone = "\uE720", Silent = "\uEC54", ItsWindow = "\uE8A7";
    static readonly Brush green = Frozen(0x2F, 0xC1, 0x55), red = Frozen(0xE5, 0x43, 0x3B), grey = Frozen(0x2E, 0x2E, 0x31);
    CallItem? item;
    TextBlock? time;

    public event Action<CallAct>? Asked;

    public CallView() => (Cursor, Background) = (System.Windows.Input.Cursors.Hand, Brushes.Transparent);

    public IEnumerable<FrameworkElement> Parts => Children[0] is Panel row ? row.Children.OfType<FrameworkElement>() : [];

    /// <summary>Whether only the time goes on.</summary>
    public bool Shows(CallItem next) => item == next;

    public void Show(CallItem next)
    {
        item = next;
        time = null;
        Children.Clear();
        Children.Add(next.Call.Stage == CallStage.Ringing ? Ringing(next.Call) : next.Open ? Talking(next.Call) : Line(next.Call));
        ShowTime();
    }

    public void ShowTime()
    {
        if (time is null || item?.Call.Since is not { } since) return;
        var passed = TimeSpan.FromMilliseconds(Math.Max(0, Environment.TickCount64 - since));
        time.Text = passed.ToString(passed.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss");
    }

    StackPanel Ringing(Call call)
    {
        var words = Words(call, $"{call.App} {(call.IsVideo ? "video" : "voice")} call");
        AutomationProperties.SetLiveSetting(words.Children[0], AutomationLiveSetting.Assertive);
        return Row(10, Sign(call), words, Round(HangUp, "Decline", red, CallAct.Decline, 40, new(18, 0, 0, 0)), Round(call.IsVideo ? Video : Phone, "Accept", green, CallAct.Accept, 40, new(10, 0, 0, 0)));
    }

    StackPanel Talking(Call call)
    {
        var row = Row(10, Sign(call), Words(call, call.App));
        if (call.Since is not null) row.Children.Add(time = Text("", 14, FontWeights.Normal, "Muted", new(16, 0, 4, 1)));
        if (call.CanMute) row.Children.Add(Round(call.Muted == true ? Silent : Microphone, call.Muted == true ? "Unmute" : "Mute", call.Muted == true ? Brushes.White : grey, CallAct.Mute, 38, new(12, 0, 0, 0)));
        if (call.HasWindow) row.Children.Add(Round(ItsWindow, $"Show or hide the window of {call.App}", grey, CallAct.Show, 38, new(8, 0, 0, 0)));
        row.Children.Add(Round(HangUp, "Hang up", red, CallAct.End, 38, new(8, 0, 0, 0)));
        return row;
    }

    StackPanel Line(Call call)
    {
        var icon = Glyph.Make(call.Muted == true ? Silent : call.IsVideo ? Video : Phone, 14);
        System.Windows.Documents.TextElement.SetForeground(icon, green);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Height = 34, Margin = new(16, 0, 18, 0), Children = { icon, Text(NameOf(call), 13.5, FontWeights.SemiBold, null, new(10, 0, 0, 2)) } };
        row.Children.Add(call.Since is null ? Text("Call", 12, FontWeights.Normal, "Muted", new(10, 0, 0, 1)) : time = Text("", 13, FontWeights.Normal, "Muted", new(10, 0, 0, 1)));
        return row;
    }

    static string NameOf(Call call) => call.Name.Length > 0 ? call.Name : call.App;

    static StackPanel Row(double sides, params UIElement[] parts)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Height = 56, Margin = new(sides, 0, sides - 1, 0) };
        foreach (var part in parts) row.Children.Add(part);
        return row;
    }

    Border Sign(Call call)
    {
        var icon = Glyph.Make(call.IsVideo ? Video : Phone, 16);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var sign = new Border { Width = 38, Height = 38, CornerRadius = new(19), Background = (Brush)FindResource("Card"), VerticalAlignment = VerticalAlignment.Center, Child = icon };
        System.Windows.Documents.TextElement.SetForeground(sign, green);
        return sign;
    }

    StackPanel Words(Call call, string below)
    {
        var name = Text(NameOf(call), 15, FontWeights.SemiBold, null, default);
        AutomationProperties.SetName(name, $"{NameOf(call)}, {below}");
        return new() { VerticalAlignment = VerticalAlignment.Center, Margin = new(12, 0, 0, 2), MinWidth = 120, Children = { name, Text(below, 12, FontWeights.Normal, "Muted", default) } };
    }

    /// <summary>Colour and icon say it all. The name is for screen readers.</summary>
    Button Round(string glyph, string name, Brush colour, CallAct act, double size, Thickness margin)
    {
        var icon = Glyph.Make(glyph, size * 0.42);
        System.Windows.Documents.TextElement.SetForeground(icon, colour == Brushes.White ? Brushes.Black : Brushes.White);
        var button = new Button { Style = (Style)FindResource("Control"), Width = size, Height = size, Margin = margin, Background = colour, Content = icon, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => Asked?.Invoke(act);
        return button;
    }

    TextBlock Text(string text, double size, FontWeight weight, string? colour, Thickness margin)
    {
        var block = new TextBlock { Text = text, FontSize = size, FontWeight = weight, Margin = margin, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        if (colour is not null) block.Foreground = (Brush)FindResource(colour);
        return block;
    }

    static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
