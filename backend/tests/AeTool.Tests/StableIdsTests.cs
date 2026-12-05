using System.Text.RegularExpressions;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>Refonte statique, lot 0 : identifiants déterministes (deux constructions identiques, mêmes identifiants).</summary>
public static class StableIdsTests
{
    public static void Run()
    {
        Test("identifiants stables : même clé, même identifiant, d'un référentiel à l'autre, à la casse et aux accents près", () =>
        {
            var a = new Repository();
            var b = new Repository();
            var id = StableIds.Object(a, "saisie", "application", "Mon Espace Eau");
            Equal(id, StableIds.Object(b, "saisie", "application", "mon espace eau"), "même objet");
            True(Regex.IsMatch(id, "^id-[0-9a-f]{32}$"), "forme d'avant : " + id);
            True(id != StableIds.Object(a, "saisie", "donnee", "Mon Espace Eau"), "un autre type donne un autre identifiant");
            Equal(StableIds.Relation(a, "acces", "x", "y"), StableIds.Relation(b, "acces", "x", "y"), "même relation");
            True(StableIds.Relation(a, "flux", "x", "y", "F1") != StableIds.Relation(a, "flux", "x", "y", "F2"), "deux flux nommés entre les mêmes applications");
        });

        Test("identifiants stables : une clé déjà prise reçoit le rang suivant, lui aussi stable", () =>
        {
            var a = new Repository();
            var first = StableIds.Object(a, "saisie", "application", "CRM");
            a.Objects[first] = new ArchObject { Id = first, TypeKey = "application", Name = "CRM" };
            var second = StableIds.Object(a, "saisie", "application", "CRM");
            True(second != first, "pas de collision");
            var b = new Repository();
            b.Objects[first] = new ArchObject { Id = first, TypeKey = "application", Name = "CRM" };
            Equal(second, StableIds.Object(b, "saisie", "application", "CRM"), "le rang 2 est le même partout");
        });

        Test("identifiants stables : désigner un maître sans accès crée le même accès dans deux constructions (Hydréane)", () =>
        {
            string Created()
            {
                var repo = Imported(out _, File.ReadAllText(Path.Combine(ExampleDatasetTests.Locate()!, "hydreane-referentiel.xml")));
                var data = repo.ActiveObjects.First(o => o.Name == "Référentiel abonnés et contrats").Id;
                var app = repo.ActiveObjects.First(o => o.Name == "FINEO").Id;
                return DataMasters.Designate(repo, data, app, DataMasters.Mode.Add).Created?.Id ?? "aucun accès créé";
            }
            var one = Created();
            True(one.StartsWith("id-"), one);
            Equal(one, Created(), "même identifiant d'accès");
        });
    }
}
