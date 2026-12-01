using System.Buffers.Binary;
namespace Berwick.Core;

/// <summary>Raw font metadata. Atlas order, palette and how it displays are still experimental.</summary>
public sealed record HelpFontMetadata(int GlyphWidth, int GlyphHeight, int GlyphCount, int Flags, IReadOnlyList<byte> WidthBytes)
{
    public static HelpFontMetadata Parse(ReadOnlySpan<byte> info, ReadOnlySpan<byte> widths)
    {
        if (info.Length != 8) throw new InvalidDataException("Unsupported help font metadata size.");
        int width=BinaryPrimitives.ReadUInt16LittleEndian(info), height=BinaryPrimitives.ReadUInt16LittleEndian(info[2..]);
        int count=BinaryPrimitives.ReadUInt16LittleEndian(info[4..]), flags=BinaryPrimitives.ReadUInt16LittleEndian(info[6..]);
        if (width == 0 || height == 0 || count == 0 || ((flags & 1) == 0 && widths.Length < count))
            throw new InvalidDataException("The help font metadata or width table is incomplete.");
        return new(width,height,count,flags,Array.AsReadOnly(widths.ToArray()));
    }
}
