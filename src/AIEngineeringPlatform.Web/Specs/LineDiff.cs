namespace AIEngineeringPlatform.Web.Specs;

internal enum DiffKind
{
    Same,
    Removed,
    Added,
}

internal sealed record DiffLine(DiffKind Kind, string Text);

/// <summary>Diferença linha a linha entre duas revisões, pela maior subsequência comum.</summary>
internal static class LineDiff
{
    /// <summary>Acima disso, a comparação vira "tudo removido, tudo adicionado": uma spec real fica bem abaixo.</summary>
    private const int MaxLines = 4000;

    public static IReadOnlyList<DiffLine> Compare(string before, string after)
    {
        var a = Lines(before);
        var b = Lines(after);
        if (a.Length > MaxLines || b.Length > MaxLines)
        {
            return [.. a.Select(line => new DiffLine(DiffKind.Removed, line)), .. b.Select(line => new DiffLine(DiffKind.Added, line))];
        }

        // lengths[i, j]: tamanho da maior subsequência comum de a[i..] e b[j..].
        var lengths = new int[a.Length + 1, b.Length + 1];
        for (var i = a.Length - 1; i >= 0; i--)
        {
            for (var j = b.Length - 1; j >= 0; j--)
            {
                lengths[i, j] = a[i] == b[j] ? lengths[i + 1, j + 1] + 1 : Math.Max(lengths[i + 1, j], lengths[i, j + 1]);
            }
        }

        var result = new List<DiffLine>(a.Length + b.Length);
        int x = 0, y = 0;
        while (x < a.Length && y < b.Length)
        {
            if (a[x] == b[y])
            {
                result.Add(new DiffLine(DiffKind.Same, a[x++]));
                y++;
            }
            else if (lengths[x + 1, y] >= lengths[x, y + 1])
            {
                result.Add(new DiffLine(DiffKind.Removed, a[x++]));
            }
            else
            {
                result.Add(new DiffLine(DiffKind.Added, b[y++]));
            }
        }

        result.AddRange(a[x..].Select(line => new DiffLine(DiffKind.Removed, line)));
        result.AddRange(b[y..].Select(line => new DiffLine(DiffKind.Added, line)));
        return result;
    }

    private static string[] Lines(string text) => text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
}
