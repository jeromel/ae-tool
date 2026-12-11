using System.Text;

namespace AeTool.Core;

/// <summary>
/// Cellule d'un export CSV (028 §3) : entre guillemets, guillemets doublés, et une valeur qui commence par =, +, -, @,
/// une tabulation ou un retour chariot préfixée d'une apostrophe, pour qu'Excel ne l'évalue pas comme une formule.
/// Tout export CSV passe par ici.
/// </summary>
public static class CsvCell
{
    public static string Escape(string? value)
    {
        var v = value ?? "";
        if (v.Length > 0 && v[0] is '=' or '+' or '-' or '@' or '\t' or '\r') v = "'" + v;
        return "\"" + v.Replace("\"", "\"\"") + "\"";
    }

    public static string Line(IEnumerable<string?> values) => string.Join(";", values.Select(Escape));

    /// <summary>Fichier CSV en UTF-8 avec BOM, pour une ouverture directe dans Excel.</summary>
    public static byte[] File(IEnumerable<IEnumerable<string?>> rows)
    {
        var sb = new StringBuilder();
        foreach (var r in rows) sb.AppendLine(Line(r));
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }
}
