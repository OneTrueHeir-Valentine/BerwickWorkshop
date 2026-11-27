using Berwick.Core;

internal static class NativeExtensionSurvey
{
    public static int Run(string path, string folder)
    {
        var disc=Inspector.Inspect(path);
        if (!disc.IsVerifiedOriginal || disc.ExecutableFile is not { } exe || disc.Profile!.ExecutableSha256 != disc.ExecutableSha256)
            throw new EditException("Select a hash-verified unmodified original disc.");
        using var stream = File.OpenRead(path);
        byte[] Read(long at,int count)
        {
            if(at<0 || at>exe.Length-count) throw new EditException("Executable region is incomplete.");
            var bytes=new byte[count]; stream.Position=exe.Offset+at; stream.ReadExactly(bytes); return bytes;
        }
        Directory.CreateDirectory(folder);
        var page=Read(GameRules.ReservedFile,GameRules.ReservedLength);
        File.WriteAllBytes(Path.Combine(folder,"reserved-page.dat"),page);
        File.WriteAllText(Path.Combine(folder,"layout.txt"),$"Disc SHA256: {disc.Sha256}\nELF SHA256: {disc.ExecutableSha256}\nPage SHA256: {NativeExtensionLayout.Hash(page)}\nSegment header: {Convert.ToHexString(Read(0x74,32))}\nHeap instruction: {Convert.ToHexString(Read(GameRules.FileOf(0x00126114),4))}\nExisting reserved offsets: {string.Join(",",NativeExtensionLayout.ExistingWordOffsets())}\nRead-only survey; no free-region authorization.\n");
        Console.WriteLine("Original executable layout collected; no disc modifications."); return 0;
    }
}
