using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using AeTool.Api.Auth;
using AeTool.Application.Continuity;
using AeTool.Core;

namespace AeTool.Api.Storage;

/// <summary>Transfert à froid, sans lancer HTTP ni activer la récupération automatique du dossier source.</summary>
public static class StorageTransfer
{
    public sealed record Report(int Objects, int Journal, int Accounts, int Files, int Backups);

    public static Report Run(IConfiguration config)
    {
        string Required(string key) => config[key] is { } path && Path.IsPathFullyQualified(path)
            ? path : throw new InvalidOperationException($"Chemin absolu requis pour {key}.");
        var source = new DataPaths(Required("Source"));
        var target = new DataPaths(Required("DataPath"));
        var destinationKeys = Required("Storage:KeyDirectory");
        var protectedSource = Path.GetFileName(source.RepositoryFile) == ProtectedStore.FileName;
        var roots = new List<string> { source.Directory, target.Directory, destinationKeys };
        if (protectedSource) roots.Add(Required("SourceStorage:KeyDirectory"));
        else if (config["SourceStorage:KeyDirectory"] != null || !source.RepositoryFile.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Indiquer le fichier JSON standard ou referentiel.ae.");
        CheckRoots(roots);
        if (!File.Exists(source.RepositoryFile)) throw new InvalidDataException("Source absente.");
        // Outil arrêté des deux côtés, pour toute la durée du transfert.
        using var sourceHold = protectedSource ? ProtectedStore.CheckedWitness(source, config["SourceStorage:KeyDirectory"]!, config).Hold() : null;
        var destination = ProtectedStore.CheckedWitness(target, destinationKeys, config);
        using var targetHold = destination.Hold();
        var before = Inventory(source.Directory);
        var marker = Path.Combine(source.Directory, ".ae-protected");
        if (!protectedSource && (File.Exists(marker) || File.Exists(Path.Combine(source.Directory, ProtectedStore.FileName))))
            throw new InvalidDataException("Dossier source mixte.");
        var readConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Storage:KeyDirectory"] = config["SourceStorage:KeyDirectory"],
            ["Storage:Certificate"] = config["SourceStorage:Certificate"],
            [LastKnownState.Setting] = config[LastKnownState.Setting]
        }).Build();
        var legacy = protectedSource && File.ReadAllText(marker) == "v1";
        var reader = ProtectedStore.Open(source, readConfig, null, legacy, StorageOpening.Source);
        // Une destination déjà suivie ne reçoit que la suite de son dernier état : un transfert ne contourne pas la reprise.
        var (known, unreadable) = destination.Read();
        if ((known is not null || unreadable) && ContinuityRule.Judge(source.Files.Track, known, unreadable) is var found && found != Continuity.Follows)
            throw new ContinuityException(found, known?.At, source.Files.Track?.At, target: true);
        var repo = protectedSource ? reader.Load() : ReadStandard(source);
        if (repo.ReadOnly) throw new InvalidDataException("Schéma futur.");
        var users = ReadAccounts(source);
        var backups = reader.Backups();
        var files = before.Keys.Where(name =>
            name != Path.GetFileName(source.RepositoryFile) && name != ".ae-protected" &&
            name != JournalFile.FileName && !name.StartsWith("cles/", StringComparison.Ordinal) &&
            !backups.Any(b => name == BackupStore.FolderName + "/" + b.Name)).ToList();
        if (files.Any(name => !IsAuxiliary(name))) throw new InvalidDataException("Fichier inconnu ou temporaire. Vérifier le dossier hors ligne.");
        var writeConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Storage:KeyDirectory"] = destinationKeys,
            ["Storage:Certificate"] = config["Storage:Certificate"],
            [LastKnownState.Setting] = config[LastKnownState.Setting],
            ["Storage:InitializeProtected"] = "true"
        }).Build();
        var writer = (ProtectedStore)ProtectedStore.Open(target, writeConfig, source.Files.LogicalName, false);
        writer.Save(repo);
        Compare(repo, writer.Load());
        foreach (var name in files)
        {
            using var stream = source.Files.Read(Path.Combine(source.Directory, name));
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            var bytes = buffer.ToArray();
            if (name == "sources.json") bytes = WithoutSecrets(bytes);
            if (name.EndsWith(".json", StringComparison.Ordinal)) JsonDocument.Parse(bytes).Dispose();
            var output = target.File(name);
            target.Files.Write(output, bytes);
            using var read = target.Files.Read(output);
            if (!SHA256.HashData(read).AsSpan().SequenceEqual(SHA256.HashData(bytes)))
                throw new InvalidDataException("Annexe non conforme après relecture.");
        }
        foreach (var backup in backups)
        {
            var content = reader.ReadBackup(reader.BackupPath(backup.Name)!);
            if (content.ReadOnly) throw new InvalidDataException("Sauvegarde de schéma futur.");
            writer.TransferBackup(backup, content);
            var name = protectedSource ? backup.Name : backup.Name + ".ae";
            Compare(content, writer.ReadBackup(writer.BackupPath(name)!));
        }
        if (writer.Backups().Count != backups.Count || ReadAccounts(target) != users ||
            !before.OrderBy(p => p.Key).SequenceEqual(Inventory(source.Directory).OrderBy(p => p.Key)))
            throw new InvalidDataException("Source modifiée ou transfert incomplet.");
        target.Files.Inherit(source.Files);
        writer.Publish();
        return new(repo.Objects.Count, repo.Journal.Count, users, files.Count, backups.Count);
    }

    private static void Compare(Repository source, Repository target)
    {
        if (!JsonSerializer.SerializeToUtf8Bytes(source).AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(target)))
            throw new InvalidDataException("Référentiel non conforme après relecture.");
    }

    private static Dictionary<string, string> Inventory(string root)
    {
        PrivateFiles.RejectLinks(new DirectoryInfo(root));
        return Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .ToDictionary(p => Path.GetRelativePath(root, p).Replace(Path.DirectorySeparatorChar, '/'),
                p => { using var file = File.OpenRead(p); return Convert.ToHexString(SHA256.HashData(file)); });
    }

    private static bool IsAuxiliary(string name) =>
        name is "utilisateurs.json" or "sources.json" or AeTool.Api.Sources.ComparisonScheduleStore.FileName or "import-sources.json" or "import-dernier.json"
        || (name.EndsWith(".json", StringComparison.Ordinal) &&
            (name.StartsWith("rapprochement-", StringComparison.Ordinal) || name.StartsWith("qualifications/", StringComparison.Ordinal)))
        || (name.EndsWith(".xml.gz", StringComparison.Ordinal) &&
            (name.StartsWith("archi-exports/", StringComparison.Ordinal) || name.StartsWith("drawio-exports/", StringComparison.Ordinal)));

    private static int ReadAccounts(DataPaths paths)
    {
        using var input = paths.Files.Read(Path.Combine(paths.Directory, "utilisateurs.json"));
        var accounts = JsonSerializer.Deserialize<List<UserAccount>>(input);
        if (accounts == null || !accounts.Any(a => a.Role == Auth.Roles.Administrator && !a.Disabled)
            || accounts.Any(a => string.IsNullOrWhiteSpace(a.Login) || string.IsNullOrWhiteSpace(a.Id) || !Auth.Roles.IsValid(a.Role))
            || accounts.Select(a => a.Id).Distinct().Count() != accounts.Count
            || accounts.Select(a => a.Login).Distinct(StringComparer.OrdinalIgnoreCase).Count() != accounts.Count)
            throw new InvalidDataException("Comptes incomplets ou administrateur actif absent.");
        return accounts.Count;
    }

    private static byte[] WithoutSecrets(byte[] bytes)
    {
        var entries = JsonNode.Parse(bytes)?.AsArray() ?? throw new InvalidDataException("Profils de sources absents.");
        foreach (var entry in entries)
        {
            var obj = entry?.AsObject() ?? throw new InvalidDataException("Profil vide.");
            foreach (var key in obj.Select(x => x.Key).Where(k => k.Equals("protectedSecret", StringComparison.OrdinalIgnoreCase)
                || k.Equals("secretOrigin", StringComparison.OrdinalIgnoreCase)).ToList()) obj.Remove(key);
        }
        return JsonSerializer.SerializeToUtf8Bytes(entries);
    }

    private static Repository ReadStandard(DataPaths source)
    {
        using var file = File.OpenRead(source.RepositoryFile);
        var repo = RepositoryUpgrader.Read(file, out _);
        var journal = Path.Combine(source.Directory, JournalFile.FileName);
        if (!File.Exists(journal) && repo.Journal.Count == 0) throw new InvalidDataException("Journal absent.");
        if (File.Exists(journal))
        {
            var lines = File.ReadLines(journal, new UTF8Encoding(false, true)).Where(l => !string.IsNullOrWhiteSpace(l))
                .Select(l => JsonSerializer.Deserialize<JournalEntry>(l) ?? throw new InvalidDataException("Journal incomplet.")).ToList();
            repo.Journal = repo.Journal.Count == 0 ? lines : JournalFile.Union(repo.Journal, lines);
        }
        return repo;
    }

    private static void CheckRoots(List<string> roots)
    {
        var seen = new List<string>();
        foreach (var root in roots)
        {
            var dir = new DirectoryInfo(root);
            if (!dir.Exists) throw new InvalidOperationException("Dossier absent.");
            for (var current = dir; current != null; current = current.Parent)
                if (current.LinkTarget != null) throw new InvalidOperationException("Lien interdit.");
            var path = Path.TrimEndingDirectorySeparator(dir.FullName) + Path.DirectorySeparatorChar;
            if (seen.Any(other => path.StartsWith(other, StringComparison.OrdinalIgnoreCase) ||
                other.StartsWith(path, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Dossiers source, cible et clés à séparer.");
            seen.Add(path);
        }
    }
}
