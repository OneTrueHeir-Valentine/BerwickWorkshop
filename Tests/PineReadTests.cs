using Berwick.Core;
using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

internal static class PineReadTests
{
    public static void Run(Action<string, Action> test)
    {
        test("PINE range reads return every requested byte", () =>
        {
            foreach (int length in new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 15, 4095, 4096, 4097, 8193 })
                foreach (uint address in new uint[] { 0x1000, 0x1001, 0x1003 })
                    CheckRange(address, length);
            CheckRange(uint.MaxValue - 6, 7);
        });
        test("PINE empty and overflowing ranges send no request", () =>
            WithServer(stream =>
            {
                if (stream.ReadByte() != -1) throw new Exception("Unexpected request.");
            }, live =>
            {
                if (live.ReadRange(0, 0).Length != 0) throw new Exception("Expected empty result.");
                Expect<ArgumentOutOfRangeException>(() => live.ReadRange(0, -1));
                Expect<ArgumentOutOfRangeException>(() => live.ReadRange(uint.MaxValue, 2));
            }));
        test("PINE rejects malformed or interrupted replies", () =>
        {
            foreach (int size in new[] { -1, 4, 450001 })
                WithServer(stream => { ReadRequest(stream); WriteSize(stream, size); },
                    live => Expect<IOException>(() => live.ReadRange(0x1000, 7)));
            WithServer(stream => { ReadRequest(stream); WriteSize(stream, 6); stream.Write(new byte[] { 0, 1 }); },
                live => Expect<IOException>(() => live.ReadRange(0x1000, 7)));
            WithServer(stream => { ReadRequest(stream); WriteSize(stream, 12); stream.WriteByte(0); },
                live => Expect<IOException>(() => live.ReadRange(0x1000, 7)));
            WithServer(stream => { ReadRequest(stream); WriteSize(stream, 5); stream.WriteByte(0xFF); },
                live => Expect<IOException>(() => live.ReadRange(0x1000, 7)));
        });
    }

    private static byte MemoryByte(uint address) => (byte)(1 + address % 251);

    private static void CheckRange(uint address, int length) => WithServer(stream =>
    {
        int done = 0;
        while (done < length)
        {
            var request = ReadRequest(stream);
            if (request.Length == 0 || request.Length % 5 != 0) throw new Exception("Invalid read batch.");
            int expected = Math.Min(4096, length - done);
            var reply = new byte[expected + 1];
            int count = 0;
            for (int i = 0; i < request.Length; i += 5)
            {
                int op = request[i];
                if (op > 3) throw new Exception("Unexpected PINE operation.");
                int width = 1 << op;
                uint at = BinaryPrimitives.ReadUInt32LittleEndian(request.AsSpan(i + 1));
                if ((ulong)at != (ulong)address + (uint)(done + count) || at % width != 0 || count + width > expected)
                    throw new Exception("Read outside the requested range or out of order.");
                for (int j = 0; j < width; j++) reply[1 + count++] = MemoryByte(at + (uint)j);
            }
            if (count != expected) throw new Exception("Incomplete read batch.");
            WriteSize(stream, reply.Length + 4);
            stream.Write(reply);
            done += count;
        }
        if (stream.ReadByte() != -1) throw new Exception("Unexpected extra request.");
    }, live =>
    {
        var bytes = live.ReadRange(address, length);
        if (bytes.Length != length) throw new Exception("Wrong range length.");
        for (int i = 0; i < bytes.Length; i++)
            if (bytes[i] != MemoryByte(address + (uint)i)) throw new Exception($"Wrong byte at {i}.");
        if (live.ChangedWords != 0) throw new Exception("A read recorded a write.");
    });

    private static void WithServer(Action<NetworkStream> serve, Action<LiveGame> check)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = Task.Run(() =>
        {
            using var peer = listener.AcceptTcpClient();
            peer.ReceiveTimeout = peer.SendTimeout = 3000;
            using var stream = peer.GetStream();
            serve(stream);
        });
        try
        {
            using var live = LiveGame.Connect(port);
            check(live);
        }
        finally
        {
            listener.Stop();
            server.GetAwaiter().GetResult();
        }
    }

    private static byte[] ReadRequest(NetworkStream stream)
    {
        var head = new byte[4];
        stream.ReadExactly(head);
        int size = BinaryPrimitives.ReadInt32LittleEndian(head);
        if (size < 5 || size > 3000) throw new Exception("Invalid request length.");
        var payload = new byte[size - 4];
        stream.ReadExactly(payload);
        return payload;
    }

    private static void WriteSize(NetworkStream stream, int size)
    {
        Span<byte> head = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(head, size);
        stream.Write(head);
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}.");
    }
}
