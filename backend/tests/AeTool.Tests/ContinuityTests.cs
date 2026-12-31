using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using AeTool.Api;
using AeTool.Api.Auth;
using AeTool.Api.Storage;
using AeTool.Application.Continuity;
using AeTool.Core;
using Roles = AeTool.Api.Auth.Roles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>Décision 043 : coupure pendant un enregistrement, retour d'un ancien dossier avec son ancien trousseau, reprise sur la machine.</summary>
public static class ContinuityTests
{
    /// <summary>Un poste fictif : dossier de données, trousseau, repères. Tout se photographie et se remet.</summary>
    private sealed class Post : IDisposable
    {
        private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "ae-suite-" + Guid.NewGuid().ToString("N"));
        public string Data => Path.Combine(Root, "donnees");
        public string Keys => Path.Combine(Root, "cles");
        public string Marks => Path.Combine(Root, "reperes");
        public string File => Path.Combine(Data, ProtectedStore.FileName);
        private int _copies;

        public Post(bool init = true)
        {
            foreach (var d in new[] { Data, Keys, Marks }) Folder(d);
            if (!init) return;
            Open(true);
            Users().Write(list =>
            {
                list.Add(new() { Id = "a", Login = "admin", DisplayName = "Admin", Role = Roles.Administrator, PasswordHash = "exemple" });
                list.Add(new() { Id = "b", Login = "ex.admin", DisplayName = "Ancien", Role = Roles.Administrator, PasswordHash = "exemple" });
                return 0;
            });
        }

        public static void Folder(string path)
        {
            if (OperatingSystem.IsWindows()) Directory.CreateDirectory(path); else Directory.CreateDirectory(path, Private);
        }

        public IConfiguration Config(params (string Key, string Value)[] more)
        {
            var values = new Dictionary<string, string?> { ["DataPath"] = File, ["Storage:KeyDirectory"] = Keys, [LastKnownState.Setting] = Marks };
            foreach (var (k, v) in more) values[k] = v;
            return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        }

        public string[] Args => [$"--DataPath={File}", $"--Storage:KeyDirectory={Keys}", $"--{LastKnownState.Setting}={Marks}", "--urls=http://127.0.0.1:0", "--Http:Autoriser=true", "--environment=Production"];

        public (IRepositoryStore Store, DataPaths Paths) Open(bool init = false)
        {
            var paths = new DataPaths(File);
            return (ProtectedStore.Open(paths, Config(("Storage:InitializeProtected", init.ToString()))), paths);
        }

        public JsonUserStore Users() { var (_, paths) = Open(); return new(paths.File("utilisateurs.json"), paths.Files); }

        public void Add(string id)
        {
            var store = Open().Store;
            var repo = store.Load();
            repo.Objects[id] = new ArchObject { Id = id, TypeKey = "application", Name = id };
            store.Save(repo);
        }

        public bool Has(string id) => Open().Store.Load().Objects.ContainsKey(id);

        /// <summary>Photographie un ou plusieurs dossiers ; <see cref="Put"/> les remet à l'octet près.</summary>
        public string Photo(params string[] folders)
        {
            var copy = Path.Combine(Root, "copie-" + ++_copies);
            foreach (var f in folders) Copy(f, Path.Combine(copy, Path.GetFileName(f)));
            return copy;
        }

        public void Put(string copy)
        {
            foreach (var f in Directory.GetDirectories(copy))
            {
                var target = Path.Combine(Root, Path.GetFileName(f));
                Directory.Delete(target, true);
                Copy(f, target);
            }
        }

        public static void Copy(string from, string to)
        {
            Folder(to);
            foreach (var f in Directory.GetFiles(from)) System.IO.File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
            foreach (var d in Directory.GetDirectories(from)) Copy(d, Path.Combine(to, Path.GetFileName(d)));
        }

        public string Print() => string.Join('\n', new[] { Data, Keys }.SelectMany(d => Directory.GetFiles(d, "*", SearchOption.AllDirectories)).Order(StringComparer.Ordinal)
            .Select(f => Path.GetRelativePath(Root, f) + ' ' + Convert.ToHexString(SHA256.HashData(System.IO.File.ReadAllBytes(f)))));

        public (int Code, string Text) Resume(params (string, string)[] options)
        {
            var lines = new List<string>();
            var code = StateResume.Run(Config(options), new DataPaths(File), lines.Add);
            return (code, string.Join('\n', lines));
        }

        public string Mark => Directory.GetFiles(Marks, "*.json").Single();

        public void Dispose() { try { Directory.Delete(Root, true); } catch (IOException) { /* sans conséquence */ } }
    }

    private sealed class Silent : IAuditLog { public void Record(string user, string action, string? targetId = null, string? detail = null) { } }

    private static void Closed(Post post, Continuity why, string message = "retour en arrière")
    {
        var before = post.Print();
        try { post.Open(); }
        catch (ContinuityException e) { Equal(why, e.Found, message); Equal(before, post.Print(), "aucun octet modifié"); return; }
        throw new Exception(message + " : l'outil aurait dû rester fermé.");
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void WindowsPermissions()
    {
        // SID nul : aucune autorisation accordée à un utilisateur du poste.
        var rule = new System.Security.AccessControl.FileSystemAccessRule(
            new System.Security.Principal.SecurityIdentifier("S-1-0-0"),
            System.Security.AccessControl.FileSystemRights.Read,
            System.Security.AccessControl.AccessControlType.Allow);
        using var post = new Post();
        foreach (var name in new[] { post.Data, post.Keys, post.Marks, post.File, post.Mark, post.Mark + ".tmp", post.Mark + ".lock" })
        {
            if (!Directory.Exists(name) && !File.Exists(name)) File.WriteAllText(name, "");
            void Set(bool add)
            {
                System.Security.AccessControl.FileSystemSecurity acl = Directory.Exists(name)
                    ? new DirectoryInfo(name).GetAccessControl() : new FileInfo(name).GetAccessControl();
                if (add) acl.AddAccessRule(rule); else acl.RemoveAccessRuleSpecific(rule);
                if (acl is System.Security.AccessControl.DirectorySecurity d) new DirectoryInfo(name).SetAccessControl(d);
                else new FileInfo(name).SetAccessControl((System.Security.AccessControl.FileSecurity)acl);
            }
            var before = post.Print();
            Set(true);
            try { post.Open(); throw new Exception("Droits trop larges acceptés"); }
            catch (StorageRefusedException e) { True(e.Message.Contains("accès trop larges"), e.Message); }
            Equal(before, post.Print(), "contenu préservé");
            Set(false);
            post.Open();
        }
    }

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private static void UnixPermissions()
    {
        using var post = new Post(false);
        foreach (var folder in new[] { post.Data, post.Keys, post.Marks })
        {
            var original = File.GetUnixFileMode(folder);
            var mode = original | UnixFileMode.GroupRead | UnixFileMode.OtherExecute;
            File.SetUnixFileMode(folder, mode);
            try { post.Open(true); throw new Exception("Dossier partagé accepté"); }
            catch (StorageRefusedException e) { True(e.Message.Contains("chmod 700"), e.Message); }
            Equal(mode, File.GetUnixFileMode(folder), "droits inchangés");
            True(!Directory.EnumerateFileSystemEntries(post.Data).Any() &&
                !Directory.EnumerateFileSystemEntries(post.Keys).Any(), "aucune initialisation");
            File.SetUnixFileMode(folder, original);
        }
        post.Open(true);
        var target = Path.Combine(post.Root, "absent");
        File.CreateSymbolicLink(post.Mark + ".lock", target);
        try { post.Open(); throw new Exception("Lien de verrou accepté"); }
        catch (StorageRefusedException e) { True(e.Message.Contains("verrou"), e.Message); }
        True(!File.Exists(target), "cible inchangée");
    }

    public static void Run()
    {
        Console.WriteLine("Continuité : coupure, retour en arrière, reprise");

        if (OperatingSystem.IsWindows())
            Test("S3 Windows : un droit tiers empêche la réouverture", WindowsPermissions);
        else
            Test("S3 Unix : les dossiers privés et le verrou sont vérifiés avant écriture", UnixPermissions);

        Test("Coupure pendant un enregistrement : à chaque point l'outil rouvre, avec l'ancien ou le nouvel état entier", () =>
        {
            using var post = new Post();
            post.Add("avant");
            var a = post.Photo(post.Data, post.Keys, post.Marks);
            post.Add("apres");
            var b = post.Photo(post.Data, post.Keys, post.Marks);
            var temporary = post.File + ".tmp";
            string From(string copy, string folder) => Path.Combine(copy, folder);
            void State(string data, string keys, string marks, bool tmp)
            {
                post.Put(a);
                foreach (var (copy, name, to) in new[] { (data, "donnees", post.Data), (keys, "cles", post.Keys), (marks, "reperes", post.Marks) })
                { Directory.Delete(to, true); Post.Copy(From(copy, name), to); }
                if (tmp) File.Copy(Path.Combine(From(b, "donnees"), ProtectedStore.FileName), temporary, true);
            }
            State(a, a, a, true);
            True(!post.Has("apres") && post.Has("avant"), "temporaire seul : l'ancien état");
            State(a, b, a, true);
            True(post.Has("apres"), "inventaire écrit, fichier pas encore remplacé : l'enregistrement s'achève");
            True(!File.Exists(temporary), "temporaire repris");
            State(b, b, a, false);
            True(post.Has("apres"), "fichier remplacé, repère en retard : pas d'alerte");
            post.Add("suite");
            True(post.Has("suite"), "le travail continue");
            // Un temporaire qui n'est pas celui de l'inventaire n'est jamais repris.
            State(a, b, a, true);
            File.WriteAllText(temporary, "autre");
            try { post.Open(); throw new Exception("Temporaire étranger accepté"); } catch (InvalidDataException) { }
            True(File.Exists(temporary), "conservé pour l'examen");
        });

        Test("Coupure pendant une suppression : elle s'achève, et le fichier peut être recréé", () =>
        {
            using var post = new Post();
            var note = Path.Combine(post.Data, "essai.json");
            post.Open().Paths.Files.Write(note, "{}"u8.ToArray());
            var before = post.Photo(post.Data);
            post.Open().Paths.Files.Delete(note);
            post.Put(before);
            var files = post.Open().Paths.Files;
            True(!File.Exists(note), "suppression achevée");
            files.Write(note, "[]"u8.ToArray());
            Equal("[]", post.Open().Paths.Files.Text(note));
        });

        Test("Remplacement impossible : l'enregistrement échoue, l'état d'avant se rouvre et l'écriture suivante passe", () =>
        {
            using var post = new Post();
            var (store, paths) = post.Open();
            var target = Path.Combine(post.Data, "essai.json");
            Directory.CreateDirectory(target);
            try { paths.Files.Write(target, "{}"u8.ToArray()); throw new Exception("Écriture acceptée"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            Directory.Delete(target);
            File.Delete(target + ".tmp");
            post.Open();
            paths.Files.Write(target, "{}"u8.ToArray());
            Equal("{}", post.Open().Paths.Files.Text(target));
        });

        Test("Ancien dossier et ancien trousseau remis ensemble : fermé, même en retard d'un seul enregistrement, fichiers intacts", () =>
        {
            using var post = new Post();
            post.Add("avant");
            var old = post.Photo(post.Data, post.Keys);
            post.Add("apres");
            var recent = post.Photo(post.Data, post.Keys);
            post.Put(old);
            Closed(post, Continuity.Behind);
            var (code, text) = post.Resume();
            Equal(StateResume.ReasonNeeded, code, "sans raison");
            True(text.Contains("ne fait pas suite") && text.Contains("restauration") && !text.Contains(post.Root) && !text.Contains("attaque"), text);
            Closed(post, Continuity.Behind, "la commande seule ne change rien");
            // L'état récent retrouvé : aucune commande.
            post.Put(recent);
            True(post.Has("apres"), "état récent accepté");
        });

        Test("Reprise : raison et administrateur exigés, un seul accès rendu, second retour encore vu, trace gardée", () =>
        {
            using var post = new Post();
            post.Add("avant");
            Directory.CreateDirectory(Path.Combine(post.Keys, KeyStorage.DirectoryName));
            File.WriteAllText(Path.Combine(post.Keys, KeyStorage.DirectoryName, "key-session.xml"), "<fictif/>");
            var old = post.Photo(post.Data, post.Keys);
            post.Users().Write(list => { list.Single(u => u.Login == "ex.admin").Disabled = true; return 0; });
            post.Add("apres");
            var recent = post.Photo(post.Data, post.Keys);
            post.Put(old);

            Equal(StateResume.StillClosed, post.Resume(("Raison", ResumeReasons.Unknown)).Code, "je ne sais pas");
            Closed(post, Continuity.Behind, "inexpliqué");
            Equal(StateResume.ReasonNeeded, post.Resume(("Raison", "autre")).Code, "raison hors liste");
            Equal(StateResume.ReasonNeeded, post.Resume(("Raison", "restauration")).Code, "administrateur manquant");
            Equal(StateResume.ReasonNeeded, post.Resume(("Raison", "restauration"), ("Administrateur", "inconnu")).Code, "administrateur inconnu");
            Closed(post, Continuity.Behind, "refus sans effet");

            var (code, text) = post.Resume(("Raison", "restauration"), ("Administrateur", "Admin"));
            Equal(StateResume.Done, code, text);
            var users = post.Users().All();
            var admin = users.Single(u => u.Login == "admin");
            True(!admin.AwaitingReview && admin.MustChangePassword && admin.PasswordHash != "exemple", "nouveau mot de passe");
            True(users.Single(u => u.Login == "ex.admin").AwaitingReview, "l'accès revenu attend");
            True(!Directory.Exists(Path.Combine(post.Keys, KeyStorage.DirectoryName)) && Directory.GetDirectories(post.Keys, "cles-ecartees-*").Length == 1, "sessions d'avant refusées, clés gardées");
            var entry = post.Open().Store.Load().Journal.Single(e => e.Action == "État du dossier repris");
            True(entry.Detail!.Contains("remise volontairement"), entry.Detail);
            True(!post.Has("apres"), "état ancien ouvert");
            var mark = File.ReadAllText(post.Mark);
            foreach (var secret in new[] { "admin", "avant", post.Root }) True(!mark.Contains(secret), "le repère ne dit rien du SI : " + secret);
            Equal(2, JsonSerializer.Deserialize<Witness>(mark)!.Resumes.Count, "réponse sans explication, puis levée");

            post.Put(recent);
            Closed(post, Continuity.Behind, "l'état écarté ne revient pas seul");
            post.Put(old);
            Closed(post, Continuity.Behind, "second retour");
            Equal(2, JsonSerializer.Deserialize<Witness>(File.ReadAllText(post.Mark))!.Resumes.Count, "traces gardées");
        });

        Test("Reprise interrompue avant la fin : l'outil reste fermé et la commande se relance", () =>
        {
            using var post = new Post();
            var old = post.Photo(post.Data, post.Keys);
            post.Add("apres");
            post.Put(old);
            var marks = post.Photo(post.Marks);
            Equal(StateResume.Done, post.Resume(("Raison", "panne"), ("Administrateur", "admin")).Code);
            post.Put(marks); // le repère n'a pas été écrit
            Closed(post, Continuity.Behind);
            Equal(StateResume.Done, post.Resume(("Raison", "panne"), ("Administrateur", "admin")).Code, "relancée");
            True(post.Open().Paths.Files.ReviewNewAccounts, "revue exigée ensuite");

            // Relancée autrement, sans administrateur : la revue commencée reste due.
            using var other = new Post();
            File.Delete(other.Mark);
            var none = other.Photo(other.Marks);
            Equal(StateResume.Done, other.Resume(("Raison", "panne"), ("Administrateur", "admin")).Code);
            other.Users().Write(_ => 0);
            other.Put(none);
            Equal(StateResume.Done, other.Resume(("Raison", "copie")).Code);
            True(other.Open().Paths.Files.ReviewNewAccounts, "marque gardée");
        });

        Test("Repère effacé, illisible ou modifiable par d'autres : confirmation sur la machine, jamais de recréation muette", () =>
        {
            using var post = new Post();
            post.Add("x");
            File.Delete(post.Mark);
            Closed(post, Continuity.NoWitness);
            True(Directory.GetFiles(post.Marks, "*.json").Length == 0, "non recréé");
            Equal(StateResume.ReasonNeeded, post.Resume(("Raison", "restauration")).Code, "restauration : administrateur exigé");
            Equal(StateResume.Done, post.Resume(("Raison", "nouveau-poste")).Code, "une action suffit");
            True(post.Has("x") && post.Users().All().All(u => !u.AwaitingReview), "comptes inchangés");
            Equal(StateResume.Done, post.Resume().Code, "rien à reprendre");

            File.WriteAllText(post.Mark, "{");
            Closed(post, Continuity.Unreadable);
            Equal(StateResume.ReasonNeeded, post.Resume(("Raison", "nouveau-poste")).Code, "repère abîmé : administrateur exigé");
            Equal(StateResume.Done, post.Resume(("Raison", "panne"), ("Administrateur", "admin")).Code);
            True(Directory.GetFiles(post.Marks, "*.ecarte-*").Length == 1, "repère illisible gardé");
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(post.Mark, File.GetUnixFileMode(post.Mark) | UnixFileMode.OtherWrite);
                Closed(post, Continuity.Unreadable, "droits trop larges");
            }
        });

        Test("Copie utilisée ailleurs : l'original n'est jamais suspect ; poursuivie puis rapportée, elle est la suite ; sinon fermé", () =>
        {
            using var post = new Post();
            using var other = new Post(false);
            post.Add("base");
            foreach (var (from, to) in new[] { (post.Data, other.Data), (post.Keys, other.Keys) }) { Directory.Delete(to, true); Post.Copy(from, to); }
            Closed(other, Continuity.NoWitness);
            Equal(StateResume.Done, other.Resume(("Raison", "copie")).Code);
            other.Add("ailleurs"); other.Add("encore");
            True(post.Has("base"), "original");
            var original = post.Photo(post.Data, post.Keys, post.Marks);
            void Bring() { foreach (var (from, to) in new[] { (other.Data, post.Data), (other.Keys, post.Keys) }) { Directory.Delete(to, true); Post.Copy(from, to); } }
            Bring();
            True(post.Has("encore"), "la copie poursuivie est la suite");
            var marks = post.Photo(post.Marks);
            post.Add("retour");
            post.Put(marks);
            True(post.Has("retour"), "coupure au premier enregistrement après le retour : pas d'alerte");
            post.Put(original);
            post.Add("divergence");
            Bring();
            Closed(post, Continuity.Behind, "l'original avait continué");
        });

        Test("Dossier jamais suivi, version antérieure et repère qui ne s'écrit plus", () =>
        {
            Equal(Continuity.FirstTracking, ContinuityRule.Judge(null, null, false), "mise à jour sans blocage");
            Equal(Continuity.Behind, ContinuityRule.Judge(null, new("p", "e", default, []), false), "suivi effacé par une version antérieure");
            // Repère bloqué pendant deux enregistrements : le dossier reste reconnu, puis le repère rattrape.
            var t1 = ContinuityRule.Next(null, "p", null, default);
            var t2 = ContinuityRule.Next(t1, "p", t1.State, default);
            var t3 = ContinuityRule.Next(t2, "p", t1.State, default);
            Equal(Continuity.Follows, ContinuityRule.Judge(t3, new("p", t1.State, default, []), false), "repère en retard");
            Equal(Continuity.Behind, ContinuityRule.Judge(t2, new("p", ContinuityRule.Next(t3, "p", t1.State, default).State, default, []), false));

            // Dossier d'avant ce suivi : coupure entre l'inventaire et le premier repère, puis disque plein.
            using (var update = new Post())
            {
                File.Delete(update.Mark);
                var provider = Microsoft.AspNetCore.DataProtection.DataProtectionProvider.Create(new DirectoryInfo(update.Keys), b => { b.SetApplicationName("ae-tool-storage-v1"); b.DisableAutomaticKeyGeneration(); });
                var protector = provider.CreateProtector("inventory-v1");
                var file = Path.Combine(update.Keys, "inventory.ae");
                void Edit(Action<System.Text.Json.Nodes.JsonObject> change)
                {
                    var json = System.Text.Json.Nodes.JsonNode.Parse(protector.Unprotect(File.ReadAllBytes(file)))!.AsObject();
                    change(json);
                    File.WriteAllBytes(file, protector.Protect(System.Text.Encoding.UTF8.GetBytes(json.ToJsonString())));
                }
                Edit(j => j["Track"]!["Pending"] = true);
                update.Open();
                True(File.Exists(update.Mark), "suivi repris après la coupure");
                // Coupure juste après le premier repère : la marque s'efface dès qu'il est reconnu.
                Edit(j => j["Track"]!["Pending"] = true);
                update.Open();
                File.Delete(update.Mark);
                Closed(update, Continuity.NoWitness, "fenêtre refermée");
                Edit(j => j.Remove("Track"));
                // Le nom du repère est connu : un dossier à la place de son temporaire l'empêche de s'écrire.
                var blocker = Path.Combine(update.Marks, Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(OperatingSystem.IsWindows() ? update.Data.ToUpperInvariant() : update.Data)))[..32].ToLowerInvariant() + ".json.tmp");
                Directory.CreateDirectory(blocker);
                try { update.Open(); throw new Exception("Premier repère non écrit"); } catch (StorageRefusedException e) { True(e.Message.Contains("espace disque"), e.Message); }
                Directory.Delete(blocker);
                update.Open();
            }

            using var post = new Post();
            var (store, paths) = post.Open();
            var blocked = post.Mark + ".tmp";
            Directory.CreateDirectory(blocked);
            store.Save(store.Load());
            True(paths.Files.WitnessLate, "retard signalé");
            post.Open();
            Directory.Delete(blocked);
            store.Save(store.Load());
            True(!paths.Files.WitnessLate, "rattrapé");
            post.Open();
        });

        Test("Transfert : cible suivie, source fermée refusée sans être modifiée", () =>
        {
            using var post = new Post();
            using var target = new Post(false);
            var old = post.Photo(post.Data, post.Keys);
            post.Add("x");
            IConfiguration Move() => target.Config(("Source", post.File), ("SourceStorage:KeyDirectory", post.Keys), (LastKnownState.Setting, post.Marks));
            var recent = post.Photo(post.Data, post.Keys);
            post.Put(old);
            var before = post.Print();
            try { StorageTransfer.Run(Move()); throw new Exception("Transfert d'un ancien état"); } catch (ContinuityException) { }
            Equal(before, post.Print(), "source intacte");
            post.Put(recent);
            StorageTransfer.Run(Move());
            Equal(2, Directory.GetFiles(post.Marks, "*.json").Length, "la cible a son repère");

            // Vers une place déjà suivie : la suite passe, un ancien état non.
            using var renewed = new Post(false);
            using var aside = new Post(false);
            void Shift(string copy)
            {
                foreach (var (name, to) in new[] { ("donnees", aside.Data), ("cles", aside.Keys) }) { Directory.Delete(to, true); Post.Copy(Path.Combine(copy, name), to); }
                foreach (var d in new[] { post.Data, renewed.Keys }) { Directory.Delete(d, true); Post.Folder(d); }
            }
            IConfiguration Back() => post.Config(("Source", aside.File), ("SourceStorage:KeyDirectory", aside.Keys), ("Storage:KeyDirectory", renewed.Keys));
            void Declare() => Equal(StateResume.Done, StateResume.Run(aside.Config((LastKnownState.Setting, post.Marks), ("Raison", "copie")), new DataPaths(aside.File), _ => { }));
            Shift(old); Declare();
            try { StorageTransfer.Run(Back()); throw new Exception("Ancien état accepté par transfert"); }
            catch (ContinuityException e) { True(e.Target, "destination déjà suivie"); }
            File.Delete(Directory.GetFiles(post.Marks, "*.json").Single(f => f == Mark(aside)));
            Shift(recent); Declare();
            StorageTransfer.Run(Back());
            True(ProtectedStore.Open(new DataPaths(post.File), Back()).Load().Objects.ContainsKey("x"), "renouvellement à la même place");

            string Mark(Post p) => Path.Combine(post.Marks, Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(OperatingSystem.IsWindows() ? p.Data.ToUpperInvariant() : p.Data)))[..32].ToLowerInvariant() + ".json");
        });

        Test("Repère refusé dans le dossier de données ou le trousseau, un seul processus par dossier", () =>
        {
            using var post = new Post();
            if (!OperatingSystem.IsWindows())
            {
                using var shared = new Post(false);
                File.SetUnixFileMode(shared.Marks, File.GetUnixFileMode(shared.Marks) | UnixFileMode.GroupWrite);
                try { shared.Open(true); throw new Exception("Dossier du repère partagé accepté"); } catch (StorageRefusedException e) { True(e.Message.Contains("chmod 700"), e.Message); }
            }
            foreach (var inside in new[] { post.Data, Path.Combine(post.Keys, "reperes") })
                try { ProtectedStore.Open(new DataPaths(post.File), post.Config((LastKnownState.Setting, inside))); throw new Exception("Accepté : " + inside); }
                catch (InvalidOperationException e) when (e is not ContinuityException) { }
            var app = AppHost.Build([.. post.Args, "--Auth:Mode=local"]);
            app.StartAsync().GetAwaiter().GetResult();
            try { post.Resume(); throw new Exception("Reprise pendant que l'outil tourne"); } catch (InvalidOperationException e) { True(e.Message.Contains("déjà ouvert"), e.Message); }
            app.StopAsync().GetAwaiter().GetResult();
            Equal(StateResume.Done, post.Resume().Code, "verrou rendu à l'arrêt");
        });

        Test("Page de fermeture : toute adresse et toute méthode répondent 503, sans date, chemin, compte ni cookie", () =>
        {
            using var post = new Post();
            var app = ClosedHost.Build(post.Args);
            app.StartAsync().GetAwaiter().GetResult();
            try
            {
                var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
                using var http = new HttpClient { BaseAddress = new Uri(address) };
                foreach (var (method, path) in new[] { ("GET", "/"), ("GET", "/projets/x"), ("GET", "/api/health"), ("GET", "/api/objects"), ("GET", "/api/export/json"), ("POST", "/api/auth/login"), ("PUT", "/api/users/a"), ("DELETE", "/api/objects/a") })
                {
                    var r = http.Send(new HttpRequestMessage(new HttpMethod(method), path));
                    var body = r.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode, method + " " + path);
                    True(!r.Headers.Contains("Set-Cookie") && !body.Contains(post.Root) && !body.Contains("admin") && !body.Contains("202"), body);
                }
            }
            finally { app.StopAsync().GetAwaiter().GetResult(); }
        });

        Test("Annuaire Microsoft après une reprise : un compte recréé à la connexion attend sa revue, même désigné dans la configuration", () =>
        {
            using var post = new Post();
            var settings = AuthSettings.Load(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:Mode"] = "entra", ["Auth:Entra:TenantId"] = "11111111-1111-1111-1111-111111111111", ["Auth:Entra:ClientId"] = "client", ["Auth:Entra:ClientSecret"] = "fictif",
                ["Auth:Entra:CreationAutomatique"] = "true", ["Auth:Entra:Administrators:0"] = "chef@exemple.test",
            }).Build(), false);
            Result<UserAccount> Enter(string login)
            {
                var (_, paths) = post.Open();
                return new AuthService(new JsonUserStore(paths.File("utilisateurs.json"), paths.Files), new SetupCode("x", _ => { }, true), new Silent(), settings, TimeProvider.System, paths)
                    .SignInEntra(new EntraProfile(login, login, "id-" + login));
            }
            True(Enter("neuf@exemple.test").Ok, "avant toute reprise");
            var old = post.Photo(post.Data, post.Keys);
            post.Add("x");
            post.Put(old);
            Equal(StateResume.Done, post.Resume(("Raison", "restauration"), ("Administrateur", "admin")).Code);
            using (var other = new Post())
            {
                var before = other.Photo(other.Data, other.Keys);
                other.Add("x");
                other.Put(before);
                Equal(StateResume.ReasonNeeded, other.Resume(("Raison", "restauration"), ("Administrateur", "admin"), ("Auth:Mode", "entra")).Code, "compte local en mode annuaire");
                Closed(other, Continuity.Behind, "refus sans effet");
            }
            foreach (var login in new[] { "parti@exemple.test", "chef@exemple.test" }) True(!Enter(login).Ok, login);
            Equal(2, post.Users().All().Count(u => u.AwaitingReview && u.Login.EndsWith("@exemple.test") && u.Login != "neuf@exemple.test"), "visibles pour la revue");
        });

        Test("Compte à revoir : ni connexion ni session, confirmé un par un, le dernier administrateur revu ne se retire pas", () =>
        {
            using var rig = new WorkflowApiTests.Rig();
            var store = rig.Server.Services.GetRequiredService<IUserStore>();
            Equal(HttpStatusCode.OK, rig.Validator.Get("/api/objects").StatusCode, "avant");
            store.Write(list => { foreach (var u in list.Where(u => u.Login != "admin")) u.AwaitingReview = true; return 0; });
            Equal(HttpStatusCode.Unauthorized, rig.Validator.Get("/api/objects").StatusCode, "session coupée");
            var again = new WorkflowApiTests.Client(rig.Server);
            Equal(HttpStatusCode.Unauthorized, again.Post("/api/auth/login", new { login = "vera", password = "Utilisateur-2024!" }).StatusCode, "connexion refusée");
            Equal(3, rig.Admin.GetJson("/api/auth/session").GetProperty("comptesARevoir").GetInt32());
            var rows = rig.Admin.GetJson("/api/users").EnumerateArray().ToList();
            var vera = rows.Single(u => u.GetProperty("login").GetString() == "vera").GetProperty("id").GetString();
            var admin = rows.Single(u => u.GetProperty("login").GetString() == "admin").GetProperty("id").GetString();
            Equal(HttpStatusCode.OK, rig.Admin.Post($"/api/users/{vera}/confirmer").StatusCode);
            var paul = rows.Single(u => u.GetProperty("login").GetString() == "paul").GetProperty("id").GetString();
            Equal(HttpStatusCode.OK, rig.Admin.Put("/api/users/" + paul, new { name = "paul", role = "contributeur", disabled = true }).StatusCode);
            Equal(1, rig.Admin.GetJson("/api/auth/session").GetProperty("comptesARevoir").GetInt32(), "désactiver vaut revue");
            Equal(HttpStatusCode.Conflict, rig.Admin.Post($"/api/users/{vera}/confirmer").StatusCode, "déjà revu");
            Equal(HttpStatusCode.OK, again.Post("/api/auth/login", new { login = "vera", password = "Utilisateur-2024!" }).StatusCode, "accès rendu");
            Equal(HttpStatusCode.Forbidden, again.Post($"/api/users/{admin}/confirmer").StatusCode, "réservé à l'administrateur");
            store.Write(list => { var u = list.Single(x => x.Login == "vera"); (u.Role, u.AwaitingReview) = (Roles.Administrator, true); return 0; });
            Equal(HttpStatusCode.Conflict, rig.Admin.Put("/api/users/" + admin, new { name = "Administrateur", role = "lecteur", disabled = false }).StatusCode, "un compte à revoir ne compte pas");
        });
    }
}
