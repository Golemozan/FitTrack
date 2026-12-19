using System.Globalization;
using FitTrack.API.Controllers;
using FitTrack.API.Data;
using FitTrack.API.Models;

namespace FitTrack.API.Services;

/// <summary>
/// Raporun "Son 30 gün beslenme" bölümünün hesabı: veritabanına dokunmaz, yalnız verilen kayıtları özetler.
/// Kayıt girilmemiş gün hiçbir ortalamaya katılmaz; kaç gün kayıt olduğu <see cref="LoggedDays"/>'de durur.
/// </summary>
public sealed record MonthlyNutrition(
    DateTime From,
    DateTime To,
    int TotalDays,
    List<MonthlyNutrition.DayTotal> Days,
    List<MonthlyNutrition.Food> TopFoods,
    List<MonthlyNutrition.MealShare> Meals,
    MonthlyNutrition.WaterStats? Water,
    List<MonthlyNutrition.Entry> Entries)
{
    public const int Window = 30;
    public const int TopFoodCount = 10;

    public sealed record DayTotal(DateTime Date, double Calories, double Protein, double Carbs, double Fat);

    /// <summary>Pencerede yenen her kayıt: gün, öğün sırası (kahvaltı → ara öğün), sonra saat sırasıyla.</summary>
    public sealed record Entry(DateTime Date, MealType Type, string Food, double Grams, double Calories, double Protein, double Carbs, double Fat);

    /// <summary>Times: kaç kez kaydedildiği; Grams ve Calories dönem toplamı.</summary>
    public sealed record Food(string Name, int Times, double Grams, double Calories);

    /// <summary>CaloriesPerDay: kayıtlı gün başına o öğünden gelen kalori; Share: toplam kalorideki payı (0–1).</summary>
    public sealed record MealShare(MealType Type, double CaloriesPerDay, double Share);

    /// <summary>Su yalnız sayaç girilen günlerden ortalanır.</summary>
    public sealed record WaterStats(double LitersPerDay, int LoggedDays, int GoalDays, double GoalLiters);

    public int LoggedDays => Days.Count;
    public double AvgCalories => Avg(d => d.Calories);
    public double AvgProtein => Avg(d => d.Protein);
    public double AvgCarbs => Avg(d => d.Carbs);
    public double AvgFat => Avg(d => d.Fat);

    private double Avg(Func<DayTotal, double> pick) => Days.Count > 0 ? Days.Average(pick) : 0;

    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    /// <param name="to">Pencerenin son günü (dahil); pencere <see cref="Window"/> gün geriye uzanır.</param>
    /// <param name="water">Simgesi "water" olan alışkanlık; yoksa su bölümü basılmaz.</param>
    public static MonthlyNutrition Build(IEnumerable<MealEntry> meals, DateTime to, Habit? water = null, IEnumerable<HabitLog>? waterLogs = null)
    {
        to = to.Date;
        var from = to.AddDays(-Window + 1);
        var inWindow = meals
            .Select(m => (Meal: m, Day: DataRules.LocalDay(m.LoggedAt)))
            .Where(x => x.Day >= from && x.Day <= to)
            .ToList();

        var days = inWindow.GroupBy(x => x.Day).OrderBy(g => g.Key)
            .Select(g => new DayTotal(g.Key, g.Sum(x => x.Meal.Calories), g.Sum(x => x.Meal.Protein), g.Sum(x => x.Meal.Carbs), g.Sum(x => x.Meal.Fat)))
            .ToList();

        // Aynı besin farklı yazılmış olabilir ("Yumurta" / "yumurta "): büyük-küçük harf ve boşluk ayırt edilmez,
        // ekranda en sık kullanılan yazılış görünür.
        var foods = inWindow
            .Where(x => !string.IsNullOrWhiteSpace(x.Meal.FoodName))
            .GroupBy(x => x.Meal.FoodName.Trim().ToLower(Tr))
            .Select(g => new Food(
                g.GroupBy(x => x.Meal.FoodName.Trim()).OrderByDescending(n => n.Count()).ThenBy(n => n.Key, StringComparer.Ordinal).First().Key,
                g.Count(),
                g.Sum(x => x.Meal.Grams),
                g.Sum(x => x.Meal.Calories)))
            .OrderByDescending(f => f.Times).ThenByDescending(f => f.Grams).ThenBy(f => f.Name, StringComparer.Create(Tr, true))
            .Take(TopFoodCount)
            .ToList();

        var totalCalories = inWindow.Sum(x => x.Meal.Calories);
        var mealShares = Enum.GetValues<MealType>()
            .Select(t =>
            {
                var cal = inWindow.Where(x => x.Meal.MealType == t).Sum(x => x.Meal.Calories);
                return new MealShare(t, days.Count > 0 ? cal / days.Count : 0, totalCalories > 0 ? cal / totalCalories : 0);
            })
            .ToList();

        WaterStats? waterStats = null;
        if (water is not null)
        {
            var counts = (waterLogs ?? Enumerable.Empty<HabitLog>())
                .Where(l => l.HabitId == water.Id && l.Count > 0 && l.Day.Date >= from && l.Day.Date <= to)
                .GroupBy(l => l.Day.Date).Select(g => g.Sum(l => l.Count)).ToList();
            var ml = water.AmountMl ?? HabitsController.DefaultGlassMl;
            if (counts.Count > 0)
                waterStats = new WaterStats(counts.Average() * ml / 1000.0, counts.Count, counts.Count(c => c >= water.Target), water.Target * ml / 1000.0);
        }

        var entries = inWindow
            .OrderBy(x => x.Day).ThenBy(x => x.Meal.MealType).ThenBy(x => x.Meal.LoggedAt)
            .Select(x => new Entry(x.Day, x.Meal.MealType, x.Meal.FoodName.Trim(), x.Meal.Grams, x.Meal.Calories, x.Meal.Protein, x.Meal.Carbs, x.Meal.Fat))
            .ToList();

        return new MonthlyNutrition(from, to, Window, days, foods, mealShares, waterStats, entries);
    }
}
