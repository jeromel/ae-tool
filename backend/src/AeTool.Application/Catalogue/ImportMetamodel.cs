using AeTool.Core;

namespace AeTool.Application.Catalogue;

public static class ImportMetamodel
{
    public abstract record Result;
    public sealed record Invalid(string Reason, string[]? Errors = null) : Result;
    public sealed record Accepted(Metamodel Model) : Result;

    // Le candidat est désérialisé à part. Seule la validation complète autorise le remplacement.
    public static Result Execute(Repository repo, Metamodel incoming, string user)
    {
        KeepUsedTypes(repo, incoming);
        var layers = LayerRules.CheckImport(incoming.Layers, incoming.ObjectTypes.Select(t => t.LayerKey));
        if (layers is LayerRules.Invalid invalid) return new Invalid(invalid.Reason);
        if (layers is LayerRules.InUse) return new Invalid("Une couche référencée par un type importé ou conservé manque dans le fichier.");
        var errors = Transcoder.Errors(incoming, incoming.Transcoding);
        if (errors.Count > 0)
            return new Invalid("Matrice de transcodification invalide.", errors.Select(e => e.Message).ToArray());
        repo.Metamodel = incoming;
        repo.Log(user, "Métamodèle importé");
        return new Accepted(incoming);
    }

    /// <summary>On ne détruit jamais de données : un type utilisé mais absent du métamodèle importé est conservé, archivé.</summary>
    private static void KeepUsedTypes(Repository repo, Metamodel incoming)
    {
        foreach (var used in repo.Objects.Values.Select(o => o.TypeKey).Distinct())
            if (incoming.Type(used) is null && repo.Metamodel.Type(used) is { } kept)
            {
                incoming.ObjectTypes.Add(kept.ArchivedCopy());
            }
        foreach (var used in repo.Relationships.Values.Select(r => r.TypeKey).Distinct())
            if (incoming.RelType(used) is null && repo.Metamodel.RelType(used) is { } kept)
            {
                incoming.RelationshipTypes.Add(kept.ArchivedCopy());
            }
    }
}
