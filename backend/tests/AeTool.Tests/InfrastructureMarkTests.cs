using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>Décision 024 : marque « infrastructure » des propriétés, retirée par la projection « métier ».</summary>
public static class InfrastructureMarkTests
{
    private static (Repository Repo, ArchObject App, Relationship Rel) Sample()
    {
        var repo = new Repository();
        var app = new ArchObject { Id = "a", TypeKey = "application", Name = "CRM" };
        app.Properties.Add(new PropertyValue { Key = "run.perimeter", Value = "SRV-TEMOIN-42" });
        app.Properties.Add(new PropertyValue { Key = "org.owner", Value = "DAF" });
        app.Properties.Add(new PropertyValue { Key = "note.interne", Value = "VALEUR-TEMOIN" });
        var data = new ArchObject { Id = "d", TypeKey = "objet-donnees", Name = "Abonné" };
        var rel = new Relationship { Id = "r", TypeKey = "acces", SourceId = "a", TargetId = "d" };
        rel.Properties.Add(new PropertyValue { Key = "vlan.id", Value = "VLAN-TEMOIN" });
        repo.Objects["a"] = app; repo.Objects["d"] = data; repo.Relationships["r"] = rel;
        return (repo, app, rel);
    }

    public static void Run()
    {
        Test("Ports d’écoute : texte des applications retiré de la projection métier", () =>
        {
            const string key = "app.listening-ports";
            var (repo, app, _) = Sample();
            var def = repo.Metamodel.Property(key);
            True(def is { Infrastructure: true, DataType: PropertyTypes.Text } && def.AppliesTo.Contains("application"), "définition applicative");
            app.Properties.Add(new PropertyValue { Key = key, Value = "TCP 1433" });
            Equal<string?>(null, ReadScope.Project(repo).Objects["a"].Get(key), "écoute masquée");
            Equal("TCP 1433", app.Get(key), "écoute conservée");
        });

        Test("024 : une propriété marquée par défaut est retirée au « métier », copie faite, source intacte", () =>
        {
            var (repo, app, rel) = Sample();
            var metier = ReadScope.Project(repo);
            var vue = metier.Objects["a"];
            Equal<string?>(null, vue.Get("run.perimeter"), "run.perimeter retiré");
            Equal<string?>("DAF", vue.Get("org.owner"), "org.owner gardé");
            Equal<string?>("VALEUR-TEMOIN", vue.Get("note.interne"), "jamais classée : gardée par le moteur (024 point 4)");
            True(!ReferenceEquals(vue, app), "copie, pas l'objet source");
            Equal<string?>("SRV-TEMOIN-42", app.Get("run.perimeter"), "la source garde la valeur");
            Equal(0, metier.Relationships["r"].Properties.Count, "vlan.id retiré de la relation");
            Equal(1, rel.Properties.Count, "la relation source garde sa valeur");
            True(ReferenceEquals(metier.Objects["d"], repo.Objects["d"]), "un objet sans valeur marquée reste partagé");
        });

        Test("024 : la marque posée à la main l'emporte sur le défaut, dans les deux sens", () =>
        {
            var (repo, _, _) = Sample();
            repo.Metamodel.PropertyDefinitions.Add(new PropertyDefinition { Key = "run.perimeter", Infrastructure = false });
            repo.Metamodel.PropertyDefinitions.Add(new PropertyDefinition { Key = "note.interne", Infrastructure = true });
            var vue = ReadScope.Project(repo).Objects["a"];
            Equal<string?>("SRV-TEMOIN-42", vue.Get("run.perimeter"), "classée visible au métier");
            Equal<string?>(null, vue.Get("note.interne"), "marquée à la main");
            Equal<bool?>(null, new PropertyDefinition { Key = "org.owner" }.EffectiveInfrastructure, "jamais classée");
            Equal<bool?>(true, new PropertyDefinition { Key = "run.perimeter" }.EffectiveInfrastructure, "défaut de la 024");
        });
    }
}
