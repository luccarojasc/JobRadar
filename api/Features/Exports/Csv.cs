using System.Globalization;
using System.Text;

namespace JobRadar.Api.Features.Exports;

public static class Csv
{
    public static IResult Download(string filename, string[] columns, IEnumerable<object?[]> rows)
    {
        var content = new StringBuilder("\uFEFF");
        content.AppendJoin(';', columns.Select(Cell)).Append("\r\n");
        foreach (var row in rows)
            content.AppendJoin(';', row.Select(Cell)).Append("\r\n");
        return Results.File(Encoding.UTF8.GetBytes(content.ToString()), "text/csv; charset=utf-8", filename);
    }

    private static string Cell(object? value)
    {
        var text = value switch
        {
            null => "",
            DateTime date => date.ToString("O", CultureInfo.InvariantCulture),
            IFormattable formatted => formatted.ToString(null, CultureInfo.GetCultureInfo("pt-BR")),
            _ => value.ToString() ?? ""
        };
        if (value is string)
        {
            var leading = text.TrimStart();
            if ((leading.Length > 0 && leading[0] is '=' or '+' or '-' or '@') ||
                (text.Length > 0 && text[0] is '\t' or '\r' or '\n'))
                text = "'" + text;
        }
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}
