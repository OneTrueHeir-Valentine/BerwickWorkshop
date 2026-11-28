using System.Text.RegularExpressions;
namespace Berwick.Core;

public enum HelpArchiveStatus { Available, Missing, Unreadable }
public sealed record HelpArchiveResult(HelpArchiveStatus Status, IReadOnlyList<TextEntry> Entries);

/// <summary>Inspects item help atomically; a malformed archive never yields a partial list.</summary>
public static class HelpArchiveInspection
{
    public static HelpArchiveResult Read(int? top, Func<int,byte[]> fetch)
    {
        if (top is null || top < 0) return new(HelpArchiveStatus.Missing, []);
        try
        {
            var data=fetch(top.Value);
            var archive=new TextArchive("msg/helpmsg.ar", false, false, true, "Item help (read-only)");
            var found=Tarc.Parse(data).Where(e=>Regex.IsMatch(e.Name,@"^item[0-9]{3}$",RegexOptions.CultureInvariant)).ToArray();
            if(found.Select(e=>e.Name).Distinct(StringComparer.Ordinal).Count()!=found.Length)
                throw new InvalidDataException("Duplicate item-help keys.");
            var entries=found.Select(e=>new TextEntry(archive,e.Name,Tarc.Extract(data,e))).ToArray();
            return new(HelpArchiveStatus.Available,entries);
        }
        catch(Exception e) when(e is InvalidDataException or IOException or ArgumentException)
        { return new(HelpArchiveStatus.Unreadable, []); }
    }
}
