using System.Text.Json;
using AeTool.Application.Sources;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

public static class ComparisonScheduleTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 8, 0, 0, TimeSpan.Zero);
    private const string Source = "cmdb";
    private const string Account = "compte-1";

    private static ComparisonScheduleState Enable(ComparisonScheduleState state, string source = Source,
        string account = Account, ComparisonCadence cadence = ComparisonCadence.Weekly) =>
        ComparisonSchedule.Configure(state, source, SourceProfile.KindApi, account, cadence, Start);

    public static void Run()
    {
        Console.WriteLine("Règle pure de comparaison planifiée");

        Test("Planification désactivée par défaut, réservée aux sources API", () =>
        {
            var state = ComparisonSchedule.Configure(ComparisonScheduleState.Empty, Source, SourceProfile.KindApi,
                Account, ComparisonCadence.Disabled, Start);
            True(!ComparisonSchedule.DueSources(state, Start.AddYears(1)).Any(), "aucun passage par défaut");
            try
            {
                ComparisonSchedule.Configure(state, "export", SourceProfile.KindFile, Account, ComparisonCadence.Daily, Start);
                throw new Exception("une source fichier pouvait être planifiée");
            }
            catch (ArgumentException error) { Equal("sourceKind", error.ParamName); }
        });

        Test("Une source quotidienne est éligible dès le lendemain et une hebdomadaire à J+7", () =>
        {
            var state = Enable(Enable(ComparisonScheduleState.Empty), "projets", cadence: ComparisonCadence.Daily);
            True(!ComparisonSchedule.DueSources(state, Start.AddDays(1).AddTicks(-1)).Any(), "échéance non atteinte");
            Equal("projets", ComparisonSchedule.DueSources(state, Start.AddDays(1)).Single());
            Equal("projets,cmdb", string.Join(",", ComparisonSchedule.DueSources(state, Start.AddDays(7))));
        });

        Test("Trois échéances hebdomadaires manquées donnent un seul rattrapage", () =>
        {
            var state = Enable(ComparisonScheduleState.Empty);
            var reopenedAt = Start.AddDays(23);
            Equal(Source, ComparisonSchedule.DueSources(state, reopenedAt).Single());
            var after = ComparisonSchedule.RecordOutcome(state, Source, ComparisonOutcome.Succeeded, reopenedAt);
            True(!ComparisonSchedule.DueSources(after, reopenedAt).Any(), "aucun deuxième rattrapage");
            True(!ComparisonSchedule.DueSources(after, reopenedAt.AddDays(7).AddTicks(-1)).Any(), "un intervalle entier avant le prochain passage");
            Equal(Source, ComparisonSchedule.DueSources(after, reopenedAt.AddDays(7)).Single());
            Equal(Source, ComparisonSchedule.DueSources(state, reopenedAt).Single(), "état précédent inchangé");
        });

        Test("Un retard de plusieurs semaines ne multiplie pas les échecs et les relances restent quotidiennes", () =>
        {
            var state = Enable(ComparisonScheduleState.Empty);
            var lateAt = Start.AddDays(30);
            var after = ComparisonSchedule.RecordOutcome(state, Source, ComparisonOutcome.TransientFailure, lateAt);
            Equal(1, after.Sources[Source].ConsecutiveFailures);
            True(!ComparisonSchedule.DueSources(after, lateAt.AddDays(1).AddTicks(-1)).Any(), "pas de relance avant le lendemain");
            Equal(Source, ComparisonSchedule.DueSources(after, lateAt.AddDays(1)).Single());
        });

        Test("Le troisième échec suspend le compte et la reprise réinitialise le compteur", () =>
        {
            var firstRun = Start.AddDays(7);
            var state = Enable(Enable(Enable(ComparisonScheduleState.Empty), "projets"), "catalogue", "compte-2");
            state = ComparisonSchedule.RecordOutcome(state, Source, ComparisonOutcome.TransientFailure, firstRun);
            state = ComparisonSchedule.RecordOutcome(state, Source, ComparisonOutcome.TransientFailure, firstRun.AddDays(1));
            var thirdRun = firstRun.AddDays(2);
            Equal(2, state.Sources[Source].ConsecutiveFailures);
            True(state.Suspensions.IsEmpty, "deux échecs laissent la relance active");
            state = ComparisonSchedule.RecordOutcome(state, Source, ComparisonOutcome.TransientFailure, thirdRun);
            Equal(ComparisonOutcome.TransientFailure, state.Suspensions[Account]);
            Equal("catalogue", ComparisonSchedule.DueSources(state, thirdRun).Single());

            var restored = JsonSerializer.Deserialize<ComparisonScheduleState>(JsonSerializer.Serialize(state))!;
            Equal(state.Sources[Source], restored.Sources[Source]);
            Equal("catalogue", ComparisonSchedule.DueSources(restored, thirdRun.AddDays(10)).Single(), "arrêt conservé au redémarrage");
            var resumed = ComparisonSchedule.Resume(restored, "projets");
            Equal("catalogue,projets,cmdb", string.Join(",", ComparisonSchedule.DueSources(resumed, thirdRun)));
            resumed = ComparisonSchedule.RecordOutcome(resumed, Source, ComparisonOutcome.TransientFailure, thirdRun);
            Equal(1, resumed.Sources[Source].ConsecutiveFailures);
            True(resumed.Suspensions.IsEmpty, "une nouvelle série d'échecs commence après reprise");
        });

        Test("Un refus ou un réglage invalide suspend immédiatement les sources du même compte", () =>
        {
            foreach (var outcome in new[] { ComparisonOutcome.AccessDenied, ComparisonOutcome.InvalidSettings })
            {
                var now = Start.AddDays(7);
                var state = Enable(Enable(Enable(ComparisonScheduleState.Empty), "projets"), "catalogue", "compte-2");
                state = ComparisonSchedule.RecordOutcome(state, Source, outcome, now);
                Equal(outcome, state.Suspensions[Account]);
                state = ComparisonSchedule.Configure(state, Source, SourceProfile.KindApi, Account, ComparisonCadence.Disabled, now);
                state = ComparisonSchedule.Configure(state, Source, SourceProfile.KindApi, Account, ComparisonCadence.Daily, now);
                state = Enable(state, "inventaire");
                Equal("catalogue", ComparisonSchedule.DueSources(state, now.AddYears(1)).Single(), "reconfiguration sans reprise");
                state = ComparisonSchedule.Resume(state, Source);
                Equal("catalogue,cmdb,inventaire,projets", string.Join(",", ComparisonSchedule.DueSources(state, now)));
            }
        });

        Test("Une lecture à vérifier ou un succès clôt une série d'échecs", () =>
        {
            foreach (var outcome in new[] { ComparisonOutcome.NeedsReview, ComparisonOutcome.Succeeded })
            {
                var firstRun = Start.AddDays(7);
                var state = Enable(ComparisonScheduleState.Empty);
                state = ComparisonSchedule.RecordOutcome(state, Source, ComparisonOutcome.TransientFailure, firstRun);
                state = ComparisonSchedule.RecordOutcome(state, Source, outcome, firstRun.AddDays(1));
                Equal(0, state.Sources[Source].ConsecutiveFailures);
                Equal<ComparisonOutcome?>(outcome, state.Sources[Source].LastOutcome);
                True(!ComparisonSchedule.DueSources(state, firstRun.AddDays(7)).Any(), "retour à la cadence hebdomadaire");
                Equal(Source, ComparisonSchedule.DueSources(state, firstRun.AddDays(8)).Single());
            }
        });

        Test("Une source désactivée ne s'exécute pas et sa relance est conservée à la réactivation", () =>
        {
            var now = Start.AddDays(7);
            var state = Enable(ComparisonScheduleState.Empty);
            state = ComparisonSchedule.RecordOutcome(state, Source, ComparisonOutcome.TransientFailure, now);
            state = ComparisonSchedule.Configure(state, Source, SourceProfile.KindApi, Account, ComparisonCadence.Disabled, now);
            True(!ComparisonSchedule.DueSources(state, now.AddYears(1)).Any(), "désactivation effective");
            Equal(state, ComparisonSchedule.RecordOutcome(state, Source, ComparisonOutcome.Succeeded, now.AddDays(1)));
            state = ComparisonSchedule.Configure(state, Source, SourceProfile.KindApi, Account, ComparisonCadence.Weekly, now.AddHours(8));
            True(!ComparisonSchedule.DueSources(state, now.AddHours(8)).Any(), "échéance de relance conservée");
            Equal(Source, ComparisonSchedule.DueSources(state, now.AddDays(1)).Single());
        });
    }
}
