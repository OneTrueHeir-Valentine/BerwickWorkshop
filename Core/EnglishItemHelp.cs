using System.Buffers.Binary;
using System.Text;
namespace Berwick.Core;

/// <summary>Conservative mapping for the English translated item-help font. Unknown words are never substituted.</summary>
public static class EnglishItemHelp
{
    public const string ArchivePath = "data3/14/helpmsg.ar";
    private static readonly string Glyphs = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz1234567890.,";
    private static char? Character(ushort word) => word < Glyphs.Length ? Glyphs[word] : word switch
    {
        0x50 => ' ', 0x4a => '+', 0x4b => '/', 0x4d => '%', 0x41 => '?',
        0x42 => ':', 0x44 => '(', 0x45 => ')', 0x8300 => '\n', _ => null
    };
    public static bool TryDecode(ReadOnlySpan<byte> bytes, out string text)
    {
        var result = new StringBuilder();
        if ((bytes.Length & 1) != 0) { text = ""; return false; }
        for (int i = 0; i < bytes.Length; i += 2)
        {
            var c = Character(BinaryPrimitives.ReadUInt16LittleEndian(bytes[i..]));
            if (c is null) { text = ""; return false; }
            result.Append(c.Value);
        }
        text = result.ToString(); return true;
    }
    public static byte[] Encode(string text)
    {
        text = text.Replace("\r\n", "\n", StringComparison.Ordinal);
        var bytes = new byte[text.Length * 2];
        for (int i = 0; i < text.Length; i++)
        {
            int word = Glyphs.IndexOf(text[i]);
            if (word < 0) word = text[i] switch { ' ' => 0x50, '+' => 0x4a, '/' => 0x4b, '%' => 0x4d, '?' => 0x41, ':' => 0x42, '(' => 0x44, ')' => 0x45, '\n' => 0x8300, _ => -1 };
            if (word < 0) throw new EditException($"The English item-help font does not have a verified mapping for '{text[i]}'.");
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i * 2), (ushort)word);
        }
        return bytes;
    }
}
