using AeTool.Core;

namespace AeTool.Connectors;

/// <summary>Anomalie d'import : signalée, jamais corrigée en silence.</summary>
public sealed record Anomaly(string Severity, string Code, string Message, string? Ref = null);

/// <summary>Une valeur remplacée (After renseigné) ou effacée (After null) par l'import.</summary>
public sealed record Overwrite(string ObjectId, string ObjectName, string Property, string Label, string Before, string? After);

public sealed class Tally
{
    public int Added { get; set; }
    public int Updated { get; set; }
    public int Unchanged { get; set; }
    public int Archived { get; set; }
    public int Total => Added + Updated + Unchanged;
}

public sealed class ImportReport
{
    public string Source { get; set; } = "";
    public IdentityReview? IdentityReview { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    public Dictionary<string, Tally> Counts { get; set; } = new();
    public List<Anomaly> Anomalies { get; set; } = new();
    public List<string> Notes { get; set; } = new();
    /// <summary>
    /// Valeurs que l'import Archi a remplacées ou effacées alors qu'elles avaient pu être saisies ici (décision 014, point 3) :
    /// Archi gagne, et on prévient.
    /// </summary>
    public List<Overwrite> Overwrites { get; set; } = new();
    /// <summary>Objets créés ici que cet import a fait passer sous la maîtrise d'Archi (décision 014, point 2).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public List<string> Returned { get; } = new();
    /// <summary>Vues dessinées ici que cet import a fait passer sous la maîtrise d'Archi (même règle que 014 et 015).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public List<string> ReturnedViews { get; } = new();
    /// <summary>Relations créées ici que cet import a fait passer sous la maîtrise d'Archi (décision 015).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public int ReturnedRelations { get; set; }
    /// <summary>Vues créées ou mises à jour par l'import, pour y mener directement (import draw.io).</summary>
    public List<string>? Views { get; set; }

    public Tally For(string category)
    {
        if (!Counts.TryGetValue(category, out var t)) Counts[category] = t = new Tally();
        return t;
    }

    public void Warn(string code, string message, string? reference = null) =>
        Anomalies.Add(new Anomaly("avertissement", code, message, reference));

    public void Error(string code, string message, string? reference = null) =>
        Anomalies.Add(new Anomaly("erreur", code, message, reference));
}
