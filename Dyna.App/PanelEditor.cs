using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>The control panel as it looks, with parts that are dragged into another order. The arrow keys move the focused one.</summary>
sealed class PanelEditor : Canvas
{
    const double PanelWidth = 350, Bottom = 10; // PanelWidth is the room in the middle, which the slim design doesn't fill
    readonly List<Part> order;
    readonly Border panel = new() { CornerRadius = new(30), Background = Brushes.Black, BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3C)), BorderThickness = new(1) };
    Part? dragged;
    double grabbed; // where in the part the mouse took it

    /// <param name="makeSwitch">From a name, whether it is on, and what to do when it changes.</param>
    public PanelEditor(Func<string, bool, Action<bool>, CheckBox> makeSwitch)
    {
        TextElement.SetFontSize(this, 14); // as in the island
        // The real parts, only not for use here.
        var real = new ControlPanel();
        real.Refresh(Status.Read());
        real.Children.Clear();
        panel.Width = real.Width;
        var hidden = Settings.Current.Hidden;
        order = [.. Settings.Current.Order.Select(section =>
        {
            var (name, content) = section switch
            {
                Section.Clock => ("Clock, sleep and settings", (FrameworkElement)real.Top),
                Section.Levels => ("Brightness and volume", real.Levels),
                Section.Modes => ("System mode", real.Modes),
                _ => ("Wi-Fi, Bluetooth and airplane mode", real.Switches),
            };
            Part part = null!;
            // The clock has the way to these settings, so it always stays.
            var shown = section == Section.Clock ? null : makeSwitch($"Show: {name}", !hidden.Contains(section), on =>
            {
                if (on) hidden.Remove(section); else hidden.Add(section);
                part.ShowAs(on);
            });
            part = new Part(section, name, content, real.Width, shown);
            part.ShowAs(!hidden.Contains(section));
            return part;
        })];

        Children.Add(panel);
        foreach (var part in order)
        {
            Children.Add(part);
            SetTop(part, 0);
            part.SizeChanged += (_, _) => Place(animate: false);
            part.MouseLeftButtonDown += (_, e) =>
            {
                part.Focus();
                if (part.CaptureMouse()) Grab(part, e.GetPosition(this).Y);
            };
            part.MouseMove += (_, e) => { if (dragged == part) DragTo(e.GetPosition(this).Y); };
            part.MouseLeftButtonUp += (_, _) => part.ReleaseMouseCapture();
            part.LostMouseCapture += (_, e) => { if (e.OriginalSource == part) LetGo(); };
            part.KeyDown += (_, e) =>
            {
                if (e.OriginalSource != part || dragged is not null || e.Key is not (Key.Up or Key.Down)) return;
                e.Handled = true; // or the page would scroll
                int to = order.IndexOf(part) + (e.Key == Key.Up ? -1 : 1);
                if (to < 0 || to >= order.Count) return;
                Move(part, to);
                Save();
            };
        }
        SizeChanged += (_, _) =>
        {
            foreach (var part in order) part.Width = ActualWidth;
            SetLeft(panel, (ActualWidth - panel.Width) / 2);
        };
    }

    internal void Grab(Part part, double y)
    {
        (dragged, grabbed) = (part, y - GetTop(part));
        foreach (var p in order) SetZIndex(p, p == part ? 1 : 0);
        Motion.Spring(part, Part.LiftProperty, true);
    }

    internal void DragTo(double y)
    {
        if (dragged is null) return;
        double top = Math.Clamp(y - grabbed, 0, order.Sum(p => p.ActualHeight) - dragged.ActualHeight);
        Motion.Slide(dragged, TopProperty, top, animate: false);
        int to = Slot([.. order.Where(p => p != dragged).Select(p => p.ActualHeight)], top);
        if (to != order.IndexOf(dragged)) Move(dragged, to);
    }

    internal void LetGo()
    {
        if (dragged is null) return;
        Motion.Spring(dragged, Part.LiftProperty, false);
        dragged = null;
        Place(animate: true);
        Save();
    }

    /// <summary>The place among the others whose top is nearest.</summary>
    internal static int Slot(IReadOnlyList<double> others, double top)
    {
        int slot = 0;
        double start = 0, nearest = Math.Abs(top);
        for (int i = 0; i < others.Count; i++)
        {
            start += others[i];
            if (Math.Abs(top - start) < nearest) (slot, nearest) = (i + 1, Math.Abs(top - start));
        }
        return slot;
    }

    void Move(Part part, int to)
    {
        order.Remove(part);
        order.Insert(to, part);
        Place(animate: true);
    }

    /// <summary>Puts every part in its place, except the one in the hand.</summary>
    void Place(bool animate)
    {
        double top = 0;
        for (int i = 0; i < order.Count; i++)
        {
            var part = order[i];
            if (part != dragged) Motion.Slide(part, TopProperty, top, animate);
            AutomationProperties.SetName(part, $"{part.Title}, {i + 1} of {order.Count}. Up and down move it");
            top += part.ActualHeight;
        }
        panel.Height = Height = top + Bottom;
    }

    void Save()
    {
        var now = order.Select(p => p.Section).ToList();
        if (now.SequenceEqual(Settings.Current.Order)) return;
        Settings.Current.Order = now;
        Settings.Current.Save();
    }

    /// <summary>A handle, the part of the panel, and its switch. A UserControl, so that screen readers see it.</summary>
    internal sealed class Part : UserControl
    {
        readonly Border back = new() { Background = new SolidColorBrush(Color.FromRgb(0x3E, 0x3E, 0x42)), CornerRadius = new(24), Margin = new(5, 1, 5, 1), Opacity = 0 };
        readonly Grid inside;
        readonly TextBlock grip;
        readonly ScaleTransform scale = new();

        public Section Section { get; }
        public string Title { get; }

        public Part(Section section, string title, FrameworkElement content, double width, CheckBox? shown)
        {
            (Section, Title) = (section, title);
            (Focusable, Cursor, Background) = (true, Cursors.SizeNS, Brushes.Transparent);
            FocusVisualStyle = (Style)Application.Current.FindResource("FocusRing");
            (RenderTransform, RenderTransformOrigin) = (scale, new(0.5, 0.5));
            grip = new() { Style = (Style)Application.Current.FindResource("Icon"), Text = "\uE76F", FontSize = 16, Opacity = 0.45, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            inside = new() { IsHitTestVisible = false, MinHeight = 44, Width = width, Children = { content } };
            KeyboardNavigation.SetTabNavigation(inside, KeyboardNavigationMode.None);
            var grid = new Grid { ColumnDefinitions = { new(), new() { Width = new(PanelWidth) }, new() }, Children = { grip, back, inside } };
            Grid.SetColumn(back, 1);
            Grid.SetColumn(inside, 1);
            if (shown is not null)
            {
                (shown.HorizontalAlignment, shown.VerticalAlignment, shown.Cursor) = (HorizontalAlignment.Center, VerticalAlignment.Center, Cursors.Arrow);
                Grid.SetColumn(shown, 2);
                grid.Children.Add(shown);
            }
            Content = grid;
            MouseEnter += (_, _) => grip.Opacity = 1;
            MouseLeave += (_, _) => grip.Opacity = 0.45;
        }

        public void ShowAs(bool shown) => Motion.Fade(inside, inside.Opacity, shown ? 1 : 0.22);

        /// <summary>From 0, in its place, to 1, in the hand.</summary>
        public static readonly DependencyProperty LiftProperty = DependencyProperty.Register("Lift", typeof(double), typeof(Part), new PropertyMetadata(0.0, (d, e) =>
        {
            var (part, lift) = ((Part)d, (double)e.NewValue);
            part.back.Opacity = Math.Clamp(lift, 0, 1);
            part.scale.ScaleX = part.scale.ScaleY = 1 + 0.03 * lift;
        }));
    }
}
