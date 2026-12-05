using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FitTrack.Tests.Infrastructure;

namespace FitTrack.Tests;

/// <summary>Vücut ölçüleri: gün başına tek satır, sınırlar, kullanıcı yalıtımı.</summary>
public class MeasurementTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;
    public MeasurementTests(TestApp app) => _app = app;

    [Fact]
    public async Task Same_day_entry_updates_instead_of_duplicating()
    {
        var (a, _, _, _) = await _app.RegisterAsync();
        var first = await (await a.PostAsJsonAsync("/api/measurements", new { waistCm = 90, notes = "sabah" })).JsonAsync();
        var second = await (await a.PostAsJsonAsync("/api/measurements", new { waistCm = 88.5, armCm = 36 })).JsonAsync();
        Assert.Equal(first.GetProperty("id").GetString(), second.GetProperty("id").GetString());

        var list = await (await a.GetAsync("/api/measurements")).JsonAsync();
        Assert.Equal(1, list.GetArrayLength());
        Assert.Equal(88.5, list[0].GetProperty("waistCm").GetDouble());
        Assert.Equal(36, list[0].GetProperty("armCm").GetDouble());
        Assert.Equal(JsonValueKind.Null, list[0].GetProperty("chestCm").ValueKind);
        Assert.False(list[0].TryGetProperty("userId", out _));
    }

    [Fact]
    public async Task Past_day_is_separate_row_and_sorted()
    {
        var (a, _, _, _) = await _app.RegisterAsync();
        await a.PostAsJsonAsync("/api/measurements", new { waistCm = 85 });
        await a.PostAsJsonAsync("/api/measurements", new { waistCm = 92, loggedAt = DateTime.Now.Date.AddDays(-14) });
        var list = await (await a.GetAsync("/api/measurements")).JsonAsync();
        Assert.Equal(2, list.GetArrayLength());
        Assert.Equal(92, list[0].GetProperty("waistCm").GetDouble());
        Assert.Equal(85, list[1].GetProperty("waistCm").GetDouble());
    }

    [Fact]
    public async Task Rejects_empty_and_out_of_range()
    {
        var (a, _, _, _) = await _app.RegisterAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync("/api/measurements", new { notes = "boş" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync("/api/measurements", new { waistCm = 900 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync("/api/measurements", new { bodyFatPct = -3 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync("/api/measurements", new { waistCm = 80, loggedAt = DateTime.Now.AddDays(5) })).StatusCode);
        Assert.Equal("[]", await a.GetStringAsync("/api/measurements"));
    }

    [Fact]
    public async Task Measurements_are_private()
    {
        var (a, _, _, _) = await _app.RegisterAsync("A");
        var (b, _, _, _) = await _app.RegisterAsync("B");
        var id = (await (await a.PostAsJsonAsync("/api/measurements", new { chestCm = 101 })).JsonAsync()).GetProperty("id").GetString();

        Assert.Equal("[]", await b.GetStringAsync("/api/measurements"));
        Assert.Equal(HttpStatusCode.NotFound, (await b.PutAsJsonAsync($"/api/measurements/{id}", new { chestCm = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.DeleteAsync($"/api/measurements/{id}")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await a.PutAsJsonAsync($"/api/measurements/{id}", new { chestCm = 102 })).StatusCode);
        Assert.Equal(102, (await (await a.GetAsync("/api/measurements")).JsonAsync())[0].GetProperty("chestCm").GetDouble());
        Assert.Equal(HttpStatusCode.NoContent, (await a.DeleteAsync($"/api/measurements/{id}")).StatusCode);
        Assert.Equal("[]", await a.GetStringAsync("/api/measurements"));
    }
}
