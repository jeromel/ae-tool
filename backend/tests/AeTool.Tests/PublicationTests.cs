using System.Diagnostics;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>
/// SEC-01, point 8, décision 021 : la publication part d'outils figés et s'arrête sur une faille élevée. Garde contre la
/// régression des scripts (pas une preuve de l'audit : la note de livraison donne la sortie réelle de la publication).
/// </summary>
public static class PublicationTests
{
    private static string? Root()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "publier.sh")) && File.Exists(Path.Combine(d.FullName, "publier.ps1"))) return d.FullName;
        return null;
    }

    public static void Run()
    {
        Console.WriteLine("SEC-01 point 8 : publication sur outils figés");
        var root = Root();
        if (root is null) { Console.WriteLine("  (scripts de publication introuvables, contrôles ignorés)"); return; }

        Test("versions-publication : une bande de SDK et une version majeure de Node, rien d'autre à deviner", () =>
        {
            var lines = File.ReadAllLines(Path.Combine(root, "outils", "versions-publication")).Where(l => !l.StartsWith('#') && l.Trim().Length > 0).ToList();
            True(lines.Any(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"^sdk=\d+\.\d+\.\dxx$")), "ligne sdk=N.N.Nxx : " + string.Join(" | ", lines));
            True(lines.Any(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"^node=\d+$")), "ligne node=N : " + string.Join(" | ", lines));
        });

        foreach (var (script, check, build) in new[] { ("publier.sh", "outils/verifier-versions.sh", "build.sh\""), ("publier.ps1", "outils\\verifier-versions.ps1", "build.ps1\"") })
            Test($"{script} : versions vérifiées avant la construction ; audit au niveau « high » sur tous les paquets", () =>
            {
                var text = File.ReadAllText(Path.Combine(root, script));
                var code = string.Join('\n', text.Split('\n').Where(l => !l.TrimStart().StartsWith('#')));
                True(code.Contains("npm audit --audit-level=high"), "audit au niveau « high »");
                True(!code.Contains("--omit=dev"), "« --omit=dev » ne doit pas revenir : les outils de construction produisent le code livré");
                True(!code.Contains("--audit-level=critical"), "pas d'autre niveau d'audit");
                var at = code.IndexOf(check, StringComparison.Ordinal);
                True(at >= 0, "vérification des versions appelée : " + check);
                True(at < code.IndexOf(build, StringComparison.Ordinal), "vérification des versions avant la construction");
            });

        Test("verifier-versions.sh : bande et version majeure respectées, sinon arrêt avec ce qu'il faut installer", () =>
        {
            var bash = new[] { "/bin/bash", "/usr/bin/bash" }.FirstOrDefault(File.Exists);
            if (bash is null) { Console.WriteLine("        (bash absent : contrôle ignoré)"); return; }
            (int Code, string Text) Check(string sdk, string node)
            {
                var p = Process.Start(new ProcessStartInfo(bash, $"\"{Path.Combine(root, "outils", "verifier-versions.sh")}\" {sdk} {node}")
                    { RedirectStandardOutput = true, RedirectStandardError = true })!;
                var text = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                p.WaitForExit();
                return (p.ExitCode, text);
            }
            var file = File.ReadAllText(Path.Combine(root, "outils", "versions-publication"));
            var band = System.Text.RegularExpressions.Regex.Match(file, @"(?m)^sdk=(\d+\.\d+\.\d)xx").Groups[1].Value;
            var major = System.Text.RegularExpressions.Regex.Match(file, @"(?m)^node=(\d+)").Groups[1].Value;
            Equal(0, Check(band + "04", $"v{major}.1.0").Code, "bande et version attendues");
            Equal(0, Check(band + "99", $"{major}.0.0").Code, "dernier correctif de la bande");
            var sdk = Check(band[..^1] + (int.Parse(band[^1..]) + 1) + "00", $"{major}.1.0");
            Equal(1, sdk.Code, "bande suivante refusée"); True(sdk.Text.Contains("Installez un SDK " + band + "xx"), sdk.Text);
            Equal(1, Check(band + "04-preview.1", $"{major}.1.0").Code, "préversion refusée");
            Equal(1, Check(band, $"{major}.1.0").Code, "numéro tronqué refusé");
            var node = Check(band + "04", $"v{int.Parse(major) - 2}.3.0");
            Equal(1, node.Code, "autre Node refusé"); True(node.Text.Contains($"Installez Node {major}"), node.Text);
        });

        // EV-19, décision 022 : garde des scripts (pas une preuve : la note de livraison donne la sortie réelle de la publication).
        foreach (var script in new[] { "publier.sh", "publier.ps1" })
            Test($"{script} : l'exe portable est autonome, en un seul fichier, sans compression ni extraction, et produit après l'audit", () =>
            {
                var code = string.Join('\n', File.ReadAllText(Path.Combine(root, script)).Split('\n').Where(l => !l.TrimStart().StartsWith('#')));
                foreach (var must in new[] { "-r win-x64 --self-contained", "-p:PublishSingleFile=true", "-p:EnableCompressionInSingleFile=false", "-p:ModePortable=true", "-p:PathMap=", "nuget-portable.config", "--packages", ".paquets-portable" })
                    True(code.Contains(must), "attendu : " + must);
                foreach (var never in new[] { "IncludeNativeLibrariesForSelfExtract", "IncludeAllContentForSelfExtract", "PublishTrimmed", "PublishAot", "EnableCompressionInSingleFile=true" })
                    True(!code.Contains(never), "interdit : " + never);
                var audit = code.IndexOf("npm audit --audit-level=high", StringComparison.Ordinal);
                var portable = code.IndexOf("-p:ModePortable=true", StringComparison.Ordinal);
                True(audit >= 0 && audit < portable, "l'exe est produit après l'audit");
                True(code.Contains(script.EndsWith(".sh") ? "sha256sum" : "Get-FileHash"), "empreinte SHA-256 jointe");
            });

        Test(".paquets-portable, dossier de paquets de l'exe portable, n'est jamais versionné", () =>
            True(File.ReadAllLines(Path.Combine(root, ".gitignore")).Any(l => l.Trim() == ".paquets-portable/"), ".gitignore"));

        Test("nuget-portable.config : nuget.org seul, pour les trois paquets du runtime Windows, signature exigée", () =>
        {
            var doc = System.Xml.Linq.XDocument.Load(Path.Combine(root, "outils", "nuget-portable.config"));
            var sources = doc.Descendants("packageSources").Single();
            True(sources.Elements("clear").Any(), "liste de sources vidée d'abord");
            Equal("https://api.nuget.org/v3/index.json", string.Join(",", sources.Elements("add").Select(e => (string?)e.Attribute("value"))), "une seule source");
            Equal("Microsoft.AspNetCore.App.Runtime.win-x64,Microsoft.NETCore.App.Host.win-x64,Microsoft.NETCore.App.Runtime.win-x64",
                string.Join(",", doc.Descendants("package").Select(e => (string?)e.Attribute("pattern")).Order(StringComparer.Ordinal)), "trois paquets, aucun motif");
            Equal("require", (string?)doc.Descendants("add").Single(e => (string?)e.Attribute("key") == "signatureValidationMode").Attribute("value"), "signature exigée");
            Equal("Microsoft", doc.Descendants("owners").Single().Value, "propriétaire Microsoft");
        });

        Test("AeTool.Api.csproj : l'exe portable n'incorpore que l'interface, la page hors ligne et Hydréane, aucune donnée ; la marque n'existe que sous ModePortable", () =>
        {
            var doc = System.Xml.Linq.XDocument.Load(Path.Combine(root, "backend", "src", "AeTool.Api", "AeTool.Api.csproj"));
            Equal("../../../exemples/hydreane/hydreane-referentiel-urbanisation.xlsx,../../../exemples/hydreane/hydreane-referentiel.xml,Offline/extrait.css,Offline/extrait.html,Offline/extrait.js,Offline/terrain.css,Offline/terrain.html,Offline/terrain.js,wwwroot/**",
                string.Join(",", doc.Descendants("EmbeddedResource").Select(e => (string?)e.Attribute("Include")).Order(StringComparer.Ordinal)), "ressources incorporées");
            // Chaque étape de « Charger l'exemple » a sa ressource incorporée sous le même nom (régression du 03/12).
            var logical = doc.Descendants("EmbeddedResource").Select(e => (string?)e.Attribute("LogicalName")).ToHashSet();
            Equal("", string.Join(", ", AeTool.Api.ExampleDataset.Steps.Select(x => x.Resource).Where(r => !logical.Contains(r))), "étapes sans ressource");
            // 041 : le modèle de la page hors ligne sert aux deux publications. Il ne porte que des emplacements, jamais une donnée.
            var page = doc.Descendants("EmbeddedResource").Where(e => ((string)e.Attribute("Include")!).StartsWith("Offline/", StringComparison.Ordinal)).ToList();
            Equal(6, page.Count, "pages hors ligne");
            True(File.ReadAllText(Path.Combine(root, "backend", "src", "AeTool.Api", "Offline", "extrait.html")).Contains(">@DATA@</script>"), "modèle sans contenu");
            True(File.ReadAllText(Path.Combine(root, "backend", "src", "AeTool.Api", "Offline", "terrain.html")).Contains(">@DATA@</script>"), "dossier sans contenu");
            True(doc.Descendants("EmbeddedResource").Except(page).All(e => ((string?)e.Parent!.Attribute("Condition"))?.Contains("'$(ModePortable)' == 'true'") == true), "seulement sous la marque");
            True(doc.Descendants("AssemblyMetadata").All(e => ((string?)e.Parent!.Attribute("Condition"))?.Contains("'$(ModePortable)' == 'true'") == true), "marque seulement sous ModePortable");
        });
    }
}
