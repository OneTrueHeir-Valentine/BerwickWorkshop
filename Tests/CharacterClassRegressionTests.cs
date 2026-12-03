using Berwick.Core;

internal static class CharacterClassRegressionTests
{
    public static void Run(Action<string, Action> Test)
    {
        Test("Character record decodes signed bonuses, growths and inventory",()=>{
            var r=new byte[0x100];var g=new byte[32];
            r[20]=22;                                   // level 22
            r[22]=8<<4;                                 // HP +8
            r[23]=(byte)((32-2)<<3);                    // Strength -2 in five signed bits
            r[24]=3;                                    // Agility +3
            r[25]=3<<2;                                 // Defense +3
            r[56+6/8]|=1<<(6%8);                        // Shieldfaire bit
            r[0xBC]=0x22;r[0xBE]=(byte)(101<<4&0xFF);r[0xBF]=(byte)(101>>4);
            g[0]=40|(30&1)<<7;g[1]=(byte)(30>>1|(18&3)<<6);g[2]=(byte)(18>>2);
            g[4]=(byte)(30<<2);g[8]=6<<4;g[13]=8<<4;
            g[20]=11;g[26]=6;for(int i=27;i<32;i++)g[i]=0xFF;
            var c=CharacterDecoder.Decode(new(0x53,"Test",0),r,g,new Dictionary<int,string>{[0x22]="Bronze Sword"});
            RecordRegressionAssert.Equal(22,c.Level);RecordRegressionAssert.Equal(8,c.HpBonus);RecordRegressionAssert.Equal(-2,c.StrengthBonus);RecordRegressionAssert.Equal(3,c.AgilityBonus);RecordRegressionAssert.Equal(3,c.DefenseBonus);
            RecordRegressionAssert.Equal(40,c.HpGrowth);RecordRegressionAssert.Equal(30,c.StrengthGrowth);RecordRegressionAssert.Equal(18,c.DefenseGrowth);RecordRegressionAssert.Equal(30,c.AgilityGrowth);
            RecordRegressionAssert.Equal("Sword:60,Shield:80",string.Join(",",c.WeaponGrowths.Select(w=>$"{w.Weapon}:{w.Value}")));
            RecordRegressionAssert.Equal("Shieldfaire",c.Skills.Single());RecordRegressionAssert.Equal("Shieldfaire",c.Learned.Single().Skill);RecordRegressionAssert.Equal(11,c.Learned.Single().Level);
            RecordRegressionAssert.Equal("Bronze Sword",c.Items.Single().Name);RecordRegressionAssert.Equal(101,c.Items.Single().Durability);
        });
        Test("Character records require complete data",()=>RecordRegressionAssert.Throws<InvalidDataException>(()=>CharacterDecoder.Decode(new(1,"x",0),new byte[16],new byte[32],new Dictionary<int,string>())));
        Test("Learned skill numbering skips unused bits",()=>{
            RecordRegressionAssert.Equal("Axe Guard",CharacterDecoder.LearnedSkillIds[30]);RecordRegressionAssert.Equal("Throw",CharacterDecoder.LearnedSkillIds[40]);
            RecordRegressionAssert.Equal("Expert",CharacterDecoder.LearnedSkillIds[66]);RecordRegressionAssert.Equal("Cavalry",CharacterDecoder.SkillBits[64]);
        });
        Test("Weapon levels show tenths only when present",()=>{RecordRegressionAssert.Equal("21",CharacterRecord.WeaponLevel(210));RecordRegressionAssert.Equal("0.8",CharacterRecord.WeaponLevel(8));});
        Test("Roster has 35 distinct characters",()=>{var r=CharacterDecoder.LoadRoster();RecordRegressionAssert.Equal(35,r.Count);RecordRegressionAssert.Equal(35,r.Select(c=>c.Id).Distinct().Count());RecordRegressionAssert.Equal("Reese",r[0].Name);});
        Test("Class record decodes base stats in disc order",()=>{
            var c=new byte[100];
            c[0]=7|(6&7)<<5;c[1]=(byte)(6>>3|7<<2);c[2]=(byte)(0|(30&7)<<5);c[3]=(byte)(30>>3);
            c[4]=25;c[8]=7;c[12+1/8]|=1<<1;c[29]=(byte)((40&7)<<5);c[30]=(byte)(40>>3|(40&31)<<3);c[31]=(byte)(40>>5);
            var r=ClassDecoder.Decode(0x1E,"Veteran Knight (mounted)",c);
            RecordRegressionAssert.Equal(30,r.Hp);RecordRegressionAssert.Equal(7,r.Strength);RecordRegressionAssert.Equal(7,r.Defense);RecordRegressionAssert.Equal(6,r.Agility);RecordRegressionAssert.Equal(0,r.Mind);RecordRegressionAssert.Equal(7,r.Move);RecordRegressionAssert.Equal(25,r.Experience);
            RecordRegressionAssert.Equal("Canto",r.Skills.Single());RecordRegressionAssert.Equal("Sword:40,Spear:40",string.Join(",",r.WeaponCaps.Select(w=>$"{w.Weapon}:{w.Value}")));
        });
        Test("Class names read naturally",()=>{
            RecordRegressionAssert.Equal("Veteran Knight (mounted)",ClassDecoder.DisplayName("VeteranKnight_R"));RecordRegressionAssert.Equal("Thief (female)",ClassDecoder.DisplayName("Thief_F"));
            RecordRegressionAssert.Equal("Wyvern Knight (Larentia) (mounted)",ClassDecoder.DisplayName("WyvernKnightLarentia_R"));RecordRegressionAssert.Equal("Chevalier (mounted)",ClassDecoder.DisplayName("Chevalire_R"));
            RecordRegressionAssert.Equal("Verian Knight 2",ClassDecoder.DisplayName("VerianKnight2"));
        });
    }
}
