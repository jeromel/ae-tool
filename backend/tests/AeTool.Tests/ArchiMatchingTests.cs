using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

public static class ArchiMatchingTests
{
    public static void Run()
    {
        Test("Rapprochement sans XML : choix explicite, réponse périmée et rejeu du lien", () =>
        {
            var repo = new Repository();
            var incoming = new Repository();
            var local = new ArchObject { Id = "local", Name = "Paie", TypeKey = "application", Source = "cmdb" };
            repo.Objects.Add(local.Id, local);
            incoming.Objects.Add("a", new() { Id = "a", Name = "PAIE", TypeKey = "application" });
            ArchiMatching.Result Evaluate(IdentityAnswers? answers = null) =>
                ArchiMatching.Evaluate(repo, incoming, "m", answers, (_, _) => "actuel");

            var pending = (ArchiMatching.Pending)Evaluate();
            Equal("local", pending.Review.Items.Single().Candidates.Single().Id);
            var choices = new Dictionary<string,string?> { ["a"] = "local" };
            True(Evaluate(new("ancien", choices)) is ArchiMatching.Refused, "réponse périmée");
            Equal(0, local.ExternalRefs.Count);
            var accepted = (ArchiMatching.Ready)Evaluate(new("actuel", choices));
            Equal("local", accepted.Links["a"]);
            Equal(0, local.ExternalRefs.Count, "le calcul ne persiste rien");

            local.ExternalRefs[ArchiMatching.ModelKey("m")] = "a";
            var replay = (ArchiMatching.Ready)Evaluate();
            Equal("local", replay.Links.Single().Value);
            Equal(1, repo.Objects.Count);
            True(Evaluate(new("actuel", choices)) is ArchiMatching.Refused, "plus de question ouverte");
        });

        Test("Rapprochement sans XML : un lien existant ambigu bloque la décision", () =>
        {
            var repo = new Repository();
            foreach (var id in new[] { "x", "y" })
                repo.Objects.Add(id, new() { Id = id, ExternalRefs = { [ArchiMatching.ModelKey("m")] = "a" } });
            True(ArchiMatching.Evaluate(repo, new(), "m", null, (_, _) => "v") is ArchiMatching.Refused,
                "aucune priorité arbitraire");
        });

        Test("Rapprochement sans XML : deux homonymes ne peuvent partager une cible", () =>
        {
            var repo = new Repository();
            var incoming = new Repository();
            foreach (var id in new[] { "a", "b" })
                incoming.Objects.Add(id, new() { Id = id, Name = "Paie", TypeKey = "application" });
            repo.Objects.Add("x", new() { Id = "x", Name = "Paie", TypeKey = "application", Source = "saisie" });
            var answers = new IdentityAnswers("v", new() { ["a"] = "x", ["b"] = "x" });
            True(ArchiMatching.Evaluate(repo, incoming, "m", answers, (_, _) => "v") is ArchiMatching.Refused,
                "double rattachement refusé");
            Equal(0, repo.Objects["x"].ExternalRefs.Count);
        });
    }
}
