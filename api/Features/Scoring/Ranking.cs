using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using JobRadar.Api.Features.Profiles;
using JobRadar.Api.Persistence;

namespace JobRadar.Api.Features.Scoring;

public record Result(bool Eligible, string Track, string Band, decimal? Overall, decimal? Technical,
    int Area, Fit Skills, decimal? Experience, int? Pay, int? Location, int? Mode,
    decimal Earned, int Available, List<string> Reasons, List<string> Exclusions, string? MatchedArea = null);

public static class Ranking
{
    private static readonly int[] Priorities = [25, 22, 19, 16, 14, 12, 10, 8, 6];

    internal static string Key(string? value) => new((value ?? "").Trim().ToUpperInvariant()
        .Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c)
            != UnicodeCategory.NonSpacingMark).ToArray());

    internal static bool Contains(string text, string term)
    {
        var needle = Key(term);
        if (needle.Length == 0) return false;
        for (var start = 0; start < text.Length;)
        {
            var at = text.IndexOf(needle, start, StringComparison.Ordinal);
            if (at < 0) return false;
            var end = at + needle.Length;
            if ((at == 0 || !char.IsLetterOrDigit(text[at - 1])) &&
                (end == text.Length || !char.IsLetterOrDigit(text[end]))) return true;
            start = at + 1;
        }
        return false;
    }

    private static bool MatchesArea(string text, string area)
    {
        if (Contains(text, area)) return true;
        string[] terms = Key(area) switch
        {
            "CIBERSEGURANCA" => ["cybersecurity", "cyber security", "information security", "segurança da informação", "SOC"],
            "REDES" => ["network", "networking"],
            "DESENVOLVIMENTO DE SOFTWARE" => ["software engineer", "developer", "desenvolvedor", "backend", "frontend"],
            "ENGENHARIA DE DADOS" => ["data engineer", "engenheiro de dados"],
            "ANALISE DE DADOS" => ["data analyst", "analista de dados"],
            "CLOUD" => ["nuvem"],
            "AUTOMACAO" => ["automation"],
            "PRODUTO" => ["product"],
            _ => []
        };
        return terms.Any(x => Contains(text, x));
    }

    public static string Band(decimal score) => score switch
    {
        >= 85 => "Prioritária", >= 75 => "Recomendada", >= 65 => "Considerar",
        >= 50 => "Baixa prioridade", _ => "Pouco compatível"
    };

    private static int? Pay(Job job, Salary rules, bool exception, bool uncertain,
        List<string> reasons, List<string> exclusions)
    {
        if (job.Currency != "BRL" || job.GrossMonthlyBrlMinCents is not long low)
        {
            reasons.Add("Salário ausente ou sem valor mensal comparável em reais.");
            return null;
        }
        int Tier(decimal value)
        {
            if (value < rules.Floor) return -1;
            if (value < rules.Minimum) return exception ? 4 : uncertain ? -2 : -1;
            if (value >= rules.Ideal) return 15;
            if (value >= rules.Target) return 13;
            if (value >= rules.Current) return 11;
            return rules.Minimum.HasValue ? 8 : -2;
        }
        var tier = Tier(low / 100m);
        if (job.GrossMonthlyBrlMaxCents is long high && Tier(high / 100m) != tier)
        {
            reasons.Add("Faixa salarial cruza limites. Conferir manualmente.");
            return null;
        }
        if (tier == -1) exclusions.Add("Remuneração abaixo do limite aplicável.");
        if (tier == -2) reasons.Add("Remuneração depende de preferências ou exceção a confirmar.");
        return tier < 0 ? null : tier;
    }

    // Exact single-place labels only. A remote role or a list of offices needs separate evidence.
    private static readonly HashSet<string> ForeignOffices = new(StringComparer.Ordinal)
    {
        "LONDON", "LONDRES", "SINGAPORE", "SINGAPURA", "TOKYO", "TOQUIO", "BOGOTA",
        "TORONTO", "GREATER TORONTO AREA", "WASHINGTON, DC", "NEW YORK", "SAN FRANCISCO",
        "UNITED STATES", "ESTADOS UNIDOS", "UNITED KINGDOM", "REINO UNIDO", "CANADA",
        "LISBON", "LISBOA", "MADRID", "BUENOS AIRES", "MEXICO CITY", "BERLIN", "BERLIM"
    };

    private static bool BrazilianState(string state) => Regex.IsMatch(state,
        @"^(AC|AL|AP|AM|BA|CE|DF|ES|GO|MA|MT|MS|MG|PA|PB|PR|PE|PI|RJ|RN|RS|RO|RR|SC|SP|SE|TO)$");

    public static Result Evaluate(Job job, Editor p)
    {
        var reasons = new List<string>();
        var exclusions = new List<string>();
        var title = Key(job.Title);
        var seniority = Key(job.Seniority ?? job.Title);
        bool Has(params string[] terms) => terms.Any(x => Contains(seniority, x));
        var senior = Has("senior", "sr", "principal", "staff", "lead", "manager", "gerente", "diretor", "diretora", "director", "head");
        var mid = Has("pleno", "mid", "intermediate");
        var junior = Has("junior", "jr", "trainee");
        if (senior) exclusions.Add("Senioridade acima do alvo.");
        if (!senior && !mid && !junior) reasons.Add("Senioridade desconhecida.");
        else if (job.Seniority == null) reasons.Add("Senioridade inferida pelo título.");
        if (job.BrazilEligible == false) exclusions.Add("Residência no Brasil incompatível.");
        if (job.BrazilEligible == null) reasons.Add("Elegibilidade no Brasil a confirmar.");
        if (!string.IsNullOrWhiteSpace(job.WorkLanguage) && !Regex.Split(Key(job.WorkLanguage), @"[,/;]| (?:OU|OR|E|AND) ")
            .Any(x => x.Trim() is "PT" or "EN" or "PT-BR" or "PORTUGUES" or "INGLES" or "PORTUGUESE" or "ENGLISH"))
            exclusions.Add("Idioma de trabalho fora do alvo.");

        if (Key(job.Contract) is "INTERNSHIP" or "ESTAGIO" or "VOLUNTEER" or "VOLUNTARIO")
            exclusions.Add("Regime de contratação fora do alvo.");
        if (string.IsNullOrWhiteSpace(job.WorkLanguage)) reasons.Add("Idioma de trabalho desconhecido.");
        if (string.IsNullOrWhiteSpace(job.Contract)) reasons.Add("Regime de contratação desconhecido.");

        var areas = p.Weights.Where(x => x.Value > 0).OrderByDescending(x => x.Value).ToArray();
        var matches = areas.Where(x => MatchesArea(Key(job.Area ?? title), x.Key)).ToArray();
        var area = matches.Length == 0 ? 0 :
            Priorities[Math.Min(areas.Count(x => x.Value > matches[0].Value), Priorities.Length - 1)];
        if (area == 0) reasons.Add("Área sem correspondência.");
        else reasons.Add($"Área {(job.Area == null ? "inferida" : "informada")} · {matches[0].Key}");
        if (matches.Length > 1) reasons.Add("Sobreposição de áreas. Usada a maior prioridade.");

        var preferences = p.Locations;
        var location = Key(job.Location);
        var mode = Key(job.WorkMode ?? job.Location);
        var remote = Contains(mode, "remote") || Contains(mode, "remoto");
        var hybrid = Contains(mode, "hybrid") || Contains(mode, "híbrido");
        var onsite = Contains(mode, "onsite") || Contains(mode, "on-site") || Contains(mode, "presencial");
        int? modePoints = hybrid ? 5 : remote ? 4 : onsite ? 3 : null;
        if (modePoints == null) reasons.Add("Modalidade desconhecida.");
        else if (job.WorkMode == null) reasons.Add("Modalidade inferida pela localização.");
        if (preferences.Mode != "" && modePoints != null)
        {
            var selected = preferences.Mode switch { "Remoto" => 4, "Presencial" => 3, _ => 5 };
            if (modePoints == selected) modePoints = 5;
            else if (modePoints == 5) modePoints = selected;
        }
        var region = Contains(location, preferences.Region);
        var priority = Contains(location, preferences.Priority);
        var state = Contains(location, preferences.State);
        int? locationPoints = null;
        if (remote && !hybrid)
        {
            if (job.BrazilEligible == true) locationPoints = 10;
            var international = Contains(Key(job.Contract), "internacional") || Contains(Key(job.Contract), "international");
            var domestic = Contains(location, "Brasil") || Contains(location, "Brazil");
            if (international && !preferences.International || !international && domestic && !preferences.Remote)
                exclusions.Add("Modalidade remota fora das preferências.");
            else if (!international && !domestic) reasons.Add("Abrangência do trabalho remoto a confirmar.");
        }
        else if (hybrid || onsite)
        {
            locationPoints = priority ? 10 : region ? 9 : state ? 6 : null;
            if (!state && BrazilianState(Key(preferences.State)))
            {
                if (ForeignOffices.Contains(location))
                    exclusions.Add("Local de trabalho presencial ou híbrido identificado fora do Brasil.");
                else if (location.IndexOfAny(['/', ';', '|']) < 0 &&
                    BrazilianState(Regex.Split(location, @",| - ")[^1].Trim()))
                    exclusions.Add("Estado fora da região permitida.");
            }
        }
        if (locationPoints == null) reasons.Add("Localização ou distância a confirmar.");
        var exception = region || matches.Any(x => Key(x.Key) == Key(p.Salary.ExceptionArea));
        var pay = Pay(job, p.Salary, exception,
            (area == 0 && job.Area == null && p.Salary.ExceptionArea != "") ||
            (preferences.Region != "" && (location == "" || preferences.Radius > 0 && (state || !Regex.IsMatch(location, @",\s*[A-Z]{2}$")))),
            reasons, exclusions);
        var fit = TechnicalFit.Assess(job, p, reasons, exclusions);
        decimal? experience = junior ? 5 : mid ? 3 : null;
        if (fit.Years is > 0)
        {
            var years = p.Experience.Select(x => Regex.Match(Key(x), @"\b(\d{1,2})\s+(ANOS?|YEARS?)\b"))
                .Where(m => m.Success).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))
                .DefaultIfEmpty().Max();
            if (years > 0)
            {
                experience = (experience ?? 0) + 10m * Math.Min(years, fit.Years.Value) / fit.Years.Value;
                reasons.Add("Experiência inferida pela maior duração profissional declarada. Confira a relevância.");
            }
            else reasons.Add("Duração profissional desconhecida.");
        }
        else reasons.Add("Tempo exigido desconhecido.");

        var earned = area + (fit.Required ?? 0) + (fit.Preferred ?? 0) + (fit.Transferable ?? 0)
            + (experience ?? 0) + (pay ?? 0) + (locationPoints ?? 0) + (modePoints ?? 0);
        var available = pay.HasValue ? 100 : 85;
        decimal? overall = exclusions.Count == 0 ? earned * 100 / available : null;
        return new(exclusions.Count == 0, exclusions.Count > 0 ? "Fora do alvo" : mid ? "Pleno" :
            junior && area > 0 ? "Principal" : "Revisar", overall.HasValue ? Band(overall.Value) : "Fora do alvo",
            overall, fit.Percent, area, fit, experience, pay, locationPoints, modePoints,
            earned, available, reasons, exclusions, matches.FirstOrDefault().Key);
    }
}
