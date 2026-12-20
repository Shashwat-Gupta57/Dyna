using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Dyna.Link;

/// <summary>
/// The browser starts this for the extension and talks to it over standard input and output. It passes everything on to the running Dyna,
/// and back. Both use Chrome's form: the length in four bytes, then JSON. When Dyna isn't running, it waits for it.
/// </summary>
static class Program
{
    const int Longest = 1 << 20; // what Chrome accepts
    static readonly Stream toChrome = Console.OpenStandardOutput();
    static volatile NamedPipeClientStream? dyna;

    static async Task Main()
    {
        _ = Task.Run(ListenToDyna);
        using var fromChrome = Console.OpenStandardInput();
        while (await Read(fromChrome) is { } message)
        {
            try { if (dyna is { } pipe) await pipe.WriteAsync(message, 0, message.Length); }
            catch (Exception e) when (e is IOException or ObjectDisposedException) { } // Dyna has quit; all is sent again when it is back
        }
        // Chrome closed its side: nothing plays any more, or it has quit.
    }

    static async Task ListenToDyna()
    {
        var hello = Encoding.UTF8.GetBytes("{\"type\":\"hello\"}");
        for (; ; await Task.Delay(1000))
        {
            using var pipe = new NamedPipeClientStream(".", $"Dyna.Media.{Process.GetCurrentProcess().SessionId}", PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                await pipe.ConnectAsync(2000);
                // So that Dyna knows which browser it is.
                var from = Encoding.UTF8.GetBytes("{\"type\":\"from\",\"exe\":\"" + Browser().Replace("\\", "\\\\") + "\"}");
                await pipe.WriteAsync([.. BitConverter.GetBytes(from.Length), .. from], 0, 4 + from.Length);
                dyna = pipe;
                toChrome.Write(BitConverter.GetBytes(hello.Length), 0, 4);
                toChrome.Write(hello, 0, hello.Length);
                toChrome.Flush();
                while (await Read(pipe) is { } message)
                {
                    toChrome.Write(message, 0, message.Length);
                    toChrome.Flush();
                }
            }
            catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException) { } // not running
            finally { dyna = null; }
        }
    }

    /// <summary>The program that started this one. Some browsers put a command prompt in between.</summary>
    static string Browser()
    {
        int id = Process.GetCurrentProcess().Id;
        for (int i = 0; i < 4; i++)
        {
            var info = new IntPtr[6];
            IntPtr process = OpenProcess(0x1000 /* limited information */, false, id);
            if (process == IntPtr.Zero) return "";
            var path = new StringBuilder(1024);
            int length = path.Capacity;
            bool known = QueryFullProcessImageName(process, 0, path, ref length);
            int failed = NtQueryInformationProcess(process, 0, info, IntPtr.Size * info.Length, out _);
            CloseHandle(process);
            if (i > 0 && known && !path.ToString().EndsWith("\\cmd.exe", StringComparison.OrdinalIgnoreCase)) return path.ToString();
            if (failed != 0) return "";
            id = info[5].ToInt32(); // who started it
        }
        return "";
    }

    [DllImport("kernel32")] static extern IntPtr OpenProcess(int access, bool inherit, int id);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int length);
    [DllImport("ntdll")] static extern int NtQueryInformationProcess(IntPtr process, int what, IntPtr[] info, int size, out int used);

    /// <summary>One message with its length in front, or null at the end.</summary>
    static async Task<byte[]?> Read(Stream from)
    {
        var length = new byte[4];
        if (!await Fill(from, length, 0)) return null;
        int size = BitConverter.ToInt32(length, 0);
        if (size is < 0 or > Longest) return null;
        var message = new byte[4 + size];
        length.CopyTo(message, 0);
        return await Fill(from, message, 4) ? message : null;
    }

    static async Task<bool> Fill(Stream from, byte[] buffer, int at)
    {
        for (int n; at < buffer.Length; at += n)
            if ((n = await from.ReadAsync(buffer, at, buffer.Length - at)) == 0) return false;
        return true;
    }
}
