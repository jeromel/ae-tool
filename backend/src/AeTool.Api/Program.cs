using AeTool.Api;

// Point d'entrée de l'API REST de l'outil d'architecture d'entreprise. La composition est dans AppHost.
IReadOnlyList<string> urls = Array.Empty<string>();
try
{
    var app = AppHost.Build(args);
    // Lues avant Run : après un échec de démarrage, l'hôte est libéré avec sa configuration.
    urls = Hosting.ListenUrls(app.Configuration);
    app.Run();
}
catch (Exception e) when (Portable.Current && (Portable.PortTakenMessage(e, urls) ?? (e as InvalidOperationException)?.Message) is { } message)
{
    // EV-19 : lancé d'un double-clic, la fenêtre se fermerait avant qu'on lise ; un message clair, et elle attend.
    Console.Error.WriteLine();
    Console.Error.WriteLine(message);
    if (!Console.IsInputRedirected) { Console.Error.WriteLine("Appuyez sur Entrée pour fermer cette fenêtre."); Console.ReadLine(); }
    return 1;
}
return 0;
