using System.Buffers.Binary;
namespace Berwick.Core;

/// <summary>An uninterpreted stored word or the final unpaired byte; no font or control meaning is inferred.</summary>
public readonly record struct HelpEntryToken(ushort? Word, byte? Tail);

/// <summary>Reads help entries without changing any bytes. Doesn't mean the text can be edited.</summary>
public static class HelpEntryWords
{
    public static IReadOnlyList<HelpEntryToken> Read(ReadOnlySpan<byte> bytes)
    {
        var result = new List<HelpEntryToken>();
        int i = 0;
        for (; i + 1 < bytes.Length; i += 2)
            result.Add(new(BinaryPrimitives.ReadUInt16LittleEndian(bytes[i..]), null));
        if (i < bytes.Length) result.Add(new(null, bytes[i]));
        return result.AsReadOnly();
    }
    public static byte[] Write(IReadOnlyList<HelpEntryToken> tokens)
    {
        var output = new List<byte>();
        for (int i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (token.Word is ushort word && token.Tail is null)
            { output.Add((byte)word); output.Add((byte)(word >> 8)); }
            else if (token.Word is null && token.Tail is byte tail && i == tokens.Count - 1)
                output.Add(tail);
            else throw new ArgumentException("A trailing byte must occur once at the end, and tokens must have exactly one value.", nameof(tokens));
        }
        return output.ToArray();
    }
    public static string Status(ReadOnlySpan<byte> bytes) => bytes.IsEmpty ? "Empty description" : "Encoded description; glyphs and controls unresolved";
    public static string Display(ReadOnlySpan<byte> bytes) => string.Join(" ", Read(bytes).Select(t => t.Word is ushort w ? $"[{w:X4}]" : $"[byte {t.Tail:X2}]"));
    public static bool IsItemHelp(TextEntry entry) => entry.Archive.Path == "msg/helpmsg.ar" && entry.Name.StartsWith("item", StringComparison.Ordinal);
    public static string ItemKey(int id) => $"msg/helpmsg.ar:item{id:D3}";
}
