using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace Dyna.App.Phone;

/// <summary>
/// Sends files the way phones have received them over Bluetooth since before apps: OBEX Object Push. The phone asks its user first.
/// Every packet is a code, its length in two bytes, and headers; the other side answers each one.
/// </summary>
static class ObexPush
{
    const byte Connect = 0x80, Put = 0x02, Disconnect = 0x81, Final = 0x80;
    const byte Continue = 0x90, Ok = 0xA0;
    const byte NameHeader = 0x01, LengthHeader = 0xC3, BodyHeader = 0x48, LastBodyHeader = 0x49;

    /// <param name="sent">Bytes of this file so far.</param>
    public static async Task Send(Stream phone, IEnumerable<(string Name, long Length, Func<Stream> Open)> files, Action<long> sent, CancellationToken stop)
    {
        // Version 1.0, no flags, and the longest packet taken here.
        var answer = await Ask(phone, Connect, [0x10, 0x00, 0xFF, 0xFF], stop);
        if (answer.Code != Ok) throw new IOException("The phone refused the connection.");
        int longest = answer.Body.Length >= 4 ? BinaryPrimitives.ReadUInt16BigEndian(answer.Body.AsSpan(2)) : 255;
        longest = Math.Clamp(longest, 255, 0xFFFF);

        long before = 0;
        foreach (var (name, length, open) in files)
        {
            await using var file = open();
            var body = new byte[longest - 3 /* of the packet */ - 3 /* of the header */];
            var text = Encoding.BigEndianUnicode.GetBytes(name + "\0");
            byte[] size = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(size, (uint)Math.Min(length, uint.MaxValue));
            byte[] first = [NameHeader, .. Length(text.Length + 3), .. text, LengthHeader, .. size];
            // The first packet tells what is coming, and the phone asks its user before it answers.
            answer = await Ask(phone, Put, first, stop);
            long done = 0;
            while (true)
            {
                if (answer.Code != Continue) throw new IOException(answer.Code is 0xC3 or 0xC1 or 0xC0 ? "It was declined on the phone." : $"The phone stopped it (code {answer.Code:X2}).");
                int read = await file.ReadAtLeastAsync(body, body.Length, throwOnEndOfStream: false, stop);
                bool last = done + read >= length || read < body.Length;
                answer = await Ask(phone, last ? (byte)(Put | Final) : Put, [last ? LastBodyHeader : BodyHeader, .. Length(read + 3), .. body.AsSpan(0, read)], stop);
                sent(before + (done += read));
                if (!last) continue;
                if (answer.Code != Ok) throw new IOException($"The phone didn't keep it (code {answer.Code:X2}).");
                break;
            }
            before += done;
        }
        await Ask(phone, Disconnect, [], stop);
    }

    static byte[] Length(int value) => [(byte)(value >> 8), (byte)value];

    static async Task<(byte Code, byte[] Body)> Ask(Stream phone, byte code, byte[] body, CancellationToken stop)
    {
        await phone.WriteAsync((byte[])[code, .. Length(body.Length + 3), .. body], stop);
        await phone.FlushAsync(stop);
        var head = new byte[3];
        await phone.ReadExactlyAsync(head, stop);
        var rest = new byte[Math.Max(0, BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(1)) - 3)];
        await phone.ReadExactlyAsync(rest, stop);
        return (head[0], rest);
    }
}
