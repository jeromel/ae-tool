using System.Globalization;

namespace AeTool.Core;

/// <summary>Un point d'accès d'une application, lu depuis son objet « interface applicative » (décision 023, point 1).</summary>
public sealed record AccessPoint(
    string Id, string Name, string ApplicationId, string ApplicationName, string? Address, string? Protocol, string? Exposure,
    string? For, string? VerifiedOn, string? PrivateAccess, string? Solution, string? Distance);

/// <summary>Valeurs saisies ou importées pour un point d'accès ; null veut dire « inchangé » à la mise à jour.</summary>
public sealed record AccessValues(
    string Address, string? Protocol, string? Exposure, string? For, string? PrivateAccess, string? Solution, DateOnly? VerifiedOn);

/// <summary>
/// Points d'accès des applications (décision 023, chemin juste du 10/12) : un objet `interface-applicative` composé par
/// l'application, qui porte l'adresse, le protocole, l'exposition, « pour », la date de vérification et l'accès privé.
/// - L'adresse est gardée sous sa forme normale (point 3) : hôte en minuscules et en forme ASCII, schéma en minuscules.
/// - `acces-prive` et `acces-prive.solution` sont de l'infrastructure (point 11). Une vue sans l'infrastructure reçoit à
///   la place la valeur réduite `acces-distance` de la décision 025 (point 2 bis).
/// </summary>
public static class AccessPoints
{
    public const string TypeKey = "interface-applicative";
    public const string Address = "adresse";
    public const string Protocol = "protocole";
    public const string Exposure = "exposition";
    public const string For = "pour";
    public const string VerifiedOn = "verifie-le";
    public const string PrivateAccess = "acces-prive";
    public const string Solution = "acces-prive.solution";
    /// <summary>Valeur réduite (025, point 2 bis) : seule trace de l'accès privé dans une vue sans l'infrastructure.</summary>
    public const string Distance = "acces-distance";

    public const string Internet = "internet";
    public const string Internal = "réseau interne";
    public const string Partner = "réseau partenaire";
    public const string Published = "publié";
    public const string ToPublish = "à publier";
    public const string NotConcerned = "non concerné";
    public const string ByPrivateAccess = "par l'accès privé";
    public const string NotRemote = "non accessible à distance";
    public const string NotFilled = "non renseigné";

    public static readonly string[] Protocols = { "HTTPS", "HTTP", "autre" };
    public static readonly string[] Exposures = { Internet, Internal, Partner };
    public static readonly string[] Uses = { "usagers", "agents", "administration", "API", "partenaires" };
    public static readonly string[] PrivateStates = { Published, ToPublish, NotConcerned };

    /// <summary>
    /// Forme normale d'une adresse : une URL http ou https garde son chemin, avec le schéma et l'hôte en minuscules et
    /// l'hôte en forme ASCII ; un nom nu devient son hôte normal. Null si ce n'est ni l'une ni l'autre.
    /// </summary>
    public static string? Normalize(string? raw)
    {
        var s = (raw ?? "").Trim();
        if (s.Length == 0 || s.Any(char.IsWhiteSpace)) return null;
        var hasScheme = s.Contains("://", StringComparison.Ordinal);
        if (!Uri.TryCreate(hasScheme ? s : "https://" + s, UriKind.Absolute, out var u)) return null;
        if (u.Scheme != Uri.UriSchemeHttps && u.Scheme != Uri.UriSchemeHttp) return null;
        if (string.IsNullOrEmpty(u.IdnHost) || !string.IsNullOrEmpty(u.UserInfo)) return null;
        var host = u.IdnHost.ToLowerInvariant();
        if (!hasScheme) return u.IsDefaultPort && u.PathAndQuery == "/" ? host : null;
        var port = u.IsDefaultPort ? "" : ":" + u.Port.ToString(CultureInfo.InvariantCulture);
        var path = u.PathAndQuery == "/" && !s.EndsWith('/') ? "" : u.PathAndQuery;
        return $"{u.Scheme}://{host}{port}{path}{u.Fragment}";
    }

    /// <summary>Protocole déduit d'une adresse : HTTPS ou HTTP selon le préfixe, rien pour un nom nu.</summary>
    public static string? ProtocolOf(string? normal) =>
        normal is null ? null : normal.StartsWith("https://", StringComparison.Ordinal) ? "HTTPS" : normal.StartsWith("http://", StringComparison.Ordinal) ? "HTTP" : null;

    /// <summary>Hôte d'une adresse normale (sert au rapprochement et à la liste de travail).</summary>
    public static string HostOf(string normal) => normal.Contains("://") ? new Uri(normal).IdnHost : normal;

    /// <summary>
    /// Valeur réduite de la 025 (point 2 bis) : rien pour un point exposé sur internet ; « par l'accès privé » s'il est
    /// publié ; « non accessible à distance » pour « à publier » ou « non concerné » ; « non renseigné » sinon.
    /// </summary>
    public static string? Reduced(string? exposure, string? privateAccess) =>
        Same(exposure, Internet) ? null : Same(privateAccess, Published) ? ByPrivateAccess
        // Écart 2 de U21 (Haussman, 025 corrigée par Colbert) : « à publier » et « non concerné » se confondent en « non
        // accessible » ; tout le reste (vide, valeur hors de la liste) est « non renseigné », jamais dit sain.
        : Same(privateAccess, ToPublish) || Same(privateAccess, NotConcerned) ? NotRemote : NotFilled;

    public static bool Same(string? a, string b) => string.Equals(a?.Trim(), b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Lit l'exposition d'un fichier d'inventaire : « internet », « interne », « sur site », « partenaire »…</summary>
    public static string? ExposureFrom(string? raw)
    {
        var s = (raw ?? "").Trim().ToLowerInvariant();
        if (s.Length == 0) return null;
        if (s.Contains("internet") || s is "externe" or "public" or "publique") return Internet;
        if (s.Contains("partenaire")) return Partner;
        if (s.Contains("interne") || s.Contains("site") || s.Contains("intranet") || s.Contains("on-prem") || s.Contains("prem")) return Internal;
        return null;
    }

    /// <summary>Lit l'état d'accès privé d'un fichier d'inventaire : « publié », « oui », « à publier », « non concerné »…</summary>
    public static string? PrivateFrom(string? raw)
    {
        var s = (raw ?? "").Trim().ToLowerInvariant();
        if (s.Length == 0) return null;
        if (s.Contains("à publier") || s.Contains("a publier") || s.Contains("todo") || s.Contains("prévu")) return ToPublish;
        if (s.Contains("non") || s.Contains("sans objet") || s == "n/a") return NotConcerned;
        if (s.Contains("publi") || s is "oui" or "fait") return Published;
        return null;
    }

    /// <summary>Les points d'accès d'une application, ou de toutes si appId est null. La relation est une composition.</summary>
    public static List<AccessPoint> Of(Repository repo, string? appId = null)
    {
        var list = new List<AccessPoint>();
        foreach (var r in repo.Relationships.Values.Where(r => r.TypeKey == "composition" && (appId is null || r.SourceId == appId)))
        {
            if (!repo.Objects.TryGetValue(r.SourceId, out var app) || app.Archived) continue;
            if (!repo.Objects.TryGetValue(r.TargetId, out var p) || p.Archived || p.TypeKey != TypeKey) continue;
            // La valeur réduite n'existe que dans une vue sans l'infrastructure (ReadScope) ; au « tout », l'état brut suffit.
            var distance = p.Get(Distance);
            list.Add(new AccessPoint(p.Id, p.Name, app.Id, app.Name, p.Get(Address), p.Get(Protocol), p.Get(Exposure), p.Get(For),
                p.Get(VerifiedOn), p.Get(PrivateAccess), p.Get(Solution), distance));
        }
        return list.OrderBy(a => a.ApplicationName, StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.Address).ToList();
    }

    /// <summary>
    /// Crée ou met à jour un point d'accès de l'application, avec sa composition, et l'écrit au journal. Le protocole manquant
    /// se déduit de l'adresse ; un point exposé sur internet ne garde pas d'état d'accès privé (023, point 9).
    /// Rend l'identifiant du point.
    /// </summary>
    public static string Upsert(Repository repo, ArchObject app, string? pointId, AccessValues v, string user, string status, string detail)
    {
        var created = pointId is null || !repo.Objects.ContainsKey(pointId);
        ArchObject p;
        if (created)
        {
            var name = ProposedName(app.Name, v.For, v.Address);
            p = new ArchObject { Id = StableIds.Object(repo, "saisie", TypeKey, name), TypeKey = TypeKey, Name = name, Source = "saisie", ValidationStatus = status };
            repo.Objects[p.Id] = p;
            var rel = new Relationship { Id = StableIds.Relation(repo, "composition", app.Id, p.Id), TypeKey = "composition", SourceId = app.Id, TargetId = p.Id };
            repo.Relationships[rel.Id] = rel;
        }
        else p = repo.Objects[pointId!];
        var before = created ? null : ChangeSet.Capture(p);
        p.Set(Address, v.Address);
        if ((v.Protocol ?? (created || p.Get(Protocol) is null ? ProtocolOf(v.Address) : null)) is { } protocol) p.Set(Protocol, protocol);
        if (v.Exposure is not null) p.Set(Exposure, v.Exposure);
        if (v.For is not null) Put(p, For, v.For);
        if (v.PrivateAccess is not null) Put(p, PrivateAccess, v.PrivateAccess);
        if (v.Solution is not null) Put(p, Solution, v.Solution);
        if (Same(p.Get(Exposure), Internet)) p.Properties.RemoveAll(x => x.Key is PrivateAccess or Solution);
        if (v.VerifiedOn is { } d) p.Set(VerifiedOn, d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        p.Properties.RemoveAll(x => x.Key == Distance);
        p.UpdatedAt = DateTime.UtcNow;
        p.UpdatedBy = user;
        repo.Log(user, created ? "Point d'accès ajouté" : "Point d'accès modifié", JournalKinds.Object, p.Id,
            ChangeSet.Between(repo.Metamodel, before, ChangeSet.Capture(p)), $"{v.Address} sur {app.Name} ({detail})");
        return p.Id;
    }

    /// <summary>Une valeur vide retire la propriété.</summary>
    private static void Put(ArchObject o, string key, string value)
    {
        if (value.Trim().Length == 0) o.Properties.RemoveAll(x => x.Key == key);
        else o.Set(key, value.Trim());
    }

    /// <summary>Nom proposé à la création (023, point 7) : « DICT · usagers », sinon « DICT · hôte ».</summary>
    public static string ProposedName(string appName, string? use, string normal) =>
        $"{appName} · {(string.IsNullOrWhiteSpace(use) ? HostOf(normal) : use.Trim())}";
}
