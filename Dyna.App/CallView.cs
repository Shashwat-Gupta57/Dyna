using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>The call island. While it rings: who it is, red to decline and green to answer. While talking: a slim line, and its buttons when it is clicked.</summary>
sealed class CallView : Grid, IIslandView
{
    const string Microphone = "\uE720", Silent = "\uEC54", ItsWindow = "\uE8A7";
    static readonly Brush green = Frozen(0x32, 0xD1, 0x58), red = Frozen(0xFF, 0x3B, 0x30), grey = Frozen(0x2E, 0x2E, 0x31), nobody = Frozen(0x5B, 0x64, 0x72);
    CallItem? item;
    TextBlock? time;

    public event Action<CallAct>? Asked;

    public CallView() => (Cursor, Background) = (System.Windows.Input.Cursors.Hand, Brushes.Transparent);

    public IEnumerable<FrameworkElement> Parts => Children[0] is Panel row ? row.Children.OfType<FrameworkElement>() : [];

    /// <summary>Whether only the time goes on.</summary>
    public bool Shows(CallItem next) => item == next;

    public bool ShowsApartFromPhoto(CallItem next) => item is not null && item != next && item with { Call = item.Call with { Photo = next.Call.Photo } } == next;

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
        AutomationProperties.SetLiveSetting(words.Children[1], AutomationLiveSetting.Assertive);
        return Row(Face(call, 52), words, Round(Glyph.HangUp, "Decline", red, CallAct.Decline, 46, new(22, 0, 0, 0)), Round(call.IsVideo ? Glyph.Camera : Glyph.Answer, "Accept", green, CallAct.Accept, 46, new(14, 0, 0, 0)));
    }

    StackPanel Talking(Call call)
    {
        var words = Words(call, call.App);
        if (call.Since is not null) time = (TextBlock)words.Children[0]; // in place of the app
        var row = Row(Face(call, 52), words);
        if (call.CanMute) row.Children.Add(Round(call.Muted == true ? Silent : Microphone, call.Muted == true ? "Unmute" : "Mute", call.Muted == true ? Brushes.White : grey, CallAct.Mute, 46, new(22, 0, 0, 0)));
        if (call.HasWindow) row.Children.Add(Round(ItsWindow, $"Show or hide the window of {call.App}", grey, CallAct.Show, 46, new(10, 0, 0, 0)));
        row.Children.Add(Round(Glyph.HangUp, "Hang up", red, CallAct.End, 46, new(10, 0, 0, 0)));
        return row;
    }

    StackPanel Line(Call call)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Height = 34, Margin = new(6, 0, 16, 0), Children = { Face(call, 24), Text(NameOf(call), 13.5, FontWeights.SemiBold, null, new(9, 0, 0, 2)) } };
        if (call.Muted == true)
        {
            var silent = Glyph.Make(Silent, 13);
            silent.Margin = new(9, 0, 0, 0);
            row.Children.Add(silent);
        }
        row.Children.Add(call.Since is null ? Text("Call", 13, FontWeights.Normal, null, new(12, 0, 0, 1)) : time = Text("", 13, FontWeights.Normal, null, new(12, 0, 0, 1)));
        ((TextBlock)row.Children[^1]).Foreground = green;
        return row;
    }

    static string NameOf(Call call) => call.Name.Length > 0 ? call.Name : call.App;

    static StackPanel Row(params UIElement[] parts)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Height = 70, Margin = new(9, 0, 13, 0) };
        foreach (var part in parts) row.Children.Add(part);
        return row;
    }

    /// <summary>The picture of who it is, or a person.</summary>
    static Border Face(Call call, double size)
    {
        double ring = size > 40 ? 2.5 : 0;
        var face = new Border { Width = size, Height = size, CornerRadius = new(size / 2), BorderBrush = Brushes.White, BorderThickness = new(call.Photo is null ? 0 : ring), VerticalAlignment = VerticalAlignment.Center };
        if (call.Photo is { } photo)
        {
            var picture = new ImageBrush(photo) { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            face.Background = picture;
            return face;
        }
        face.Background = nobody;
        face.Child = Glyph.Make(Glyph.Person, size * 0.56);
        ((FrameworkElement)face.Child).HorizontalAlignment = HorizontalAlignment.Center;
        System.Windows.Documents.TextElement.SetForeground(face, Brushes.White);
        return face;
    }

    StackPanel Words(Call call, string above)
    {
        var name = Text(NameOf(call), 16.5, FontWeights.SemiBold, null, default);
        AutomationProperties.SetName(name, $"{NameOf(call)}, {above}");
        return new() { VerticalAlignment = VerticalAlignment.Center, Margin = new(15, 0, 0, 2), MinWidth = 130, Children = { Text(above, 12.5, FontWeights.Normal, "Muted", new(0, 0, 0, 1)), name } };
    }

    /// <summary>Colour and icon say it all. The name is for screen readers.</summary>
    Button Round(string glyph, string name, Brush colour, CallAct act, double size, Thickness margin)
    {
        bool isSolid = glyph is Glyph.HangUp or Glyph.Answer or Glyph.Camera;
        var icon = Glyph.Make(glyph, size * (isSolid ? 0.52 : 0.4));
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
