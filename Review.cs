using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace TrayAccordion;

/// A review sent from inside the app. Only what is listed here is
/// sent; memos, links and folders never are. Fields, counting and
/// timing match the Mac version (Review.swift), and the receiving
/// end is shared with History Recorder.
public sealed record Review(int Stars, string Kind, string Message, int Months)
{
    public const int MaxLength = 200;

    // The receiving end knows these Japanese names only, so they are
    // sent as they are whatever the display language is.
    public static readonly string[] Kinds = { "要望", "不具合", "感想" };

    // Adds one row to the author's private sheet and answers only
    // whether that worked.
    public static string Endpoint { get; } =
#if REVIEW_TEST
        Environment.GetEnvironmentVariable("STOWBOARD_REVIEW_URL") ?? "";
#else
        "https://script.google.com/macros/s/AKfycbxxl5CUVODM65e2LZ6TKWd0Hg0KOlqve-z6Emlxt-QGobzWw3TdB3dC2tHnJgns4XeH/exec";
#endif

    // One line break counts as one character, like on the Mac.
    public static string Normalize(string? text) =>
        (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');

    public static bool IsTooLong(string? text) => Normalize(text).Length > MaxLength;

    public string ToJson() => JsonSerializer.Serialize(new
    {
        app = "StowBoard",
        stars = Stars,
        kind = Kind,
        message = Normalize(Message).Trim(),
        months = Months,
        os = "Windows",
    });

    public static bool Accepted(string reply)
    {
        try
        {
            using var json = JsonDocument.Parse(reply);
            return json.RootElement.ValueKind == JsonValueKind.Object
                && json.RootElement.TryGetProperty("ok", out var ok)
                && ok.ValueKind == JsonValueKind.True;
        }
        catch (JsonException) { return false; }
    }

    // Full months since the first use.
    public static int MonthsBetween(DateTime start, DateTime now)
    {
        var months = (now.Year - start.Year) * 12 + now.Month - start.Month;
        if (start.Date.AddMonths(months) > now.Date) months--;
        return Math.Max(0, months);
    }

    // The one-time notice appears two weeks after the first use
    // (the text calls it 半月).
    public static bool IsNoticeDue(DateTime start, DateTime now) =>
        (now.Date - start.Date).Days >= 14;

    public async Task<bool> SendAsync()
    {
        if (Endpoint.Length == 0) return false;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            using var body = new StringContent(ToJson(), Encoding.UTF8, "application/json");
            using var response = await http.PostAsync(Endpoint, body);
            return response.IsSuccessStatusCode
                && Accepted(await response.Content.ReadAsStringAsync());
        }
        catch { return false; } // the panel tells the user
    }
}
