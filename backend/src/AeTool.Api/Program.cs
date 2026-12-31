using AeTool.Api;
using AeTool.Api.Storage;

if (args.FirstOrDefault() == "--transfer-storage")
{
    try
    {
        var report = StorageTransfer.Run(new ConfigurationBuilder().AddCommandLine(args[1..]).Build());
        Console.WriteLine($"Transfert vérifié · {report.Objects} objets, {report.Journal} événements, {report.Accounts} comptes, {report.Files} annexes, {report.Backups} sauvegardes. Ressaisir les secrets des sources.");
        return 0;
    }
    catch (ContinuityException e)
    {
        foreach (var line in StateResume.Explain(e)) Console.Error.WriteLine(line);
        Console.Error.WriteLine(e.Target
            ? $"Transfert refusé : la destination a déjà connu un état dont cette source n'est pas la suite. Choisir un autre dossier, ou remettre cet état à sa place et utiliser {StateResume.Command}."
            : $"Transfert refusé. Traiter d'abord la source avec {StateResume.Command}.");
        return 1;
    }
    catch (StorageRefusedException e) { Console.Error.WriteLine(e.Message); return 1; }
    catch (Exception e)
    {
        Console.Error.WriteLine($"Transfert refusé ({e.GetType().Name}). Conserver la source, vérifier les dossiers, comptes, journal et clés. Ne pas utiliser la cible.");
        return 1;
    }
}

if (args.Contains(StateResume.Command))
{
    try
    {
        var settings = AppHost.Settings(args.Where(a => a != StateResume.Command).ToArray()).Configuration;
        return StateResume.Run(settings, AppHost.Paths(settings), Console.WriteLine, Console.IsOutputRedirected);
    }
    catch (Exception e) when (e is StorageRefusedException or InvalidDataException)
    {
        // Rien à reprendre ici : relancer la même commande n'y changerait rien.
        Console.Error.WriteLine(e.Message);
        if (e is InvalidDataException) Console.Error.WriteLine("Si ce message revient, le dossier de données et le trousseau ne vont pas ensemble. N'effacez rien et reprenez une copie des deux faite au même moment.");
        return StateResume.Failed;
    }
    catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"Reprise interrompue : {e.Message} L'outil reste fermé. Conserver les deux dossiers, puis relancer la commande.");
        return StateResume.Failed;
    }
}

// Point d'entrée de l'API REST de l'outil d'architecture d'entreprise. La composition est dans AppHost.
IReadOnlyList<string> urls = Array.Empty<string>();
try
{
    WebApplication app;
    try { app = AppHost.Build(args); }
    catch (ContinuityException e)
    {
        // 043 : l'outil ne s'ouvre pas sur un état dont il ne sait pas s'il est le dernier. La console dit quoi faire.
        Console.WriteLine("L'outil est fermé.");
        foreach (var line in StateResume.Explain(e).Concat(StateResume.Help(e.Found))) Console.WriteLine(line);
        app = ClosedHost.Build(args);
    }
    // Lues avant Run : après un échec de démarrage, l'hôte est libéré avec sa configuration.
    urls = Hosting.ListenUrls(app.Configuration);
    app.Run();
}
catch (StorageRefusedException e) when (!Portable.Current)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}
catch (InvalidDataException e)
{
    // Dossier protégé incomplet, altéré ou dépareillé : une consigne, pas une trace technique.
    Console.Error.WriteLine($"L'outil ne s'ouvre pas : {e.Message}");
    Console.Error.WriteLine("N'effacez rien. Conservez le dossier de données et le trousseau, puis reprenez une copie complète des deux dans des dossiers séparés. Si l'un des deux vient d'une autre copie, ils ne vont pas ensemble.");
    if (Portable.Current && !Console.IsInputRedirected) { Console.Error.WriteLine("Appuyez sur Entrée pour fermer cette fenêtre."); Console.ReadLine(); }
    return 1;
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
