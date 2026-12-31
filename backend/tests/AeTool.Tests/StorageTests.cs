using AeTool.Api.Sources;
using AeTool.Application.Sources;
using Microsoft.Extensions.Configuration;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AeTool.Api;
using AeTool.Api.Storage;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>Stockage durci : journal séparé en ajout seul, écriture sûre, sauvegardes, restauration. Sans HTTP, dans des dossiers temporaires.</summary>
public static class StorageTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2025, 5, 2, 9, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Dir : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ae-storage-" + Guid.NewGuid().ToString("N"));
        public string Repository => System.IO.Path.Combine(Path, "referentiel.json");
        public string Journal => System.IO.Path.Combine(Path, "journal.jsonl");
        public string Backups => System.IO.Path.Combine(Path, "sauvegardes");
        public Dir()
        {
            if (OperatingSystem.IsWindows()) Directory.CreateDirectory(Path);
            else Directory.CreateDirectory(Path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        public JsonFileStore Store(int keep = 40, int daily = 30) => new(Repository, keep, daily);
        public Workspace Workspace(Clock clock, int keep = 40, int daily = 30) => new(Store(keep, daily), clock);
        public string[] JournalLines() => File.Exists(Journal) ? File.ReadAllLines(Journal).Where(l => l.Length > 0).ToArray() : Array.Empty<string>();
        public string[] BackupNames() => Directory.Exists(Backups) ? Directory.GetFiles(Backups).Select(f => System.IO.Path.GetFileName(f)).Order().ToArray() : Array.Empty<string>();
        public void Dispose() { try { Directory.Delete(Path, recursive: true); } catch (IOException) { /* sans conséquence */ } }
    }

    private static void AddObject(Workspace ws, string id, string name) =>
        ws.Write(repo =>
        {
            repo.Objects[id] = new ArchObject { Id = id, TypeKey = "application", Name = name };
            repo.Log("ann", "Objet créé", JournalKinds.Object, id, null, name);
            return 0;
        });

    public static void Run()
    {
        Console.WriteLine("Stockage : journal séparé, écriture sûre, sauvegardes");

        Test("039 : sans état aucune lecture, état inconnu jamais écrasé", () =>
        {
            using var dir = new Dir();
            var paths = new DataPaths(dir.Repository);
            var store = new ComparisonScheduleStore(paths);
            var file = paths.File(ComparisonScheduleStore.FileName);
            True(store.Read().Sources.IsEmpty && !File.Exists(file), "désactivé sans écriture");
            const string unknown = """{"version":2,"sources":{},"suspensions":{}}""";
            File.WriteAllText(file, unknown);
            try { store.Update(_ => ComparisonScheduleState.Empty); throw new Exception("État ignoré"); }
            catch (InvalidDataException) { }
            Equal(unknown, File.ReadAllText(file));
        });

        Test("Transfert hors ligne puis rotation : journal, comptes, historique, archives et source intacte", () =>
        {
            using var source = new Dir();
            using var target = new Dir();
            using var keys = new Dir();
            using var rotated = new Dir();
            using var newKeys = new Dir();
            foreach (var dir in new[] { keys, newKeys, target, rotated })
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(dir.Path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            static string ProtectedPath(Dir dir) => Path.Combine(dir.Path, ProtectedStore.FileName);
            static IConfiguration Settings(string from, Dir to, Dir keys, Dir? previous = null) =>
                new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Source"] = from, ["DataPath"] = ProtectedPath(to), ["Storage:KeyDirectory"] = keys.Path,
                    ["SourceStorage:KeyDirectory"] = previous?.Path
                }).Build();
            var repo = Imported(out _);
            repo.Log("test", "Transfert fictif");
            var standard = source.Store();
            standard.Save(repo);
            var contents = File.ReadAllBytes(source.Repository);
            var users = new AeTool.Api.Auth.JsonUserStore(Path.Combine(source.Path, "utilisateurs.json"));
            users.Write(list =>
            {
                list.Add(new() { Id = "a", Login = "admin", Role = "administrateur", PasswordHash = "exemple" });
                list.Add(new() { Id = "b", Login = "lecteur", Disabled = true, ReadScope = "metier" });
                return true;
            });
            File.WriteAllText(Path.Combine(source.Path, "sources.json"), """[{"profile":{"key":"parc"},"protectedSecret":"ancien","secretOrigin":"https://example.org"}]""");
            var now = DateTimeOffset.UtcNow;
            var schedules = new ComparisonScheduleStore(new DataPaths(source.Repository));
            schedules.Update(s => ComparisonSchedule.Configure(s, "parc", SourceProfile.KindApi, "compte-fictif", ComparisonCadence.Daily, now));
            schedules.Update(s => ComparisonSchedule.RecordOutcome(s, "parc", ComparisonOutcome.AccessDenied, now.AddDays(1)));
            var xml = new ArchiExportStore(new DataPaths(source.Repository)).Save("test", repo, "<model/>"u8.ToArray());
            standard.Backup(repo, "test", DateTime.UtcNow);
            standard.Backup(repo, "auto", DateTime.UtcNow);
            var first = Settings(source.Repository, target, keys);
            var second = Settings(ProtectedPath(target), rotated, newKeys, keys);
            var report = StorageTransfer.Run(first);
            Equal(2, report.Backups, "toutes les sauvegardes");
            Equal(2, report.Accounts, "comptes");
            True(contents.SequenceEqual(File.ReadAllBytes(source.Repository)), "source intacte");
            Equal(report, StorageTransfer.Run(second), "rotation");
            var paths = new DataPaths(ProtectedPath(rotated));
            var store = ProtectedStore.Open(paths, second);
            var restored = store.Load();
            True(restored.Journal.Any(e => e.Action == "Transfert fictif"), "journal");
            Equal("<model/>", new ArchiExportStore(paths).Read("test", restored, xml.Id), "identité logique du dessin");
            var reader = new AeTool.Api.Auth.JsonUserStore(paths.File("utilisateurs.json"), paths.Files).All().Single(u => u.Id == "b");
            True(reader.Disabled && reader.ReadScope == "metier", "état et périmètre");
            True(!paths.Files.Text(paths.File("sources.json")).Contains("ancien"), "secret à ressaisir");
            var schedule = new ComparisonScheduleStore(paths).Read();
            Equal(ComparisonOutcome.AccessDenied, schedule.Suspensions["compte-fictif"]);
            True(!ComparisonSchedule.DueSources(schedule, now.AddDays(20)).Any(), "arrêt conservé après rotation");
            True(!Encoding.UTF8.GetString(File.ReadAllBytes(paths.File(ComparisonScheduleStore.FileName))).Contains("compte-fictif"),
                "état protégé après transfert");
            True(store.Backups().All(b => store.ReadBackup(store.BackupPath(b.Name)!).Objects.Count == repo.Objects.Count), "archives relues");
            try { StorageTransfer.Run(first); throw new Exception("Écrasement de cible"); }
            catch (InvalidOperationException) { }
        });

        Test("Transfert interrompu : une sauvegarde illisible ne publie pas la destination", () =>
        {
            using var source = new Dir();
            using var target = new Dir();
            using var keys = new Dir();
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(keys.Path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var repo = new Repository();
            repo.Log("test", "exemple");
            var store = source.Store();
            store.Save(repo);
            var b = store.Backup(repo, "test", DateTime.UtcNow);
            File.WriteAllText(store.BackupPath(b.Name)!, "tronqué");
            File.WriteAllText(Path.Combine(source.Path, "utilisateurs.json"), """[{"Id":"a","Login":"admin","Role":"administrateur","PasswordHash":"exemple"}]""");
            var path = Path.Combine(target.Path, ProtectedStore.FileName);
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
              { ["Source"] = source.Repository, ["DataPath"] = path, ["Storage:KeyDirectory"] = keys.Path }).Build();
            try { StorageTransfer.Run(config); throw new Exception("Transfert accepté"); }
            catch (InvalidDataException) { }
            True(File.Exists(path), "interruption après écriture");
            try { ProtectedStore.Open(new DataPaths(path), config); throw new Exception("Publication partielle"); }
            catch (InvalidDataException) { }
        });

        Test("Protection des rapprochements et des historiques de dessin dans le dossier du pilote", () =>
        {
            using var data = new Dir();
            using var keys = new Dir();
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(keys.Path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var paths = new DataPaths(Path.Combine(data.Path, ProtectedStore.FileName));
            ProtectedStore.Open(paths, new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Storage:KeyDirectory"] = keys.Path, ["Storage:InitializeProtected"] = "true"
            }).Build());
            const string sample = "TEST-FICTIF-RESERVE";
            new AeTool.Api.Sources.SourceRuns(paths).Put("cmdb", new() { SourceName = sample });
            var users = new AeTool.Api.Auth.JsonUserStore(paths.File("utilisateurs.json"), paths.Files);
            users.Write(list => { list.Add(new() { Login = sample }); return 1; });
            Equal(sample, new AeTool.Api.Auth.JsonUserStore(paths.File("utilisateurs.json"), paths.Files).All().Single().Login, "comptes protégés");
            var drawings = new DrawingExportStore(paths);
            var repo = new Repository();
            var version = drawings.Save("admin", repo, Encoding.UTF8.GetBytes(sample));
            Equal(sample, drawings.Read("admin", repo, version.Id), "lecture du dessin");
            Equal(sample, new AeTool.Api.Sources.SourceRuns(paths).Get("cmdb")!.SourceName, "relecture");
            foreach (var f in Directory.GetFiles(data.Path, "*", SearchOption.AllDirectories))
                True(!Encoding.UTF8.GetString(File.ReadAllBytes(f)).Contains(sample), "aucune donnée de rapprochement en clair");
        });

        Test("Instantané courant : version explicite unique et parité avec la lecture classique", () =>
        {
            foreach (var json in new[] { "{}", "[]", "{\"SchemaVersion\":1}", "{\"SchemaVersion\":99999}",
                "{\"SchemaVersion\":1,\"SchemaVersion\":" + Repository.CurrentSchemaVersion + "}",
                "{\"Objects\":{},\"SchemaVersion\":null}", "{\"SchemaVersion\":" + Repository.CurrentSchemaVersion + "}{}" })
            {
                var refused = false;
                try { RepositoryUpgrader.ReadCurrentSnapshot(Encoding.UTF8.GetBytes(json)); }
                catch (Exception e) when (e is InvalidDataException or JsonException) { refused = true; }
                True(refused, "instantané incompatible refusé");
            }
            var repo = new Repository();
            repo.Metamodel.Transcoding.TypeMarkerProperty = "ae:type";
            repo.Metamodel.Settings.ListeningPortsKey = "ecoutes-locales";
            repo.Metamodel.Settings.FlowPortKey = "port-local";
            repo.Metamodel.PropertyDefinitions.RemoveAll(p => p.Key is ShippedProperties.FlowPort or ShippedProperties.ListeningPorts);
            foreach (var omitListening in new[] { false, true })
            foreach (var omitFlow in new[] { false, true })
            {
                var root = JsonSerializer.SerializeToNode(repo)!.AsObject();
                var settings = root["Metamodel"]!["Settings"]!.AsObject();
                if (omitListening) settings.Remove("ListeningPortsKey");
                if (omitFlow) settings.Remove("FlowPortKey");
                var bytes = JsonSerializer.SerializeToUtf8Bytes(root);
                var classic = RepositoryUpgrader.Read(new MemoryStream(bytes), out _);
                var fast = RepositoryUpgrader.ReadCurrentSnapshot(bytes);
                True(JsonSerializer.Serialize(classic) == JsonSerializer.Serialize(fast), "mêmes règles et valeurs");
                Equal(omitListening, fast.Metamodel.Property(ShippedProperties.ListeningPorts) != null);
                Equal(omitFlow, fast.Metamodel.Property(ShippedProperties.FlowPort) != null);
            }
        });

        Test("Pilote protégé : réouverture, copie, restauration et refus sans repli", () =>
        {
            using var data = new Dir();
            using var keys = new Dir();
            using var other = new Dir();
            using var otherKeys = new Dir();
            foreach (var dir in new[] { data, keys, other, otherKeys })
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(dir.Path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var path = Path.Combine(data.Path, ProtectedStore.FileName);
            static IRepositoryStore Open(Dir dir, Dir key, bool init = false) =>
                ProtectedStore.Open(new DataPaths(Path.Combine(dir.Path, ProtectedStore.FileName)),
                    new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Storage:KeyDirectory"] = key.Path,
                        ["Storage:InitializeProtected"] = init.ToString()
                    }).Build());
            static void Refused(Action action)
            {
                try { action(); }
                catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException) { return; }
                throw new Exception("Le stockage aurait dû refuser l’opération.");
            }
            Refused(() => Open(data, data, true));
            Refused(() => Open(data, keys));
            var store = Open(data, keys, true);
            var ws = new Workspace(store, new Clock());
            AddObject(ws, "id-x", "CONFIDENTIEL-TEST");
            ws.Append(new JournalEntry { Action = "MARQUEUR-JOURNAL" });
            var backup = store.Backup(store.Load(), "test", DateTime.UtcNow);
            var file = store.BackupPath(backup.Name)!;
            True(file.EndsWith(".gz.ae"), "nom du téléchargement");
            foreach (var f in Directory.GetFiles(data.Path, "*", SearchOption.AllDirectories))
            {
                var raw = Encoding.UTF8.GetString(File.ReadAllBytes(f));
                True(!raw.Contains("CONFIDENTIEL-TEST") && !raw.Contains("MARQUEUR-JOURNAL"), "marqueurs absents");
            }
            using var copy = new Dir();
            using var rescue = new Dir();
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(rescue.Path, File.GetUnixFileMode(keys.Path));
            foreach (var f in Directory.GetFiles(data.Path)) File.Copy(f, Path.Combine(copy.Path, Path.GetFileName(f)));
            Directory.CreateDirectory(copy.Backups);
            File.Copy(file, Path.Combine(copy.Backups, backup.Name));
            Refused(() => Open(copy, rescue));
            foreach (var f in Directory.GetFiles(keys.Path)) File.Copy(f, Path.Combine(rescue.Path, Path.GetFileName(f)));
            // 043 : un autre emplacement se confirme sur la machine, une fois.
            Refused(() => Open(copy, rescue));
            Equal(StateResume.Done, StateResume.Run(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                { ["Storage:KeyDirectory"] = rescue.Path, ["Raison"] = "copie" }).Build(), new DataPaths(Path.Combine(copy.Path, ProtectedStore.FileName)), _ => { }));
            var recovered = Open(copy, rescue);
            Equal("CONFIDENTIEL-TEST", recovered.Load().Objects["id-x"].Name, "copie et secours séparé");
            True(recovered.ReadBackup(recovered.BackupPath(backup.Name)!).Journal.Any(e => e.Action == "MARQUEUR-JOURNAL"), "historique du secours");
            var reopened = Open(data, keys);
            True(reopened.Load().Journal.Any(e => e.Action == "MARQUEUR-JOURNAL"), "journal conservé");
            Equal("CONFIDENTIEL-TEST", reopened.ReadBackup(file).Objects["id-x"].Name, "sauvegarde lisible");
            var snapshot = File.ReadAllBytes(path);
            Refused(() => Open(data, keys, true));
            Refused(() => ProtectedStore.Open(new DataPaths(data.Repository), new ConfigurationBuilder().Build()));
            Refused(() => Open(data, otherKeys));
            Open(other, otherKeys, true);
            Refused(() => Open(data, otherKeys));
            True(snapshot.SequenceEqual(File.ReadAllBytes(path)), "aucun écrasement");
            AddObject(ws, "id-y", "après");
            ws.Restore(backup.Name, "test");
            True(!store.Load().Objects.ContainsKey("id-y"), "restauration effective");
            var current = File.ReadAllBytes(path);
            File.WriteAllBytes(path, snapshot);
            Refused(() => store.Load());
            Refused(() => Open(data, keys));
            True(snapshot.SequenceEqual(File.ReadAllBytes(path)), "ancien instantané valide refusé après redémarrage");
            File.WriteAllBytes(path, current);
            Open(data, keys);
            File.WriteAllBytes(file, current);
            Refused(() => ws.Restore(backup.Name, "test"));
            True(current.SequenceEqual(File.ReadAllBytes(path)), "sauvegarde substituée refusée");
            current[^1] ^= 1;
            File.WriteAllBytes(path, current);
            Refused(() => Open(data, keys));
            Refused(() => store.Save(new Repository()));
            True(current.SequenceEqual(File.ReadAllBytes(path)), "altération sans écrasement");
            File.Move(path, path + ".tmp");
            Refused(() => Open(data, keys));
            True(!File.Exists(path), "aucune recréation à vide");
        });

        Test("le journal n'est plus dans le fichier du référentiel : il est dans journal.jsonl, relu au démarrage", () =>
        {
            using var d = new Dir();
            var store = d.Store();
            var repo = store.Load();
            repo.Log("ann", "Objet créé", JournalKinds.Object, "o1", new[] { new FieldChange("Nom", null, "A") }, "A");
            repo.Log("bob", "Import Archi");
            store.Save(repo);
            True(!JsonNode.Parse(File.ReadAllText(d.Repository))!.AsObject().ContainsKey("Journal"), "pas de Journal dans referentiel.json");
            Equal(2, d.JournalLines().Length, "une ligne par entrée");
            var again = d.Store().Load();
            Equal(2, again.Journal.Count, "entrées relues");
            Equal(new FieldChange("Nom", null, "A"), again.Journal[0].Changes![0], "avant/après relus");
        });

        Test("ajout seul : une écriture n'ajoute que les nouvelles lignes, les anciennes restent à l'octet près", () =>
        {
            using var d = new Dir();
            var store = d.Store();
            var repo = store.Load();
            repo.Log("ann", "Premier");
            store.Save(repo);
            var first = File.ReadAllBytes(d.Journal);
            repo.Log("ann", "Second");
            store.Save(repo);
            var second = File.ReadAllBytes(d.Journal);
            True(second.Length > first.Length && second.Take(first.Length).SequenceEqual(first), "préfixe conservé");
            store.Save(repo);
            Equal(second.Length, File.ReadAllBytes(d.Journal).Length, "une sauvegarde sans nouvelle entrée n'ajoute rien");
        });

        Test("aucun plafond : 5 200 entrées sont conservées et relues", () =>
        {
            using var d = new Dir();
            var store = d.Store();
            var repo = store.Load();
            for (var i = 0; i < 5200; i++) repo.Log("ann", "Objet modifié", $"o{i}");
            store.Save(repo);
            Equal(5200, d.Store().Load().Journal.Count, "entrées relues");
        });

        Test("EV-19 (W8, W9) : une seule écriture du dossier de données ; aucun File.Move ni File.WriteAll… ailleurs dans l'API", () =>
        {
            string? api = null;
            for (var x = new DirectoryInfo(AppContext.BaseDirectory); x is not null && api is null; x = x.Parent)
                if (Directory.Exists(Path.Combine(x.FullName, "src", "AeTool.Api"))) api = Path.Combine(x.FullName, "src", "AeTool.Api");
            True(api is not null, "sources de l'API trouvées");
            var bad = Directory.EnumerateFiles(api!, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
                .Where(f => Path.GetFileName(f) != "AtomicFile.cs")
                .SelectMany(f => File.ReadAllLines(f).Select((l, i) => (f, i, l)))
                .Where(x => !x.l.TrimStart().StartsWith("//") && System.Text.RegularExpressions.Regex.IsMatch(x.l, @"File\.(Move|Replace|WriteAll\w*|Create)\("))
                .Select(x => $"{Path.GetRelativePath(api!, x.f)}:{x.i + 1}").ToList();
            Equal("", string.Join(", ", bad), "écritures hors AtomicFile");
        });

        Test("EV-19 : l'écriture sûre ne laisse pas de .tmp ; « ownerOnly » rend le fichier lisible par son seul propriétaire", () =>
        {
            using var d = new Dir();
            var f = Path.Combine(d.Path, "comptes.json");
            AtomicFile.WriteText(f, "un");
            AtomicFile.WriteText(f, "deux", ownerOnly: true);
            Equal("deux", File.ReadAllText(f), "contenu remplacé");
            True(!File.Exists(f + ".tmp"), "pas de .tmp");
            if (!OperatingSystem.IsWindows()) Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(f), "600");
        });

        Test("écriture annulable (collages, vue en couloirs) : une commande qui modifie puis échoue est rembobinée ; mémoire, fichier et Défaire comme avant", () =>
        {
            using var d = new Dir();
            var ws = d.Workspace(new Clock());
            AddObject(ws, "o1", "A");
            var file = File.ReadAllBytes(d.Repository);
            string State(Repository r) => string.Join("|", r.Objects.Values.OrderBy(o => o.Id).Select(o => $"{o.Id}:{o.Name}:{o.Archived}"));
            var memory = ws.Read((r, _) => State(r));
            try
            {
                ws.WriteUndoable<int>(repo =>
                {
                    repo.Objects["o1"].Name = "A renommé";
                    repo.Objects["o2"] = new ArchObject { Id = "o2", TypeKey = "application", Name = "B" };
                    throw new CreationPlan.PasteRefusedException("« B » refusé : essai. Rien n'a été collé.");
                }, _ => true, "ann", _ => "essai", _ => null);
                True(false, "l'exception doit sortir");
            }
            catch (CreationPlan.PasteRefusedException) { }
            Equal(memory, ws.Read((r, _) => State(r)), "mémoire comme avant");
            True(file.SequenceEqual(File.ReadAllBytes(d.Repository)), "fichier comme avant");
            Equal(memory, d.Workspace(new Clock()).Read((r, _) => State(r)), "relu du disque : comme avant");
            Equal(null, ws.Undoable("ann"), "« Défaire » n'est pas armé");
        });

        Test("aucune perte si l'application s'arrête entre deux écritures : l'entrée ajoutée seule est là au redémarrage", () =>
        {
            using var d = new Dir();
            var clock = new Clock();
            var ws = d.Workspace(clock);
            AddObject(ws, "o1", "A");
            ws.Append(new JournalEntry { At = DateTime.UtcNow, User = "ann", Action = "Connexion", TargetKind = JournalKinds.Account });
            // Arrêt brutal simulé : aucune autre écriture, on repart du dossier tel quel.
            var restarted = d.Workspace(clock);
            True(restarted.Read((repo, _) => repo.Objects.ContainsKey("o1")), "objet écrit");
            Equal(2, restarted.Read((repo, _) => repo.Journal.Count), "journal : création et connexion");
        });

        Test("écriture légère : Append n'écrit qu'une ligne et ne touche pas au fichier du référentiel", () =>
        {
            using var d = new Dir();
            var ws = d.Workspace(new Clock());
            AddObject(ws, "o1", "A");
            var referentiel = File.ReadAllBytes(d.Repository);
            var lines = d.JournalLines().Length;
            ws.Append(new JournalEntry { At = DateTime.UtcNow, User = "ann", Action = "Connexion" });
            Equal(lines + 1, d.JournalLines().Length, "une ligne de plus");
            True(File.ReadAllBytes(d.Repository).SequenceEqual(referentiel), "référentiel intact");
        });

        Test("dernière ligne tronquée par un arrêt brutal : ignorée, et l'ajout suivant ne s'y colle pas", () =>
        {
            using var d = new Dir();
            var store = d.Store();
            var repo = store.Load();
            repo.Log("ann", "Premier");
            store.Save(repo);
            File.AppendAllText(d.Journal, "{\"At\":\"2025-01-01T00:00:00Z\",\"User\":\"an");
            var reloaded = d.Store();
            var repo2 = reloaded.Load();
            Equal(1, repo2.Journal.Count, "ligne tronquée ignorée");
            repo2.Log("ann", "Suivant");
            reloaded.Save(repo2);
            var final = d.Store().Load();
            Equal("Premier,Suivant", string.Join(",", final.Journal.Select(e => e.Action)), "entrées saines relues");
        });

        Test("transfert : un référentiel qui portait son journal le passe à journal.jsonl à la première sauvegarde, sans doublon", () =>
        {
            using var d = new Dir();
            var json = JsonSerializer.Serialize(new Repository { Journal = { new JournalEntry { At = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc), User = "ancien", Action = "Objet créé" } } });
            File.WriteAllText(d.Repository, json);
            var store = d.Store();
            var repo = store.Load();
            Equal(1, repo.Journal.Count, "journal d'origine lu");
            repo.Log("ann", "Nouveau");
            store.Save(repo);
            Equal(2, d.JournalLines().Length, "journal transféré puis complété");
            True(!JsonNode.Parse(File.ReadAllText(d.Repository))!.AsObject().ContainsKey("Journal"), "plus de journal dans le référentiel");
            Equal(2, d.Store().Load().Journal.Count, "relu sans doublon");
        });

        Test("transfert interrompu : journal.jsonl déjà écrit mais le référentiel porte encore le sien, aucun doublon ni perte", () =>
        {
            using var d = new Dir();
            var old = new JournalEntry { At = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc), User = "ancien", Action = "Objet créé" };
            File.WriteAllText(d.Repository, JsonSerializer.Serialize(new Repository { Journal = { old } }));
            File.WriteAllText(d.Journal, JsonSerializer.Serialize(old) + "\n" + JsonSerializer.Serialize(new JournalEntry { At = DateTime.UtcNow, User = "ann", Action = "Après" }) + "\n");
            var repo = d.Store().Load();
            Equal("Objet créé,Après", string.Join(",", repo.Journal.Select(e => e.Action)), "réunion sans doublon");
        });

        Test("migration de schéma : le journal d'un fichier v1 est transféré, l'original est copié sous le numéro de sa version", () =>
        {
            using var d = new Dir();
            var v2 = JsonNode.Parse(JsonSerializer.Serialize(new Repository { Journal = { new JournalEntry { At = DateTime.UtcNow, User = "ancien", Action = "Objet créé" } } }))!.AsObject();
            v2["SchemaVersion"] = 2;
            File.WriteAllText(d.Repository, v2.ToJsonString());
            var repo = d.Store().Load();
            True(File.Exists(Path.Combine(d.Path, "referentiel.avant-migration-v2.json")), "copie de l'original d'une version 2");
            Equal(1, d.JournalLines().Length, "journal transféré dès la migration");
            Equal(Repository.CurrentSchemaVersion, JsonNode.Parse(File.ReadAllText(d.Repository))!["SchemaVersion"]!.GetValue<int>(), "version écrite");
            Equal(1, repo.Journal.Count, "journal en mémoire");
        });

        Test("écriture sûre : pas de fichier temporaire après l'écriture, un reste d'une coupure est écrasé", () =>
        {
            using var d = new Dir();
            File.WriteAllText(d.Repository + ".tmp", "reste tronqué d'une coupure");
            var store = d.Store();
            var repo = store.Load();
            repo.Objects["o1"] = new ArchObject { Id = "o1", TypeKey = "application", Name = "A" };
            store.Save(repo);
            True(!File.Exists(d.Repository + ".tmp"), "fichier temporaire remplacé");
            Equal("A", d.Store().Load().Objects["o1"].Name, "contenu relu");
        });

        Test("sauvegarde quotidienne : une seule par jour, à la première écriture, de l'état d'avant", () =>
        {
            using var d = new Dir();
            var clock = new Clock();
            var ws = d.Workspace(clock);
            AddObject(ws, "o1", "A");
            Equal(1, d.BackupNames().Length, "première écriture du jour");
            True(d.BackupNames()[0].StartsWith("referentiel-20250502-090000-auto"), "nom : date, heure UTC, motif : " + d.BackupNames()[0]);
            AddObject(ws, "o2", "B");
            Equal(1, d.BackupNames().Length, "pas de seconde le même jour");
            clock.Now = clock.Now.AddDays(1);
            AddObject(ws, "o3", "C");
            Equal(2, d.BackupNames().Length, "le lendemain");
            var restarted = d.Workspace(clock);
            AddObject(restarted, "o4", "D");
            Equal(2, d.BackupNames().Length, "un redémarrage le même jour n'en ajoute pas");
            var content = new JsonFileStore(d.Repository).ReadBackup(Path.Combine(d.Backups, d.BackupNames()[1]));
            Equal(2, content.Objects.Count, "la sauvegarde du lendemain est celle de l'état d'avant l'écriture (o1, o2)");
        });

        Test("avant une opération risquée : sauvegarde au motif de l'opération, même si la quotidienne existe", () =>
        {
            using var d = new Dir();
            var clock = new Clock();
            var ws = d.Workspace(clock);
            AddObject(ws, "o1", "A");
            ws.Write(repo => 0, BackupReasons.ArchiImport);
            clock.Now = clock.Now.AddSeconds(5);
            ws.Write(repo => 0, BackupReasons.MetamodelImport);
            var names = d.BackupNames();
            Equal(3, names.Length, "auto + deux opérations");
            True(names.Any(n => n.EndsWith("-import-archi.json.gz")) && names.Any(n => n.EndsWith("-import-metamodele.json.gz")), "motifs : " + string.Join(", ", names));
        });

        Test("deux sauvegardes dans la même seconde ne s'écrasent pas", () =>
        {
            using var d = new Dir();
            var ws = d.Workspace(new Clock());
            ws.Backup("manuelle", "ann");
            ws.Backup("manuelle", "ann");
            Equal(2, d.BackupNames().Length, "fichiers");
            Equal(2, ws.Backups().Count, "liste");
        });

        Test("rotation : seules les plus récentes sont gardées (réglage Storage:BackupsToKeep)", () =>
        {
            using var d = new Dir();
            var clock = new Clock();
            var ws = d.Workspace(clock, keep: 3);
            for (var i = 0; i < 6; i++)
            {
                clock.Now = clock.Now.AddMinutes(1);
                ws.Backup("manuelle", "ann");
            }
            var kept = ws.Backups();
            Equal(3, kept.Count, "conservées");
            Equal("090600,090500,090400", string.Join(",", kept.Select(b => b.At.ToString("HHmmss"))), "les trois plus récentes, la plus récente d'abord");
        });

        Test("rotation : les sauvegardes quotidiennes ont leur propre quota, une série d'opérations ne les évince pas", () =>
        {
            using var d = new Dir();
            var clock = new Clock();
            var ws = d.Workspace(clock, keep: 2, daily: 2);
            for (var day = 0; day < 3; day++)
            {
                AddObject(ws, "o" + day, "Objet " + day);          // première écriture du jour : sauvegarde quotidienne
                for (var i = 0; i < 3; i++)
                {
                    clock.Now = clock.Now.AddMinutes(1);
                    ws.Backup("manuelle", "ann");
                }
                clock.Now = clock.Now.AddDays(1);
            }
            var kept = ws.Backups();
            Equal(2, kept.Count(b => b.Reason == "auto"), "deux quotidiennes gardées malgré neuf sauvegardes manuelles");
            Equal(2, kept.Count(b => b.Reason != "auto"), "deux manuelles gardées");
            Equal(2, kept.Where(b => b.Reason == "auto").Select(b => b.At.Date).Distinct().Count(), "les deux derniers jours");
        });

        Test("restauration : l'état d'origine revient, une sauvegarde de précaution est prise, le journal n'est pas rembobiné", () =>
        {
            using var d = new Dir();
            var clock = new Clock();
            var ws = d.Workspace(clock);
            AddObject(ws, "o1", "A");
            var snapshot = ws.Backup("manuelle", "ann");
            AddObject(ws, "o2", "B");
            ws.Write(repo => { repo.Objects["o1"].Name = "A modifié"; return 0; });
            clock.Now = clock.Now.AddMinutes(1);
            var before = ws.Read((repo, _) => repo.Journal.Count);
            Equal(snapshot.Name, ws.Restore(snapshot.Name, "adm")!.Name, "restauration");
            Equal("A", ws.Read((repo, _) => repo.Objects["o1"].Name), "nom d'origine");
            True(ws.Read((repo, _) => !repo.Objects.ContainsKey("o2")), "objet créé après la sauvegarde disparu");
            True(d.BackupNames().Any(n => n.Contains("-avant-restauration")), "sauvegarde de précaution");
            True(ws.Read((repo, _) => repo.Journal.Count > before && repo.Journal[^1].Action == "Sauvegarde restaurée"), "journal complété, restauration tracée");
            var restarted = d.Workspace(clock);
            Equal("A", restarted.Read((repo, _) => repo.Objects["o1"].Name), "état restauré sur le disque");
            Equal(ws.Read((repo, _) => repo.Journal.Count), restarted.Read((repo, _) => repo.Journal.Count), "journal identique après redémarrage");
        });

        Test("restauration d'une sauvegarde de schéma plus ancien : lue par le migrateur", () =>
        {
            using var d = new Dir();
            var ws = d.Workspace(new Clock());
            AddObject(ws, "o1", "A");
            var info = ws.Backup("manuelle", "ann");
            var path = Path.Combine(d.Backups, info.Name);
            JsonNode root;
            using (var gz = new GZipStream(File.OpenRead(path), CompressionMode.Decompress)) root = JsonNode.Parse(gz)!;
            root["SchemaVersion"] = 2;
            root["Objects"]!["o1"]!["Source"] = "archi";
            using (var gz = new GZipStream(File.Create(path), CompressionLevel.Optimal)) gz.Write(Encoding.UTF8.GetBytes(root.ToJsonString()));
            ws.Restore(info.Name, "adm");
            Equal("Validé", ws.Read((repo, _) => repo.Objects["o1"].ValidationStatus), "migration des statuts appliquée à la restauration");
        });

        Test("restauration refusée pour un schéma futur, sans modifier le disque ni le journal", () =>
        {
            using var d = new Dir();
            var ws = d.Workspace(new Clock());
            AddObject(ws, "o1", "A");
            var info = ws.Backup("manuelle", "ann");
            AddObject(ws, "o2", "B");
            var path = Path.Combine(d.Backups, info.Name);
            JsonNode root;
            using (var gz = new GZipStream(File.OpenRead(path), CompressionMode.Decompress)) root = JsonNode.Parse(gz)!;
            root["SchemaVersion"] = Repository.CurrentSchemaVersion + 1;
            using (var gz = new GZipStream(File.Create(path), CompressionMode.Compress)) JsonSerializer.Serialize(gz, root);
            var journal = File.ReadAllBytes(d.Journal);
            var graph = File.ReadAllBytes(d.Repository);
            var refused = false;
            try { ws.Restore(info.Name, "adm"); }
            catch (ReadOnlyRepositoryException) { refused = true; }
            True(refused, "version future refusée");
            True(ws.Read((repo, _) => repo.Objects.ContainsKey("o2")), "état courant maintenu");
            True(graph.SequenceEqual(File.ReadAllBytes(d.Repository)), "graphe inchangé");
            True(journal.SequenceEqual(File.ReadAllBytes(d.Journal)), "journal inchangé");
            True(!d.BackupNames().Any(n => n.Contains("-avant-restauration")), "aucune écriture de précaution");
        });

        Test("sauvegarde illisible : la restauration échoue et rien n'est modifié", () =>
        {
            using var d = new Dir();
            var ws = d.Workspace(new Clock());
            AddObject(ws, "o1", "A");
            var info = ws.Backup("manuelle", "ann");
            File.WriteAllText(Path.Combine(d.Backups, info.Name), "pas du gzip");
            var failed = false;
            try { ws.Restore(info.Name, "adm"); } catch (Exception e) when (e is InvalidDataException or JsonException) { failed = true; }
            True(failed, "erreur de lecture signalée");
            Equal("A", ws.Read((repo, _) => repo.Objects["o1"].Name), "état intact");
        });

        Test("nom de sauvegarde malveillant : refusé, jamais ouvert", () =>
        {
            using var d = new Dir();
            var ws = d.Workspace(new Clock());
            AddObject(ws, "o1", "A");
            File.WriteAllText(Path.Combine(d.Path, "secret.json.gz"), "secret");
            var valid = ws.Backups()[0].Name;
            foreach (var name in new[] { "../secret.json.gz", "..\\secret.json.gz", "/etc/passwd", Path.Combine(d.Path, "secret.json.gz"), "", "referentiel.json",
                         "sauvegardes/" + valid, "./" + valid, valid + "/../../secret.json.gz", "referentiel-20250101-000000-auto.json.gz", "referentiel-20250502-090000-../x.json.gz", valid + "\0.txt" })
            {
                Equal(null, ws.BackupPath(name), $"chemin « {name.Replace("\0", "\\0")} »");
                Equal(null, ws.Restore(name, "adm"), $"restauration « {name.Replace("\0", "\\0")} »");
            }
            True(ws.BackupPath(valid) is not null, "un vrai nom est accepté");
        });

        Test("la sauvegarde contient le référentiel et son journal, en gzip lisible", () =>
        {
            using var d = new Dir();
            var ws = d.Workspace(new Clock());
            AddObject(ws, "o1", "A");
            var info = ws.Backup("manuelle", "ann");
            using var gz = new GZipStream(File.OpenRead(Path.Combine(d.Backups, info.Name)), CompressionMode.Decompress);
            var root = JsonNode.Parse(gz)!.AsObject();
            True(root.ContainsKey("Objects") && root["Journal"]!.AsArray().Count >= 1, "objets et journal présents");
        });

        Test("remise à zéro : sauvegarde d'abord, le journal est conservé et la trace ajoutée", () =>
        {
            using var d = new Dir();
            var clock = new Clock();
            var ws = d.Workspace(clock);
            AddObject(ws, "o1", "A");
            ws.Reset("adm");
            True(d.BackupNames().Any(n => n.Contains("-remise-a-zero")), "sauvegarde avant remise à zéro");
            Equal(0, ws.Read((repo, _) => repo.Objects.Count), "référentiel vide");
            var actions = ws.Read((repo, _) => repo.Journal.Select(e => e.Action).ToList());
            True(actions.Contains("Objet créé") && actions.Contains("Remise à zéro du référentiel"), "journal conservé : " + string.Join(", ", actions));
            Equal(actions.Count, d.Workspace(clock).Read((repo, _) => repo.Journal.Count), "relu au redémarrage");
        });

        Test("W9, FAT32 : un remplacement interrompu après la suppression de la cible s'achève au démarrage depuis le temporaire complet", () =>
        {
            using var d = new Dir();
            var clock = new Clock();
            var ws = d.Workspace(clock);
            AddObject(ws, "id-a", "Annuaire");
            ws.Backup(BackupReasons.Manual, "ann");
            var backups = d.BackupNames().Length;
            var backup = Directory.GetFiles(d.Backups).Order(StringComparer.Ordinal).First();
            var code = System.IO.Path.Combine(d.Path, "code-installation.txt");
            File.WriteAllText(code, "ABCD-EFGH\n");
            // Ce que laisse une clé retirée entre la suppression de la cible et le renommage : le temporaire seul.
            foreach (var f in new[] { d.Repository, d.Journal, backup, code }) File.Move(f, f + ".tmp");
            var r = AtomicFile.RecoverInterrupted(d.Path);
            Equal(4, r.Restored.Count, "quatre fichiers rétablis : " + string.Join(", ", r.Restored));
            Equal(0, r.Refused.Count, "aucun refus");
            True(!Directory.EnumerateFiles(d.Path, "*.tmp", SearchOption.AllDirectories).Any(), "plus aucun temporaire");
            var again = d.Workspace(clock);
            Equal("Annuaire", again.Read((repo, _) => repo.Objects["id-a"].Name), "le référentiel se relit");
            True(again.Read((repo, _) => repo.Journal.Count) > 0, "le journal se relit");
            Equal(backups, d.BackupNames().Length, "la sauvegarde est de retour");
        });

        Test("W9, FAT32 : un temporaire tronqué ne remplace rien, il est laissé et signalé ; à côté d'une cible présente, rien ne bouge", () =>
        {
            using var d = new Dir();
            var ws = d.Workspace(new Clock());
            AddObject(ws, "id-a", "Annuaire");
            ws.Backup(BackupReasons.Manual, "ann");
            var backups = d.BackupNames().Length;
            var backup = Directory.GetFiles(d.Backups).Order(StringComparer.Ordinal).First();
            void Truncate(string f) { var b = File.ReadAllBytes(f); File.Delete(f); File.WriteAllBytes(f + ".tmp", b[..(b.Length / 2)]); }
            Truncate(d.Repository); Truncate(backup); Truncate(d.Journal);
            File.WriteAllText(System.IO.Path.Combine(d.Path, "code-installation.txt.tmp"), "ABCD");
            File.WriteAllText(System.IO.Path.Combine(d.Path, "inconnu.bin.tmp"), "x");
            Directory.CreateDirectory(System.IO.Path.Combine(d.Path, "cles"));
            File.WriteAllText(System.IO.Path.Combine(d.Path, "cles", "aleatoire.tmp"), "<key");
            File.WriteAllText(System.IO.Path.Combine(d.Path, "utilisateurs.json"), "[]");
            File.WriteAllText(System.IO.Path.Combine(d.Path, "utilisateurs.json.tmp"), "[{\"login\":\"x\"}]");
            var r = AtomicFile.RecoverInterrupted(d.Path);
            Equal(0, r.Restored.Count, "rien de rétabli : " + string.Join(", ", r.Restored));
            Equal(string.Join(",", new[] { "code-installation.txt.tmp", "inconnu.bin.tmp", "journal.jsonl.tmp", "referentiel.json.tmp", System.IO.Path.GetFileName(backup) + ".tmp" }.Order(StringComparer.Ordinal)),
                string.Join(",", r.Refused.Select(System.IO.Path.GetFileName).Order(StringComparer.Ordinal)), "les temporaires incomplets ou inconnus sont signalés");
            True(r.Refused.All(File.Exists), "et laissés sur le disque");
            True(!File.Exists(d.Repository) && !File.Exists(backup), "aucune cible fabriquée");
            Equal("[]", File.ReadAllText(System.IO.Path.Combine(d.Path, "utilisateurs.json")), "cible présente : intacte");
            True(File.Exists(System.IO.Path.Combine(d.Path, "cles", "aleatoire.tmp")), "les clés ne sont pas touchées");
        });

        Test("W9 : la bannière du mode portable dit de couper l'outil avant de retirer une clé FAT32 ou exFAT, et seulement alors", () =>
        {
            foreach (var fs in new[] { "FAT32", "exFAT", "EXFAT" })
                True(Portable.Banner("http://127.0.0.1:5080/", "D:\\donnees", fs).Contains($"Disque en {fs} : arrêtez l'outil avant de retirer la clé."), fs);
            foreach (var fs in new[] { "NTFS", "ext4", null })
                True(!Portable.Banner("http://127.0.0.1:5080/", "D:\\donnees", fs).Contains("retirer la clé"), fs ?? "inconnu");
            True(Portable.FileSystemOf(System.IO.Path.GetTempPath()) is { Length: > 0 }, "le système de fichiers se lit");
        });
    }
}
