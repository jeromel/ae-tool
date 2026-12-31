using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

public static class QualityCoverageTests
{
    public static void Run()
    {
        var today = new DateOnly(2028, 2, 29);
        Test("qualité : affectation, alias et conflits ne comptent chaque application qu’une fois", () =>
        {
            var repo = new Repository();
            var app = repo.Objects["app"] = new ArchObject { Id = "app", TypeKey = repo.Metamodel.FirstTypeWith(Roles.Application)!.Key };
            var org = repo.Objects["org"] = new ArchObject { Id = "org", TypeKey = "acteur", Name = "Direction" };
            repo.Relationships["r"] = new Relationship { Id = "r", TypeKey = "affectation", SourceId = "org", TargetId = "app" };
            string? Key() => QualityCoverage.Of(repo, today).Items.Single(r => r.Id == "app").BusinessKey;
            Equal("org:org", Key());
            org.Set("ae.alias", "DIR");
            app.Set(CatalogueModel.BusinessOwner, "dir");
            Equal("org:org", Key());
            repo.Objects["other"] = new ArchObject { Id = "other", TypeKey = "acteur", Name = "DIR" };
            Equal("ambiguous", Key());
            app.Set(CatalogueModel.BusinessOwner, "Inconnu");
            Equal("ambiguous", Key());
        });

        Test("qualité : dates manquantes, date future, frontière des douze mois et archives", () =>
        {
            var repo = new Repository();
            void Add(string id, DateTime? reviewed) => repo.Objects[id] = new ArchObject
            {
                Id = id, TypeKey = "test", ReviewedAt = reviewed, EnteredAt = new DateTime(2020, 1, 1)
            };
            Add("missing", null);
            Add("future", new DateTime(2028, 3, 1));
            Add("old", new DateTime(2027, 2, 27, 23, 59, 59));
            Add("recent", new DateTime(2027, 2, 28));
            Add("retired", null);
            repo.Objects["retired"].Archived = true;
            var rows = QualityCoverage.Of(repo, today).Items;
            Equal(4, rows.Count);
            foreach (var row in rows) Equal(row.Id, row.Freshness);
        });

        Test("qualité : obligations du métamodèle, valeurs vides et responsabilités distinctes", () =>
        {
            var repo = new Repository();
            repo.Metamodel.PropertyDefinitions.Clear();
            repo.Metamodel.PropertyDefinitions.Add(new() { Key = "code", Required = true, AppliesTo = ["x"] });
            var a = repo.Objects["a"] = new ArchObject { Id = "a", TypeKey = "x", Owner = " Alice ", Documentation = " " };
            a.Set(CatalogueModel.BusinessOwner, "Direction");
            a.Set(CatalogueModel.DataOwner, "Bob");
            a.Set("code", " ");
            repo.Objects["b"] = new ArchObject { Id = "b", TypeKey = "y", Owner = " ", Documentation = "Description" };
            var rows = QualityCoverage.Of(repo, today).Items;
            var x = rows.Single(r => r.Id == "a");
            var y = rows.Single(r => r.Id == "b");
            True(!x.Documented && x.Complete == false, "champ applicable absent");
            True(y.Documented && y.Complete is null && y.Owner is null, "aucune obligation");
            True(x.Owner == "Alice" && x.BusinessOwner == "Direction (texte)" && x.DataOwner == "Bob", "trois champs distincts");
            a.Set("code", "01");
            True(QualityCoverage.Of(repo, today).Items.Single(r => r.Id == "a").Complete == true, "champ renseigné");
        });
    }
}
