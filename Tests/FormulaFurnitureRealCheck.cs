using Berwick.Core;

internal static class FormulaFurnitureRealCheck
{
    public static int Run(string image,string folder)
    {
        var disc=Inspector.Inspect(image);
        if(!disc.IsVerifiedOriginal) throw new EditException("Select a hash-verified original disc.");
        Directory.CreateDirectory(folder);
        var session=new EditSession(disc);
        var edits=new (int Id,int Value)[]{(267,2),(50,11),(257,9),(246,20),(10,4)};
        session.Apply(edits.Select(e=>new FieldEdit(EditSession.Rules,e.Id,GameRules.ById(e.Id).Key,e.Value)).ToList());
        var patches=Exporter.PatchesFor(session,disc);
        var reopened=EditSession.FromJson(disc,session.ToJson());
        var after=Exporter.PatchesFor(reopened,disc);
        if(patches.Count!=after.Count || !patches.Zip(after).All(p=>p.First.Offset==p.Second.Offset && p.First.Bytes.AsSpan().SequenceEqual(p.Second.Bytes)))
            throw new EditException("Reopen changed the export plan.");
        string temporary=Path.Combine(folder,"temporary-"+Guid.NewGuid().ToString("N")+".iso");
        try
        {
            if(new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!).AvailableFreeSpace<disc.Size+64L*1024*1024) throw new IOException("Not enough disk space for temporary export.");
            var result=Exporter.Export(disc.Path,disc.Sha256,temporary,patches);
            var back=Inspector.Inspect(temporary);
            if(!back.Supported || !back.IsModified || back.Sha256!=result.Sha256 || back.DifferentTableRecords!=0) throw new EditException("Exported image failed readback.");
            var verify=new EditSession(back);
            foreach(var (id,value) in edits)
                if(verify.Value(EditSession.Rules,id,GameRules.ById(id).Key)!=value) throw new EditException($"Rule {id} did not persist.");
            if(Inspector.Inspect(image).Sha256!=disc.Sha256) throw new EditException("Original disc changed.");
            void Fixture(string name,params (int Id,int Value)[] values)
            {
                var trial=new EditSession(disc);
                trial.Apply(values.Select(e=>new FieldEdit(EditSession.Rules,e.Id,GameRules.ById(e.Id).Key,e.Value)).ToList());
                trial.Save(Path.Combine(folder,name+".bwproj"));
            }
            Fixture("Parry-Double-Proficiency",(267,2));
            Fixture("Furniture-Block-Luxury-Bed",(257,9),(246,20));
            Console.WriteLine($"PASS {disc.Edition}: {edits.Length} settings, {patches.Count} patches; original {disc.Sha256}; edited {back.Sha256}; gameplay not tested.");
            return 0;
        }
        finally { if(File.Exists(temporary))File.Delete(temporary); }
    }
}
