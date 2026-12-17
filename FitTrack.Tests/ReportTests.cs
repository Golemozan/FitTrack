using System.Net;
using System.Net.Http.Json;
using FitTrack.API.Data;
using FitTrack.API.Services;
using FitTrack.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace FitTrack.Tests;

/// <summary>PDF sonuç raporu.</summary>
public class ReportTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;
    public ReportTests(TestApp app) => _app = app;

    private static string Day(int daysAgo) => DateTime.Today.AddDays(-daysAgo).ToString("yyyy-MM-dd");

    [Fact]
    public async Task Report_is_a_pdf_and_empty_account_still_renders()
    {
        var (a, _, _, _) = await _app.RegisterAsync("Bos");
        var resp = await a.GetAsync("/api/report/pdf?days=30");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("application/pdf", resp.Content.Headers.ContentType!.MediaType);
        Assert.Equal("%PDF"u8.ToArray(), (await resp.Content.ReadAsByteArrayAsync())[..4]);

        Assert.Equal(HttpStatusCode.BadRequest, (await a.GetAsync("/api/report/pdf?days=5000")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _app.Browser().GetAsync("/api/report/pdf")).StatusCode);
    }

    [Fact]
    public async Task Report_data_holds_only_own_records_inside_the_period()
    {
        var (a, aId, _, _) = await _app.RegisterAsync("Rapor");
        var (b, _, _, _) = await _app.RegisterAsync("Komsu");
        await a.PostAsJsonAsync("/api/weight/log", new { weightKg = 90, loggedAt = Day(40) });
        await a.PostAsJsonAsync("/api/weight/log", new { weightKg = 88, loggedAt = Day(3) });
        await b.PostAsJsonAsync("/api/weight/log", new { weightKg = 55, loggedAt = Day(2) });

        using var scope = _app.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<FitTrack.API.Security.CurrentUser>().ActAs(aId);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var month = await ReportData.LoadAsync(db, aId, 30, default);
        var quarter = await ReportData.LoadAsync(db, aId, 90, default);

        Assert.Equal("Rapor", month.Name);
        Assert.Equal(88, Assert.Single(month.Weights).WeightKg);
        Assert.Equal(new double[] { 90, 88 }, quarter.Weights.Select(w => w.WeightKg));
    }
}
