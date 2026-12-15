using System.Net;
using System.Net.Http.Json;
using FitTrack.Tests.Infrastructure;

namespace FitTrack.Tests;

/// <summary>
/// Çevrimdışı antrenman kuyruğu: kimlikleri istemci üretir, cevabı kaybolan istek tekrar gelir.
/// Tekrar çift kayıt açmamalı, geç gelen antrenman kendi gününe düşmeli.
/// </summary>
public class OfflineSyncTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;
    public OfflineSyncTests(TestApp app) => _app = app;

    [Fact]
    public async Task Replayed_queue_creates_each_row_once()
    {
        var (a, _, _, _) = await _app.RegisterAsync();
        Guid session = Guid.NewGuid(), exercise = Guid.NewGuid(), set = Guid.NewGuid();
        for (var i = 0; i < 2; i++)
        {
            (await a.PostAsJsonAsync("/api/workout/session", new { id = session, name = "Push", loggedAt = DateTime.UtcNow })).EnsureSuccessStatusCode();
            (await a.PostAsJsonAsync("/api/workout/exercise", new { id = exercise, workoutSessionId = session, name = "Bench", muscleGroup = "Göğüs" })).EnsureSuccessStatusCode();
            (await a.PostAsJsonAsync("/api/workout/set", new { id = set, exerciseId = exercise, setNumber = 1, weightKg = 80, reps = 8, isCompleted = true })).EnsureSuccessStatusCode();
        }

        var today = await (await a.GetAsync("/api/workout/session/today")).JsonAsync();
        Assert.Equal(session, today.GetProperty("id").GetGuid());
        var ex = Assert.Single(today.GetProperty("exercises").EnumerateArray());
        Assert.Equal(exercise, ex.GetProperty("id").GetGuid());
        Assert.Equal(set, Assert.Single(ex.GetProperty("sets").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(1, (await (await a.GetAsync("/api/workout/sessions")).JsonAsync()).GetArrayLength());
    }

    [Fact]
    public async Task Late_session_keeps_its_own_day_and_future_clock_is_clamped()
    {
        var (a, _, _, _) = await _app.RegisterAsync();
        var past = DateTime.Now.AddDays(-2);
        await a.PostAsJsonAsync("/api/workout/session", new { id = Guid.NewGuid(), name = "Geç", loggedAt = past.ToUniversalTime() });
        await a.PostAsJsonAsync("/api/workout/session", new { id = Guid.NewGuid(), name = "İleri", loggedAt = DateTime.UtcNow.AddHours(30) });

        var list = (await (await a.GetAsync("/api/workout/sessions")).JsonAsync()).EnumerateArray()
            .ToDictionary(s => s.GetProperty("name").GetString()!, s => s.GetProperty("loggedAt").GetString()![..10]);
        Assert.Equal(past.ToString("yyyy-MM-dd"), list["Geç"]);
        Assert.Equal(DateTime.Now.ToString("yyyy-MM-dd"), list["İleri"]);
    }

    [Fact]
    public async Task Id_of_another_user_is_refused_without_touching_their_row()
    {
        var (a, _, _, _) = await _app.RegisterAsync();
        var (b, _, _, _) = await _app.RegisterAsync();
        Guid sa = Guid.NewGuid(), ea = Guid.NewGuid(), setA = Guid.NewGuid(), sb = Guid.NewGuid(), eb = Guid.NewGuid();
        await a.PostAsJsonAsync("/api/workout/session", new { id = sa, name = "A" });
        await a.PostAsJsonAsync("/api/workout/exercise", new { id = ea, workoutSessionId = sa, name = "Squat", muscleGroup = "Bacak" });
        await a.PostAsJsonAsync("/api/workout/set", new { id = setA, exerciseId = ea, setNumber = 1, weightKg = 100, reps = 5 });

        var steal = await b.PostAsJsonAsync("/api/workout/session", new { id = sa, name = "B" });
        Assert.Equal(HttpStatusCode.Conflict, steal.StatusCode);
        await b.PostAsJsonAsync("/api/workout/session", new { id = sb, name = "B" });
        Assert.Equal(HttpStatusCode.Conflict, (await b.PostAsJsonAsync("/api/workout/exercise", new { id = ea, workoutSessionId = sb, name = "X", muscleGroup = "" })).StatusCode);
        await b.PostAsJsonAsync("/api/workout/exercise", new { id = eb, workoutSessionId = sb, name = "X", muscleGroup = "" });
        Assert.Equal(HttpStatusCode.Conflict, (await b.PostAsJsonAsync("/api/workout/set", new { id = setA, exerciseId = eb, setNumber = 1, weightKg = 1, reps = 1 })).StatusCode);

        var today = await (await a.GetAsync("/api/workout/session/today")).JsonAsync();
        Assert.Equal("A", today.GetProperty("name").GetString());
        Assert.Equal(100, today.GetProperty("exercises")[0].GetProperty("sets")[0].GetProperty("weightKg").GetDouble());
    }

    [Fact]
    public async Task Filled_session_wins_over_newer_empty_one()
    {
        var (a, _, _, _) = await _app.RegisterAsync();
        var filled = Guid.NewGuid();
        await a.PostAsJsonAsync("/api/workout/session", new { id = filled, name = "Telefon", loggedAt = DateTime.Now.Date.ToUniversalTime() });
        await a.PostAsJsonAsync("/api/workout/exercise", new { workoutSessionId = filled, name = "Row", muscleGroup = "Sırt" });
        await a.PostAsJsonAsync("/api/workout/session", new { name = "Boş" });

        var today = await (await a.GetAsync("/api/workout/session/today")).JsonAsync();
        Assert.Equal(filled, today.GetProperty("id").GetGuid());
    }
}
