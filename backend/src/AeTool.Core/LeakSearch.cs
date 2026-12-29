using System.Text.Json;
using System.Text.RegularExpressions;

namespace AeTool.Core;

/// <summary>Une chaîne trouvée : ce qu'on cherchait, d'où elle vient, le fichier et le champ où elle figure.</summary>
public sealed record LeakHit(string Value, string Origin, string File, string Field);

/// <summary>
/// Ce que le point de vue retire, à chercher dans un export (029 §6, point 5 ; revue de Colbert, 10/12, point 6) : les
/// objets et relations retirés par le point de vue (types exclus, infrastructure), et les valeurs des propriétés qu'il
/// retire. Un objet hors du périmètre n'est pas un secret, seulement hors sujet : il n'est pas cherché.
/// </summary>
public sealed class LeakTargets
{
    /// <summary>Identifiants, noms et autres noms : cherchés partout, y compris dans un texte gardé (026, point 4).</summary>
    public Dictionary<string, string> Names { get; } = new(StringComparer.Ordinal);
    /// <summary>Valeurs retirées : une fuite si elles forment un champ entier ; ignorées, et listées, dans un texte gardé.</summary>
    public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);
    /// <summary>Homonymes et chaînes trop courtes : non cherchés, et dits dans le rapport.</summary>
    public List<string> Skipped { get; } = new();

    /// <summary>Plus court, un nom se retrouve partout (« DB », « SI ») : il est écarté et dit dans le rapport.</summary>
    public const int MinLength = 3;

    /// <param name="source">Le référentiel complet.</param>
    /// <param name="viewpointOnly">Le référentiel projeté par le point de vue seul, sans le périmètre.</param>
    public static LeakTargets Of(Repository source, Repository viewpointOnly)
    {
        var t = new LeakTargets();
        // Homonymes (026) : un nom identique à celui d'un objet gardé n'est pas cherché.
        var keptNames = viewpointOnly.Objects.Values.SelectMany(o => CreationPlan.Aliases(o).Prepend(o.Name)).Select(n => n.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        void Name(string? value, string origin)
        {
            var v = value?.Trim();
            if (string.IsNullOrEmpty(v)) return;
            if (keptNames.Contains(v)) { t.Skipped.Add($"« {v} » ({origin}) : homonyme d'un objet gardé"); return; }
            if (v.Length < MinLength) { t.Skipped.Add($"« {v} » ({origin}) : trop court pour être cherché"); return; }
            t.Names.TryAdd(v, origin);
        }
        foreach (var o in source.Objects.Values.Where(o => !viewpointOnly.Objects.ContainsKey(o.Id)))
        {
            Name(o.Id, "identifiant d'un objet retiré");
            Name(o.Name, "nom d'un objet retiré");
            foreach (var a in CreationPlan.Aliases(o)) Name(a, $"autre nom de {o.Name}");
        }
        foreach (var r in source.Relationships.Values.Where(r => !viewpointOnly.Relationships.ContainsKey(r.Id)))
            Name(r.Id, "identifiant d'une relation retirée");

        // Valeurs retirées des objets et relations gardés, pour les seules propriétés marquées « infrastructure » (024) :
        // une propriété libre jamais classée est retirée par prudence (027 §1.4), pas parce qu'elle est secrète. Sa valeur
        // (« Fonctionnelle ») peut être un mot de l'outil, et la chercher refuserait tout export (revue de Colbert, point 6).
        var marked = source.Metamodel.PropertyDefinitions.Where(d => d.EffectiveInfrastructure == true).Select(d => d.Key)
            .Concat(PropertyDefinition.DefaultInfrastructure).ToHashSet();
        // Une valeur d'une liste du métamodèle (« LDAPS », liste du protocole) est un mot de l'outil, publié avec le métamodèle :
        // elle n'est pas cherchée, et le rapport le dit.
        // Les solutions d'accès privé sont propres au site, retirées du métamodèle servi (023 point 11) : elles sont cherchées.
        var vocabulary = source.Metamodel.PropertyDefinitions.Where(d => d.DataType == PropertyTypes.List && d.Key != AccessPoints.Solution)
            .SelectMany(d => d.AllowedValues).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Les mots que la projection écrit elle-même (valeurs réduites de l'accès et de l'échéance) : un site qui les aurait
        // pour valeur d'une propriété retirée ne doit pas faire refuser l'export (Colbert, écart 2 de U21).
        vocabulary.UnionWith(LeakSearch.ReducedWords);
        if (viewpointOnly.Metamodel.Property(AccessPoints.Solution) is { AllowedValues.Count: 0 })
            foreach (var solution in source.Metamodel.Property(AccessPoints.Solution)?.AllowedValues ?? [])
                if (solution.Trim().Length >= MinLength) t.Names.TryAdd(solution.Trim(), "solution d'accès privé");
        void Values(IEnumerable<PropertyValue> before, IEnumerable<PropertyValue> after, string owner)
        {
            var kept = after.Select(p => (p.Key, p.Value)).ToHashSet();
            foreach (var p in before.Where(p => marked.Contains(p.Key) && !kept.Contains((p.Key, p.Value))))
                if (p.Value?.Trim() is { } w && vocabulary.Contains(w)) t.Skipped.Add($"« {w} » ({p.Key} de {owner}) : valeur d'une liste du métamodèle");
                // Une date de vérification seule ne désigne rien, et d'autres dates gardées peuvent l'égaler (025 point 2 bis).
                else if (p.Key == AccessPoints.VerifiedOn) t.Skipped.Add($"« {p.Value} » ({p.Key} de {owner}) : une date seule");
                else if (p.Value?.Trim() is { Length: >= MinLength } v && !keptNames.Contains(v)) t.Values.TryAdd(v, $"{p.Key} de {owner}");
                else if (p.Value?.Trim() is { Length: > 0 } s) t.Skipped.Add($"« {s} » ({p.Key} de {owner}) : trop court ou homonyme");
        }
        foreach (var o in viewpointOnly.Objects.Values) Values(source.Objects[o.Id].Properties, o.Properties, o.Name);
        // 032 §1 point 4 : l'adresse d'un lien que la vue retire (chemin local, lien non coché) est une fuite où qu'elle soit.
        var links = source.Metamodel.PropertyDefinitions.Where(d => d.DataType == PropertyTypes.Link).Select(d => d.Key).ToHashSet();
        // Une adresse cochée sur un autre objet sort légitimement : elle n'est pas cherchée.
        var shown = source.Objects.Values.SelectMany(o => o.Properties.Where(p => links.Contains(p.Key)))
            .SelectMany(p => DocumentLinks.Parse(DocumentLinks.ForView(p.Value))).Select(l => l.Address.Trim()).ToHashSet();
        foreach (var o in source.Objects.Values)
            foreach (var p in o.Properties.Where(p => links.Contains(p.Key)))
                foreach (var address in DocumentLinks.Removed(p.Value).Where(a => a.Length >= MinLength && !shown.Contains(a)))
                    t.Names.TryAdd(address, $"adresse d'un lien retiré de {o.Name}");
        // Décision 988234c : une adresse interne retirée d'un fichier exporté est une fuite où qu'elle soit, adresse et hôte.
        foreach (var o in source.Objects.Values.Where(o => o.TypeKey == AccessPoints.TypeKey && o.Get(AccessPoints.Address) is not null))
            if (viewpointOnly.Objects.TryGetValue(o.Id, out var kept) && kept.Get(AccessPoints.Address) is null)
                foreach (var a in new[] { o.Get(AccessPoints.Address)!, AccessPoints.HostOf(o.Get(AccessPoints.Address)!) }.Where(a => a.Length >= MinLength))
                    t.Names.TryAdd(a, $"adresse interne de {o.Name}");
        foreach (var r in viewpointOnly.Relationships.Values) Values(source.Relationships[r.Id].Properties, r.Properties, r.Name ?? r.Id);
        // 042 : le constat d'une étape est réservé aux valideurs. Ses textes et ses valeurs propres ne sortent jamais. Un motif
        // se cherche comme champ entier, et seulement si c'est une phrase : un mot seul (« Serveur », « Prévue ») se retrouve dans
        // tout export sans rien révéler, et le constat ne se corrige plus.
        var published = source.Scenarios.Values.SelectMany(s => s.Steps).Select(s => s.Publication).OfType<StepPublication>().ToList();
        var open = published.Count == 0 ? [] : PublicTexts(viewpointOnly);
        foreach (var p in published)
        {
            foreach (var text in p.Lines.Select(l => l.Reason).Concat(p.Unplanned.Values).OfType<string>().Select(x => x.Trim()).Distinct())
                if (text.Length < 12 || !text.Contains(' ')) t.Skipped.Add($"« {text} » (motif du constat d'une étape) : trop court pour être cherché");
                else if (open.Contains(text) || vocabulary.Contains(text)) t.Skipped.Add($"« {text} » (motif du constat d'une étape) : même texte qu'un contenu gardé");
                else t.Values.TryAdd(text, "motif du constat d'une étape");
            // Une valeur portée depuis dans l'existant se lit sur la fiche : seul ce qui reste à porter est cherché.
            foreach (var r in p.Requests.Where(r => !r.Done(source) && r.Wanted != r.Planned && r.Wanted is { Length: >= MinLength } w && !vocabulary.Contains(w) && !keptNames.Contains(w)))
                t.Values.TryAdd(r.Wanted!, $"correction en attente de {r.Label}");
        }
        return t;
    }

    /// <summary>
    /// Les textes que la vue publie de toute façon, libellés du métamodèle compris : retrouver l'un d'eux n'apprend rien. Les
    /// constats sont sautés, sinon une projection qui les laisserait passer ferait taire la fouille.
    /// </summary>
    private static HashSet<string> PublicTexts(Repository kept)
    {
        var all = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Walk(JsonElement e)
        {
            if (e.ValueKind == JsonValueKind.String) { if (e.GetString()?.Trim() is { Length: >= MinLength } s) all.Add(s); }
            else if (e.ValueKind == JsonValueKind.Array) foreach (var x in e.EnumerateArray()) Walk(x);
            else if (e.ValueKind == JsonValueKind.Object)
                foreach (var p in e.EnumerateObject().Where(p => p.Name is not (nameof(TrajectoryStep.Publication) or nameof(Repository.Journal)))) Walk(p.Value);
        }
        using var document = JsonSerializer.SerializeToDocument(kept);
        Walk(document.RootElement);
        return all;
    }
}

/// <summary>
/// La fouille d'un export (G3, forme ratifiée de la 026 point 4, df204bb), réécrite en C# : elle passe sur chaque fichier
/// de données avant l'écriture du zip. Un nom, un autre nom ou un identifiant retiré, trouvé où que ce soit, est une
/// fuite, en clair comme encodé dans une adresse. Une valeur retirée est une fuite si elle forme à elle seule un champ
/// (valeur JSON, nœud de texte) ; à l'intérieur d'un texte gardé, elle est ignorée et listée pour relecture.
/// </summary>
public sealed class LeakSearch
{
    /// <summary>Mots écrits par la projection : jamais une fuite.</summary>
    public static readonly IReadOnlySet<string> ReducedWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        AccessPoints.ByPrivateAccess, AccessPoints.NotRemote, AccessPoints.NotFilled,
        Obsolescence.OutOfSupport, Obsolescence.Within12Months, Obsolescence.Later, Obsolescence.Unknown,
    };

    public List<LeakHit> Leaks { get; } = new();
    public List<LeakHit> Ignored { get; } = new();

    // Deux emplacements du métamodèle publient les discriminants livrés avec le produit.
    // Les noms retirés restent contrôlés partout, ainsi que ces mêmes valeurs dans les fiches.
    private static readonly Lazy<HashSet<string>> BuiltInSubtypes = new(() =>
        Metamodel.Default().Transcoding.Elements.Where(e => e.WhenProperty == CatalogueModel.Subtype)
            .Select(e => e.WhenValue).OfType<string>().ToHashSet(StringComparer.Ordinal));

    private readonly LeakTargets _targets;
    private readonly List<(string Needle, string Value, string Origin)> _names;

    // Seuls les libellés livrés, inchangés et présents dans le périmètre exporté sont publics.
    private readonly Dictionary<(string Layer, string Type), string> _typeLabels = new();
    private readonly Dictionary<string, string> _objectLabels = new();

    public LeakSearch(LeakTargets targets, Repository? visible = null)
    {
        if (visible is not null)
        {
            var shipped = Metamodel.Default();
            var publicTypes = visible.Metamodel.ObjectTypes
                .Where(t => !t.Archived && shipped.Type(t.Key)?.Label == t.Label && BuiltInSubtypes.Value.Contains(t.Label))
                .ToDictionary(t => t.Key);
            foreach (var o in visible.ActiveObjects)
            {
                if (!publicTypes.TryGetValue(o.TypeKey, out var type)) continue;
                _typeLabels[(type.LayerKey, type.Key)] = type.Label;
                _objectLabels[o.Id] = type.Label;
            }
        }
        _targets = targets;
        // Chaque nom est cherché tel quel et sous sa forme d'adresse (« objets/VM%20FACT » dans un lien).
        _names = targets.Names.SelectMany(kv => new[] { (kv.Key, kv.Key, kv.Value), (Uri.EscapeDataString(kv.Key), kv.Key, kv.Value) })
            .Where(n => n.Item1.Length > 0).Distinct().ToList();
    }

    /// <summary>Un fichier JSON : chaque clé et chaque chaîne, une fois décodée (les « é » ne cachent rien).</summary>
    public void Json(string file, JsonElement root) => Walk(file, root, "$");

    /// <summary>Un texte (HTML) : les noms partout, les valeurs retirées comme nœud de texte entier.</summary>
    public void Text(string file, string text)
    {
        foreach (var (needle, value, origin) in _names)
            if (text.Contains(needle, StringComparison.Ordinal)) Leaks.Add(new(value, origin, file, "texte"));
        foreach (var (value, origin) in _targets.Values)
            if (text.Contains(">" + value + "<", StringComparison.Ordinal)) Leaks.Add(new(value, origin, file, "nœud de texte"));
            else if (text.Contains(value, StringComparison.Ordinal)) Ignored.Add(new(value, origin, file, "dans un texte"));
    }

    private bool PublicLabel(string file, string path, JsonElement parent, string value, string? context)
    {
        if (parent.ValueKind != JsonValueKind.Object || !BuiltInSubtypes.Value.Contains(value)) return false;
        string Key(string field) => parent.TryGetProperty(field, out var key) && key.ValueKind == JsonValueKind.String
            ? key.GetString()! : "";
        bool Matches(string id) => id.Length > 0 && _objectLabels.GetValueOrDefault(id) == value;
        if (file == "data/existant/summary.js")
            return Regex.IsMatch(path, @"^\$\.layers\[[0-9]+\]\.types\[[0-9]+\]\.label\z")
                && context is not null && _typeLabels.GetValueOrDefault((context, Key("key"))) == value;
        if (file == "data/existant/spaces~2Fflows.js")
            return Regex.IsMatch(path, @"^\$\[[0-9]+\]\.(source|target)Type\z")
                && Matches(Key(path.EndsWith(".sourceType", StringComparison.Ordinal) ? "sourceId" : "targetId"));
        if (file.StartsWith("data/existant/diagrams~2F", StringComparison.Ordinal))
            return Regex.IsMatch(path, @"^\$\.nodes\[[0-9]+\]\.typeLabel\z") && Matches(Key("elementId"));
        if (file.StartsWith("data/existant/objects~2F", StringComparison.Ordinal))
            return Regex.IsMatch(path, @"^\$\.(brief|(incoming|outgoing)\[[0-9]+\]\.other)\.typeLabel\z") && Matches(Key("id"));
        if (file.StartsWith("data/existant/chaines~2Fimpact~2F", StringComparison.Ordinal))
            return path == "$.object.typeLabel" && Matches(Key("id"));
        if (!file.StartsWith("data/existant/parcours~2F", StringComparison.Ordinal)) return false;
        if (path == "$.focus.typeLabel") return Matches(Key("id"));
        return context is not null && path == $"$.symbols.{context}.typeLabel" && Matches(context);
    }

    private void Walk(string file, JsonElement e, string path, JsonElement parent = default, string? context = null)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var p in e.EnumerateObject())
                {
                    String(file, p.Name, path + " (clé)");
                    // Conserver la clé JSON brute. Un identifiant de symbole peut lui-même contenir un point.
                    var next = path == "$.symbols" ? p.Name : context;
                    if (p.Name == "types" && file == "data/existant/summary.js"
                        && e.TryGetProperty("key", out var layer) && layer.ValueKind == JsonValueKind.String)
                        next = layer.GetString();
                    Walk(file, p.Value, path + "." + p.Name, e, next);
                }
                break;
            case JsonValueKind.Array:
                var i = 0;
                foreach (var item in e.EnumerateArray()) Walk(file, item, $"{path}[{i++}]", context: context);
                break;
            case JsonValueKind.String:
                String(file, e.GetString() ?? "", path, parent, context);
                break;
        }
    }

    private void String(string file, string s, string path, JsonElement parent = default, string? context = null)
    {
        if (s.Length == 0) return;
        foreach (var (needle, value, origin) in _names)
            if (s.Contains(needle, StringComparison.Ordinal)) Leaks.Add(new(value, origin, file, path));
        foreach (var (value, origin) in _targets.Values)
        {
            if (s == value && file == "data/existant/metamodel.js" && BuiltInSubtypes.Value.Contains(value)
                && System.Text.RegularExpressions.Regex.IsMatch(path, @"^\$\.(objectTypes\[[0-9]+\]\.label|transcoding\.elements\[[0-9]+\]\.whenValue)$"))
                Ignored.Add(new(value, origin, file, path + " (sous-type livré)"));
            else if (s == value && PublicLabel(file, path, parent, value, context))
                Ignored.Add(new(value, origin, file, path + " (libellé du type visible)"));
            else if (s.Trim() == value) Leaks.Add(new(value, origin, file, path));
            else if (s.Contains(value, StringComparison.Ordinal)) Ignored.Add(new(value, origin, file, path));
        }
    }
}
