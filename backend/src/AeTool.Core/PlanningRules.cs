namespace AeTool.Core;

public static class PlanningRules
{
    public static string? CheckImpact(string nature) =>
        ImpactNature.All.Contains(nature) ? null : $"Nature inconnue : {nature}";

    public static string? CheckAssessment(Assessment input)
    {
        if (input.Cm is < 1 or > 4) return "La criticité métier (CM) va de 1 à 4.";
        foreach (var e in input.Evidences)
        {
            var value = Normalize(e.Value);
            if (value is not ("0" or "0.5" or "1" or "N/A" or "NC"))
                return $"Preuve « {e.SubCriterion} » : valeur {value} hors liste (0, 0.5, 1, N/A, NC).";
        }
        return null;
    }

    public static string Normalize(string? value) => (value ?? "NC").Trim().Replace(',', '.');
}
