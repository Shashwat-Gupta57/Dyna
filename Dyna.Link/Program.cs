using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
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
