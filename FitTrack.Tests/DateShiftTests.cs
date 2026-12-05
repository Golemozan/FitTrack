using System.Net.Http.Json;
using FitTrack.Tests.Infrastructure;

namespace FitTrack.Tests;

/// <summary>
/// Tarayıcı seçilen günü `new Date("YYYY-MM-DDT00:00:00").toISOString()` ile yolluyordu: yerel gece
/// yarısının UTC karşılığı (Türkiye'de bir önceki gün 21:00Z). Kayıt yine de seçilen güne düşmeli.
/// </summary>
public class DateShiftTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;
    public DateShiftTests(TestApp app) => _app = app;

    private static string BrowserIso(DateTime localDay) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(localDay.Date, DateTimeKind.Local)).ToString("yyyy-MM-ddTHH:mm:ss.fffZ");

    [Fact]
    public async Task Weight_logged_for_past_day_lands_on_that_day()
    {
        var (a, _, _, _) = await _app.RegisterAsync();
        var day = DateTime.Now.Date.AddDays(-3);
        await a.PostAsJsonAsync("/api/weight/log", new { weightKg = 80.5, loggedAt = BrowserIso(day) });
        var logs = await (await a.GetAsync("/api/weight/logs")).JsonAsync();
        Assert.Equal(day.ToString("yyyy-MM-dd"), logs[0].GetProperty("loggedAt").GetString()![..10]);
    }

    [Fact]
    public async Task Measurement_logged_with_browser_iso_lands_on_that_day()
    {
        var (a, _, _, _) = await _app.RegisterAsync();
        var day = DateTime.Now.Date.AddDays(-3);
        await a.PostAsJsonAsync("/api/measurements", new { waistCm = 90, loggedAt = BrowserIso(day) });
        var list = await (await a.GetAsync("/api/measurements")).JsonAsync();
        Assert.Equal(day.ToString("yyyy-MM-dd"), list[0].GetProperty("loggedAt").GetString()![..10]);
    }
}
