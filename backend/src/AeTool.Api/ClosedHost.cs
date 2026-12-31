using AeTool.Api.Auth;

namespace AeTool.Api;

/// <summary>
/// L'outil fermé (décision 043). Une application à part, sans référentiel, sans compte, sans tâche de fond et sans écriture :
/// il n'y a rien à protéger route par route. Toute adresse rend la même page, sans date, chemin ni compte.
/// </summary>
public static class ClosedHost
{
    public const string Message = "Consultation suspendue. Contactez la personne qui exploite l'outil.";

    private const string Page = """
        <!doctype html><html lang="fr"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width">
        <title>Consultation suspendue</title>
        <style>body{font:18px/1.6 system-ui,sans-serif;color:#1d1b4c;background:#f6f6fb;margin:0}
        main{max-width:640px;margin:12vh auto;padding:32px 40px;background:#fff;border:1px solid #e3e2f3;border-radius:12px}
        h1{font-size:26px;margin:0 0 12px}</style></head><body><main>
        <h1>Consultation suspendue</h1>
        <p>L'outil doit vérifier que ses données sont bien les plus récentes. Rien n'a été effacé ni modifié.</p>
        <p><b>Que faire ?</b> Contactez la personne qui exploite l'outil. La marche à suivre est affichée dans la fenêtre où il a été lancé.</p>
        </main></body></html>
        """;

    public static WebApplication Build(string[] args)
    {
        var builder = AppHost.Settings(args);
        // La console porte la marche à suivre : les traces de requêtes ne la font pas défiler.
        builder.Logging.SetMinimumLevel(LogLevel.Warning).AddFilter(null, LogLevel.Warning);
        builder.AddProxySupport();
        builder.CheckTransport();
        var app = builder.Build();
        app.Use(AuthSetup.SecurityHeaders);
        app.Run(async context =>
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            context.Response.Headers.CacheControl = "no-store";
            if (context.Request.Path.StartsWithSegments("/api/health")) await context.Response.WriteAsJsonAsync(new { status = "indisponible", version = Hosting.Version });
            else if (context.Request.Path.StartsWithSegments("/api")) await context.Response.WriteAsJsonAsync(new { error = Message });
            else { context.Response.ContentType = "text/html; charset=utf-8"; await context.Response.WriteAsync(Page); }
        });
        return app;
    }
}
