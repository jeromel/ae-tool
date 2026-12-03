namespace AeTool.Core;

/// <summary>
/// EV-05 R3 (décision 010, point 3) : la mémoire des dessins draw.io se tient par page, pas par fichier. Un dessin renvoyé
/// sous un autre nom de fichier (`…-v2.drawio`) retrouve ses liens et sa vue. Une page déclarée « autre dessin » garde la
/// clé par fichier et page, pour ne pas reprendre les liens d'un dessin qui n'a en commun que son gabarit.
/// </summary>
public static class DrawioMemory
{
    public const string Prefix = "drawio";
    /// <summary>Identifiant de page draw.io d'où vient une vue (accepté par Colbert, note-trajet-archi §3).</summary>
    public const string PageIdProperty = "drawio.pageId";
    /// <summary>Clé de mémoire des liens de la vue (<c>ExternalRefs</c> des objets) : par page, ou par fichier et page.</summary>
    public const string RefProperty = "drawio.ref";
    /// <summary>Date du dernier import qui a écrit la vue (UTC, ISO 8601).</summary>
    public const string ImportedAtProperty = "drawio.importedAt";

    public static string PageRef(string pageId) => $"{Prefix}:{pageId}";

    public static string FileRef(string fileSlug, string pageId) => $"{Prefix}:{fileSlug}:{pageId}";

    public static string? Get(Diagram d, string key) => d.Properties.FirstOrDefault(p => p.Key == key)?.Value;

    public static void Set(Diagram d, string key, string? value)
    {
        d.Properties.RemoveAll(p => p.Key == key);
        if (value is not null) d.Properties.Add(new PropertyValue { Key = key, Value = value });
    }

    /// <summary>
    /// Mise à niveau 6 → 7 (revue de Colbert, R3 a) : les clés <c>drawio:&lt;fichier&gt;:&lt;page&gt;</c> deviennent
    /// <c>drawio:&lt;page&gt;</c>, et chaque vue venue d'un dessin reçoit son identifiant de page et sa clé. L'identifiant de
    /// la vue ne change pas : des liens, des dossiers et des adresses le citent ; la vue se retrouve par sa page.
    /// Deux fichiers qui partageaient une page gardent, pour le second, leur ancienne clé : c'est celle d'un « autre dessin ».
    /// </summary>
    public static (int Refs, int Views) MigrateToPageKeys(Repository repo)
    {
        var refs = 0;
        // Page de chaque (fichier, page) connu par les liens : sert à retrouver la page d'une vue d'après son identifiant.
        var pagesByFile = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        // Fichier gardé pour chaque page : le premier rencontré (ordre des clés), les autres restent « autre dessin ».
        var owner = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var o in repo.Objects.Values.OrderBy(o => o.Id, StringComparer.Ordinal))
            foreach (var key in o.ExternalRefs.Keys.Where(k => k.StartsWith(Prefix + ":", StringComparison.Ordinal)).OrderBy(k => k, StringComparer.Ordinal).ToList())
            {
                var rest = key[(Prefix.Length + 1)..];
                var colon = rest.IndexOf(':');
                if (colon <= 0) continue; // déjà par page
                var (file, page) = (rest[..colon], rest[(colon + 1)..]);
                if (!pagesByFile.TryGetValue(file, out var set)) pagesByFile[file] = set = new HashSet<string>(StringComparer.Ordinal);
                set.Add(page);
                if (!owner.TryGetValue(page, out var kept)) owner[page] = kept = file;
                if (kept != file) continue;
                var cell = o.ExternalRefs[key];
                o.ExternalRefs.Remove(key);
                o.ExternalRefs[PageRef(page)] = cell;
                refs++;
            }

        var views = 0;
        foreach (var d in repo.Diagrams.Values.Where(d => d.Source == Prefix && Get(d, PageIdProperty) is null))
        {
            var file = Get(d, "drawio.file");
            if (file is null) continue;
            var slug = FileSlug(file);
            var prefix = $"{Prefix}-{slug}-";
            if (!d.Id.StartsWith(prefix, StringComparison.Ordinal) || !pagesByFile.TryGetValue(slug, out var pages)) continue;
            var page = pages.FirstOrDefault(p => Text.Slug(p) == d.Id[prefix.Length..]);
            if (page is null) continue;
            Set(d, PageIdProperty, page);
            Set(d, RefProperty, owner.GetValueOrDefault(page) == slug ? PageRef(page) : FileRef(slug, page));
            views++;
        }
        return (refs, views);
    }

    /// <summary>Nom de fichier sans ses extensions de dessin : « si.drawio.svg » donne « si ».</summary>
    public static string FileSlug(string fileName)
    {
        var name = fileName;
        foreach (var ext in new[] { ".svg", ".xml", ".drawio", ".dio" })
            if (name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) name = name[..^ext.Length];
        return Text.Slug(name);
    }
}
