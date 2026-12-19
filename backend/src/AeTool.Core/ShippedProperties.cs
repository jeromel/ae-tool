namespace AeTool.Core;

/// <summary>
/// Réglages du métamodèle livrés avec l'outil (décision 032 §1 points 1 et 6) : ce sont des données, posées sur un
/// métamodèle neuf et par mise à niveau (schéma 8) sur un référentiel existant. Apply est idempotent : une définition
/// réglée à la main (libellé, liste, marque) n'est jamais écrasée ; seul ce qui manque est ajouté.
/// </summary>
public static class ShippedProperties
{
    public const string Condition = "condition";
    public const string GatewayNature = "passerelle.nature";

    /// <summary>ADR 030 §2-3 : compléter les définitions sans changer les rôles ni les couples du site.</summary>
    public static int AddBpmn(Metamodel m)
    {
        var before = m.PropertyDefinitions.Count;
        // AppliesTo ne référence que des types d'objets. La condition est portée par le lien d'enchaînement.
        if (m.Property(Condition) is null && m.RelationshipTypes.Any(t => t.Roles.Contains(Roles.Sequence)))
            m.PropertyDefinitions.Add(new PropertyDefinition { Key = Condition, Label = "Condition",
                DataType = PropertyTypes.Text, Infrastructure = false });

        var gateways = m.ObjectTypes.Where(t => m.ConceptOf(t.Key) is "AndJunction" or "OrJunction")
            .Select(t => t.Key).ToList();
        if (gateways.Count > 0 && m.Property(GatewayNature) is null)
            m.PropertyDefinitions.Add(new PropertyDefinition { Key = GatewayNature, Label = "Nature de la passerelle",
                DataType = PropertyTypes.Text, Infrastructure = false, AppliesTo = gateways });
        return m.PropertyDefinitions.Count - before;
    }

    public const string Origin = "asset.origin";
    public const string FlowPort = "flow.destination-port";
    public static int AddFlowPort(Metamodel m)
    {
        if (m.Settings.FlowPortKey != FlowPort || m.Property(FlowPort) is not null) return 0;
        m.PropertyDefinitions.Add(new PropertyDefinition { Key = FlowPort, Label = "Port de destination",
            DataType = PropertyTypes.Text, Infrastructure = true });
        return 1;
    }

    public const string ListeningPorts = "app.listening-ports";

    public static int AddListeningPorts(Metamodel m)
    {
        if (m.Settings.ListeningPortsKey != ListeningPorts || m.Property(ListeningPorts) is not null) return 0;
        var types = m.TypeKeysWith(Roles.Application).ToList();
        if (types.Count == 0) return 0;
        m.PropertyDefinitions.Add(new PropertyDefinition { Key = ListeningPorts, Label = "Ports d’écoute",
            DataType = PropertyTypes.Text, Infrastructure = true, AppliesTo = types });
        return 1;
    }

    public const string Directory = "app.annuaire";

    /// <summary>Codes d'origine ajoutés (affichés « Développement métier » et « Script », PropertyLabels).</summary>
    public const string BusinessDeveloped = "BusinessDeveloped";
    public const string Script = "Script";

    /// <summary>Liste du protocole d'un flux (PO, 10/12). Une valeur hors liste, venue d'Archi, est gardée et signalée.</summary>
    public static readonly IReadOnlyList<string> Protocols = new[]
    {
        "Kerberos", "NTLM", "LDAP", "LDAPS", "SAML 2", "OpenID Connect", "OAuth 2", "RADIUS", "comptes propres à l'application",
        "HTTPS", "HTTP", "SFTP", "FTP", "SMTP", "SQL direct", "SMB", "API",
    };

    private static readonly string[] Origins = { "PurchasedSoftware", "SaaS", "DevelopedInHouse", BusinessDeveloped, Script };

    /// <summary>Propriétés de données et de souveraineté (scène 7 de la démonstration, note du 10/12 §9).</summary>
    private static readonly (string Key, string Label, string Type, string[] Values, string Role)[] Added =
    {
        (DocumentLinks.Property, "Documents", PropertyTypes.Link, [], ""),
        ("data.volume", "Volume", PropertyTypes.Text, [], Roles.Data),
        ("data.temperature", "Chaude ou froide", PropertyTypes.List, ["chaude", "froide"], Roles.Data),
        ("data.access-time", "Temps d'accès attendu", PropertyTypes.Text, [], Roles.Data),
        ("data.retention", "Durée de conservation", PropertyTypes.Text, [], Roles.Data),
        ("data.copy", "Copie", PropertyTypes.List, ["copie de référence", "copie de confort"], Roles.Data),
        ("data.format", "Format des fichiers", PropertyTypes.List, ["ouvert", "propriétaire"], Roles.Data),
        ("code.source", "Code source détenu", PropertyTypes.List, ["oui", "non", "sous séquestre"], Roles.Application),
        ("code.build", "Compilable en interne", PropertyTypes.Boolean, [], Roles.Application),
        ("code.fee", "Licence ou redevance", PropertyTypes.Boolean, [], Roles.Application),
        (Directory, "Annuaire (AD, SSO)", PropertyTypes.Boolean, [], Roles.Application),
        // 032 §2 point 5 : date du départ prévu ou passé du référent de l'application, seconde cause d'arrêt dans I1.
        (Worklist.ReferentLeaving, "Départ du référent", PropertyTypes.Date, [], Roles.Application),
    };

    /// <summary>
    /// Clés posées par la seule lecture projetée (025 point 2 bis, EV-22) : jamais saisies, jamais importées, jamais définies
    /// par le site. Une valeur sous ces clés dans la source est un faux ; elle est refusée à l'écriture et retirée à la lecture.
    /// </summary>
    public static readonly IReadOnlySet<string> Reserved = new HashSet<string> { AccessPoints.Distance, Obsolescence.ReducedState, Obsolescence.ReducedDate };

    /// <summary>
    /// Mise à niveau (Colbert, contrôle d'EV-22) : une définition du site (Archi ou saisie) qui porte une clé réservée est
    /// refusée et remplacée par celle du produit ; toute valeur sous une clé réservée est retirée de la source. Idempotent.
    /// </summary>
    public static int RefuseReserved(Repository repo)
    {
        // Forme du produit : texte (la date pour echeance-socles.date), visible au métier, saisie par l'outil ; tout autre est du site.
        var m = repo.Metamodel;
        var removed = m.PropertyDefinitions.RemoveAll(d => Reserved.Contains(d.Key)
            && (d.Source != "saisie" || d.Infrastructure != false || d.DataType != (d.Key == Obsolescence.ReducedDate ? PropertyTypes.Date : PropertyTypes.Text)));
        if (removed > 0) { AccessProperties(m); SocleProperties(m); }
        foreach (var props in repo.Objects.Values.Select(o => o.Properties).Concat(repo.Relationships.Values.Select(r => r.Properties)))
            removed += props.RemoveAll(p => Reserved.Contains(p.Key));
        return removed;
    }

    /// <summary>Pose ce qui manque ; rend le nombre de définitions ajoutées ou complétées.</summary>
    public static int Apply(Metamodel m)
    {
        var changed = 0;
        foreach (var (key, label, type, values, role) in Added)
        {
            if (m.Property(key) is not null) continue;
            var types = role.Length == 0 ? new List<string>()
                : m.ObjectTypes.Where(t => t.Roles.Contains(role) || (role == Roles.Data && t.Roles.Contains(Roles.DataCarrier))).Select(t => t.Key).ToList();
            // Classées visibles au « métier » (024) : documents, données et souveraineté ne sont pas de l'infrastructure.
            m.PropertyDefinitions.Add(new PropertyDefinition
            {
                Key = key, Label = label, DataType = type, AllowedValues = values.ToList(), AppliesTo = types, Infrastructure = false,
            });
            changed++;
        }
        changed += AddListeningPorts(m);
        changed += AddFlowPort(m);
        changed += AddBpmn(m);
        changed += AccessProperties(m);
        changed += SocleProperties(m);
        changed += Listed(m, Origin, Origins, null);
        changed += Listed(m, m.Settings.FlowProtocolKey, Protocols, true);
        return changed;
    }

    /// <summary>
    /// Propriétés d'un point d'accès (023, points 1, 7, 8, 9 ; 025 point 2 bis), sur le type « interface applicative ».
    /// La date de vérification et l'accès privé sont de l'infrastructure ; la solution est une liste ouverte, vide par
    /// défaut, tenue par l'administrateur (aucun produit dans le code). La valeur réduite n'est posée que par la projection.
    /// </summary>
    /// <summary>
    /// EV-22 : fin de support et sa source sur les socles (logiciels système, nœuds, équipements), marquées infrastructure
    /// (024) ; la valeur réduite de l'échéance sur l'application, posée par la seule lecture projetée.
    /// </summary>
    private static int SocleProperties(Metamodel m)
    {
        var socles = Obsolescence.SocleTypes(m).Where(k => m.Type(k) is not null).OrderBy(k => k).ToList();
        var apps = m.ObjectTypes.Where(t => t.Roles.Contains(Roles.Application)).Select(t => t.Key).ToList();
        (string Key, string Label, string Type, List<string> Types, bool Infra)[] defs =
        {
            (Obsolescence.EndOfSupport, "Fin de support", PropertyTypes.Date, socles, true),
            (Obsolescence.EndOfSupportSource, "Source de la fin de support", PropertyTypes.Text, socles, true),
            (Obsolescence.ReducedState, "Échéance", PropertyTypes.Text, apps, false),
            (Obsolescence.ReducedDate, "Date d'échéance", PropertyTypes.Date, apps, false),
        };
        var changed = 0;
        foreach (var (key, label, type, types, infra) in defs)
        {
            if (m.Property(key) is not null) continue;
            m.PropertyDefinitions.Add(new PropertyDefinition { Key = key, Label = label, DataType = type, AppliesTo = types.ToList(), Infrastructure = infra });
            changed++;
        }
        return changed;
    }

    private static int AccessProperties(Metamodel m)
    {
        var types = m.Type(AccessPoints.TypeKey) is null ? new List<string>() : new List<string> { AccessPoints.TypeKey };
        (string Key, string Label, string Type, string[] Values, bool Infra)[] defs =
        {
            (AccessPoints.Address, "Adresse", PropertyTypes.Text, [], false),
            (AccessPoints.Protocol, "Protocole d'accès", PropertyTypes.List, AccessPoints.Protocols, false),
            (AccessPoints.Exposure, "Exposition", PropertyTypes.List, AccessPoints.Exposures, false),
            (AccessPoints.For, "Pour", PropertyTypes.List, AccessPoints.Uses, false),
            (AccessPoints.VerifiedOn, "Vérifié le", PropertyTypes.Date, [], true),
            (AccessPoints.PrivateAccess, "Accès privé", PropertyTypes.List, AccessPoints.PrivateStates, true),
            (AccessPoints.Solution, "Solution d'accès privé", PropertyTypes.List, [], true),
            (AccessPoints.Distance, "Accès à distance", PropertyTypes.Text, [], false),
        };
        var changed = 0;
        foreach (var (key, label, type, values, infra) in defs)
        {
            if (m.Property(key) is not null) continue;
            m.PropertyDefinitions.Add(new PropertyDefinition
            {
                Key = key, Label = label, DataType = type, AllowedValues = values.ToList(), AppliesTo = types.ToList(), Infrastructure = infra,
            });
            changed++;
        }
        return changed;
    }

    /// <summary>
    /// Une propriété texte devient une liste : la définition absente est créée ; une définition texte sans liste (venue
    /// d'Archi) prend la liste ; une liste déjà réglée reçoit seulement les valeurs qui lui manquent.
    /// </summary>
    private static int Listed(Metamodel m, string key, IEnumerable<string> values, bool? infrastructure)
    {
        var def = m.Property(key);
        if (def is null)
        {
            m.PropertyDefinitions.Add(new PropertyDefinition
            {
                Key = key, Label = PropertyLabels.LabelOf(key) ?? key, DataType = PropertyTypes.List, AllowedValues = values.ToList(),
                Infrastructure = infrastructure,
            });
            return 1;
        }
        if (def.DataType == PropertyTypes.Text && def.AllowedValues.Count == 0) def.DataType = PropertyTypes.List;
        if (def.DataType != PropertyTypes.List) return 0;
        var missing = values.Where(v => !def.AllowedValues.Contains(v, StringComparer.OrdinalIgnoreCase)).ToList();
        def.AllowedValues.AddRange(missing);
        return missing.Count > 0 ? 1 : 0;
    }
}
