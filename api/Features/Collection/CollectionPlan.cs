using System.Runtime.InteropServices;
using System.Text.Json;
using JobRadar.Api.Persistence;

namespace JobRadar.Api.Features.Collection;

public record Rule(bool Enabled, int Minutes);
public record MailTiming(DateTime? Attempt = null, DateTime? Success = null, DateTime? Retry = null);

public sealed class CollectionPlan
{
    public static readonly Dictionary<string, int> Defaults = new()
    {
        ["Greenhouse"] = 360, ["Lever"] = 360, ["Ashby"] = 360, ["Careers"] = 720, ["Alerts"] = 30, ["Recruitment"] = 10
    };
    private record State(Dictionary<string, Rule> Rules, MailTiming Mail, MailTiming? Recruitment = null);
    private readonly string path;
    private readonly Lock sync = new();
    private readonly HashSet<string> locked = [];
    private volatile State state;
    public MailTiming Mail => state.Mail;
    public MailTiming Recruitment => state.Recruitment ?? new();
    public static bool IsMail(string key) => key is "Alerts" or "Recruitment";
    public void RecordRecruitment(MailTiming timing)
    {
        lock (sync) Save(state with { Recruitment = timing });
    }
    public Rule this[string key] => state.Rules[key];
    public bool Locked(string key) => locked.Contains(key);
    public static string Group(Board board) => board.IsCareerPage ? "Careers" : board.Provider.ToString();
    public static string Group(Source source) => source.SourceKey is "Greenhouse:stripe" or "Greenhouse:brex"
        ? "Careers" : source.Kind;

    public CollectionPlan(string directory, IConfiguration config)
    {
        path = Path.Combine(directory, "collection.json");
        State? saved = null;
        if (File.Exists(path))
        {
            try { saved = JsonSerializer.Deserialize<State>(File.ReadAllText(path)); }
            catch (JsonException) { }
            if (saved?.Rules == null || saved.Mail == null)
            {
                File.Move(path, path + ".invalid", true);
                saved = null;
            }
        }
        var rules = new Dictionary<string, Rule>();
        foreach (var (key, minutes) in Defaults)
        {
            var setting = IsMail(key) ? "Outlook:" + key : "Collection:" + (key == "Careers" ? "Greenhouse" : key);
            var initial = config.GetValue<bool?>(setting);
            if (initial == false) locked.Add(key);
            var rule = saved?.Rules.GetValueOrDefault(key) ?? new Rule(initial == true, minutes);
            if (!Valid(key, rule)) rule = new(false, minutes);
            rules[key] = rule with { Enabled = rule.Enabled && !Locked(key) };
        }
        state = new(rules, saved?.Mail ?? new(), saved?.Recruitment);
    }

    private static bool Valid(string key, Rule rule) =>
        rule.Minutes >= (IsMail(key) ? Defaults[key] : 60) && rule.Minutes <= 10080;

    public bool Set(string key, Rule rule)
    {
        if (!Defaults.ContainsKey(key) || Locked(key) || !Valid(key, rule)) return false;
        lock (sync)
        {
            var rules = new Dictionary<string, Rule>(state.Rules) { [key] = rule };
            Save(state with { Rules = rules });
        }
        return true;
    }

    public void Record(MailTiming mail)
    {
        lock (sync) Save(state with { Mail = mail });
    }

    private void Save(State next)
    {
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(next));
        File.Move(path + ".tmp", path, true);
        state = next;
    }
}

public class LoadMonitor
{
    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong Physical, Available, Page, PageAvailable, Virtual, VirtualAvailable, Extended;
    }

    private long idle, total;
    private bool busy;
    private readonly Lock sync = new();

    public virtual bool High()
    {
        if (OperatingSystem.IsWindows())
        {
            var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
            if (GlobalMemoryStatusEx(ref status) && status.Load >= 90) return true;
        }
        var memory = GC.GetGCMemoryInfo();
        if (!OperatingSystem.IsWindows() && memory.HighMemoryLoadThresholdBytes > 0 && memory.MemoryLoadBytes >= memory.HighMemoryLoadThresholdBytes)
            return true;
        lock (sync)
        {
            if (OperatingSystem.IsWindows() && GetSystemTimes(out var current, out var kernel, out var user))
            {
                var elapsed = kernel + user - total;
                if (elapsed >= TimeSpan.TicksPerSecond)
                {
                    busy = total > 0 && current - idle < elapsed * 0.10;
                    idle = current;
                    total = kernel + user;
                }
            }
            return busy;
        }
    }
}
