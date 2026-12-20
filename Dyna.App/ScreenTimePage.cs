using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Dyna.App;

// The page about screen time.
public partial class SettingsWindow
{
    const int FirstApps = 8, MostWindows = 12;

    void ScreenTimePage()
    {
        var here = page;
        var day = DateOnly.FromDateTime(DateTime.Now);
        int week = 0; // 1 is the seven days before
        bool all = false;
        int? hour = null; // of the timeline, when looking closer
        var open = new HashSet<string>();
        var report = new StackPanel();
        here.Children.Add(report);
        var size = new TextBlock { Foreground = Brush("Muted"), Margin = new(0, 0, 12, 0) }; // of the history

        Section("What is counted");
        Row("Count screen time", "Only names, times and places: which windows are open, where, and which one is in front. Never screenshots or what is in them. It stays on this PC, for 30 days.", Switch("Count screen time", s.ScreenTime, v =>
        {
            s.ScreenTime = v;
            Dispatcher.BeginInvoke(Show);
        }));
        Row("Names of windows and tabs", "The title Windows shows for the window, such as the name of the tab. Private browser windows are never named.", Switch("Names of windows and tabs", s.WindowNames, v => s.WindowNames = v));
        bool sure = false;
        var delete = new Button { Content = "Delete", Style = (Style)FindResource("Tinted") };
        AutomationProperties.SetName(delete, "Delete the history of screen time");
        delete.Click += (_, _) =>
        {
            if (!sure) { (sure, delete.Content) = (true, "Delete everything?"); return; }
            try { ScreenTime.Delete(); }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { delete.Content = "Didn't work, try again"; return; }
            (sure, delete.Content) = (false, "Deleted");
            Show();
        };
        Row("Delete history", null, size, delete);

        here.IsVisibleChanged += (_, _) => { if (here.IsVisible) Show(); }; // time goes on while other pages are open
        Show();

        void Show()
        {
            var (bytes, kept) = ScreenTime.Size();
            size.Text = kept == 0 ? "Empty" : $"{(bytes < 1_000_000 ? $"{Math.Max(1, bytes / 1000)} KB" : $"{bytes / 1e6:0.0} MB")} for {(kept == 1 ? "1 day" : $"{kept} days")}";
            var settings = (page, card);
            page = report;
            report.Children.Clear();
            var now = DateOnly.FromDateTime(DateTime.Now);
            var days = Enumerable.Range(0, 7).Select(i => now.AddDays(i - 6 - 7 * week)).Select(d => (Day: d, Use: ScreenTime.Of(d))).ToList();
            if (!s.ScreenTime && week == 0 && days.All(d => d.Use is null or { Apps.Count: 0 }))
            {
                Section("Screen time");
                Row("See where your time goes", "Switch it on below. From then on, Dyna shows how long you used each app, window and tab, and how much battery went with it.");
            }
            else
            {
                Section("Screen time");
                Week(days);
                var use = days.Find(d => d.Day == day).Use;
                if (use is { Front.Count: > 0 })
                {
                    Section("Timeline");
                    Timeline(use);
                }
                if (use is { Battery.Count: > 1 })
                {
                    Section("Battery");
                    card.Children.Add(new BatteryChart(use.Battery) { Margin = new(6, 8, 6, 2) });
                }
                if (use is { Apps.Count: > 0 })
                {
                    bool drained = use.Apps.Values.Any(a => a.Battery >= 0.5);
                    Section(drained ? "Apps, and the battery used while they were in front" : "Apps");
                    Apps(use);
                }
            }
            (page, card) = settings;
        }

        void Week(List<(DateOnly Day, DayUse? Use)> days)
        {
            double total = days.Find(d => d.Day == day).Use?.Total ?? 0, most = Math.Max(3600, days.Max(d => d.Use?.Total ?? 0));
            var head = new DockPanel { Margin = new(14, 10, 8, 0) };
            var later = Arrow("\uE76C", "Later week", week > 0, () => Turn(-1));
            DockPanel.SetDock(later, Dock.Right);
            var earlier = Arrow("\uE76B", "Earlier week", week < 4, () => Turn(1));
            DockPanel.SetDock(earlier, Dock.Right);
            head.Children.Add(later);
            head.Children.Add(earlier);
            var name = day == DateOnly.FromDateTime(DateTime.Now) ? "Today" : day.ToString("dddd, d MMMM", CultureInfo.CurrentCulture);
            head.Children.Add(new StackPanel { Children = { new TextBlock { Text = total > 0 ? ScreenTime.Text(total) : "Nothing counted", FontSize = 26, FontWeight = FontWeights.SemiBold }, new TextBlock { Text = name, Foreground = Brush("Muted") } } });
            card.Children.Add(head);

            var bars = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new(10, 10, 10, 8) };
            foreach (var (date, use) in days)
            {
                double time = use?.Total ?? 0;
                bool chosen = date == day;
                var bar = new Border { Width = 26, Height = time > 0 ? Math.Max(4, 84 * time / most) : 2, CornerRadius = new(4, 4, 0, 0), VerticalAlignment = VerticalAlignment.Bottom, Background = Brush(chosen ? "Accent" : "Line") };
                var label = new TextBlock { Text = date.ToString("ddd", CultureInfo.CurrentCulture), FontSize = 11.5, Foreground = Brush(chosen ? "Text" : "Muted"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 5, 0, 0) };
                var above = new TextBlock { Text = time >= 60 ? $"{(int)time / 3600}:{(int)time / 60 % 60:00}" : "", FontSize = 11, Foreground = Brush("Muted"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 0, 0, 3) };
                var column = new Button { Style = (Style)FindResource("Clickable"), Content = new StackPanel { Children = { new Grid { Height = 102, Children = { new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Children = { above, bar } } } }, label } }, IsEnabled = date <= DateOnly.FromDateTime(DateTime.Now) };
                AutomationProperties.SetName(column, $"{date.ToString("dddd, d MMMM", CultureInfo.CurrentCulture)}: {(time > 0 ? ScreenTime.Text(time) : "nothing counted")}{(chosen ? ", shown" : "")}");
                column.Click += (_, _) => { (day, all, hour) = (date, false, null); open.Clear(); Show(); };
                bars.Children.Add(column);
            }
            card.Children.Add(bars);
        }

        void Turn(int step)
        {
            (week, day, hour) = (week + step, day.AddDays(-7 * step), null);
            open.Clear();
        }

        Button Arrow(string glyph, string name, bool enabled, Action step)
        {
            var button = new Button { Style = (Style)FindResource("Tool"), Width = 34, Height = 34, VerticalAlignment = VerticalAlignment.Top, IsEnabled = enabled, Content = Glyph.Make(glyph, 12) };
            AutomationProperties.SetName(button, name);
            button.Click += (_, _) => { step(); Show(); };
            return button;
        }

        void Travel(int? second)
        {
            TimeMachineWanted?.Invoke(day, second);
            Close();
        }

        // The whole day, or one hour of it with a list.
        void Timeline(DayUse use)
        {
            int first = use.Front[0].From / 3600, last = (use.Front[^1].To - 1) / 3600;
            var (from, to) = hour is { } h ? (h * 3600, (h + 1) * 3600) : (Math.Min(first, 21) * 3600, Math.Max(last + 1, Math.Min(first, 21) + 3) * 3600);
            var head = new DockPanel { Margin = new(14, 8, 8, 0), Height = 34 };
            if (hour is { } shown)
            {
                var later = Arrow("\uE76C", "Next hour", shown < last, () => hour = shown + 1);
                var earlier = Arrow("\uE76B", "Hour before", shown > first, () => hour = shown - 1);
                var whole = new Button { Content = "Whole day", Style = (Style)FindResource("Plain"), VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetName(whole, "Whole day");
                whole.Click += (_, _) => { hour = null; Show(); };
                foreach (var button in new[] { later, earlier, whole })
                {
                    DockPanel.SetDock(button, Dock.Right);
                    head.Children.Add(button);
                }
                head.Children.Add(new TextBlock { Text = $"{BatteryChart.Time(shown * 60)} – {BatteryChart.Time(shown * 60 + 60)}", FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            }
            else
            {
                var closer = new Button { Content = "Last hour", Style = (Style)FindResource("Plain"), VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetName(closer, "Look closer at the last hour");
                closer.Click += (_, _) => { hour = last; Show(); };
                var machine = new Button { Content = "Time machine", Style = (Style)FindResource("Tinted"), VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetName(machine, "Open the time machine");
                machine.Click += (_, _) => Travel(null);
                foreach (var button in new[] { machine, closer })
                {
                    DockPanel.SetDock(button, Dock.Right);
                    head.Children.Add(button);
                }
                head.Children.Add(new TextBlock { Text = "Click a time to see the desktop then.", Foreground = Brush("Muted"), VerticalAlignment = VerticalAlignment.Center });
            }
            card.Children.Add(head);
            var chart = new TimelineChart(use, from, to, IconOf) { Margin = new(8, 4, 2, 6) };
            if (hour is null)
            {
                chart.Cursor = System.Windows.Input.Cursors.Hand;
                chart.Clicked += second => Travel(second);
            }
            card.Children.Add(chart);
            if (hour is null) return;

            var sessions = Sessions.Of(use.Front, from, to);
            foreach (var session in sessions)
            {
                var time = new TextBlock { Text = $"{BatteryChart.Time(session.From / 60)} – {BatteryChart.Time(session.To / 60)}", Foreground = Brush("Muted"), Width = 140, VerticalAlignment = VerticalAlignment.Center };
                var length = new TextBlock { Text = ScreenTime.Text(session.To - session.From), Margin = new(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(length, Dock.Right);
                var what = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = session.App, TextTrimming = TextTrimming.CharacterEllipsis } } };
                if (session.Title.Length > 0) what.Children.Add(new TextBlock { Text = session.Title, ToolTip = session.Title, FontSize = 11.5, Foreground = Brush("Muted"), TextTrimming = TextTrimming.CharacterEllipsis });
                card.Children.Add(new Border { Height = 1, Background = Brush("Separator"), Margin = new(14, 0, 0, 0) });
                card.Children.Add(new DockPanel { Margin = new(14, 7, 14, 7), Children = { length, time, what } });
            }
            card.Children.Add(new TextBlock { Text = sessions.Count > 0 ? "Less than a minute in an app is left out here." : "Nothing here was in front for a minute.", FontSize = 11.5, Foreground = Brush("Muted"), Margin = new(14, 6, 14, 10) });
        }

        void Apps(DayUse use)
        {
            var apps = use.Apps.Where(a => a.Value.Seconds >= 1).OrderByDescending(a => a.Value.Seconds).ToList();
            foreach (var (name, app) in all ? apps : apps.Take(FirstApps))
            {
                var row = new DockPanel { Margin = new(2, 3, 2, 3) };
                var icon = new Image { Source = IconOf(app.Program), Width = 24, Height = 24, Margin = new(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
                var time = new StackPanel { MinWidth = 86, VerticalAlignment = VerticalAlignment.Center, Margin = new(14, 0, 0, 0), Children = { new TextBlock { Text = ScreenTime.Text(app.Seconds), TextAlignment = TextAlignment.Right } } };
                if (app.Battery >= 0.5) time.Children.Add(new TextBlock { Text = $"{app.Battery:0}% battery", FontSize = 11.5, Foreground = Brush("Muted"), TextAlignment = TextAlignment.Right });
                DockPanel.SetDock(time, Dock.Right);
                double part = app.Seconds / apps[0].Value.Seconds;
                var length = new Grid { Height = 4, Margin = new(0, 5, 0, 0), ColumnDefinitions = { new() { Width = new(part, GridUnitType.Star) }, new() { Width = new(1 - part, GridUnitType.Star) } }, Children = { new Border { Background = Brush("Accent"), CornerRadius = new(2), MinWidth = 4 } } };
                row.Children.Add(icon);
                row.Children.Add(time);
                row.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis }, length } });
                if (card.Children.Count > 0) card.Children.Add(new Border { Height = 1, Background = Brush("Separator"), Margin = new(50, 0, 0, 0) });
                bool more = app.Windows.Count > 0;
                var button = new Button { Style = (Style)FindResource("Clickable"), Content = row, Padding = new(12, 4, 12, 4), IsHitTestVisible = more, Focusable = more };
                AutomationProperties.SetName(button, $"{name}: {ScreenTime.Text(app.Seconds)}{(app.Battery >= 0.5 ? $", {app.Battery:0}% battery" : "")}{(more ? ". Show its windows" : "")}");
                button.Click += (_, _) => { if (!open.Remove(name)) open.Add(name); Show(); };
                card.Children.Add(button);
                if (open.Contains(name)) card.Children.Add(WindowsOf(app));
            }
            if (all || apps.Count <= FirstApps) return;
            var rest = new Button { Content = $"Show all {apps.Count}", Style = (Style)FindResource("Plain"), Margin = new(0, 2, 0, 6) };
            AutomationProperties.SetName(rest, $"Show all {apps.Count} apps");
            rest.Click += (_, _) => { all = true; Show(); };
            card.Children.Add(rest);
        }

        StackPanel WindowsOf(AppUse app)
        {
            var list = new StackPanel { Margin = new(50, 0, 16, 10) };
            foreach (var (name, seconds) in app.Windows.OrderByDescending(w => w.Value).Take(MostWindows))
            {
                var time = new TextBlock { Text = ScreenTime.Text(seconds), FontSize = 12, Foreground = Brush("Muted"), Margin = new(14, 0, 0, 0) };
                DockPanel.SetDock(time, Dock.Right);
                list.Children.Add(new DockPanel { Margin = new(0, 3, 0, 3), Children = { time, new TextBlock { Text = name, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = name } } });
            }
            return list;
        }
    }

    static readonly Dictionary<string, BitmapSource?> icons = [];

    internal static BitmapSource? IconOf(string program)
    {
        if (icons.TryGetValue(program, out var known)) return known;
        BitmapSource? image = null;
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(program);
            if (icon is not null) image = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image?.Freeze();
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { } // removed since
        return icons[program] = image;
    }
}
