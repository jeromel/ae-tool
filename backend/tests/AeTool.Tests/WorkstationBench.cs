using System.Diagnostics;
using System.Text.Json;
using AeTool.Api;
using AeTool.Api.Storage;
using AeTool.Core;
using Microsoft.Extensions.Configuration;

namespace AeTool.Tests;

/// <summary>Une seule taille par processus. Aucune lecture de configuration ou de données du site.</summary>
internal static class WorkstationBench
{
    private const int Seed = 3801;
    private static readonly DateTime Epoch = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public static int Run(string[] args)
    {
        if (args is not ["--banc-poste", "6" or "50"])
        {
            Console.Error.WriteLine("Usage : --banc-poste 6 ou --banc-poste 50");
            return 2;
        }
        try
        {
            object result;
            var temp = Directory.CreateTempSubdirectory("ae-banc-");
            try
            {
                result = Measure(temp, int.Parse(args[1]) * 1_000_000);
            }
            finally { temp.Delete(true); }
            Console.WriteLine(JsonSerializer.Serialize(result));
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Échec du banc ({ex.GetType().Name}). Vérifier les ressources et le nettoyage du dossier temporaire ae-banc-.");
            return 1;
        }
    }

    private static object Measure(DirectoryInfo temp, int target)
    {
        var data = temp.CreateSubdirectory("donnees");
        var keys = temp.CreateSubdirectory("cles");
        if (!OperatingSystem.IsWindows())
        {
            const UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            File.SetUnixFileMode(data.FullName, mode);
            File.SetUnixFileMode(keys.FullName, mode);
        }
        var path = Path.Combine(data.FullName, ProtectedStore.FileName);
        IRepositoryStore Open(bool init = false) => ProtectedStore.Open(new DataPaths(path),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Storage:KeyDirectory"] = keys.FullName, ["Storage:InitializeProtected"] = init.ToString()
            }).Build());

        var repo = Graph(target);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(repo).Length;
        if (bytes < target || bytes >= target + 10_000) throw new InvalidDataException();
        Open(true).Save(repo);
        var encryptedBytes = new FileInfo(path).Length;
        var timer = Stopwatch.StartNew();
        var ws = new Workspace(Open(), TimeProvider.System);
        var openMs = timer.ElapsedMilliseconds;
        timer.Restart();
        var backup = ws.Backup("manuelle", "test");
        var backupMs = timer.ElapsedMilliseconds;
        // La restauration fusionne les journaux. Vérifier la copie seule avant cette fusion.
        var archive = Open();
        var saved = archive.ReadBackup(archive.BackupPath(backup.Name) ?? throw new InvalidDataException());
        VerifyGraph(repo, saved);
        if (saved.Journal.Count != repo.Journal.Count) throw new InvalidDataException();
        timer.Restart();
        ws.Write(r =>
        {
            r.Relationships["r0"].TargetId = "o2";
            r.Log("test", "Modification du flux", "r0");
            return 0;
        });
        var writeMs = timer.ElapsedMilliseconds;
        if (Open().Load().Relationships["r0"].TargetId != "o2") throw new InvalidDataException();
        timer.Restart();
        var restored = ws.Restore(backup.Name, "test");
        var restoreMs = timer.ElapsedMilliseconds;
        if (restored?.Name != backup.Name) throw new InvalidDataException();
        var check = Open().Load();
        VerifyGraph(repo, check);
        var events = check.Journal.Skip(repo.Journal.Count).ToArray();
        if (events.Length != 3 || events.Any(j => j.User != "test")
            || events[0].Action != "Sauvegarde créée" || events[0].Detail != backup.Name
            || events[1].Action != "Modification du flux" || events[1].TargetId != "r0"
            || events[2].Action != "Sauvegarde restaurée" || events[2].Detail != backup.Name)
            throw new InvalidDataException();

        using var process = Process.GetCurrentProcess();
        return new
        {
            seed = Seed, target, bytes, encryptedBytes, objects = repo.Objects.Count,
            links = repo.Relationships.Count, journal = repo.Journal.Count, openMs, backupMs, writeMs,
            restoreMs, peakBytes = process.PeakWorkingSet64, verified = true
        };
    }

    private static void VerifyGraph(Repository expected, Repository actual)
    {
        static bool Same<T>(T before, T after) =>
            JsonSerializer.SerializeToUtf8Bytes(before).AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(after));
        if (actual.Objects.Count != expected.Objects.Count || actual.Relationships.Count != expected.Relationships.Count
            || expected.Objects.Any(o => !actual.Objects.TryGetValue(o.Key, out var item) || !Same(o.Value, item))
            || expected.Relationships.Any(r => !actual.Relationships.TryGetValue(r.Key, out var item) || !Same(r.Value, item))
            || actual.Journal.Count < expected.Journal.Count
            || expected.Journal.Where((entry, i) => !Same(entry, actual.Journal[i])).Any())
            throw new InvalidDataException();
    }

    private static Repository Graph(int target)
    {
        var repo = new Repository();
        var rng = new Random(Seed);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(repo).Length;
        // Les clés ASCII ajoutent deux guillemets, deux-points et, après le premier, une virgule.
        static int Size<T>(string id, T item, int count) =>
            id.Length + 3 + (count > 1 ? 1 : 0) + JsonSerializer.SerializeToUtf8Bytes(item).Length;
        for (var i = 0; bytes < target; i++)
        {
            var id = $"o{i}";
            var o = new ArchObject { Id = id, TypeKey = "application", Name = $"Application {i}",
                Owner = $"Equipe {rng.Next(100)}", UpdatedAt = Epoch.AddMinutes(i), EnteredAt = Epoch.AddMinutes(i) };
            o.Set("product.version", $"{rng.Next(1, 30)}.{rng.Next(100)}");
            repo.Objects.Add(id, o);
            bytes += Size(id, o, repo.Objects.Count);
            if (i % 5 == 0)
            {
                var j = new JournalEntry { Action = "Création", TargetId = id, User = "test", At = o.UpdatedAt };
                repo.Journal.Add(j);
                bytes += JsonSerializer.SerializeToUtf8Bytes(j).Length + (i == 0 ? 0 : 1);
            }
            for (var n = 0; n < Math.Min(i, 2); n++)
            {
                var key = $"r{repo.Relationships.Count}";
                var r = new Relationship { Id = key, SourceId = $"o{(n == 0 ? i - 1 : rng.Next(i - 1))}",
                    TargetId = id, TypeKey = "flux", Name = $"Échange {i}-{n}" };
                r.Properties.Add(new PropertyValue { Key = repo.Metamodel.Settings.FlowPortKey, Value = $"TCP {rng.Next(1024, 65536)}" });
                repo.Relationships.Add(key, r);
                bytes += Size(key, r, repo.Relationships.Count);
            }
        }
        return repo;
    }
}
