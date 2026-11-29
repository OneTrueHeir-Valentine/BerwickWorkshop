using System.Buffers.Binary;
using System.Text;
using Berwick.Core;

internal static class NativeElfMetadataSurvey
{
    public static int Run(string path, string folder)
    {
        var disc = Inspector.Inspect(path);
        if (!disc.IsVerifiedOriginal || disc.ExecutableFile is not { } exe || disc.Profile!.ExecutableSha256 != disc.ExecutableSha256)
            throw new EditException("Select a hash-verified original disc.");
        using var stream = File.OpenRead(path);
        byte[] Read(long at,int count)
        {
            if(at<0 || count<0 || at>exe.Length-count) throw new EditException("ELF range outside executable.");
            var b=new byte[count]; stream.Position=exe.Offset+at; stream.ReadExactly(b); return b;
        }
        var report = Inspect(Read, exe.Length);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder,"elf-metadata.txt"),$"ISO SHA256: {disc.Sha256}\nELF SHA256: {disc.ExecutableSha256}\n{report}");
        Console.WriteLine("Original ELF metadata collected; no disc modifications or region authorization.");
        return 0;
    }

    internal static string Inspect(Func<long,int,byte[]> read,long length)
    {
        static uint U32(byte[] b,int offset)=>BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(offset,4));
        static ushort U16(byte[] b,int offset)=>BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(offset,2));
        static bool Overlap(long a,long n,long b,long m)=>n>0 && m>0 && a<b+m && b<a+n;
        byte[] h=read(0,52);
        if(!h.AsSpan(0,6).SequenceEqual(new byte[]{0x7F,0x45,0x4C,0x46,1,1}) || U16(h,18)!=8 || U16(h,40)!=52)
            throw new EditException("Expected a little-endian ELF32 MIPS header.");
        long ph=U32(h,28),sh=U32(h,32);
        int ps=U16(h,42),pc=U16(h,44),ss=U16(h,46),sc=U16(h,48),si=U16(h,50);
        if(pc==0 || pc>128 || ps!=32 || ph<52 || ph>length-(long)ps*pc || sc>4096 || (sc>0 && (ss!=40 || sh<52 || sh>length-(long)ss*sc)) || (sc>0 && si>=sc))
            throw new EditException("Unsupported or incomplete ELF metadata tables.");
        long page=GameRules.ReservedFile,va=GameRules.ReservedAddress,span=GameRules.ReservedLength;
        var sb=new StringBuilder();
        sb.AppendLine($"File size: {length}; program table 0x{ph:X}, {pc} entries; section table 0x{sh:X}, {sc} entries");
        sb.AppendLine($"Page intersects metadata tables: {Overlap(page,span,ph,(long)ps*pc)||Overlap(page,span,sh,(long)ss*sc)}");
        for(int i=0;i<pc;i++)
        {
            var p=read(ph+i*ps,ps); uint type=U32(p,0),off=U32(p,4),addr=U32(p,8),files=U32(p,16),mem=U32(p,20);
            sb.AppendLine($"PH {i}: type {type}, file 0x{off:X}+0x{files:X}, virtual 0x{addr:X}+0x{mem:X}, flags 0x{U32(p,24):X}, align 0x{U32(p,28):X}; file overlap {Overlap(page,span,off,files)}, virtual overlap {Overlap(va,span,addr,mem)}");
        }
        if(sc==0) sb.AppendLine("No section table: debug classification unresolved.");
        else
        {
            var strings=read(sh+si*ss,ss); uint size=U32(strings,20),off=U32(strings,16);
            if(si==0 || U32(strings,4)!=3 || size>1024*1024 || off>length-size) throw new EditException("Unsupported section name table.");
            byte[] names=read(off,(int)size);
            for(int i=0;i<sc;i++)
            {
                var s=read(sh+i*ss,ss);uint name=U32(s,0),type=U32(s,4),flags=U32(s,8),addr=U32(s,12),start=U32(s,16),bytes=U32(s,20);
                if(name>=names.Length) throw new EditException("Invalid section name offset.");
                int end=Array.IndexOf(names,(byte)0,(int)name);if(end<0) throw new EditException("Unterminated section name.");
                string label=Encoding.ASCII.GetString(names,(int)name,end-(int)name);
                sb.AppendLine($"SH {i} {label}: type {type}, flags 0x{flags:X}, file 0x{start:X}+0x{bytes:X}, virtual 0x{addr:X}; file overlap {type!=8&&Overlap(page,span,start,bytes)}, allocated virtual overlap {(flags&2)!=0&&Overlap(va,span,addr,bytes)}");
            }
        }
        sb.AppendLine("Read-only metadata evidence. Nonloaded debug records are not automatically authorized for overwrite; runtime heap bounds and source ownership still require verification.");
        return sb.ToString();
    }
}
