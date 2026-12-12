using System.Text.RegularExpressions;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>
/// Gardes de construction. Le SDK 8 signale un « async » sans « await » (CS1998), et Cadre.props en fait une erreur : le ZIP
/// 0.22.0 ne se construisait pas chez le PO. Le SDK 10, le nôtre, ne le signale plus. La garde lit donc les sources.
/// </summary>
public static class BuildGuardTests
{
    public static void Run()
    {
        Console.WriteLine("Gardes de construction");
        var src = Source();
        if (src is null) { Console.WriteLine("  (sources introuvables, garde ignorée)"); return; }

        Test("aucun « async » sans « await » dans le code serveur (CS1998 sous le SDK 8, en erreur par Cadre.props)", () =>
        {
            var found = new List<string>();
            foreach (var file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
                         .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
            {
                var text = File.ReadAllText(file);
                foreach (var start in AsyncBodies(text))
                    if (!Body(text, start).Contains("await"))
                        found.Add($"{Path.GetRelativePath(src, file)}:{text[..start].Count(c => c == '\n') + 1}");
            }
            True(found.Count == 0, "async sans await : " + string.Join(", ", found));
        });

        Test("la garde voit un « async » sans « await »", () =>
        {
            const string sample = "api.MapPost(\"/x\", async (HttpRequest req) =>\n{\n    return Results.Ok();\n});";
            var starts = AsyncBodies(sample).ToList();
            True(starts.Count == 1 && !Body(sample, starts[0]).Contains("await"), "l'exemple n'est pas reconnu");
        });
    }

    private static readonly Regex Lambda = new(@"\basync\s*(\([^)]*\)|\w+)\s*=>\s*", RegexOptions.Compiled);
    private static readonly Regex Method = new(@"\basync\s+(?:Task|ValueTask)(?:<[^>]*>)?\s+\w+\s*\([^)]*\)\s*(?=\{)", RegexOptions.Compiled);

    /// <summary>Le début du corps de chaque lambda ou méthode « async ».</summary>
    private static IEnumerable<int> AsyncBodies(string text) =>
        Lambda.Matches(text).Select(m => m.Index + m.Length).Concat(Method.Matches(text).Select(m => m.Index + m.Length));

    /// <summary>Le corps : un bloc entre accolades appariées, ou une expression jusqu'au point-virgule.</summary>
    private static string Body(string text, int start)
    {
        if (start >= text.Length) return "";
        if (text[start] != '{')
        {
            var end = text.IndexOf(';', start);
            return end < 0 ? text[start..] : text[start..end];
        }
        var depth = 0;
        for (var i = start; i < text.Length; i++)
        {
            if (text[i] == '{') depth++;
            else if (text[i] == '}' && --depth == 0) return text[start..i];
        }
        return text[start..];
    }

    private static string? Source()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var candidate = Path.Combine(d.FullName, "backend", "src");
            if (Directory.Exists(candidate)) return candidate;
        }
        return null;
    }
}
