using System.Buffers.Binary;
using Berwick.Core;

internal static class NativeElfMetadataTests
{
    public static void Run(Action<string,Action> test)
    {
        test("ELF metadata survey distinguishes an empty segment from a loaded page",()=>
        {
            byte[] image=new byte[0x200]; image[0]=0x7f;image[1]=0x45;image[2]=0x4c;image[3]=0x46;image[4]=1;image[5]=1;
            void W16(int at,ushort n)=>BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(at,2),n);
            void W32(int at,uint n)=>BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(at,4),n);
            W16(18,8);W16(40,52);W32(28,52);W16(42,32);W16(44,1);
            W32(52,1);W32(56,(uint)GameRules.ReservedFile);W32(60,GameRules.ReservedAddress);
            string Read()=>NativeElfMetadataSurvey.Inspect((at,count)=>image.AsSpan((int)at,count).ToArray(),image.Length);
            string empty=Read();Check(empty.Contains("file overlap False, virtual overlap False")&&empty.Contains("No section table"));
            W32(68,4096);W32(72,4096);Check(Read().Contains("file overlap True, virtual overlap True"));
            W16(44,65535);try{Read();}catch(EditException){return;}throw new Exception("Invalid table accepted.");
        });
    }
    private static void Check(bool ok){if(!ok)throw new Exception("Unexpected ELF metadata result.");}
}
