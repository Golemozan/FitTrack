using FitTrack.API.Data;
using FitTrack.API.Models;
using Microsoft.EntityFrameworkCore;

namespace FitTrack.API.Services;

/// <summary>
/// Sonuç raporunun ham verisi: seçilen dönemin kayıtları. Sorguların tamamı
/// <see cref="AppDbContext"/>'in sahiplik filtresinden geçer — rapor yalnız isteği yapanın verisini görür.
/// </summary>
public sealed record ReportData(
    string Name,
    DateTime From,
    DateTime To,
    DateTime GeneratedAt,
    Profile? Profile,
    UserGoals? Goals,
    List<WeightLog> Weights,
    List<BodyMeasurement> Measurements,
    List<MealEntry> Meals,
    List<WorkoutSession> Sessions,
    List<CheckIn> CheckIns,
    List<Habit> Habits,
    List<HabitLog> HabitLogs,
    MonthlyNutrition LastMonth)
{
    public static async Task<ReportData> LoadAsync(AppDbContext db, Guid userId, int days, CancellationToken ct)
    {
        var now = DateTime.Now;
        var from = now.Date.AddDays(-days + 1);
        var end = now.Date.AddDays(1);

        // Users tablosunda sahiplik filtresi yok; kimlik açıkça verilir.
        var name = await db.Users.Where(u => u.Id == userId).Select(u => u.DisplayName).FirstOrDefaultAsync(ct) ?? "";

        var sessions = await db.WorkoutSessions.AsNoTracking()
            .Include(w => w.Exercises).ThenInclude(e => e.Sets)
            .Where(w => w.LoggedAt >= from && w.LoggedAt < end)
            .OrderBy(w => w.LoggedAt)
            .AsSplitQuery()
            .ToListAsync(ct);
        foreach (var session in sessions)
        {
            session.Exercises = session.Exercises.OrderBy(e => e.CreatedAt ?? DateTime.MinValue).ThenBy(e => e.Id).ToList();
            foreach (var exercise in session.Exercises)
                exercise.Sets = exercise.Sets.OrderBy(s => s.SetNumber).ToList();
        }

        var habitLogs = await db.HabitLogs.AsNoTracking().Where(l => l.Day >= from && l.Day < end).ToListAsync(ct);
        var habits = await db.Habits.AsNoTracking().OrderBy(h => h.SortOrder).ToListAsync(ct);
        // Arşivlenmiş alışkanlık yalnız bu dönemde kaydı varsa rapora girer.
        habits = habits.Where(h => !h.IsArchived || habitLogs.Any(l => l.HabitId == h.Id && l.Count > 0)).ToList();

        // Son 30 gün beslenme, seçilen dönemden bağımsız: 7 günlük raporda da ay basılır.
        var monthFrom = now.Date.AddDays(-MonthlyNutrition.Window + 1);
        var monthMeals = await db.MealEntries.AsNoTracking().Where(m => m.LoggedAt >= monthFrom && m.LoggedAt < end).ToListAsync(ct);
        var water = habits.FirstOrDefault(h => h.Icon == "water" && !h.IsArchived);
        var waterLogs = water is null ? new List<HabitLog>()
            : await db.HabitLogs.AsNoTracking().Where(l => l.HabitId == water.Id && l.Day >= monthFrom && l.Day < end).ToListAsync(ct);

        return new ReportData(
            name, from, now.Date, now,
            await db.Profiles.AsNoTracking().FirstOrDefaultAsync(ct),
            await db.UserGoals.AsNoTracking().FirstOrDefaultAsync(ct),
            await db.WeightLogs.AsNoTracking().Where(w => w.LoggedAt >= from && w.LoggedAt < end).OrderBy(w => w.LoggedAt).ToListAsync(ct),
            await db.BodyMeasurements.AsNoTracking().Where(m => m.LoggedAt >= from && m.LoggedAt < end).OrderBy(m => m.LoggedAt).ToListAsync(ct),
            await db.MealEntries.AsNoTracking().Where(m => m.LoggedAt >= from && m.LoggedAt < end).OrderBy(m => m.LoggedAt).ToListAsync(ct),
            sessions,
            await db.CheckIns.AsNoTracking().Where(c => c.LoggedAt >= from && c.LoggedAt < end).OrderBy(c => c.LoggedAt).ToListAsync(ct),
            habits,
            habitLogs,
            MonthlyNutrition.Build(monthMeals, now.Date, water, waterLogs));
    }
}
