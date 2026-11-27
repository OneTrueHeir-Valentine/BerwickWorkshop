namespace Berwick.Core;

public sealed record ParryInputs(int WeaponLevel, int ItemBonus, bool Eligible);
public sealed record MaimInputs(int WeaponLevel, bool Eligible);

public static partial class Formulas
{
    public static FormulaResult Parry(EditSession session, ParryInputs input)
    {
        RequireRange(input.WeaponLevel,0,1023,"Effective whole weapon proficiency");
        RequireRange(input.ItemBonus,-128,127,"Native signed item bonus");
        if (!input.Eligible) return new(null,null,"Ordinary Parry eligibility not supplied.","Ordinary Parry eligibility not supplied.");
        (int Value,string Steps) One(bool original)
        {
            int mode=Rule(session,1,original), bonus=Rule(session,50,original);
            if(mode==1) return (100,"Always, for a usable and eligible weapon.");
            if(mode==2) return (0,"Never.");
            int term=Rule(session,267,original) switch {0=>input.WeaponLevel,1=>input.WeaponLevel/2,2=>checked(input.WeaponLevel*2),3=>0,_=>throw new EditException("Unrecognized Parry scaling.")};
            int value=checked((term+bonus)/2+input.ItemBonus);
            return (value,$"floor(({term} + {bonus}) / 2) + {input.ItemBonus} = {value}");
        }
        var a=One(true); var b=One(false);
        return new(a.Value,b.Value,a.Steps,b.Steps);
    }

    public static FormulaResult Maim(EditSession session, MaimInputs input)
    {
        RequireRange(input.WeaponLevel,0,1023,"Effective whole weapon proficiency");
        if(!input.Eligible) return new(0,0,"No eligible activation attempt.","No eligible activation attempt.");
        (int Value,string Steps) One(bool original)
        {
            int mode=Rule(session,264,original), bonus=Rule(session,146,original);
            int term=mode switch {0=>input.WeaponLevel/2,1=>input.WeaponLevel,2=>input.WeaponLevel/4,3=>input.WeaponLevel/8,4=>checked(input.WeaponLevel*2),5=>0,_=>throw new EditException("Unrecognized Maim contribution.")};
            int value=checked(term+bonus);
            return (value,$"Proficiency contribution {term} + {bonus} = {value}");
        }
        var a=One(true); var b=One(false);
        return new(a.Value,b.Value,a.Steps,b.Steps);
    }
}
