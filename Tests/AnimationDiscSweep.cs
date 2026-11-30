using Berwick.Core;
using System.Security.Cryptography;
using System.Text;

internal static class AnimationDiscSweep
{
    public static int Run(string isoPath, string outputPath)
    {
        using var input = File.OpenRead(isoPath);
        using var iso = new IsoImage(input);
        var archives = new GameArchives(iso);
        using var output = new StreamWriter(new FileStream(outputPath, FileMode.CreateNew), new UTF8Encoding(false));
        output.WriteLine("Set\tMotion\tPalette\tPicture\tWidth\tHeight\tOriginX\tOriginY\tVisiblePixels\tSHA256\tStatus");
        int sets = 0, images = 0, errors = 0, empty = 0;
        foreach (int number in AnimationSet.OnDisc(archives).Keys.Order())
        {
            string name = AnimationSet.FileName(number);
            sets++;
            try
            {
                var set = AnimationSet.Load(archives, number) ?? throw new InvalidDataException("Archive not found.");
                var palettes = set.Palettes.Prepend(0).Distinct().ToArray();
                if (set.Motions.Count == 0)
                    output.WriteLine($"{name}\t\t\t\t\t\t\t\t\t\tNo body motions");
                foreach (string motion in set.Motions)
                {
                    var frames = set.Frames(motion);
                    if (frames.Count == 0)
                        output.WriteLine($"{name}\t{motion}\t\t\t\t\t\t\t\t\tNo body frames");
                    foreach (int palette in palettes)
                    foreach (int picture in frames.Select(f => f.Picture).Distinct())
                    {
                        try
                        {
                            var image = set.Draw(motion, picture, palette);
                            if (image.Width <= 0 || image.Height <= 0 || image.Pixels.LongLength != (long)image.Width * image.Height * 4)
                                throw new InvalidDataException("Invalid image dimensions.");
                            int visible = 0;
                            for (int i = 3; i < image.Pixels.Length; i += 4)
                                if (image.Pixels[i] != 0) visible++;
                            images++;
                            if (visible == 0) empty++;
                            string hash = Convert.ToHexString(SHA256.HashData(image.Pixels));
                            output.WriteLine($"{name}\t{motion}\t{palette}\t{picture}\t{image.Width}\t{image.Height}\t{image.OriginX}\t{image.OriginY}\t{visible}\t{hash}\t{(visible == 0 ? "Empty" : "Rendered")}");
                        }
                        catch (Exception ex) when (ex is not OutOfMemoryException)
                        {
                            errors++;
                            output.WriteLine($"{name}\t{motion}\t{palette}\t{picture}\t\t\t\t\t\t\tError: {Clean(ex.Message)}");
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                errors++;
                output.WriteLine($"{name}\t\t\t\t\t\t\t\t\t\tError: {Clean(ex.Message)}");
            }
            Console.WriteLine($"{name}: scanned ({sets} sets, {images} pictures)");
        }
        Console.WriteLine($"{sets} sets, {images} pictures, {empty} empty, {errors} errors");
        return errors == 0 && sets > 0 && images > 0 ? 0 : 1;
    }

    private static string Clean(string text) => text.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
}
