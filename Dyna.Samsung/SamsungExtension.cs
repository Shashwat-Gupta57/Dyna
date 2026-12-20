using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Dyna.Extensions;
using Microsoft.Win32;

namespace Dyna.Samsung;

/// <summary>
/// The performance modes of Samsung Galaxy Books. Samsung's own service switches them, asked the way Samsung Settings does it.
/// Some versions of the service answer only programs signed by Samsung; then there is nothing to be done. The way of asking is that
/// of OneTaskBar. Not yet tried on a Samsung.
/// </summary>
public sealed class SamsungExtension : IExtension, ISystemModes
{
    const string Module = "ModulePerformance", Engine = "SamsungSystemSupportEngine";
    static readonly (int Number, SystemMode Mode)[] Known =
    [
        (0, new("silent", "Silent", ModeLook.Calm)), (1, new("quiet", "Quiet", ModeLook.Calm)), (2, new("optimized", "Optimized", ModeLook.Steady)), (3, new("performance", "Performance", ModeLook.Power)),
    ];
    readonly string pipeName;
    readonly Func<string, object?> read;

    public SamsungExtension() : this("{9187E7E8-51A8-473D-A0D5-ED2B2E7D0770}_" + Engine, Read) { }

    internal SamsungExtension(string pipeName, Func<string, object?> read) => (this.pipeName, this.read) = (pipeName, read);

    public string Name => "Samsung";

    public string? WhyNot() => !Pc.Maker.StartsWith("SAMSUNG", StringComparison.OrdinalIgnoreCase) ? Reason.OtherBrand : Check();

    internal string? Check()
    {
        if (read("Support") is not 1 || All.Count == 0) return "Samsung Settings offers no modes here";
        var (answered, value) = Ask(1 /* get */, "Support", "");
        return !answered ? "Samsung's service didn't answer" : value is "1" or "true" or "True" ? null : "Samsung's service takes the mode only from Samsung's own apps";
    }

    public ISystemModes Modes => this;

    public IReadOnlyList<SystemMode> All
    {
        get
        {
            try { return JsonSerializer.Deserialize<string[]>(read("ModeList") as string ?? "[]") is { } there ? [.. Known.Where(k => there.Contains(k.Number.ToString())).Select(k => k.Mode)] : []; }
            catch (JsonException) { return []; }
        }
    }

    /// <summary>6 is performance with the fan at its highest.</summary>
    public string? Current() => read("Value") is int value ? Known.FirstOrDefault(k => k.Number == (value == 6 ? 3 : value)).Mode?.Id : null;

    public void Set(string id)
    {
        if (!All.Any(m => m.Id == id) || Current() == id) return;
        Ask(2 /* set */, "Value", Known.First(k => k.Mode.Id == id).Number.ToString());
        var waiting = Stopwatch.StartNew();
        while (Current() != id && waiting.ElapsedMilliseconds < 2000) Thread.Sleep(50);
    }

    /// <summary>One message each way, as JSON in UTF-16.</summary>
    (bool Answered, string? Value) Ask(int action, string key, string input)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            pipe.Connect(700);
            pipe.ReadMode = PipeTransmissionMode.Message;
            using var patience = new CancellationTokenSource(2500);
            pipe.WriteAsync(Encoding.Unicode.GetBytes(JsonSerializer.Serialize(new { ModuleName = Module, Action = action, Key = key, Input = input, Output = "" })), patience.Token).AsTask().GetAwaiter().GetResult();
            using var whole = new MemoryStream();
            var part = new byte[2048];
            do
            {
                int length = pipe.ReadAsync(part, patience.Token).AsTask().GetAwaiter().GetResult();
                if (length == 0) return (false, null);
                whole.Write(part, 0, length);
            }
            while (!pipe.IsMessageComplete && whole.Length < 16384);
            var text = Encoding.Unicode.GetString(whole.ToArray()).TrimEnd('\0');
            using var json = JsonDocument.Parse(text);
            return (true, json.RootElement.TryGetProperty("Output", out var output) ? output.ToString() : null);
        }
        catch (JsonException) { return (true, null); } // "No Verify Client" and the like: it answers, but not us
        catch (Exception e) when (e is IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException) { return (false, null); }
    }

    static object? Read(string name)
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Samsung\SamsungSettings\" + Module);
        return key?.GetValue(name);
    }
}
