using System.Text.Json;
using AeTool.Core;

namespace AeTool.Connectors;

/// <summary>
/// 033 §8 : les décisions de démonstration, chargées par « Tout importer », comme les trajectoires. Le format est celui du
/// référentiel (`{ "Decisions": { id: décision } }`), sans second schéma. Rien n'est injecté au démarrage.
/// - Une décision qui cite un objet inconnu, ou dont la nature ou le statut est inconnu, n'est pas chargée.
/// - Un successeur doit être dans le fichier ou dans le registre.
/// - Un second chargement remplace les décisions du fichier (par identifiant), sans les doubler ; les autres restent.
/// - Le journal reçoit une ligne, sans aucun texte libre des décisions (033 §4 point 5).
/// </summary>
public static class DecisionImporter
{
    public const string Category = "Décisions";

    private sealed class FileShape
    {
        public Dictionary<string, ArchDecision> Decisions { get; set; } = new();
    }

    public static ImportReport Import(Stream stream, Repository repo, string user)
    {
        var report = new ImportReport { Source = "decisions" };
        var tally = report.For(Category);
        FileShape? file;
        try { file = JsonSerializer.Deserialize<FileShape>(stream); }
        // InvalidOperationException : texte dont l'encodage est invalide, que le lecteur JSON ne classe pas en erreur de format.
        catch (Exception x) when (x is JsonException or InvalidOperationException) { report.Error("fichier-illisible", $"Fichier de décisions illisible : {x.Message}"); return report; }
        if (file?.Decisions is null || file.Decisions.Count == 0) { report.Error("fichier-vide", "Le fichier ne contient aucune décision."); return report; }

        if (file.Decisions.Values.Any(d => d?.Links is null || d.FollowUp is null || d.History is null || d.History.Any(h => h is null) || d.Subject is null || d.Choice is null || d.Links.Any(id => id is null)))
        { report.Error("fichier-illisible", "Fichier de décisions illisible : une décision est vide, ou l'un de ses champs obligatoires l'est."); return report; }

        var incoming = file.Decisions.Select(kv => { kv.Value.Id = string.IsNullOrEmpty(kv.Value.Id) ? kv.Key : kv.Value.Id; return kv.Value; }).ToList();
        var accepted = new List<ArchDecision>();
        foreach (var d in incoming)
        {
            var previousOpinion = repo.Decisions.GetValueOrDefault(d.Id)?.OpinionId;
            // Un fichier d'échange antérieur (ou expurgé) peut omettre la citation.
            d.OpinionId = d.OpinionId is null ? previousOpinion : d.OpinionId.Trim();
            string? problem =
                repo.Objects.ContainsKey(d.Id) || repo.Relationships.ContainsKey(d.Id) || repo.Scenarios.ContainsKey(d.Id) ? "cet identifiant désigne déjà un autre élément du référentiel"
                : string.IsNullOrWhiteSpace(d.Subject) || string.IsNullOrWhiteSpace(d.Choice) ? "sujet ou choix vide"
                : !DecisionNatures.All.Contains(d.Nature) ? $"nature « {d.Nature} » inconnue"
                : !DecisionStatuses.All.Contains(d.Status) ? $"statut « {d.Status} » inconnu"
                : !DecisionRealisations.All.Contains(d.Realisation) ? $"réalisation « {d.Realisation} » inconnue"
                : d.Links.FirstOrDefault(id => !repo.Objects.ContainsKey(id)) is { } unknown ? $"l'objet « {unknown} » n'existe pas dans le référentiel"
                : DocumentLinks.Problem(d.Documents) ?? DecisionRegister.OpinionProblem(repo, d.OpinionId, previousOpinion, d.Links);
            if (problem is not null) { report.Error("decision-refusee", $"Décision {d.Id} : {problem}. Décision non chargée.", d.Id); continue; }
            accepted.Add(d);
        }
        // Un successeur absent : la décision remplacée n'est pas chargée (elle pointerait dans le vide).
        bool changed;
        do
        {
            changed = false;
            foreach (var d in accepted.ToList())
                if (d.SuccessorId is { } s && accepted.All(a => a.Id != s) && !(repo.Decisions.ContainsKey(s) && incoming.All(i => i.Id != s)))
                {
                    report.Error("successeur-absent", $"Décision {d.Id} : son successeur n'est pas chargé. Décision non chargée.", d.Id);
                    accepted.Remove(d); changed = true;
                }
        } while (changed);

        var now = DateTime.UtcNow;
        foreach (var d in accepted)
        {
            if (repo.Decisions.ContainsKey(d.Id)) tally.Updated++; else tally.Added++;
            d.CreatedBy = string.IsNullOrEmpty(d.CreatedBy) ? user : d.CreatedBy;
            if (d.CreatedAt == default) d.CreatedAt = now;
            d.UpdatedBy = string.IsNullOrEmpty(d.UpdatedBy) ? user : d.UpdatedBy;
            if (d.UpdatedAt == default) d.UpdatedAt = now;
            d.Version = Math.Max(1, d.Version);
            // Un registre ne sort pas : la case « visible dans les vues exportées » n'existe pas pour une décision.
            if (d.Documents is not null) d.Documents = DocumentLinks.Format(DocumentLinks.Parse(d.Documents).Select(l => l with { Exported = false }));
            repo.Decisions[d.Id] = d;
        }
        if (accepted.Count > 0)
            repo.Log(user, "Décisions importées", DecisionRegister.Kind, null, null, $"{accepted.Count} décision(s)");
        return report;
    }
}
