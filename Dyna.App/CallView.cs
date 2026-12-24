using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>The call island. While it rings: who it is, red to decline and green to answer. While talking: a slim line, and its buttons when it is clicked.</summary>
sealed class CallView : Grid, IIslandView
{
    const string ToStatus = "\uE72B", Microphone = "\uE720", Silent = "\uEC54", ItsWindow = "\uE8A7", Screen = "\uE7F4", Speaker = "\uE767", Whole = "\uE740", Back = "\uE73F";
    const double Header = 40, Controls = 72; // of WhatsApp's window, above and below the video
    static readonly Brush green = Frozen(0x32, 0xD1, 0x58), red = Frozen(0xFF, 0x3B, 0x30), grey = Frozen(0x2E, 0x2E, 0x31), nobody = Frozen(0x5B, 0x64, 0x72);
    CallItem? item;
    TextBlock? time;

    public event Action<CallAct>? Asked;
    /// <summary>A large picture was clicked, or the mouse is on it: see <see cref="LivePicture.Press"/>.</summary>
    public Func<Point, bool, bool>? FilmPressed { get; set; }

    /// <summary>Over the whole screen.</summary>
    public bool IsFull { get; init; }

    public CallView() => (Cursor, Background) = (System.Windows.Input.Cursors.Hand, Brushes.Transparent);

    public IEnumerable<FrameworkElement> Parts => Children[0] is LivePicture or Grid ? [this] : Children[0] is Panel row ? row.Children.OfType<FrameworkElement>() : [];

    /// <summary>Whether only the time goes on.</summary>
    public bool Shows(CallItem next) => item == next;

    public bool ShowsApartFromPhoto(CallItem next) => item is not null && item != next && item with { Call = item.Call with { Photo = next.Call.Photo } } == next;

    /// <summary>For the whole screen, as often as one likes.</summary>
    public void Show(Call call, bool outputs)
    {
        var next = new CallItem(call, true, outputs);
        if (Shows(next)) ShowTime();
        else Show(next);
    }

    public void Show(CallItem next)
    {
        item = next;
        time = null;
        Children.Clear();
        var call = next.Call;
        Children.Add(call.Stage == CallStage.Ringing ? Ringing(call) : IsFull ? WholeScreen(next) : (call.IsVideo, next.Open) switch { (true, true) => Film(next), (true, false) => SmallFilm(call), (_, true) => Talking(next), _ => Line(call) });
        ShowTime();
    }

    public void ShowTime()
    {
        if (time is null || item?.Call.Since is not { } since) return;
        var passed = TimeSpan.FromMilliseconds(Math.Max(0, Environment.TickCount64 - since));
        time.Text = passed.ToString(passed.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss");
    }

    Spread Ringing(Call call)
    {
        var words = Words(call, $"{call.App} {(call.IsVideo ? "video" : "voice")} call");
        AutomationProperties.SetLiveSetting(words.Children[1], AutomationLiveSetting.Assertive);
        var row = Row(Face(call, 38), words, Round(Glyph.HangUp, "Decline", red, CallAct.Decline, 36, new(20, 0, 0, 0)), Round(call.IsVideo ? Glyph.Camera : Glyph.Answer, "Accept", green, CallAct.Accept, 36, new(10, 0, 0, 0)));
        row.Far = 2;
        return row;
    }

    StackPanel Talking(CallItem now)
    {
        var all = new StackPanel { Children = { Row([Face(now.Call, 38), WithTime(now.Call), .. Buttons(now.Call, 32, isLarge: true)]) } };
        if (now.Outputs) all.Children.Add(Outputs());
        return all;
    }

    /// <summary>A little picture on the left, as long as nobody asks for more.</summary>
    StackPanel SmallFilm(Call call)
    {
        var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 18, 0), Children = { WithTime(call), new StackPanel { Orientation = Orientation.Horizontal, Margin = new(7, 8, 0, 0) } } };
        foreach (var button in Buttons(call, 30, isLarge: false)) ((StackPanel)right.Children[1]).Children.Add(button);
        return new() { Orientation = Orientation.Horizontal, Height = 106, Children = { Picture(call, 150, 84, new(12, 11, 0, 11)), right } };
    }

    StackPanel Film(CallItem now)
    {
        double width = Place.Chosen.IsColumn ? 540 : 660;
        var below = new DockPanel { Margin = new(8, 0, 14, 0), Height = 54 };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var button in Buttons(now.Call, 34, isLarge: true)) buttons.Children.Add(button);
        DockPanel.SetDock(buttons, Dock.Right);
        below.Children.Add(buttons);
        below.Children.Add(WithTime(now.Call));
        var all = new StackPanel { Width = width + 24, Children = { Picture(now.Call, width, Math.Round(width * 9 / 16), new(12, 12, 12, 4)), below } };
        if (now.Outputs) all.Children.Add(Outputs());
        return all;
    }

    Grid WholeScreen(CallItem now)
    {
        var all = new Grid { RowDefinitions = { new(), new() { Height = GridLength.Auto } }, Background = Brushes.Black };
        all.Children.Add(Picture(now.Call, double.NaN, double.NaN, default));
        var below = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        below.Children.Add(Row([WithTime(now.Call), .. Buttons(now.Call, 42, isLarge: true)]));
        ((FrameworkElement)below.Children[0]).Height = 76;
        if (now.Outputs) below.Children.Add(Outputs());
        SetRow(below, 1);
        all.Children.Add(below);
        return all;
    }

    FrameworkElement Picture(Call call, double width, double height, Thickness margin)
    {
        if (call.Film is { } pictures)
        {
            // Kept while the buttons around it change, as the live picture is.
            if (frames?.Tag != pictures) (frames = new Image { Tag = pictures, Stretch = Stretch.Uniform }).Loaded += (_, _) => pictures.Show(frames);
            if (frames.Parent is Panel before) before.Children.Remove(frames);
            (frames.Width, frames.Height, frames.Margin) = (width, height, margin);
            AutomationProperties.SetName(frames, $"Video of {NameOf(call)}");
            return frames;
        }
        // Kept while the buttons around it change, or it would flicker.
        if (film is null || film.Source != call.Window) film = new() { Source = call.Window, Above = Header, Below = Controls };
        if (film.Parent is Panel old) old.Children.Remove(film);
        (film.Width, film.Height, film.Margin) = (width, height, margin);
        (film.Press, film.Cursor) = (width < 200 ? null : FilmPressed, null); // the small one only opens the large one
        AutomationProperties.SetName(film, $"Video of {NameOf(call)}");
        return film;
    }
    LivePicture? film;
    Image? frames;

    /// <summary>Those that are needed most, or all.</summary>
    IEnumerable<Button> Buttons(Call call, double size, bool isLarge)
    {
        double between = size / 5;
        bool silent = call.Muted == true;
        yield return Round(silent ? Silent : Microphone, silent ? "Unmute" : "Mute", silent ? Brushes.White : grey, CallAct.Mute, size, new(isLarge ? 20 : between, 0, 0, 0));
        if (call.HasWindow) yield return Round(Glyph.Camera, call.HasCamera ? "Turn off the camera" : "Turn on the camera", call.HasCamera ? Brushes.White : grey, CallAct.Camera, size, new(between, 0, 0, 0));
        if (isLarge && call.HasWindow && call.CanShare) yield return Round(Screen, call.IsSharing ? "Stop sharing the screen" : "Share the screen", call.IsSharing ? Brushes.White : grey, CallAct.Share, size, new(between, 0, 0, 0));
        if (isLarge) yield return Round(Speaker, "Speakers and headphones", item?.Outputs == true ? Brushes.White : grey, CallAct.Outputs, size, new(between, 0, 0, 0));
        if (isLarge && call.IsVideo) yield return Round(IsFull ? Back : Whole, IsFull ? "Back to the island" : "Full screen", grey, CallAct.Full, size, new(between, 0, 0, 0));
        if (isLarge && !IsFull) yield return Round(ToStatus, "Back to the status island", grey, CallAct.Status, size, new(between, 0, 0, 0));
        if (isLarge && call.HasWindow) yield return Round(ItsWindow, $"Show the window of {call.App}", grey, CallAct.Show, size, new(between, 0, 0, 0));
        yield return Round(Glyph.HangUp, "Hang up", red, CallAct.End, size, new(between, 0, 0, 0));
    }

    /// <summary>The speakers and headphones, with the one that is used.</summary>
    WrapPanel Outputs()
    {
        var all = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new(16, 0, 16, 10), MaxWidth = 560 };
        foreach (var (id, name, isUsed) in AudioOutputs.All())
        {
            var button = new Button { Style = (Style)FindResource("Small"), FontSize = 12, Margin = new(3, 2, 3, 2), Content = new TextBlock { Text = name, MaxWidth = 190, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = isUsed ? FontWeights.SemiBold : FontWeights.Normal, Foreground = isUsed ? green : (Brush)FindResource("Text") } };
            AutomationProperties.SetName(button, isUsed ? $"{name}, used now" : $"Use {name}");
            button.Click += (_, _) => { AudioOutputs.Use(id); Asked?.Invoke(CallAct.Outputs); };
            all.Children.Add(button);
        }
        return all;
    }

    /// <summary>The time in place of the app.</summary>
    StackPanel WithTime(Call call)
    {
        var words = Words(call, call.Status ?? call.App);
        if (call.Since is not null) time = (TextBlock)words.Children[0];
        return words;
    }

    /// <summary>The slimmest one.</summary>
    Spread Line(Call call)
    {
        var row = new Spread { Far = 2, Orientation = Orientation.Horizontal, Height = 34, Margin = new(6, 0, 16, 0), Children = { Face(call, 24), Text(NameOf(call), 13.5, FontWeights.SemiBold, null, new(9, 0, 0, 2)) } };
        if (call.Muted == true)
        {
            var silent = Glyph.Make(Silent, 13);
            silent.Margin = new(9, 0, 0, 0);
            row.Children.Add(silent);
        }
        row.Children.Add(call.Since is null ? Text(call.Status ?? "Call", 13, FontWeights.Normal, null, new(12, 0, 0, 1)) : time = Text("", 13, FontWeights.Normal, null, new(12, 0, 0, 1)));
        ((TextBlock)row.Children[^1]).Foreground = green;
        return row;
    }

    static string NameOf(Call call) => call.Name.Length > 0 ? call.Name : call.App;

    static Spread Row(params UIElement[] parts)
    {
        var row = new Spread { Orientation = Orientation.Horizontal, Height = 52, Margin = new(7, 0, 9, 0) };
        foreach (var part in parts) row.Children.Add(part);
        return row;
    }

    /// <summary>The picture of who it is, or a person.</summary>
    static Border Face(Call call, double size)
    {
        double ring = size > 30 ? 1.5 : 0;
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
        var name = Text(NameOf(call), 14.5, FontWeights.SemiBold, null, default);
        AutomationProperties.SetName(name, $"{NameOf(call)}, {above}");
        return new() { VerticalAlignment = VerticalAlignment.Center, Margin = new(11, 0, 0, 2), MinWidth = 84, Children = { Text(above, 11, FontWeights.Normal, "Muted", default), name } };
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
        var block = new TextBlock { Text = text, FontSize = size, FontWeight = weight, Margin = margin, MaxWidth = 220, HorizontalAlignment = HorizontalAlignment.Left, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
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
