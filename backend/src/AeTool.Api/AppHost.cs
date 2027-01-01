using AeTool.Application.Qualification;
using AeTool.Api.Auth;
using AeTool.Api.Endpoints;
using AeTool.Api.Sources;
using AeTool.Api.Storage;

namespace AeTool.Api;

/// <summary>
/// Composition de l'application : services, chaîne de traitement HTTP et routes.
/// Séparée de Program.cs pour que les tests d'intégration démarrent la même application, en mémoire, sur un port libre.
/// </summary>
public static class AppHost
{
    /// <summary>Réglages communs à l'outil, à la page de fermeture et à la commande de reprise.</summary>
    internal static WebApplicationBuilder Settings(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        // EV-19 : sous la marque portable, des valeurs par défaut ; variables AETOOL_ et ligne de commande, ajoutées après, les écrasent.
        if (Portable.Current)
        {
            var settings = Path.Combine(AppContext.BaseDirectory, Portable.SettingsFile);
            builder.Configuration.AddInMemoryCollection(Portable.Defaults(true, AppContext.BaseDirectory, File.Exists(settings) ? File.ReadAllText(settings) : null));
        }
        builder.AddToolEnvironment(args);
        return builder;
    }

    internal static DataPaths Paths(IConfiguration config) =>
        new(config["DataPath"] ?? Path.Combine(AppContext.BaseDirectory, "data", "referentiel.json"));

    public static WebApplication Build(string[] args)
    {
        var builder = Settings(args);
        var paths = Paths(builder.Configuration);
        // 043 : un seul processus par dossier protégé. Le verrou vit autant que l'application.
        var hold = ProtectedStore.Hold(paths, builder.Configuration);
        try { return Build(builder, paths, hold); }
        catch { hold?.Dispose(); throw; }
    }

    private static WebApplication Build(WebApplicationBuilder builder, DataPaths paths, IDisposable? hold)
    {
        // Avant toute lecture du dossier de données : un remplacement interrompu (FAT32, exFAT) s'achève, ou se signale.
        var store = ProtectedStore.Open(paths, builder.Configuration);
        var recovery = paths.Files.Protected ? new AtomicFile.Recovery([], []) : AtomicFile.RecoverInterrupted(paths.Directory);
        builder.Services.AddSingleton(paths);
        builder.Services.AddSingleton<ArchiExportStore>();
        builder.Services.AddSingleton<DrawingExportStore>();
        builder.Services.AddSingleton<IRepositoryStore>(store);
        builder.Services.AddSingleton<Workspace>();
        builder.Services.AddSingleton<IQualificationWriter>(sp => sp.GetRequiredService<Workspace>());
        builder.Services.AddSingleton<IQualificationStore, QualificationStore>();
        builder.Services.AddSingleton<IArchiBatchReader, ArchiBatchReader>();
        builder.Services.AddSingleton<IntegrateBatch>();
        builder.Services.AddSingleton<QualificationSessions>();
        builder.Services.AddKeyStorage(paths);
        builder.Services.AddSingleton(sp => new AeTool.Api.Offline.OfflineFile(
            sp.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(), sp.GetRequiredService<Workspace>().Clock));
        builder.AddAeAuthentication(paths);
        builder.Services.AddSources(paths, builder.Configuration);
        builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 100 * 1024 * 1024);
        builder.AddProxySupport();
        builder.CheckTransport();

        var app = builder.Build();
        if (hold is not null) app.Lifetime.ApplicationStopped.Register(hold.Dispose);
        // EV-19 : l'exe portable sert l'interface incorporée ; rien ne s'extrait sur le disque.
        if (Portable.Current && EmbeddedWebRoot.Of(typeof(AppHost).Assembly) is { IsEmpty: false } embedded)
            app.Environment.WebRootFileProvider = embedded;
        var installation = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Installation");
        if (paths.Files is { Protected: true, Found: AeTool.Application.Continuity.Continuity.FirstTracking })
            installation.LogInformation("Suivi du dernier état connu commencé : un retour en arrière du dossier et de son trousseau sera signalé à partir d'aujourd'hui.");
        foreach (var f in recovery.Restored) installation.LogWarning("Écriture interrompue achevée : {File} rétabli depuis son temporaire complet.", f);
        foreach (var f in recovery.Refused) installation.LogError("Temporaire incomplet laissé tel quel, rien n'est remplacé : {File}. À examiner avant de le supprimer.", f);
        app.Services.GetRequiredService<AeTool.Connectors.SourceDestinations>().Warn = message => app.Logger.LogWarning("{Message}", message);
        // En premier : le reste de la chaîne doit voir l'adresse et le protocole d'origine quand un mandataire est devant.
        app.UseHosting(paths);
        // Avant les fichiers statiques : les en-têtes de sécurité couvrent aussi l'interface ; les habilitations ne visent que /api.
        app.UseAeAuthentication();
        // Après les habilitations : l'état projeté (paramètre « etat ») vaut pour toutes les lectures de la requête.
        app.Use(ProjectionContext.Middleware);
        // Périmètre de lecture du compte (décision 012) : lecture filtrée, routes non filtrées fermées.
        app.Use(ScopeContext.Middleware);
        app.UseDefaultFiles();
        app.UseStaticFiles();

        // Tout ce que fait l'interface passe par les routes de /api, regroupées par domaine dans Endpoints/.
        var api = app.MapGroup("/api");
        Hosting.MapHealth(api);
        // Description OpenAPI des routes ci-dessous, produite à partir d'elles (décision 013).
        AeTool.Api.Endpoints.OpenApiEndpoints.Map(api);
        AuthEndpoints.Map(api);
        ViewpointEndpoints.Map(api);
        UserEndpoints.Map(api);
        SummaryEndpoints.Map(api);
        MetamodelEndpoints.Map(api);
        MetamodelInsightEndpoints.Map(api);
        ObjectEndpoints.Map(api);
        DocumentEndpoints.Map(api);
        AccessEndpoints.Map(api);
        WorklistEndpoints.Map(api);
        DecisionEndpoints.Map(api);
        OpinionEndpoints.Map(api);
        ObsolescenceEndpoints.Map(api);
        DashboardEndpoints.Map(api);
        EditingEndpoints.Map(api);
        ValidationEndpoints.Map(api);
        ChainEndpoints.Map(api);
        PlanEndpoints.Map(api);
        ViewEndpoints.Map(api);
        DrawingEndpoints.Map(api);
        AnalysisEndpoints.Map(api);
        SpaceEndpoints.Map(api);
        ProjectEndpoints.Map(api);
        AeTool.Api.Endpoints.TrajectoryEndpoints.Map(api);
        AeTool.Api.Endpoints.OfflineEndpoints.Map(api);
        AeTool.Api.Endpoints.FieldOfflineEndpoints.Map(api);
        PublicationEndpoints.Map(api);
        AeTool.Api.Endpoints.FieldReturnEndpoints.Map(api);
        PortfolioEndpoints.Map(api);
        ExchangeEndpoints.Map(api);
        QualificationEndpoints.Map(api);
        SourceEndpoints.Map(api);
        GroupEndpoints.Map(api);
        OriginEndpoints.Map(api);
        ImportAllEndpoints.Map(api);
        CatalogueEndpoints.Map(api);
        AdminEndpoints.Map(api);
        if (app.Environment.IsDevelopment()) AdminEndpoints.MapDevelopment(api);

        app.MapFallbackToFile("index.html");
        return app;
    }
}
