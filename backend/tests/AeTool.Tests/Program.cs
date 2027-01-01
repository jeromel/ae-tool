using AeTool.Tests;

// 043 : le repère du dernier état connu ne s'écrit jamais dans le vrai profil pendant les tests.
var witnesses = Path.Combine(Path.GetTempPath(), "ae-reperes-" + Guid.NewGuid().ToString("N"));
AeTool.Api.Storage.LastKnownState.DefaultDirectory = () => witnesses;
AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Directory.Delete(witnesses, true); } catch (IOException) { } };

if (args.Contains("--banc-poste")) return WorkstationBench.Run(args);

// Tests automatisés, sans framework tiers : `dotnet run --project tests/AeTool.Tests`.
// Code de sortie 0 si tout passe, 1 sinon. Options : `--fichier chemin.xml` rejoue les contrôles d'import sur un vrai export Archi ;
// `--v1 chemin.json` migre un vrai référentiel au format 1 et contrôle les effectifs.
// Pour ajouter un domaine : une classe statique avec Run(), puis une ligne ici.
// `--domaine AccessPoints,Views` ne joue que ces domaines (nom de la classe sans « Tests », casse ignorée) : pour les rouges.

var only = args.SkipWhile(a => a != "--domaine").Skip(1).FirstOrDefault()?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
void Domain(string name, Action run)
{
    if (only is null || only.Contains(name, StringComparer.OrdinalIgnoreCase)) run();
}

Domain("Qualification", () => QualificationTests.Run());
Domain("Metamodel", () => MetamodelTests.Run());
Domain("Transcoding", () => TranscodingTests.Run());
Domain("CreationPlan", () => CreationPlanTests.Run());
Domain("Upgrade", () => UpgradeTests.Run(args));
Domain("History", () => HistoryTests.Run());
Domain("Validation", () => ValidationTests.Run(args));
Domain("Storage", () => StorageTests.Run());
Domain("Continuite", () => ContinuityTests.Run());
Domain("Conformity", () => ConformityTests.Run());
Domain("Mastery", () => MasteryTests.Run());
Domain("StableIds", () => StableIdsTests.Run());
Domain("InfrastructureMark", () => InfrastructureMarkTests.Run());
Domain("Views", () => ViewsTests.Run());
Domain("DocumentLinks", () => DocumentLinksTests.Run());
Domain("AccessPoints", () => AccessPointsTests.Run());
Domain("Worklist", () => WorklistTests.Run());
Domain("QualityCoverage", () => QualityCoverageTests.Run());
Domain("Obsolescence", () => ObsolescenceTests.Run());
Domain("Tableaux", () => DashboardTests.Run());
Domain("VueProjet", () => ProjectPageTests.Run());
Domain("Registre", () => DecisionTests.Run());
Domain("Avis", () => OpinionBasisTests.Run());
Domain("HorsLigne", () => OfflineTests.Run());
Domain("Terrain", () => FieldOfflineTests.Run());
Domain("Realise", () => StepPublishingTests.Run());
Domain("Construction", () => BuildGuardTests.Run());
Domain("Spaces", () => SpacesTests.Run());
Domain("Drawing", () => DrawingTests.Run());
Domain("Composition", () => CompositionTests.Run());
Domain("Scoring", () => ScoringTests.Run());
Domain("Import", () => ImportTests.Run());
Domain("Export", () => ExportTests.Run());
Domain("XlsxWriter", () => XlsxWriterTests.Run());
Domain("ArchiPending", () => ArchiPendingTests.Run());
Domain("Analysis", () => AnalysisTests.Run());
Domain("Urba", () => UrbaTests.Run());
Domain("Reconciliation", () => ReconciliationTests.Run());
Domain("Groups", () => GroupTests.Run());
Domain("Origins", () => OriginTests.Run());
Domain("Tabular", () => TabularTests.Run());
Domain("Decompression", () => DecompressionTests.Run());
Domain("XmlLimits", () => XmlLimitsTests.Run());
Domain("RestSourceClient", () => RestSourceClientTests.Run());
Domain("ComparisonSchedule", () => ComparisonScheduleTests.Run());
Domain("SourcesApi", () => SourcesApiTests.Run());
Domain("ImportAll", () => ImportAllTests.Run());
Domain("Hosting", () => HostingTests.Run());
Domain("Publication", () => PublicationTests.Run());
Domain("AccessRules", () => AccessRulesTests.Run());
Domain("OpenApi", () => OpenApiTests.Run());
Domain("Scope", () => ScopeTests.Run());
Domain("Auth", () => AuthTests.Run());
Domain("Api", () => ApiTests.Run());
Domain("MetamodelApi", () => MetamodelApiTests.Run());
Domain("Editing", () => EditingTests.Run());
Domain("WorkflowApi", () => WorkflowApiTests.Run());
Domain("MetamodelInsight", () => MetamodelInsightTests.Run());
Domain("Drawio", () => DrawioTests.Run());
Domain("Layout", () => LayoutTests.Run());
Domain("Trajectory", () => TrajectoryTests.Run());
Domain("FieldReturn", () => FieldReturnTests.Run());
Domain("Catalogue", () => CatalogueTests.Run());
Domain("ExampleDataset", () => ExampleDatasetTests.Run());
Domain("InterventionDataset", () => InterventionDatasetTests.Run());
Domain("RealFile", () => RealFileTests.Run(args));
return Harness.Finish();
