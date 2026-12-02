using Berwick.Core;

internal static class ItemRecordRegressionTests
{
    public static void RunDecoding(Action<string, Action> Test)
    {
        Test("Bit fields cross bytes correctly", () => {
            RecordRegressionAssert.Equal(53,ItemDecoder.Bits(new byte[]{0xA0,0x06},0,5,6));
            RecordRegressionAssert.Equal(0x1234,ItemDecoder.Bits(new byte[]{0x34,0x12},0,0,16));
        });
        Test("Bit reads reject truncated input",()=>RecordRegressionAssert.Throws<InvalidDataException>(()=>ItemDecoder.Bits(new byte[]{0},0,7,7)));
        Test("Item record decodes packed combat fields", () => {
            var b=new byte[56]; b[0]=0xA0;b[1]=0x81;b[2]=0x23;b[3]=0x09;b[4]=1;b[5]=7;b[8]=0x34;b[9]=0x12;
            var i=ItemDecoder.Decode(34,"Bronze Sword",b);
            RecordRegressionAssert.Equal(13,i.Might);RecordRegressionAssert.Equal(71,i.Accuracy);RecordRegressionAssert.Equal(4,i.Weight);RecordRegressionAssert.Equal(4660,i.Price);RecordRegressionAssert.Equal(1,i.MinRange);RecordRegressionAssert.Equal(1,i.MaxRange);RecordRegressionAssert.Equal(7,i.Critical);
        });
        Test("Item records require complete data",()=>RecordRegressionAssert.Throws<InvalidDataException>(()=>ItemDecoder.Decode(1,"Dagger",new byte[12])));
        Test("Catalogue preserves names shared by distinct IDs",()=>{
            var names=Catalogue.Load(); RecordRegressionAssert.Equal("Pickaxe",names[0xB0]);RecordRegressionAssert.Equal("Pickaxe",names[0x1FA]);RecordRegressionAssert.Equal(646,names.Count);
        });
        Test("Unknown image cannot select a profile",()=>RecordRegressionAssert.Equal<GameProfile?>(null,Profiles.Match(new string('0',64))));
        Test("Japanese and English use separate item tables",()=>{
            RecordRegressionAssert.Equal(0x0CC0C04L,Profiles.Match("77a280686e34d26053ce03873eb6cd0f7fd9730c0b4d4e104f6eb63ac5bd7320")!.ItemTable);
            RecordRegressionAssert.Equal(0x0CB7404L,Profiles.Match("d7355857377114af3c7734f43250eea2a01cef755531aff04df0a4ccff215111")!.ItemTable);
        });
        Test("Comparison joins by ID instead of label or position",()=>{
            var a=new ItemRecord(176,"Pickaxe",5,70,4,200,1,1,0,20,1,2,0,0,"");
            var b=a with{Id=506,Price=90};
            var changes=ItemComparison.Compare(new[]{a,b},new[]{b with{Price=95},a});
            RecordRegressionAssert.Equal(1,changes.Count);RecordRegressionAssert.Equal(506,changes[0].Id);RecordRegressionAssert.Equal("Price",changes[0].Field);RecordRegressionAssert.Equal("90",changes[0].First);RecordRegressionAssert.Equal("95",changes[0].Second);
        });
    }

    public static void RunEncoding(Action<string, Action> Test)
    {
        Test("Item encoder writes are exact inverses of the decoder",()=>{
            var rng=new Random(7);
            foreach(var f in ItemEncoder.Fields)
                foreach(int v in new[]{f.Min,f.Max,(f.Min+f.Max)/2})
                {
                    var before=new byte[56];rng.NextBytes(before);var after=(byte[])before.Clone();
                    ItemEncoder.Write(after,f,v);
                    RecordRegressionAssert.Equal(v,ItemEncoder.Read(after,f));
                    for(int bit=0;bit<56*8;bit++)
                    {
                        bool changed=((before[bit/8]^after[bit/8])>>(bit%8)&1)!=0;
                        bool inside=bit>=f.Offset*8+f.Bit && bit<f.Offset*8+f.Bit+f.Width;
                        if(changed && !inside) throw new Exception($"{f.Key}={v} changed bit {bit} outside its field");
                    }
                }
        });
        Test("Item encoder fields agree with decoded record properties",()=>{
            var b=new byte[56];new Random(3).NextBytes(b);var r=ItemDecoder.Decode(1,"Dagger",b);
            var expected=new Dictionary<string,int>{["type"]=r.Type,["might"]=r.Might,["accuracy"]=r.Accuracy,["weight"]=r.Weight,["minRange"]=r.MinRange,["maxRange"]=r.MaxRange,["critical"]=r.Critical,["level"]=r.Level,["price"]=r.Price,["durability"]=r.Durability,["uses"]=r.Uses};
            foreach(var f in ItemEncoder.Fields.Where(f=>f.Group.Length==0)) RecordRegressionAssert.Equal($"{f.Key}={expected[f.Key]}",$"{f.Key}={ItemEncoder.Read(b,f)}");
            var rec=new byte[56];
            foreach(var f in ItemEncoder.Fields.Where(f=>f.Group.Length>0))
                foreach(int v in new[]{f.Min,f.Max,0,f.Min/2})
                {
                    Array.Clear(rec);ItemEncoder.Write(rec,f,v);RecordRegressionAssert.Equal($"{f.Key}={v}",$"{f.Key}={ItemEncoder.Read(rec,f)}");
                    foreach(var g in ItemEncoder.Fields.Where(g=>g!=f && g.Group.Length>0)) RecordRegressionAssert.Equal($"{g.Key}=0",$"{g.Key}={ItemEncoder.Read(rec,g)}");
                }
            var kind=ItemEncoder.Field("effectKind");RecordRegressionAssert.Equal("None/Sword break/Other (125)/Other (50)",$"{FieldCodec.Format(kind,0)}/{FieldCodec.Format(kind,108)}/{FieldCodec.Format(kind,125)}/{FieldCodec.Format(kind,50)}");
            RecordRegressionAssert.Equal(true,FieldCodec.TryParse(kind,"injury",out int injury,out _));RecordRegressionAssert.Equal(131,injury);RecordRegressionAssert.Equal(-1,kind.ChoiceIndex(125));RecordRegressionAssert.Equal(0,kind.ChoiceIndex(0));RecordRegressionAssert.Equal(108,kind.ChoiceValue(kind.ChoiceIndex(108)));
            RecordRegressionAssert.Equal(37,ItemEncoder.Fields.Count(f=>f.Group=="Effects"));RecordRegressionAssert.Equal(ItemEncoder.Fields.Count,ItemEncoder.Fields.Select(f=>f.Key).Distinct().Count());
        });
        Test("Parry bonus is a named special effect without changing the packed layout",()=>{
            var kind=ItemEncoder.Field("effectKind");var amount=ItemEncoder.Field("effectAmount");
            RecordRegressionAssert.Equal("Parry chance bonus (experimental)",FieldCodec.Format(kind,112));
            RecordRegressionAssert.Equal(true,FieldCodec.TryParse(kind,"Parry chance bonus (experimental)",out int selector,out _));RecordRegressionAssert.Equal(112,selector);
            var bytes=new byte[56];bytes[26]=0x80;ItemEncoder.Write(bytes,kind,selector);ItemEncoder.Write(bytes,amount,10);
            RecordRegressionAssert.Equal((byte)0x8A,bytes[26]);RecordRegressionAssert.Equal((byte)0x70,bytes[27]);
            RecordRegressionAssert.Equal("Parry chance bonus (experimental): 10",ItemDecoder.Decode(12,"MainGauche",bytes).EffectDescription);
            RecordRegressionAssert.Equal(0,ItemEncoder.Read(bytes,ItemEncoder.Field("effect47")));
        });
        Test("Multiple item flags, a special effect and numerical combat fields coexist",()=>{
            var bytes=new byte[56];
            var fields=new Dictionary<string,int>{["effect47"]=1,["effect18"]=1,["effect24"]=1,["effect25"]=1,["effect83"]=1,["effectKind"]=112,["effectAmount"]=10,["chargeMight"]=3,["additionalStrikes"]=2};
            foreach(var (key,value) in fields) ItemEncoder.Write(bytes,ItemEncoder.Field(key),value);
            foreach(var (key,value) in fields) RecordRegressionAssert.Equal(value,ItemEncoder.Read(bytes,ItemEncoder.Field(key)));
            ItemEncoder.Write(bytes,ItemEncoder.Field("effectKind"),131);
            foreach(var (key,value) in fields.Where(f=>f.Key!="effectKind")) RecordRegressionAssert.Equal(value,ItemEncoder.Read(bytes,ItemEncoder.Field(key)));
            RecordRegressionAssert.Equal(131,ItemEncoder.Read(bytes,ItemEncoder.Field("effectKind")));
        });
    }
}
