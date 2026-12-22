using System.Globalization;

namespace Genbox.FastData.Tests;

/// <summary>Reads the embedded files of the Vectors folder. Vectors/README.md describes their lines and sources.</summary>
internal static class VectorFile
{
    private static readonly char[] Parentheses = ['(', ')'];

    internal static string[][] Read(string name)
    {
        using Stream stream = typeof(VectorFile).Assembly.GetManifestResourceStream(name)!;
        using StreamReader reader = new StreamReader(stream);
        return [.. reader.ReadToEnd().Split('\n').Select(static x => x.Trim()).Where(static x => x.Length != 0 && x[0] != '#').Select(static x => x.Split(' '))];
    }

    internal static string[][] Read(string name, string kind)
    {
        string[][] lines = [.. Read(name).Where(x => string.Equals(x[0], kind, StringComparison.Ordinal))];
        Assert.NotEmpty(lines);
        return lines;
    }

    // "-" is empty input, and (00*16) repeats a group of bytes.
    internal static byte[] FromHex(string text)
    {
        if (string.Equals(text, "-", StringComparison.Ordinal))
            return [];

        List<byte> bytes = [];

        foreach (string part in text.Split(Parentheses))
        {
            string[] group = part.Split('*');
            int count = group.Length == 1 ? 1 : int.Parse(group[1], CultureInfo.InvariantCulture);
            for (int i = 0; i < count; i++)
                bytes.AddRange(Convert.FromHexString(group[0]));
        }

        return [.. bytes];
    }

    // Expands the key grammar of Vectors/README.md.
    internal static ulong[] Keys(string specification)
    {
        List<ulong> keys = [];

        foreach (string token in specification.Split(','))
        {
            ulong[] arguments = [.. token.TrimStart('+', '~', '#').Split('*').Select(static x => x[0] == '-' ? unchecked((ulong)long.Parse(x, CultureInfo.InvariantCulture)) : ulong.Parse(x, CultureInfo.InvariantCulture))];

            unchecked
            {
                switch (token[0])
                {
                    case '+':
                        for (ulong i = 0; i < arguments[1]; i++)
                            keys.Add(keys[^1] + arguments[0]);

                        break;
                    case '~':
                        ulong state = arguments[0];

                        for (ulong i = 0; i < arguments[1]; i++)
                        {
                            state = (state * 6364136223846793005) + 1442695040888963407;
                            keys.Add(keys[^1] + 1 + ((state >> 33) % arguments[2]));
                        }

                        break;
                    case '#':
                        for (ulong i = 1; i <= arguments[1]; i++)
                            keys.Add(Mix(arguments[0] + (i * 0x9E3779B97F4A7C15)));

                        break;
                    default:
                        keys.Add(arguments[0]);
                        break;
                }
            }
        }

        return [.. keys];
    }

    private static ulong Mix(ulong value)
    {
        unchecked
        {
            value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9;
            value = (value ^ (value >> 27)) * 0x94D049BB133111EB;
            return value ^ (value >> 31);
        }
    }
}