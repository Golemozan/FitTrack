using System.Net;
using System.Net.Http.Json;
using FitTrack.API.Data;
using FitTrack.API.Models;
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

    [Fact]
    public async Task Last_month_is_in_every_report_and_pdf_renders_with_meals()
    {
        var (a, aId, _, _) = await _app.RegisterAsync("Aylik");
        await a.PutAsJsonAsync("/api/goals", new { calorieGoal = 2000, proteinGoal = 150, carbGoal = 200, fatGoal = 60 });
        foreach (var (food, grams, daysAgo) in new[] { ("Yumurta", 100, 1), ("Yumurta", 150, 2), ("Pilav", 200, 2), ("Pilav", 200, 20), ("Elma", 150, 35) })
            await a.PostAsJsonAsync("/api/nutrition/log", new { foodName = food, grams, calories = grams * 2, protein = grams / 10.0, carbs = grams / 5.0, fat = grams / 20.0, mealType = "Lunch", logDate = Day(daysAgo) });

        using var scope = _app.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<FitTrack.API.Security.CurrentUser>().ActAs(aId);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // Seçilen dönem 7 gün olsa da ay 30 gün: 20 gün önceki pilav içeride, 35 gün önceki elma dışarıda.
        var week = await ReportData.LoadAsync(db, aId, 7, default);
        Assert.Equal(3, week.LastMonth.LoggedDays);
        // İkisi de 2 kez: eşitlikte toplam gramı çok olan önde.
        Assert.Equal(new[] { "Pilav", "Yumurta" }, week.LastMonth.TopFoods.Select(f => f.Name));
        Assert.Equal((2, 400.0), (week.LastMonth.TopFoods[0].Times, week.LastMonth.TopFoods[0].Grams));

        foreach (var days in new[] { 7, 30, 90 })
        {
            var pdf = await a.GetByteArrayAsync($"/api/report/pdf?days={days}");
            Assert.Equal("%PDF"u8.ToArray(), pdf[..4]);
        }
    }
}

/// <summary>Son 30 gün beslenme özetinin hesabı.</summary>
public class MonthlyNutritionTests
{
    private static readonly DateTime Today = new(2026, 12, 19);

    private static MealEntry Meal(string food, int daysAgo, double grams = 100, double kcal = 100, double p = 10, double c = 10, double f = 5,
        MealType type = MealType.Lunch) =>
        new() { FoodName = food, LoggedAt = Today.AddDays(-daysAgo).AddHours(12), Grams = grams, Calories = kcal, Protein = p, Carbs = c, Fat = f, MealType = type };

    [Fact]
    public void Empty_days_do_not_pull_averages_down()
    {
        // 30 günün yalnız 2'sinde kayıt: ortalama bu iki günden alınır, 30'a bölünmez.
        var m = MonthlyNutrition.Build(new[]
        {
            Meal("Yumurta", 0, kcal: 1500, p: 100, c: 150, f: 50),
            Meal("Pilav", 0, kcal: 500, p: 20, c: 50, f: 10),
            Meal("Tavuk", 10, kcal: 1000, p: 120, c: 0, f: 20),
        }, Today);

        Assert.Equal(new DateTime(2026, 11, 20), m.From);
        Assert.Equal(30, m.TotalDays);
        Assert.Equal(2, m.LoggedDays);
        Assert.Equal(1500, m.AvgCalories);
        Assert.Equal(120, m.AvgProtein);
        Assert.Equal(100, m.AvgCarbs);
        Assert.Equal(40, m.AvgFat);
    }

    [Fact]
    public void Records_outside_the_window_are_left_out()
    {
        var m = MonthlyNutrition.Build(new[] { Meal("Elma", 30), Meal("Armut", -1), Meal("Muz", 29) }, Today);
        Assert.Equal("Muz", Assert.Single(m.TopFoods).Name);
        Assert.Equal(m.From, Assert.Single(m.Days).Date);
    }

    [Fact]
    public void Top_foods_count_times_and_total_grams_ignoring_case_and_spaces()
    {
        var m = MonthlyNutrition.Build(new[]
        {
            Meal("Yumurta", 1, grams: 100), Meal("yumurta ", 2, grams: 50), Meal("Yumurta", 3, grams: 60),
            Meal("Pilav", 1, grams: 300), Meal("Pilav", 2, grams: 300),
            Meal("Elma", 1, grams: 150), Meal("Muz", 1, grams: 120),
        }, Today);

        Assert.Equal(new[] { "Yumurta", "Pilav", "Elma", "Muz" }, m.TopFoods.Select(f => f.Name));
        Assert.Equal((3, 210.0), (m.TopFoods[0].Times, m.TopFoods[0].Grams));
        Assert.Equal((2, 600.0), (m.TopFoods[1].Times, m.TopFoods[1].Grams));
    }

    [Fact]
    public void Top_foods_are_capped()
    {
        var meals = Enumerable.Range(0, 15).Select(i => Meal($"Besin {i}", 1));
        Assert.Equal(MonthlyNutrition.TopFoodCount, MonthlyNutrition.Build(meals, Today).TopFoods.Count);
    }

    [Fact]
    public void Meal_shares_split_calories_per_logged_day()
    {
        var m = MonthlyNutrition.Build(new[]
        {
            Meal("Yulaf", 0, kcal: 400, type: MealType.Breakfast),
            Meal("Tavuk", 0, kcal: 600, type: MealType.Dinner),
            Meal("Yulaf", 5, kcal: 400, type: MealType.Breakfast),
            Meal("Kuruyemiş", 5, kcal: 600, type: MealType.Snack),
        }, Today);

        var breakfast = m.Meals.Single(x => x.Type == MealType.Breakfast);
        Assert.Equal(400, breakfast.CaloriesPerDay);
        Assert.Equal(0.4, breakfast.Share, 3);
        Assert.Equal(0, m.Meals.Single(x => x.Type == MealType.Lunch).Share);
        Assert.Equal(1, m.Meals.Sum(x => x.Share), 3);
    }

    [Fact]
    public void Eaten_log_lists_every_entry_by_day_then_meal_then_time()
    {
        var late = Meal("Kahve ", 1, type: MealType.Breakfast);
        late.LoggedAt = late.LoggedAt.AddHours(-3); // aynı kahvaltıda simitten önce
        var m = MonthlyNutrition.Build(new[]
        {
            Meal("Tavuk", 1, grams: 200, type: MealType.Dinner),
            Meal("Simit", 1, type: MealType.Breakfast),
            late,
            Meal("Elma", 0, grams: 150, kcal: 80, p: 0.4, c: 21, f: 0.3, type: MealType.Snack),
            Meal("Eski", 31),
        }, Today);

        Assert.Equal(4, m.Entries.Count); // 31 gün önceki kayıt dışarıda
        Assert.Equal(new[] { "Kahve", "Simit", "Tavuk", "Elma" }, m.Entries.Select(e => e.Food));
        Assert.Equal(new[] { Today.AddDays(-1), Today.AddDays(-1), Today.AddDays(-1), Today }, m.Entries.Select(e => e.Date));
        var apple = m.Entries[^1];
        Assert.Equal((MealType.Snack, 150.0, 80.0, 0.4, 21.0, 0.3), (apple.Type, apple.Grams, apple.Calories, apple.Protein, apple.Carbs, apple.Fat));
    }

    [Fact]
    public void Water_averages_only_logged_days()
    {
        var water = new Habit { Id = Guid.NewGuid(), Icon = "water", Target = 8, AmountMl = 250 };
        var logs = new[]
        {
            new HabitLog { HabitId = water.Id, Day = Today, Count = 8 },
            new HabitLog { HabitId = water.Id, Day = Today.AddDays(-1), Count = 4 },
            new HabitLog { HabitId = water.Id, Day = Today.AddDays(-2), Count = 0 },
            new HabitLog { HabitId = water.Id, Day = Today.AddDays(-40), Count = 20 },
            new HabitLog { HabitId = Guid.NewGuid(), Day = Today, Count = 30 },
        };

        var w = MonthlyNutrition.Build(Array.Empty<MealEntry>(), Today, water, logs).Water!;
        Assert.Equal(1.5, w.LitersPerDay, 3); // (8 + 4) / 2 bardak × 250 ml
        Assert.Equal(2, w.LoggedDays);
        Assert.Equal(1, w.GoalDays);
        Assert.Equal(2, w.GoalLiters);

        Assert.Null(MonthlyNutrition.Build(Array.Empty<MealEntry>(), Today).Water);
        Assert.Null(MonthlyNutrition.Build(Array.Empty<MealEntry>(), Today, water, Array.Empty<HabitLog>()).Water);
    }
}
