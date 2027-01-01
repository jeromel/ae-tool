using AeTool.Application.Decisions;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using AeTool.Api.Storage;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>033, lot 1a : le registre des décisions. Les règles du cœur (§3), puis les rouges de la fermeture, de la concurrence et de la garde (Conséquences).</summary>
public static class DecisionTests
{
    private static readonly DateOnly Today = new(2026, 12, 12);
    private static readonly DateTime Now = new(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);
    private const string Csit = "id-b20d5caa5f315ca7962cf6ca7722eca0", Hydrovision = "id-477097e44fed5cccb5a4a8f655e2338b";

    private static Repository Hydreane(string dir)
    {
        var repo = new Repository();
        using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"))) ArchimateExchange.Import(s, repo);
        return repo;
    }

    private static DecisionInput Transitional(string subject = "Envoi des courriels", string? target = "La Messagerie collaborative.") =>
        new(Subject: subject, Choice: "Par le relais interne.", Nature: DecisionNatures.Transitional, Target: target, Links: new() { Csit });

    private static T Refused<T>(Func<T> action, string? field, string what)
    {
        try { action(); }
        catch (DecisionRefusedException e)
        {
            if (field is not null) Equal(field, e.Field, what + " : " + e.Message);
            return default!;
        }
        throw new Exception(what + " : accepté à tort");
    }

    private static string Snapshot(Repository r) => JsonSerializer.Serialize(r.Decisions) + "|" + r.Journal.Count;

    private sealed class MemoryReader(params DecisionCandidate[] rows) : IDecisionReader
    {
        public IReadOnlyList<DecisionCandidate> Read(DateOnly today, string? query, string? objectId) => rows;
    }

    private sealed class CountingStore(Repository repo) : IRepositoryStore
    {
        public int Saves, BackupsMade;
        public Repository Load() => repo;
        public List<BackupInfo> Backups() => [];
        public BackupInfo Backup(Repository repository, string reason, DateTime now)
        {
            BackupsMade++;
            return new("test", reason, now, 0);
        }
        public void Save(Repository repository)
        {
            Saves++;
            throw new IOException("échec simulé");
        }
        public void SaveJournal(Repository repository) => throw new NotSupportedException();
        public string? BackupPath(string? name) => throw new NotSupportedException();
        public Repository ReadBackup(string path) => throw new NotSupportedException();
    }

    public static void Run()
    {
        Console.WriteLine("Registre des décisions (033, lot 1a)");
        Test("Maintenance 3 : seule une citation existante peut garder un avis remplacé", () =>
        {
            var opinion = new ArchitectureOpinion("avis", "projet", null, new(), 1, "rendu", "anne", []);
            Equal("projet", opinion.ProjectForCitation(true));
            var previous = opinion with { Status = "remplace" };
            Equal(null, previous.ProjectForCitation(true));
            Equal("projet", previous.ProjectForCitation(false));
            Equal(null, (opinion with { Status = "brouillon" }).ProjectForCitation(false));
        });

        Test("Maintenance 3 : acter vérifie la version avant l’attestation et restaure le registre sur panne", () =>
        {
            var repo = new Repository();
            var d = DecisionRegister.Create(repo, new DecisionInput("Choix", "Solution", DecisionNatures.Target),
                DecisionStatuses.Reported, false, "paul", Now, null);
            var store = new CountingStore(repo);
            var ws = new AeTool.Api.Workspace(store, new FixedClock(Now));
            var before = Snapshot(repo);
            ActDecision.Result? Act(string id, int version, bool attested) =>
                ActDecision.Execute(ws, id, version, attested, true, "anne", "commentaire privé");
            Equal(null, Act("absente", d.Version, false));
            try { Act(d.Id, d.Version + 1, false); throw new Exception("conflit attendu"); }
            catch (DecisionConflictException e) { Equal(d.Version, e.Current); }
            Refused(() => Act(d.Id, d.Version, false), "attestation", "refus sans attestation");
            Equal(0, store.Saves, "aucune écriture pour les refus");
            Equal(before, Snapshot(repo), "aucun effet avant la sauvegarde");
            try { Act(d.Id, d.Version, true); throw new Exception("panne attendue"); }
            catch (IOException) { }
            Equal(1, store.Saves, "une seule tentative");
            Equal(before, ws.ReadCurrent((current, _) => Snapshot(current)), "version, suivi, historique et journal restaurés");
        });

        Test("A2 : les rejeux ne déclenchent aucune écriture et un échec de sauvegarde laisse la version initiale en mémoire", () =>
        {
            var repo = new Repository();
            var input = new DecisionInput("Choix", "Solution", DecisionNatures.Target);
            var d = DecisionRegister.Create(repo, input, DecisionStatuses.Reported, false, "paul", Now, "rejeu");
            DecisionRegister.Flag(repo, d, "paul", Now, null);
            var before = Snapshot(repo);
            var store = new CountingStore(repo);
            var ws = new AeTool.Api.Workspace(store, TimeProvider.System);
            Equal(d.Id, ChangeDecision.Create(ws, input, d.Status, false, "paul", "rejeu").Id, "jeton rejoué");
            foreach (var request in new ChangeDecision.Change[] { new ChangeDecision.Flag(null), new ChangeDecision.Correct(input, null) })
                Equal(d.Version, ChangeDecision.Execute(ws, d.Id, d.Version, "paul", request)!.Version, "version inchangée");
            Equal(0, store.BackupsMade, "aucune sauvegarde quotidienne");
            Equal(0, store.Saves, "aucune écriture");
            try
            {
                ChangeDecision.Execute(ws, d.Id, d.Version, "paul", new ChangeDecision.Correct(new(Motive: "Correction"), null));
                throw new Exception("erreur de stockage attendue");
            }
            catch (IOException) { }
            Equal(1, store.Saves, "unique tentative");
            Equal(before, ws.ReadCurrent((current, _) => Snapshot(current)), "état restauré");
        });

        foreach (var operation in new[] { "acter", "corriger" })
            Test($"A2 : panne entre journal et fichier pendant {operation}, la prochaine action reste tracée", () =>
            {
                var temp = Directory.CreateTempSubdirectory();
                try
                {
                    var path = Path.Combine(temp.FullName, "repo.json");
                    var store = new JsonFileStore(path);
                    var repo = new Repository();
                    var d = DecisionRegister.Create(repo, new("Choix", "Solution", DecisionNatures.Target),
                        DecisionStatuses.Reported, false, "paul", Now, null);
                    store.Save(repo);
                    var ws = new AeTool.Api.Workspace(store, TimeProvider.System);
                    Directory.CreateDirectory(path + ".tmp");
                    try
                    {
                        if (operation == "acter")
                            ActDecision.Execute(ws, d.Id, d.Version, true, true, "alice", "commentaire privé");
                        else
                            ChangeDecision.Execute(ws, d.Id, d.Version, "alice", new ChangeDecision.Correct(new(Motive: "Refus"), null));
                        throw new Exception("panne attendue");
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                    Directory.Delete(path + ".tmp");
                    Equal(d.Version, ws.ReadDecisionSheet(d.Id, false)!.Decision.Version, "version restaurée");
                    ChangeDecision.Execute(ws, d.Id, d.Version, "bob", new ChangeDecision.Flag(null));
                    var saved = new JsonFileStore(path).Load();
                    True(saved.Decisions[d.Id].Flagged && saved.Decisions[d.Id].Motive == null, "seul le signalement a abouti");
                    Equal(DecisionStatuses.Reported, saved.Decisions[d.Id].Status, "aucune validation enregistrée");
                    var attempt = saved.Journal.Single(j => j.User == "alice");
                    True(!JsonSerializer.Serialize(attempt).Contains("commentaire"), "commentaire absent de la trace persistée");
                    Equal(1, saved.Journal.Count(j => j.User == "bob"), "trace de la reprise");
                    Equal(saved.Journal.Count, ws.ReadCurrent((r, _) => r.Journal.Count), "journal cohérent");
                }
                finally { temp.Delete(true); }
            });

        Test("034 : la liste combine trois filtres et garde les compteurs globaux sans stockage", () =>
        {
            var line = new ListDecisions.Line("a", "Choix", "Solution", DecisionNatures.Target, DecisionStatuses.Reported,
                null, false, null, null, false, true, false, 1);
            const string confirm = DecisionRegister.Questions.ToConfirm;
            var hit = new DecisionCandidate(line, [confirm], true, true);
            var reader = new MemoryReader(hit, hit with { MatchesText = false }, hit with { MatchesObject = false },
                new DecisionCandidate(line with { Id = "b", ToConfirm = false, Status = DecisionStatuses.Track }, [], true, true));
            var result = ListDecisions.Execute(reader, Today, "choix", confirm, "objet")!;
            Equal("a", result.Decisions.Single().Id, "intersection");
            Equal(3, result.Counts[confirm], "toutes les décisions rapportées");
            Equal(0, result.Counts[DecisionRegister.Questions.ToReview], "catégorie vide");
            True(ListDecisions.Execute(new MemoryReader(), Today, null, "inconnue", null) is null, "question inconnue");
        });

        Test("034 : acter sans fichier, API ni référentiel", () =>
        {
            var current = new DecisionToEnact(DecisionStatuses.Track, DecisionNatures.Target);
            var request = new EnactmentRequest(true, false, "  motif  ");
            var target = request.Decide(current);
            True(!target.OpenFollowUp && !target.ClearClosure, "suivi facultatif");
            Equal(DecisionEnactment.Attestation + ". motif", target.HistoryComment, "motif privé");
            var temporary = request.Decide(current with { Nature = DecisionNatures.Transitional });
            True(temporary.OpenFollowUp && temporary.ClearClosure, "réouverture obligatoire");
            True(new EnactmentRequest(true, true, null).Decide(current).OpenFollowUp, "suivi demandé");
            Refused(() => request.Decide(current with { Status = DecisionStatuses.Enacted }), null, "déjà actée");
            Refused(() => new EnactmentRequest(false, true, null).Decide(current), "attestation", "sans attestation");
        });
        var dir = ExampleDatasetTests.Locate();
        if (dir is null) { Console.WriteLine("  (jeu exemples/hydreane introuvable)"); return; }

        Test("034 : fiche détachée après relecture, liens archivés et manquants, filiation et historique", () =>
        {
            var temp = Directory.CreateTempSubdirectory();
            try
            {
                var store = new JsonFileStore(Path.Combine(temp.FullName, "repo.json"));
                var repo = Hydreane(dir);
                var input = Transitional() with { Documents = "Notice | https://example.org/notice" };
                var d = DecisionRegister.Create(repo, input, DecisionStatuses.Enacted, true, "paul", Now, "jeton-fiche");
                DecisionRegister.Correct(repo, d, new DecisionInput(Motive: "Correction"), "paul", Now, "commentaire");
                var next = DecisionRegister.Create(repo, Transitional("Suite"), DecisionStatuses.Enacted, true, "anne", Now, null);
                DecisionRegister.Replace(repo, d, next.Id, null, new FollowUpFate(false, "Fin"), "anne", Now);
                repo.Objects[Csit].Archived = true;
                d.Links.Add("absent");
                store.Save(repo);
                var ws = new AeTool.Api.Workspace(store, TimeProvider.System);
                var sheet = ws.ReadDecisionSheet(d.Id, false)!;
                Equal(next.Id, sheet.Successor!.Id, "successeur");
                Equal(d.Id, ws.ReadDecisionSheet(next.Id, true)!.Predecessors.Single().Id, "prédécesseur");
                True(sheet.Links.First().Archived && !sheet.Links.Last().Exists, "liens distingués");
                True(sheet.Documents.Single().IsWeb, "notice web");
                ws.WriteDecision(r =>
                {
                    var original = r.Decisions[d.Id];
                    original.FollowUp.Open = true;
                    original.Links.Clear();
                    original.History[1].Changes!.Clear();
                    original.History[1].Comment = "autre";
                    original.History.Clear();
                    return original;
                });
                True(!sheet.Decision.FollowUp.Open && sheet.Decision.Links.Count == 2, "suivi et liens détachés");
                Equal("commentaire", sheet.Decision.History[1].Comment, "événement détaché");
                Equal("Correction", sheet.Decision.History[1].Changes!.Single().After, "correction détachée");
            }
            finally { temp.Delete(true); }
        });

        Test("034 : deux validations concurrentes de la même version, une seule écriture", () =>
        {
            var temp = Directory.CreateTempSubdirectory();
            try
            {
                var store = new JsonFileStore(Path.Combine(temp.FullName, "repo.json"));
                var repo = Hydreane(dir);
                var d = DecisionRegister.Create(repo, Transitional(), DecisionStatuses.Reported, false, "paul", Now, null);
                store.Save(repo);
                var ws = new AeTool.Api.Workspace(store, TimeProvider.System);
                var before = ws.ReadCurrent((r, _) => r.Journal.Count);
                using var start = new Barrier(2);
                bool Act(string user)
                {
                    start.SignalAndWait();
                    try
                    {
                        var result = ActDecision.Execute(ws, d.Id, d.Version, true, false, user, null);
                        Equal(d.Version + 1, result!.Version, "version actée");
                        return true;
                    }
                    catch (DecisionConflictException e)
                    {
                        Equal(d.Version + 1, e.Current, "version du conflit");
                        return false;
                    }
                }
                var other = Task.Run(() => Act("vera"));
                var first = Act("anne");
                True(first != other.GetAwaiter().GetResult(), "un succès et un conflit");
                Equal(before + 1, ws.ReadCurrent((r, _) => r.Journal.Count), "une entrée de journal");
                var saved = store.Load().Decisions[d.Id];
                Equal(DecisionStatuses.Enacted, saved.Status, "statut enregistré");
                Equal(d.Subject, saved.Subject, "sujet préservé");
                True(saved.Links.SequenceEqual(d.Links), "liens préservés");
                Equal(d.History.Count + 1, saved.History.Count, "un seul événement ajouté");
                Equal(first ? "anne" : "vera", saved.UpdatedBy, "auteur enregistré");
            }
            finally { temp.Delete(true); }
        });

        Test("consigner : quatre gestes obligatoires, le champ fautif nommé ; le statut suit le bouton ; acter demande l'attestation", () =>
        {
            var repo = Hydreane(dir);
            Refused(() => DecisionRegister.Create(repo, Transitional(subject: "  "), DecisionStatuses.Reported, false, "paul", Now, null), "subject", "sujet vide");
            Refused(() => DecisionRegister.Create(repo, Transitional() with { Choice = "" }, DecisionStatuses.Reported, false, "paul", Now, null), "choice", "choix vide");
            Refused(() => DecisionRegister.Create(repo, Transitional() with { Nature = null }, DecisionStatuses.Reported, false, "paul", Now, null), "nature", "nature sans valeur initiale");
            Refused(() => DecisionRegister.Create(repo, Transitional(target: null), DecisionStatuses.Reported, false, "paul", Now, null), "target", "transitoire sans cible");
            Refused(() => DecisionRegister.Create(repo, Transitional() with { Links = new() { "inconnu" } }, DecisionStatuses.Reported, false, "paul", Now, null), "links", "objet inconnu");
            Refused(() => DecisionRegister.Create(repo, Transitional(), DecisionStatuses.Enacted, false, "vera", Now, null), "attestation", "acter sans attestation");
            Equal(0, repo.Decisions.Count, "rien d'écrit");
            var toDefine = DecisionRegister.Create(repo, Transitional(target: null) with { TargetToDefine = true }, DecisionStatuses.Reported, false, "paul", Now, null);
            Equal(DecisionStatuses.Reported, toDefine.Status, "« Enregistrer » : rapportée");
            True(DecisionRegister.TargetToSpecify(toDefine), "cible à définir : à préciser");
            Equal(DecisionStatuses.Track, DecisionRegister.Create(repo, Transitional(), DecisionStatuses.Track, false, "paul", Now, null).Status, "piste");
            var acted = DecisionRegister.Create(repo, Transitional(), DecisionStatuses.Enacted, true, "vera", Now, null);
            True(acted.Status == DecisionStatuses.Enacted && acted.FollowUp.Open, "actée, suivi ouvert (transitoire)");
            var target = DecisionRegister.Create(repo, Transitional() with { Nature = DecisionNatures.Target }, DecisionStatuses.Enacted, true, "vera", Now, null);
            True(!target.FollowUp.Open, "cible : suivi facultatif");
        });

        Test("rouge 033 : une rapportée de nature cible est dans « À confirmer » ; une piste n'est jamais présentée comme actée", () =>
        {
            var repo = Hydreane(dir);
            var d = DecisionRegister.Create(repo, new DecisionInput("FINEO fait foi", "FINEO", DecisionNatures.Target), DecisionStatuses.Reported, false, "paul", Now, null);
            True(DecisionRegister.ToConfirm(d), "à confirmer");
            True(DecisionRegister.Question(DecisionRegister.Questions.ToConfirm, Today)(d), "même question pour le registre");
            var track = DecisionRegister.Create(repo, Transitional(), DecisionStatuses.Track, false, "paul", Now, null);
            True(!DecisionRegister.ToConfirm(track) && track.Status != DecisionStatuses.Enacted, "piste");
        });

        Test("rouge 033 : une date de revue vide ne compte jamais dans « À réexaminer » ; elle range dans « Sans date de revue »", () =>
        {
            var repo = Hydreane(dir);
            var d = DecisionRegister.Create(repo, Transitional(), DecisionStatuses.Enacted, true, "vera", Now, null);
            True(!DecisionRegister.ToReview(d, Today) && DecisionRegister.WithoutReviewDate(d), "sans date");
            True(DecisionRegister.WithoutPilot(d), "sans pilote, le texte vide");
            d.FollowUp.Pilot = "   ";
            True(DecisionRegister.WithoutPilot(d), "des blancs ne sont pas un pilote");
            d.FollowUp.ReviewDate = Today;
            True(DecisionRegister.ToReview(d, Today), "du jour : à réexaminer");
            d.FollowUp.ReviewDate = Today.AddDays(1);
            True(!DecisionRegister.ToReview(d, Today), "future : non");
            DecisionRegister.Flag(repo, d, "paul", Now, null);
            True(DecisionRegister.ToReview(d, Today), "signalée à la main");
        });

        Test("aujourd'hui se lit au fuseau Europe/Paris, sur une horloge remplaçable", () =>
        {
            var clock = new FixedClock(new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.Zero));
            Equal(new DateOnly(2027, 1, 1), DecisionRegister.Today(clock), "23 h 30 UTC le 31/12 : déjà le 1er janvier à Paris");
        });

        Test("maintenir : un motif et un nouveau repère, date future ou événement ; le signalement est levé", () =>
        {
            var repo = Hydreane(dir);
            var d = DecisionRegister.Create(repo, Transitional(), DecisionStatuses.Enacted, true, "vera", Now, null);
            DecisionRegister.Flag(repo, d, "paul", Now, null);
            var before = Snapshot(repo);
            Refused(() => DecisionRegister.Maintain(repo, d, "", "2027-06-30", null, Today, "vera", Now), "motive", "sans motif");
            Refused(() => DecisionRegister.Maintain(repo, d, "Toujours utile", null, null, Today, "vera", Now), "reviewDate", "sans repère");
            Refused(() => DecisionRegister.Maintain(repo, d, "Toujours utile", "2026-12-12", null, Today, "vera", Now), "reviewDate", "date non future");
            Equal(before, Snapshot(repo), "refus sans écriture");
            DecisionRegister.Maintain(repo, d, "Toujours utile", null, "à la fin de la migration", Today, "vera", Now);
            True(!d.Flagged && DecisionRegister.WithoutReviewDate(d), "un événement seul : reste sans date de revue");
            Equal(DecisionActions.Maintained, d.History[^1].Action, "historique");
        });

        Test("clore le suivi demande une justification ; la décision reste consultable", () =>
        {
            var repo = Hydreane(dir);
            var d = DecisionRegister.Create(repo, Transitional(), DecisionStatuses.Enacted, true, "vera", Now, null);
            Refused(() => DecisionRegister.Close(repo, d, " ", "vera", Now), "justification", "sans justification");
            DecisionRegister.Close(repo, d, "Réalisé : https://wiki.hydreane.local/preuve", "vera", Now);
            True(!d.FollowUp.Open && d.Status == DecisionStatuses.Enacted && repo.Decisions.ContainsKey(d.Id), "close, actée, là");
        });

        Test("rouge 033 : un remplacement en cycle est refusé sans écriture partielle ; un successeur non acté aussi", () =>
        {
            var repo = Hydreane(dir);
            var a = DecisionRegister.Create(repo, Transitional("A"), DecisionStatuses.Enacted, true, "vera", Now, null);
            var b = DecisionRegister.Create(repo, Transitional("B"), DecisionStatuses.Enacted, true, "vera", Now, null);
            var c = DecisionRegister.Create(repo, Transitional("C"), DecisionStatuses.Enacted, true, "vera", Now, null);
            var track = DecisionRegister.Create(repo, Transitional("P"), DecisionStatuses.Track, false, "paul", Now, null);
            DecisionRegister.Close(repo, b, "fini", "vera", Now);
            DecisionRegister.Replace(repo, a, b.Id, "B couvre A", new FollowUpFate(true, null), "vera", Now);
            Equal(DecisionStatuses.Replaced, a.Status, "A remplacée");
            True(b.FollowUp.Open && !a.FollowUp.Open, "le suivi est repris par B");
            // Un cycle ne se forme pas entre actées (une remplacée ne l'est plus) ; on le force : D → E, puis D redevenue actée.
            var d = DecisionRegister.Create(repo, Transitional("D"), DecisionStatuses.Enacted, true, "vera", Now, null);
            var e = DecisionRegister.Create(repo, Transitional("E"), DecisionStatuses.Enacted, true, "vera", Now, null);
            DecisionRegister.Close(repo, d, "fini", "vera", Now);
            DecisionRegister.Replace(repo, d, e.Id, null, null, "vera", Now);
            d.Status = DecisionStatuses.Enacted;
            var before = Snapshot(repo);
            Refused(() => DecisionRegister.Replace(repo, e, d.Id, null, new FollowUpFate(false, "x"), "vera", Now), "successor", "E → D alors que D → E : cycle");
            Equal(before, Snapshot(repo), "aucune écriture partielle");
            Refused(() => DecisionRegister.Replace(repo, c, track.Id, null, new FollowUpFate(false, "x"), "vera", Now), "successor", "successeur non acté");
            Refused(() => DecisionRegister.Replace(repo, c, c.Id, null, new FollowUpFate(false, "x"), "vera", Now), "successor", "elle-même");
            Refused(() => DecisionRegister.Replace(repo, c, e.Id, null, null, "vera", Now), "followUp", "suivi ouvert sans sort");
            Equal(before, Snapshot(repo), "toujours rien");
        });

        Test("annuler : un motif, le suivi ouvert clos dans la même opération ; sans justification, rien n'est écrit", () =>
        {
            var repo = Hydreane(dir);
            var d = DecisionRegister.Create(repo, Transitional(), DecisionStatuses.Enacted, true, "vera", Now, null);
            var before = Snapshot(repo);
            Refused(() => DecisionRegister.Cancel(repo, d, "", new FollowUpFate(false, "x"), "vera", Now), "motive", "sans motif");
            Refused(() => DecisionRegister.Cancel(repo, d, "Abandon", new FollowUpFate(false, " "), "vera", Now), "justification", "suivi sans justification");
            Refused(() => DecisionRegister.Cancel(repo, d, "Abandon", new FollowUpFate(true, null), "vera", Now), "followUp", "reprise sans successeur");
            Equal(before, Snapshot(repo), "refus sans écriture");
            DecisionRegister.Cancel(repo, d, "Abandon", new FollowUpFate(false, "Plus utile"), "vera", Now);
            True(d.Status == DecisionStatuses.Cancelled && !d.FollowUp.Open && d.FollowUp.ClosingJustification == "Plus utile", "annulée, suivi clos");
            Refused(() => DecisionRegister.Cancel(repo, d, "encore", null, "vera", Now), null, "déjà annulée");
        });

        Test("corriger : l'avant et l'après dans l'historique ; un choix acté ne se corrige pas, il se remplace", () =>
        {
            var repo = Hydreane(dir);
            var d = DecisionRegister.Create(repo, Transitional(), DecisionStatuses.Enacted, true, "vera", Now, null);
            DecisionRegister.Correct(repo, d, new DecisionInput(Motive: "Coquille corrigée", Realisation: DecisionRealisations.Done), "paul", Now, "faute de frappe");
            var changes = d.History[^1].Changes!;
            True(changes.Any(c => c.Field == "motif" && c.Before is null && c.After == "Coquille corrigée") && changes.Any(c => c.Field == "réalisation" && c.After == "réalisée"), "avant/après");
            Equal(DecisionStatuses.Enacted, d.Status, "la réalisation ne change jamais le statut");
            Refused(() => DecisionRegister.Correct(repo, d, new DecisionInput(Choice: "Autre choix"), "paul", Now, null), "choice", "choix acté");
        });

        Test("rouge 033 : une version périmée est refusée (409) avant toute règle ; le jeton de création rend la décision déjà créée", () =>
        {
            var repo = Hydreane(dir);
            var d = DecisionRegister.Create(repo, Transitional(), DecisionStatuses.Reported, false, "paul", Now, "jeton-1");
            var again = DecisionRegister.Create(repo, Transitional("Autre"), DecisionStatuses.Reported, false, "paul", Now, "jeton-1");
            True(ReferenceEquals(d, again) && repo.Decisions.Count == 1, "pas de doublon");
            Equal(1, d.Version, "version initiale");
            DecisionRegister.Correct(repo, DecisionRegister.Find(repo, d.Id, 1)!, new DecisionInput(Motive: "x"), "paul", Now, null);
            Equal(2, d.Version, "version suivante");
            try { DecisionRegister.Find(repo, d.Id, 1); throw new Exception("version périmée acceptée"); }
            catch (DecisionConflictException e) { Equal(2, e.Current, "version courante rendue"); }
            Equal(null, DecisionRegister.Find(repo, "inconnue", 1), "introuvable");
        });

        Test("journal : une ligne par action, nature « décision », sans aucun texte libre", () =>
        {
            var repo = Hydreane(dir);
            var d = DecisionRegister.Create(repo, Transitional("Sujet-secret-123") with { Motive = "Motif-secret-456", Target = "Cible-secrète-789" }, DecisionStatuses.Reported, false, "paul", Now, null);
            DecisionRegister.Act(repo, d, true, false, "vera", Now, "Commentaire-secret-000");
            var lines = repo.Journal.Where(j => j.TargetKind == DecisionRegister.Kind).ToList();
            Equal(2, lines.Count, "consignée, actée");
            var text = JsonSerializer.Serialize(lines);
            True(!text.Contains("secret") && !text.Contains("secrète") && lines.All(j => j.TargetId == d.Id && j.Detail is null && j.Changes is null), "sans texte libre : " + text);
            True(d.History.Any(h => h.Comment?.Contains("Commentaire-secret-000") == true), "le commentaire reste dans la décision");
        });

        Test("documents : jamais « visible dans les vues exportées » ; un schéma refusé ne passe pas", () =>
        {
            var repo = Hydreane(dir);
            var d = DecisionRegister.Create(repo, Transitional() with { Documents = "CR | https://wiki.hydreane.local/cr | exporté" }, DecisionStatuses.Reported, false, "paul", Now, null);
            True(DocumentLinks.Parse(d.Documents).All(l => !l.Exported), "case retirée");
            Refused(() => DecisionRegister.Create(repo, Transitional() with { Documents = "javascript:alert(1)" }, DecisionStatuses.Reported, false, "paul", Now, null), "documents", "schéma refusé");
        });

        Test("« À traiter » : deux groupes et la ligne des incomplètes, hors du total ; les mêmes questions que le registre", () =>
        {
            var repo = Hydreane(dir);
            var r = DecisionRegister.Create(repo, Transitional(), DecisionStatuses.Reported, false, "paul", Now, null);
            var a = DecisionRegister.Create(repo, Transitional(), DecisionStatuses.Enacted, true, "vera", Now, null);
            a.FollowUp.ReviewDate = Today.AddDays(-3);
            var groups = DecisionRegister.WorkGroups(repo, Today);
            Equal(1, groups.Single(g => g.Key == "decisions-a-confirmer").Count, "à confirmer");
            var line = groups.Single(g => g.Key == "decisions-a-reexaminer").Items.Single();
            Equal(a.Id, line.Id, "à réexaminer");
            Equal(Today.AddDays(-3).ToString("yyyy-MM-dd"), line.Date, "date ISO, comme les autres groupes (l'interface la met en forme)");
            var incomplete = groups.Single(g => g.Key == "decisions-incompletes");
            True(!incomplete.InTotal && incomplete.Note == "1 sans pilote", incomplete.Note!);
            foreach (var g in groups.Where(g => g.InTotal))
                Equal(g.Count, repo.Decisions.Values.Count(DecisionRegister.Question(g.Link!.Split('=')[1], Today)), "même calcul : " + g.Key);
        });

        Test("recherche : sans casse ni accents, sur le sujet, le choix, la cible et le nom des objets liés", () =>
        {
            var repo = Hydreane(dir);
            var d = DecisionRegister.Create(repo, Transitional("Envoi des courriels") with { Target = "Messagerie collaborative" }, DecisionStatuses.Reported, false, "paul", Now, null);
            foreach (var q in new[] { "ENVOI", "relais interne", "messagerie COLLABORATIVE", "centre de SERVICES it", "courriels" })
                True(DecisionRegister.Matches(repo, d, q), q);
            True(!DecisionRegister.Matches(repo, d, "FINEO"), "pas FINEO");
        });

        Test("schéma 17 : un fichier en 12 se relit avec un registre vide ; un fichier en 18 s'ouvre en lecture seule", () =>
        {
            var repo = Hydreane(dir);
            var node = JsonSerializer.SerializeToNode(repo)!.AsObject();
            node.Remove("Decisions");
            node["SchemaVersion"] = 12;
            var old = RepositoryUpgrader.Read(new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(node)), out var upgraded);
            True(upgraded && old.Decisions.Count == 0 && old.SchemaVersion == 17 && !old.ReadOnly, "12 → 17, registre vide");
            node["SchemaVersion"] = 18;
            var newer = RepositoryUpgrader.Read(new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(node)), out upgraded);
            True(!upgraded && newer.SchemaVersion == 18 && newer.ReadOnly, "18 : lecture seule, numéro gardé");
        });

        Test("démonstration : les décisions d'Hydréane, les cinq statuts ; un second chargement remplace sans doubler ; aucun mot des cas réels", () =>
        {
            var repo = Hydreane(dir);
            var path = Path.Combine(dir, "decisions-hydreane.json");
            var report = DecisionImporter.Import(File.OpenRead(path), repo, "admin");
            Equal(0, report.Anomalies.Count, string.Join(" | ", report.Anomalies.Select(i => i.Message)));
            Equal(7, repo.Decisions.Count, "sept décisions");
            True(DecisionStatuses.All.All(s => repo.Decisions.Values.Any(d => d.Status == s)), "les cinq statuts");
            DecisionImporter.Import(File.OpenRead(path), repo, "admin");
            Equal(7, repo.Decisions.Count, "pas de doublon");
            var hydro = repo.Decisions["dec-hyd-hydrovision-annuaire"];
            True(DecisionRegister.WithoutPilot(hydro) && hydro.Links.Contains(Hydrovision), "HYDROVISION, sans pilote");
            True(DecisionRegister.ToReview(repo.Decisions["dec-hyd-courriels-csit"], Today), "courriels : date de revue passée");
            True(DecisionRegister.ToConfirm(repo.Decisions["dec-hyd-fineo-fournisseurs"]), "FINEO : à confirmer");
            var text = File.ReadAllText(path);
            foreach (var word in new[] { "SSO", "IAM", " OT ", "OT)" }) True(!text.Contains(word), "mot interdit : " + word);
        });

        Test("Import : un fichier mal formé est refusé, un identifiant déjà pris par une fiche aussi", () =>
        {
            var repo = new Repository();
            repo.Objects["pris"] = new ArchObject { Id = "pris", Name = "Fiche" };
            ImportReport Load(byte[] bytes) => DecisionImporter.Import(new MemoryStream(bytes), repo, "admin");
            var bad = System.Text.Encoding.Latin1.GetBytes("{\"Decisions\":{\"\u00e9\":{}}}");
            foreach (var bytes in new[] { bad, "{\"Decisions\":null}"u8.ToArray(), "{\"Decisions\":{\"a\":null}}"u8.ToArray(),
                "{\"Decisions\":{\"a\":{\"Links\":null}}}"u8.ToArray(), "{\"Decisions\":{\"a\":{\"Links\":[null]}}}"u8.ToArray(), "{\"Decisions\":{\"\\ud800\":{}}}"u8.ToArray() })
                True(Load(bytes).Anomalies.Count > 0, System.Text.Encoding.Latin1.GetString(bytes));
            var d = new ArchDecision { Id = "pris", Subject = "Sujet", Choice = "Choix", Nature = DecisionNatures.All.First(), Status = DecisionStatuses.All.First(), Realisation = DecisionRealisations.All.First() };
            byte[] File() => System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { Decisions = new Dictionary<string, ArchDecision> { [d.Id] = d } });
            True(Load(File()).Anomalies.Any(a => a.Message.Contains("déjà un autre élément")), "identifiant pris");
            Equal(0, repo.Decisions.Count);
            d.Id = "libre";
            Equal(0, Load(File()).Anomalies.Count);
            Equal(1, repo.Decisions.Count);
        });
        Test("039 L4 : un import sans citation conserve l’avis cité et refuse un projet incompatible", () =>
        {
            var repo = Hydreane(dir);
            const string projectId = "id-hyd-prj-itsm", opinionId = "avis-test", decisionId = "dec-import";
            repo.Opinions[opinionId] = new(opinionId, projectId, null, new(), 2, "rendu", "anne", []);
            ImportReport Import(string link, string? opinion = null)
            {
                var decision = new ArchDecision { Subject = "Sujet importé", Choice = "Choix", Nature = DecisionNatures.Target,
                    Links = [link], OpinionId = opinion };
                using var stream = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(
                    new { Decisions = new Dictionary<string, ArchDecision> { [decisionId] = decision } }));
                return DecisionImporter.Import(stream, repo, "admin");
            }

            Equal(1, Import(Csit, opinionId).Anomalies.Count, "citation d’un autre projet refusée");
            True(!repo.Decisions.ContainsKey(decisionId), "aucune écriture");
            Equal(0, Import(projectId, opinionId).Anomalies.Count, "avis rendu du projet accepté");
            repo.Opinions[opinionId] = repo.Opinions[opinionId] with { Status = "remplace" };
            Equal(0, Import(projectId).Anomalies.Count, "ancien format réimporté");
            Equal(opinionId, repo.Decisions[decisionId].OpinionId, "citation conservée après remplacement de l’avis");
            Equal(1, Import(Csit).Anomalies.Count, "l’import ne dissocie pas le projet d’une citation existante");
            Equal(projectId, repo.Decisions[decisionId].Links.Single(), "décision préservée");
        });

        Api(dir);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    // ------------------------------------------------------------ L'API : droits, fermeture, concurrence, garde

    private static void Api(string dir)
    {
        var web = Path.Combine(Path.GetTempPath(), "ae-web-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(web, "statique"));
        File.WriteAllText(Path.Combine(web, "statique", "app.js"), "/* interface */");
        WorkflowApiTests.Rig Rig(int? schema = null, Action<Repository>? seed = null) => new(path =>
        {
            var repo = Hydreane(dir);
            seed?.Invoke(repo);
            new JsonFileStore(path).Save(repo);
            if (schema is { } v)
            {
                var node = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
                node["SchemaVersion"] = v;
                File.WriteAllText(path, node.ToJsonString());
            }
        }, "--webroot=" + web);
        static JsonElement J(HttpResponseMessage r) => WorkflowApiTests.Client.Json(r);
        const string Subject = "Sujet-introuvable-dans-un-export";
        object Body(string status = "rapportee", bool attest = false, string? token = null) => new
        {
            decision = new { subject = Subject, choice = "Par le relais interne.", nature = "transitoire", target = "La Messagerie collaborative.", links = new[] { Csit } },
            statut = status, atteste = attest, jeton = token,
        };
        Test("039 : préparation et rendu nominatifs, maintien motivé, abandon du brouillon", () =>
        {
            using var rig = Rig();
            const string projectId = "id-hyd-prj-itsm", list = "/api/avis?projectId=" + projectId;
            var text = new { alignment = "partiel", justification = Subject, verdict = "reserves" };
            var id = J(rig.Validator.Post("/api/avis", new { projectId, text, status = "rendu", preparedBy = "faux" })).GetProperty("id").GetString();
            var url = $"/api/avis/{id}";
            string? Token() => rig.Validator.GetJson(list)[0].GetProperty("token").GetString();
            Equal(HttpStatusCode.BadRequest, rig.Validator.Post(url + "/rendre", new { version = 1, token = Token(), attested = true }).StatusCode);
            Equal(HttpStatusCode.OK, rig.Validator.Post("/api/avis", new { id, version = 1, projectId,
                text = new { text.alignment, text.justification, verdict = "indetermine", missing = "Plan de secours" } }).StatusCode);
            Equal(HttpStatusCode.OK, rig.Validator.Post(url + "/rendre", new { version = 2, token = Token(), attested = true }).StatusCode);
            True(rig.Validator.GetJson(list)[0].GetProperty("samePerson").GetBoolean(), "cumul visible");
            Equal(HttpStatusCode.BadRequest, rig.Validator.Post(url + "/maintenir", new { version = 3, token = Token(), attested = true }).StatusCode);
            Equal(HttpStatusCode.OK, rig.Validator.Post(url + "/maintenir", new { version = 3, token = Token(), attested = true, reason = "Plan toujours attendu" }).StatusCode);
            var other = J(rig.Contributor.Post("/api/avis", new { projectId, text })).GetProperty("id").GetString();
            Equal(HttpStatusCode.OK, rig.Contributor.Post($"/api/avis/{other}/abandonner", new { version = 1 }).StatusCode);
            foreach (var odd in new[] { "%FF", "%00", "%C3%28", "absent" })
                True((int)rig.Contributor.Post($"/api/avis/{odd}/abandonner", new { version = 1 }).StatusCode is >= 400 and < 500, "identifiant mal formé " + odd);
            True((int)rig.Contributor.Get("/api/avis?projectId=%FF").StatusCode is >= 400 and < 500, "projet mal formé");
            True(rig.Contributor.Get(list).Headers.CacheControl?.NoStore == true, "avis non conservé par le navigateur");
        });

        Test("039 : rendu sur dossier relu, avis figé, remplacé et absent des exports", () =>
        {
            using var rig = Rig();
            const string projectId = "id-hyd-prj-itsm", list = "/api/avis?projectId=" + projectId;
            var text = new { alignment = "partiel", justification = Subject, verdict = "favorable", agentAssisted = true };
            string Create() => J(rig.Contributor.Post("/api/avis", new { projectId, text })).GetProperty("id").GetString()!;
            var id = Create();
            Equal(HttpStatusCode.Forbidden, rig.Reader.Get(list).StatusCode);
            var first = rig.Validator.GetJson(list)[0];
            True(!first.TryGetProperty("basis", out _), "empreinte privée");
            var url = $"/api/avis/{id}/rendre";
            var act = new { version = 1, token = first.GetProperty("token").GetString(), attested = true };
            Equal(HttpStatusCode.Forbidden, rig.Contributor.Post(url, act).StatusCode);
            Equal(HttpStatusCode.Conflict, rig.Validator.Post(url, new { version = 1, token = "ancien", attested = true }).StatusCode);
            Equal(HttpStatusCode.BadRequest, rig.Validator.Post(url, new { version = 1, act.token }).StatusCode);
            Equal(HttpStatusCode.OK, rig.Validator.Post(url, act).StatusCode);
            Equal(HttpStatusCode.Conflict, rig.Validator.Post(url, act).StatusCode);
            Equal(HttpStatusCode.Conflict, rig.Contributor.Post("/api/avis", new { id, version = 2, projectId, text }).StatusCode);
            var next = Create();
            var token = rig.Validator.GetJson(list).EnumerateArray().Single(x => x.GetProperty("id").GetString() == next).GetProperty("token").GetString();
            Equal(HttpStatusCode.OK, rig.Validator.Post($"/api/avis/{next}/rendre", new { version = 1, token, attested = true }).StatusCode);
            var statuses = rig.Validator.GetJson(list).EnumerateArray().Select(x => x.GetProperty("status").GetString()).ToArray();
            True(statuses.Length == 2 && statuses.Contains("rendu") && statuses.Contains("remplace"), "un seul rendu");
            var export = rig.Admin.GetJson("/api/export/json");
            True(!export.TryGetProperty("Opinions", out _) && !export.GetRawText().Contains(Subject), "avis exclu");
            Equal(HttpStatusCode.OK, rig.Admin.Post("/api/apercu", new { pointDeVue = "portefeuille" }).StatusCode);
            Equal(HttpStatusCode.Forbidden, rig.Admin.Get(list).StatusCode);
        });

        Test("039 L4 : décision indépendante du verdict, citation réservée au registre et au dossier", () =>
        {
            using var rig = Rig();
            const string projectId = "id-hyd-prj-itsm", list = "/api/avis?projectId=" + projectId;
            const string witness = "MotifConfidentielAvis039L4";
            var text = new { alignment = "non", justification = witness, verdict = "defavorable", reason = witness };
            string Prepare() => J(rig.Contributor.Post("/api/avis", new { projectId, text })).GetProperty("id").GetString()!;
            JsonElement Opinion(string opinionId) => rig.Contributor.GetJson(list).EnumerateArray()
                .Single(x => x.GetProperty("id").GetString() == opinionId);
            void Issue(string opinionId) => Equal(HttpStatusCode.OK, rig.Validator.Post($"/api/avis/{opinionId}/rendre",
                new { version = 1, token = Opinion(opinionId).GetProperty("token").GetString(), attested = true }).StatusCode);
            object Citation(string opinionId, string projectLink) => new
            {
                decision = new { subject = "Autorisation de poursuivre", choice = "Poursuivre le projet", nature = "cible",
                    links = new[] { projectLink }, opinionId },
                statut = "actee", atteste = true,
            };
            void Refuse(string opinionId, string projectLink)
            {
                using var response = rig.Validator.Post("/api/decisions", Citation(opinionId, projectLink));
                Equal(HttpStatusCode.BadRequest, response.StatusCode);
                Equal("opinionId", J(response).GetProperty("field").GetString());
            }

            var opinion = Prepare();
            Refuse(opinion, projectId);
            Refuse("inconnu", projectId);
            Issue(opinion);
            Refuse(opinion, Csit);
            Equal(HttpStatusCode.Forbidden, rig.Contributor.Post("/api/decisions", Citation(opinion, projectId)).StatusCode);
            var created = J(rig.Validator.Post("/api/decisions", Citation(opinion, projectId)));
            var decisionId = created.GetProperty("id").GetString()!;
            var path = "/api/decisions/" + decisionId;
            Equal(DecisionStatuses.Enacted, created.GetProperty("status").GetString());
            Equal(HttpStatusCode.Forbidden, rig.Reader.Get(path).StatusCode);
            Equal(opinion, rig.Contributor.GetJson(path).GetProperty("decision").GetProperty("opinionId").GetString());
            True(!rig.Contributor.GetJson(path).GetRawText().Contains(witness), "fiche sans contenu de l’avis");
            var linked = Opinion(opinion).GetProperty("decisions").EnumerateArray().Single();
            Equal(decisionId, linked.GetProperty("id").GetString());
            Equal("Poursuivre le projet", linked.GetProperty("choice").GetString());
            Equal(DecisionStatuses.Enacted, linked.GetProperty("status").GetString());
            var stored = new JsonFileStore(Path.Combine(rig.Server.DataDirectory, "referentiel.json")).Load();
            Equal(opinion, stored.Decisions[decisionId].OpinionId, "citation réouverte depuis le fichier");
            True(!rig.Admin.GetJson("/api/export/json").GetRawText().Contains(opinion), "citation courante expurgée");
            using var publication = rig.Admin.Post("/api/apercu/export", new { pointDeVue = "projet", projet = projectId });
            Equal(HttpStatusCode.OK, publication.StatusCode);
            using var zip = new System.IO.Compression.ZipArchive(publication.Content.ReadAsStream());
            foreach (var entry in zip.Entries)
            {
                using var reader = new StreamReader(entry.Open());
                var content = reader.ReadToEnd();
                True(!content.Contains(opinion) && !content.Contains(decisionId) && !content.Contains(witness),
                    "publication expurgée : " + entry.Name);
            }

            var next = Prepare();
            Issue(next);
            Refuse(opinion, projectId);
            var corrected = rig.Contributor.Put(path, new { version = 1, decision = new { motive = "Correction" } });
            Equal(HttpStatusCode.OK, corrected.StatusCode);
            Equal(opinion, rig.Contributor.GetJson(path).GetProperty("decision").GetProperty("opinionId").GetString());
            Equal(HttpStatusCode.BadRequest, rig.Contributor.Put(path,
                new { version = 2, decision = new { links = new[] { Csit } } }).StatusCode);
            Equal(HttpStatusCode.OK, rig.Contributor.Put(path,
                new { version = 2, decision = new { opinionId = next } }).StatusCode);
            Equal(0, Opinion(opinion).GetProperty("decisions").GetArrayLength());
            Equal(decisionId, Opinion(next).GetProperty("decisions")[0].GetProperty("id").GetString());
            Equal(HttpStatusCode.OK, rig.Contributor.Put(path,
                new { version = 3, decision = new { opinionId = "", links = new[] { Csit } } }).StatusCode);
            Equal(0, Opinion(next).GetProperty("decisions").GetArrayLength());

            var export = rig.Admin.GetJson("/api/export/json");
            True(export.GetProperty("Decisions").TryGetProperty(decisionId, out _), "format d’export préservé");
            foreach (var output in new[] { export, rig.Validator.GetJson("/api/journal"), rig.Contributor.GetJson("/api/decisions") })
                True(!output.GetRawText().Contains(opinion) && !output.GetRawText().Contains(next) &&
                     !output.GetRawText().Contains(witness), "aucune donnée d’avis dans les sorties");
            Equal(HttpStatusCode.OK, rig.Admin.Post("/api/apercu", new { pointDeVue = "portefeuille" }).StatusCode);
            Equal(HttpStatusCode.Forbidden, rig.Admin.Get(path).StatusCode);
            Equal(HttpStatusCode.Forbidden, rig.Admin.Get(list).StatusCode);
        });

        Test("034 : le jeton survit à la relecture et reste hors de la fiche", () =>
        {
            const string token = "jeton-prive-034";
            string id = "";
            using var rig = Rig(seed: repo => id = DecisionRegister.Create(repo, Transitional(Subject),
                DecisionStatuses.Reported, false, "paul", Now, token).Id);
            var sheet = rig.Contributor.GetJson($"/api/decisions/{id}");
            True(!sheet.GetProperty("decision").TryGetProperty("creationToken", out _) &&
                !sheet.ToString().Contains(token), "jeton absent");
            True(!sheet.GetProperty("canValidate").GetBoolean(), "contributeur");
            True(rig.Validator.GetJson($"/api/decisions/{id}").GetProperty("canValidate").GetBoolean(), "valideur");
            Equal(id, J(rig.Contributor.Post("/api/decisions", Body(token: token))).GetProperty("id").GetString(), "rejeu");
            Equal(HttpStatusCode.NotFound, rig.Contributor.Get("/api/decisions/absente").StatusCode, "absente");
        });

        Test("034 : liste filtrée par objet, nom lié et question, sans historique ni indicateurs internes", () =>
        {
            using var rig = Rig();
            var client = rig.Contributor;
            Equal(HttpStatusCode.BadRequest, client.Get("/api/decisions?question=inconnue").StatusCode, "question inconnue");
            var id = J(client.Post("/api/decisions", Body())).GetProperty("id").GetString();
            const string witness = "CommentairePrive034";
            Equal(HttpStatusCode.OK, client.Post($"/api/decisions/{id}/signaler", new { version = 1, commentaire = witness }).StatusCode, "signalement");
            True(J(client.Get($"/api/decisions/{id}")).ToString().Contains(witness), "témoin présent en fiche");
            var filter = $"/api/decisions?question=a-confirmer&objectId={Csit}";
            var found = J(client.Get(filter + "&q=centre%20de%20services%20it"));
            var row = found.GetProperty("decisions").EnumerateArray().Single();
            Equal(id, row.GetProperty("id").GetString(), "nom lié");
            foreach (var key in new[] { "history", "links", "documents", "questions", "matchesText", "matchesObject" })
                True(!row.TryGetProperty(key, out _), key);
            True(!found.ToString().Contains(witness), "commentaire absent");
            foreach (var path in new[] { filter + "&q=" + witness, $"/api/decisions?objectId={Hydrovision}", "/api/decisions?question=sans-pilote" })
            {
                var empty = J(client.Get(path));
                Equal(0, empty.GetProperty("decisions").GetArrayLength(), path);
                Equal(1, empty.GetProperty("counts").GetProperty("a-confirmer").GetInt32(), "compteur global");
            }
        });

        Test("rouge 033 : un lecteur reçoit 403 par identifiant, par recherche et par objectId", () =>
        {
            using var rig = Rig();
            var id = J(rig.Contributor.Post("/api/decisions", Body())).GetProperty("id").GetString()!;
            Equal(HttpStatusCode.OK, rig.Contributor.Get($"/api/decisions/{id}").StatusCode, "le contributeur lit");
            // Un lecteur « métier » est aussi fermé par son périmètre ; le lecteur « tout » ne l'est que par son rôle.
            var full = rig.Account("rene", AeTool.Api.Auth.Roles.Reader, ReadScope.All);
            foreach (var reader in new[] { rig.Reader, full })
            {
                foreach (var path in new[] { "/api/decisions/absente", "/api/decisions?question=inconnue", $"/api/decisions/{id}", "/api/decisions?q=relais", $"/api/decisions?objectId={Csit}", "/api/decisions" })
                    Equal(HttpStatusCode.Forbidden, reader.Get(path).StatusCode, "lecteur : " + path);
                Equal(HttpStatusCode.Forbidden, reader.Post("/api/decisions", Body()).StatusCode, "lecteur : consigner");
                Equal(HttpStatusCode.Forbidden, reader.Post($"/api/decisions/{id}/acter", new { version = 1, atteste = true }).StatusCode, "lecteur : acter");
            }
        });

        Test("rouge 033 : un aperçu répond 403, même pour l'administrateur ; la réponse d'un objet et l'export n'en portent aucune trace", () =>
        {
            using var rig = Rig();
            var id = J(rig.Admin.Post("/api/decisions", Body())).GetProperty("id").GetString()!;
            True(!rig.Admin.Get($"/api/objects/{Csit}").Content.ReadAsStringAsync().GetAwaiter().GetResult().Contains(Subject), "la réponse d'un objet");
            Equal(HttpStatusCode.OK, rig.Admin.Post("/api/apercu", new { pointDeVue = "portefeuille" }).StatusCode, "aperçu");
            foreach (var path in new[] { "/api/decisions/absente", "/api/decisions?question=inconnue", $"/api/decisions/{id}", "/api/decisions", $"/api/decisions?objectId={Csit}" })
                Equal(HttpStatusCode.Forbidden, rig.Admin.Get(path).StatusCode, "aperçu : " + path);
            Equal(HttpStatusCode.Forbidden, rig.Admin.Post("/api/decisions", Body()).StatusCode, "aperçu : consigner");
            Equal(HttpStatusCode.Forbidden, rig.Admin.Post($"/api/decisions/{id}/acter", new { version = 1, atteste = true }).StatusCode, "aperçu : acter");
            Equal(HttpStatusCode.NoContent, rig.Admin.Send(HttpMethod.Delete, "/api/apercu").StatusCode, "quitter");
            var r = rig.Admin.Post("/api/apercu/export", new { pointDeVue = "projet", projet = "id-hyd-prj-itsm" });
            Equal(HttpStatusCode.OK, r.StatusCode, r.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            using var zip = new System.IO.Compression.ZipArchive(r.Content.ReadAsStream());
            var all = string.Concat(zip.Entries.Select(e => new StreamReader(e.Open()).ReadToEnd()));
            True(!all.Contains(Subject) && !all.Contains(id), "export de vue : aucune trace de la décision");
        });

        Test("rouge 033 : une version périmée reçoit 409 sans écriture ; un état projeté, 400 ; acter est réservé au valideur", () =>
        {
            using var rig = Rig();
            var id = J(rig.Contributor.Post("/api/decisions", Body())).GetProperty("id").GetString()!;
            Equal(HttpStatusCode.OK, rig.Contributor.Put($"/api/decisions/{id}", new { version = 1, decision = new { motive = "Premier" } }).StatusCode, "correction v1");
            var stale = rig.Contributor.Put($"/api/decisions/{id}", new { version = 1, decision = new { motive = "Écrasé" } });
            Equal(HttpStatusCode.Conflict, stale.StatusCode, "version périmée");
            Equal(2, J(stale).GetProperty("version").GetInt32(), "version courante rendue");
            Equal("Premier", J(rig.Contributor.Get($"/api/decisions/{id}")).GetProperty("decision").GetProperty("motive").GetString(), "rien d'écrit");
            Equal(HttpStatusCode.BadRequest, rig.Contributor.Put($"/api/decisions/{id}?etat=s:e", new { version = 2, decision = new { motive = "x" } }).StatusCode, "état projeté");
            Equal(HttpStatusCode.Forbidden, rig.Contributor.Post($"/api/decisions/{id}/acter", new { version = 2, atteste = true }).StatusCode, "contributeur : acter");
            Equal(HttpStatusCode.Forbidden, rig.Contributor.Post("/api/decisions", Body("actee", true)).StatusCode, "contributeur : enregistrer et acter");
            Equal(HttpStatusCode.OK, rig.Contributor.Post($"/api/decisions/{id}/signaler", new { version = 2 }).StatusCode, "contributeur : signaler");
            var path = $"/api/decisions/{id}/acter";
            Equal(HttpStatusCode.BadRequest, rig.Validator.Post(path + "?etat=s:e", new { version = 3, atteste = true }).StatusCode, "acte projeté");
            Equal(HttpStatusCode.BadRequest, rig.Validator.Post(path, new { version = 3 }).StatusCode, "sans attestation");
            Equal(HttpStatusCode.Conflict, rig.Validator.Post(path, new { version = 2, atteste = true }).StatusCode, "acte périmé");
            const string witness = "Motif-prive-034";
            var acted = rig.Validator.Post(path, new { version = 3, atteste = true, commentaire = witness });
            True(!J(acted).ToString().Contains(witness), "réponse sans commentaire");
            True(J(rig.Validator.Get($"/api/decisions/{id}")).ToString().Contains(witness), "historique du registre");
            Equal(HttpStatusCode.OK, acted.StatusCode, acted.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            var refused = rig.Validator.Post($"/api/decisions/{id}/maintenir", new { version = 4, motif = "" });
            Equal(HttpStatusCode.BadRequest, refused.StatusCode, "règle refusée");
            Equal("motive", J(refused).GetProperty("field").GetString(), "le champ fautif");
            // Le jeton : un second envoi rend la même décision.
            var a = J(rig.Contributor.Post("/api/decisions", Body(token: "t-1"))).GetProperty("id").GetString();
            var b = J(rig.Contributor.Post("/api/decisions", Body(token: "t-1"))).GetProperty("id").GetString();
            Equal(a, b, "jeton : même décision");
            // « À traiter » montre les groupes ; le journal (valideur) a ses lignes sans texte libre.
            var worklist = rig.Contributor.Get("/api/a-traiter").Content.ReadAsStringAsync().GetAwaiter().GetResult();
            True(worklist.Contains("decisions-a-confirmer") && worklist.Contains("decisions-a-reexaminer"), "À traiter");
            var journal = rig.Validator.Get("/api/journal").Content.ReadAsStringAsync().GetAwaiter().GetResult();
            True(journal.Contains(id) && !journal.Contains(Subject) && !journal.Contains(witness), "journal sans texte libre");
        });

        Test("A2 : une correction vide ou identique ne réécrit ni la décision ni le fichier", () =>
        {
            using var rig = Rig();
            var client = rig.Contributor;
            var id = J(client.Post("/api/decisions", Body())).GetProperty("id").GetString();
            var path = $"/api/decisions/{id}";
            var before = client.GetJson(path).GetRawText();
            var journal = rig.Validator.GetJson("/api/journal").GetRawText();
            var file = Path.Combine(rig.Server.DataDirectory, "referentiel.json");
            File.SetLastWriteTimeUtc(file, Now.AddYears(-1));
            var lastWrite = File.GetLastWriteTimeUtc(file);

            foreach (var decision in new object[] { new { }, new { subject = "  " + Subject + "  " } })
            {
                using var corrected = client.Put(path, new { version = 1, decision, commentaire = "Sans changement" });
                Equal(HttpStatusCode.OK, corrected.StatusCode, "correction sans changement");
                Equal(1, J(corrected).GetProperty("version").GetInt32(), "version conservée");
                Equal(before, client.GetJson(path).GetRawText(), "fiche et historique conservés");
                Equal(journal, rig.Validator.GetJson("/api/journal").GetRawText(), "journal conservé");
                Equal(lastWrite, File.GetLastWriteTimeUtc(file), "fichier sans réécriture");
            }
        });

        Test("A2 : la correction garde l'avant et l'après, une version périmée ou un document invalide ne change rien", () =>
        {
            using var rig = Rig();
            var client = rig.Contributor;
            var id = J(client.Post("/api/decisions", Body())).GetProperty("id").GetString();
            var path = $"/api/decisions/{id}";
            const string correctedSubject = "Sujet corrigé";
            const string comment = "Erreur de transcription";
            using var corrected = client.Put(path, new { version = 1, decision = new { subject = correctedSubject }, commentaire = comment });
            Equal(HttpStatusCode.OK, corrected.StatusCode, "correction acceptée");
            Equal(2, J(corrected).GetProperty("version").GetInt32(), "version corrigée");
            var sheet = client.GetJson(path);
            var decision = sheet.GetProperty("decision");
            Equal(correctedSubject, decision.GetProperty("subject").GetString(), "sujet corrigé");
            var history = decision.GetProperty("history");
            Equal(2, history.GetArrayLength(), "consignation et correction");
            var entry = history[1];
            Equal(DecisionActions.Corrected, entry.GetProperty("action").GetString(), "action");
            Equal("paul", entry.GetProperty("user").GetString(), "auteur");
            Equal(comment, entry.GetProperty("comment").GetString(), "commentaire");
            var change = entry.GetProperty("changes").EnumerateArray().Single();
            Equal("sujet", change.GetProperty("field").GetString(), "champ corrigé");
            Equal(Subject, change.GetProperty("before").GetString(), "avant");
            Equal(correctedSubject, change.GetProperty("after").GetString(), "après");

            var journal = rig.Validator.GetJson("/api/journal");
            var line = journal.GetProperty("items").EnumerateArray().Single(item =>
                item.GetProperty("targetId").GetString() == id && item.GetProperty("action").GetString() == "Décision " + DecisionActions.Corrected);
            Equal(DecisionRegister.Kind, line.GetProperty("targetKind").GetString(), "nature de l'entrée");
            True(!line.GetRawText().Contains(comment) && !line.GetRawText().Contains(Subject) &&
                JsonValueKind.Null == line.GetProperty("changes").ValueKind, "aucune valeur corrigée dans le journal");
            var invalid = new { subject = "Sujet refusé", documents = "javascript:alert(1)" };
            using var stale = client.Put(path, new { version = 1, decision = invalid });
            Equal(HttpStatusCode.Conflict, stale.StatusCode, "version vérifiée avant le document");
            Equal(2, J(stale).GetProperty("version").GetInt32(), "version courante");
            using var refused = client.Put(path, new { version = 2, decision = invalid });
            Equal(HttpStatusCode.BadRequest, refused.StatusCode, "document refusé après les autres champs");
            Equal("documents", J(refused).GetProperty("field").GetString(), "champ invalide");
            Equal(sheet.GetRawText(), client.GetJson(path).GetRawText(), "aucune mutation de la fiche");
            Equal(journal.GetRawText(), rig.Validator.GetJson("/api/journal").GetRawText(), "aucune mutation du journal");
        });

        Test("A2 : maintenir, clore, remplacer et annuler conservent les effets et l'atomicité du suivi", () =>
        {
            using var rig = Rig();
            var client = rig.Validator;
            var id = J(client.Post("/api/decisions", Body("actee", true))).GetProperty("id").GetString();
            var successorId = J(client.Post("/api/decisions", Body("actee", true))).GetProperty("id").GetString();
            var path = $"/api/decisions/{id}";
            var successorPath = $"/api/decisions/{successorId}";
            void Action(string route, object body, int version)
            {
                using var response = client.Post(route, body);
                Equal(HttpStatusCode.OK, response.StatusCode, route);
                Equal(version, J(response).GetProperty("version").GetInt32(), route + " : version");
            }

            Action(path + "/signaler", new { version = 1 }, 2);
            Action(path + "/maintenir", new { version = 2, motif = "Encore nécessaire", quandYRevenir = "Fin de migration" }, 3);
            var before = client.GetJson(path);
            True(!before.GetProperty("decision").GetProperty("flagged").GetBoolean(), "le maintien lève le signalement");
            var successorBefore = client.GetJson(successorPath);
            var journal = client.GetJson("/api/journal").GetRawText();
            using var refusedReplacement = client.Post(path + "/remplacer", new { version = 3, successeur = successorId, suivi = "reprendre" });
            Equal(HttpStatusCode.BadRequest, refusedReplacement.StatusCode, "successeur au suivi déjà ouvert");
            Equal("followUp", J(refusedReplacement).GetProperty("field").GetString(), "sort du suivi refusé");
            Equal(before.GetRawText(), client.GetJson(path).GetRawText(), "décision initiale intacte");
            Equal(successorBefore.GetRawText(), client.GetJson(successorPath).GetRawText(), "successeur intact");
            Equal(journal, client.GetJson("/api/journal").GetRawText(), "aucune trace de remplacement refusé");

            Action(successorPath + "/clore", new { version = 1, justification = "Premier suivi terminé" }, 2);
            Action(path + "/remplacer", new { version = 3, successeur = successorId, suivi = "reprendre" }, 4);
            var replaced = client.GetJson(path).GetProperty("decision");
            Equal(DecisionStatuses.Replaced, replaced.GetProperty("status").GetString(), "décision remplacée");
            Equal(successorId, replaced.GetProperty("successorId").GetString(), "successeur enregistré");
            True(!replaced.GetProperty("followUp").GetProperty("open").GetBoolean(), "suivi initial fermé");
            var takenOver = client.GetJson(successorPath);
            var successor = takenOver.GetProperty("decision");
            Equal(3, successor.GetProperty("version").GetInt32(), "successeur versionné dans la même action");
            var followUp = successor.GetProperty("followUp");
            True(followUp.GetProperty("open").GetBoolean(), "suivi repris");
            Equal("Fin de migration", followUp.GetProperty("whenToReturn").GetString(), "repère transféré");
            Equal(DecisionActions.TookOver, successor.GetProperty("history").EnumerateArray().Last().GetProperty("action").GetString(), "reprise historisée");

            journal = client.GetJson("/api/journal").GetRawText();
            using var refusedCancellation = client.Post(successorPath + "/annuler", new { version = 3, motif = "Fin", suivi = "clore" });
            Equal(HttpStatusCode.BadRequest, refusedCancellation.StatusCode, "annulation sans justification de clôture");
            Equal("justification", J(refusedCancellation).GetProperty("field").GetString(), "justification demandée");
            Equal(takenOver.GetRawText(), client.GetJson(successorPath).GetRawText(), "suivi conservé après le refus");
            Equal(journal, client.GetJson("/api/journal").GetRawText(), "aucune trace d'annulation refusée");
            Action(successorPath + "/annuler", new { version = 3, motif = "Fin", suivi = "clore", justification = "Service arrêté" }, 4);
            var cancelled = client.GetJson(successorPath).GetProperty("decision");
            Equal(DecisionStatuses.Cancelled, cancelled.GetProperty("status").GetString(), "décision annulée");
            followUp = cancelled.GetProperty("followUp");
            True(!followUp.GetProperty("open").GetBoolean(), "suivi clos avec l'annulation");
            Equal("Service arrêté", followUp.GetProperty("closingJustification").GetString(), "justification conservée");
            Equal(DecisionActions.Cancelled, cancelled.GetProperty("history").EnumerateArray().Last().GetProperty("action").GetString(), "annulation historisée");
        });

        Test("rouge 033 : un schéma 18 s'ouvre en lecture seule ; toute écriture refusée, la lecture et la sauvegarde complète permises", () =>
        {
            using var rig = Rig(18);
            var summary = rig.Admin.GetJson("/api/summary");
            True(summary.GetProperty("readOnly").GetBoolean() && summary.GetProperty("schemaVersion").GetInt32() == 18, "le bandeau le sait");
            var r = rig.Admin.Post("/api/decisions", Body());
            Equal(HttpStatusCode.Conflict, r.StatusCode, r.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            True(J(r).GetProperty("readOnly").GetBoolean(), "lecture seule dite");
            var created = rig.Admin.Post("/api/objects", new { name = "Ne doit pas s'écrire", typeKey = rig.TypeKey() });
            True(created.StatusCode != HttpStatusCode.OK, "un objet non plus : " + created.StatusCode);
            Equal(HttpStatusCode.OK, rig.Admin.Get($"/api/objects/{Csit}").StatusCode, "lecture permise");
            Equal(HttpStatusCode.OK, rig.Admin.Get("/api/export/json").StatusCode, "sauvegarde complète permise");
            var file = JsonNode.Parse(File.ReadAllText(Path.Combine(rig.Server.DataDirectory, "referentiel.json")))!;
            Equal(18, file["SchemaVersion"]!.GetValue<int>(), "le fichier n'est pas réécrit");
        });
    }
}
