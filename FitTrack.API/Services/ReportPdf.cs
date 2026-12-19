using System.Globalization;
using System.Text;
using FitTrack.API.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace FitTrack.API.Services;

/// <summary>
/// Sonuç raporu (A4 PDF). Her sayı kullanıcının girdiği kayıtlardan gelir; kayıt yoksa "—" yazılır,
/// sıfır gibi gösterilmez. Ortalamalar yalnız kayıt girilen günler üzerinden alınır.
/// </summary>
public static class ReportPdf
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    private const string Ink = "#181A2A";
    private const string Muted = "#6B6E80";
    private const string Line = "#E3E4EC";
    private const string Soft = "#F5F5F9";
    private const string Accent = "#C8F04B";

    static ReportPdf()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        // Sunucuda sistem yazı tipi yok; kütüphaneyle gelen Lato (Türkçe harfleri tam) her yerde aynı sonucu verir.
        QuestPDF.Settings.UseEnvironmentFonts = false;
        // Yazı tipinde olmayan bir karakter raporu düşürmesin.
        QuestPDF.Settings.CheckIfAllTextGlyphsAreAvailable = false;
    }

    public static byte[] Render(ReportData d) => Document.Create(document => document.Page(page =>
    {
        page.Size(PageSizes.A4);
        page.Margin(32);
        page.DefaultTextStyle(t => t.FontSize(9).FontColor(Ink));

        page.Header().PaddingBottom(12).BorderBottom(2).BorderColor(Accent).PaddingBottom(6).Row(row =>
        {
            row.RelativeItem().Column(c =>
            {
                c.Item().Text("Sonuç Raporu").FontSize(18).Bold();
                c.Item().Text(d.Name).FontSize(11);
            });
            row.ConstantItem(200).AlignRight().Column(c =>
            {
                c.Item().AlignRight().Text($"{Date(d.From)} – {Date(d.To)}").Bold();
                c.Item().AlignRight().Text($"Hazırlanma: {d.GeneratedAt.ToString("d MMMM yyyy HH:mm", Tr)}").FontColor(Muted);
            });
        });

        page.Content().Column(col =>
        {
            col.Spacing(8);
            Summary(col, d);
            Body(col, d);
            Nutrition(col, d);
            LastMonth(col, d.LastMonth, d.Goals);
            Workouts(col, d);
            CheckIns(col, d);
            Habits(col, d);
        });

        page.Footer().PaddingTop(8).Row(row =>
        {
            row.RelativeItem().Text("FitTrack").FontColor(Muted);
            row.RelativeItem().AlignRight().Text(t =>
            {
                t.DefaultTextStyle(s => s.FontColor(Muted));
                t.Span("Sayfa ");
                t.CurrentPageNumber();
                t.Span(" / ");
                t.TotalPages();
            });
        });
    })).GeneratePdf();

    // ---- Özet ----

    private static void Summary(ColumnDescriptor col, ReportData d)
    {
        Heading(col, "Özet");

        var first = d.Weights.FirstOrDefault();
        var last = d.Weights.LastOrDefault();
        var mealDays = MealDays(d);
        var sets = d.Sessions.SelectMany(CompletedSets).ToList();
        var weeks = ((d.To - d.From).Days + 1) / 7.0;
        var waist = d.Measurements.Where(m => m.WaistCm.HasValue).Select(m => m.WaistCm!.Value).ToList();
        var fat = d.Measurements.Where(m => m.BodyFatPct.HasValue).Select(m => m.BodyFatPct!.Value).ToList();

        Stats(col,
            ("Güncel kilo", Unit(last?.WeightKg, "kg"), first is null ? "kilo kaydı yok" : $"başlangıç {Num(first.WeightKg)} kg"),
            ("Kilo değişimi", d.Weights.Count > 1 ? Signed(last!.WeightKg - first!.WeightKg, "kg") : "—", $"{d.Weights.Count} tartı"),
            ("Bel değişimi", waist.Count > 1 ? Signed(waist[^1] - waist[0], "cm") : "—", waist.Count > 0 ? $"güncel {Num(waist[^1])} cm" : "ölçü yok"),
            ("Yağ oranı", fat.Count > 0 ? $"%{Num(fat[^1])}" : "—", fat.Count > 1 ? $"değişim {Signed(fat[^1] - fat[0], "puan")}" : $"{fat.Count} ölçüm"));
        Stats(col,
            ("Antrenman", d.Sessions.Count.ToString(Tr), $"haftada {Num(d.Sessions.Count / weeks)}"),
            ("Toplam hacim", $"{Int(sets.Sum(s => s.WeightKg * s.Reps))} kg", $"{sets.Count} tamamlanan set"),
            ("Günlük kalori", mealDays.Count > 0 ? $"{Int(mealDays.Average(x => x.Calories))} kcal" : "—", $"{mealDays.Count} gün kayıtlı"),
            ("Günlük protein", mealDays.Count > 0 ? $"{Int(mealDays.Average(x => x.Protein))} g" : "—", d.Goals is { ProteinGoal: > 0 } g ? $"hedef {Int(g.ProteinGoal)} g" : "hedef yok"));
    }

    // ---- Vücut ----

    private static void Body(ColumnDescriptor col, ReportData d)
    {
        Heading(col, "Vücut");

        var height = d.Profile?.HeightCm;
        var current = d.Weights.LastOrDefault()?.WeightKg;
        double? bmi = height is > 0 && current is not null ? current / Math.Pow(height.Value / 100, 2) : null;
        Stats(col,
            ("Boy", Unit(height, "cm"), ""),
            ("Hedef kilo", Unit(d.Profile?.TargetWeightKg, "kg"), d.Profile?.TargetWeightKg is { } t && current is { } w ? $"fark {Signed(w - t, "kg")}" : ""),
            ("Vücut kitle indeksi", bmi is null ? "—" : Num(bmi.Value), ""),
            ("Ortalama kilo", d.Weights.Count > 0 ? $"{Num(d.Weights.Average(x => x.WeightKg))} kg" : "—", $"{d.Weights.Count} tartı"));

        if (d.Weights.Count > 1)
        {
            LineChart(col, "Kilo (kg)", d.Weights.Select(x => (x.LoggedAt, x.WeightKg)).ToList(), d.From, d.To);
        }
        else Empty(col, "Kilo grafiği için en az iki tartı gerekir.");

        var fields = new (string Label, Func<BodyMeasurement, double?> Get)[]
        {
            ("Bel (cm)", m => m.WaistCm), ("Göğüs (cm)", m => m.ChestCm), ("Kalça (cm)", m => m.HipsCm),
            ("Boyun (cm)", m => m.NeckCm), ("Kol (cm)", m => m.ArmCm), ("Bacak (cm)", m => m.ThighCm),
            ("Baldır (cm)", m => m.CalfCm), ("Yağ oranı (%)", m => m.BodyFatPct),
        };
        var series = fields
            .Select(f => (f.Label, Points: d.Measurements.Where(m => f.Get(m).HasValue).Select(m => (m.LoggedAt, f.Get(m)!.Value)).ToList()))
            .Where(f => f.Points.Count > 0).ToList();
        if (series.Count == 0) return;

        Sub(col, "Ölçüler");
        Table(col, new[] { 1f, -90f, -90f, -90f }, new[] { "Ölçü", "İlk", "Son", "Değişim" },
            series.Select(f => new[]
            {
                f.Label, Num(f.Points[0].Item2), Num(f.Points[^1].Item2),
                f.Points.Count > 1 ? Signed(f.Points[^1].Item2 - f.Points[0].Item2, "") : "—",
            }));
        foreach (var f in series.Where(f => f.Points.Count > 1 && (f.Label.StartsWith("Bel") || f.Label.StartsWith("Yağ"))))
        {
            LineChart(col, f.Label, f.Points, d.From, d.To);
        }
    }

    // ---- Beslenme ----

    private sealed record Day(DateTime Date, double Calories, double Protein, double Carbs, double Fat);

    private static List<Day> MealDays(ReportData d) => d.Meals.GroupBy(m => m.LoggedAt.Date).OrderBy(g => g.Key)
        .Select(g => new Day(g.Key, g.Sum(x => x.Calories), g.Sum(x => x.Protein), g.Sum(x => x.Carbs), g.Sum(x => x.Fat)))
        .ToList();

    private static void Nutrition(ColumnDescriptor col, ReportData d)
    {
        var total = (d.To - d.From).Days + 1;
        // 30 günlük raporda dönem ile "Son 30 gün beslenme" aynı günler: bölüm iki kez basılmaz.
        if (total == MonthlyNutrition.Window) return;

        Heading(col, "Beslenme");
        var days = MealDays(d);
        if (days.Count == 0)
        {
            Empty(col, "Bu dönemde öğün kaydı yok.");
            return;
        }

        var g = d.Goals;
        NutritionAverages(col, d, days, total);

        // Uzun dönemde gün gün çubuk okunmaz: haftalık ortalamaya geçilir. Kayıtsız gün ortalamayı düşürmez.
        var weekly = total > 45;
        var suffix = weekly ? "haftalık ortalama" : "gün gün";
        BarChart(col, $"Kalori (kcal), {suffix}", Buckets(d, days.Select(x => (x.Date, x.Calories)), weekly, average: true), g?.CalorieGoal, d.From, d.To);
        BarChart(col, $"Protein (g), {suffix}", Buckets(d, days.Select(x => (x.Date, x.Protein)), weekly, average: true), g?.ProteinGoal, d.From, d.To);
    }

    private static void NutritionAverages(ColumnDescriptor col, ReportData d, List<Day> days, int total)
    {
        var g = d.Goals;
        Table(col, new[] { 1f, -110f, -110f }, new[] { $"Kayıtlı {days.Count} / {total} gün", "Günlük ortalama", "Hedef" }, new[]
        {
            new[] { "Kalori (kcal)", Int(days.Average(x => x.Calories)), Goal(g?.CalorieGoal) },
            new[] { "Protein (g)", Int(days.Average(x => x.Protein)), Goal(g?.ProteinGoal) },
            new[] { "Karbonhidrat (g)", Int(days.Average(x => x.Carbs)), Goal(g?.CarbGoal) },
            new[] { "Yağ (g)", Int(days.Average(x => x.Fat)), Goal(g?.FatGoal) },
        });

        GoalDays(col, g, days.Select(x => (x.Calories, x.Protein)).ToList());
    }

    private static void GoalDays(ColumnDescriptor col, UserGoals? g, List<(double Calories, double Protein)> days)
    {
        if (g is { CalorieGoal: > 0 })
            col.Item().Text($"Kalori hedefine ±%10 yakın gün: {days.Count(x => x.Calories >= g.CalorieGoal * 0.9 && x.Calories <= g.CalorieGoal * 1.1)} / {days.Count}");
        if (g is { ProteinGoal: > 0 })
            col.Item().Text($"Protein hedefinin en az %90'ına ulaşılan gün: {days.Count(x => x.Protein >= g.ProteinGoal * 0.9)} / {days.Count}");
    }

    // ---- Son 30 gün beslenme ----

    private const string ProteinColor = Ink, CarbColor = "#8E93B0", FatColor = "#9BC21F";

    private static string MealName(MealType t) => t switch
    {
        MealType.Breakfast => "Kahvaltı",
        MealType.Lunch => "Öğle",
        MealType.Dinner => "Akşam",
        _ => "Ara öğün",
    };

    private static void LastMonth(ColumnDescriptor col, MonthlyNutrition m, UserGoals? g)
    {
        Heading(col, "Son 30 gün beslenme");
        col.Item().Text($"{Date(m.From)} – {Date(m.To)}  ·  {m.LoggedDays} / {m.TotalDays} gün kayıtlı. Kayıt girilmemiş günler ortalamaya katılmaz.")
            .FontColor(Muted);
        if (m.LoggedDays == 0)
        {
            Empty(col, "Son 30 günde öğün kaydı yok.");
            return;
        }

        // Makronun kaloriye payı: protein ve karbonhidrat gramı 4, yağ 9 kcal.
        var macroKcal = m.AvgProtein * 4 + m.AvgCarbs * 4 + m.AvgFat * 9;
        string Share(double kcal) => macroKcal > 0 ? $"%{Int(100 * kcal / macroKcal)}" : "—";
        Table(col, new[] { 1f, -80f, -60f, -80f, -70f },
            new[] { "Günlük ortalama", "Ortalama", "Hedef", "Hedefe göre", "Kaloriye payı" }, new[]
            {
                new[] { "Kalori (kcal)", Int(m.AvgCalories), Goal(g?.CalorieGoal), VersusGoal(m.AvgCalories, g?.CalorieGoal), "—" },
                new[] { "Protein (g)", Int(m.AvgProtein), Goal(g?.ProteinGoal), VersusGoal(m.AvgProtein, g?.ProteinGoal), Share(m.AvgProtein * 4) },
                new[] { "Karbonhidrat (g)", Int(m.AvgCarbs), Goal(g?.CarbGoal), VersusGoal(m.AvgCarbs, g?.CarbGoal), Share(m.AvgCarbs * 4) },
                new[] { "Yağ (g)", Int(m.AvgFat), Goal(g?.FatGoal), VersusGoal(m.AvgFat, g?.FatGoal), Share(m.AvgFat * 9) },
            });
        GoalDays(col, g, m.Days.Select(x => (x.Calories, x.Protein)).ToList());

        var byDay = m.Days.ToDictionary(x => x.Date);
        var stacks = Enumerable.Range(0, m.TotalDays)
            .Select(i => byDay.TryGetValue(m.From.AddDays(i), out var x) ? new[] { x.Protein * 4, x.Carbs * 4, x.Fat * 9 } : null)
            .ToList();
        StackedBarChart(col, "Makrolardan gelen kalori (kcal), gün gün", stacks,
            new[] { ("Protein", ProteinColor), ("Karbonhidrat", CarbColor), ("Yağ", FatColor) }, g?.CalorieGoal, m.From, m.To);
        BarChart(col, "Protein (g), gün gün", Enumerable.Range(0, m.TotalDays).Select(i => byDay.TryGetValue(m.From.AddDays(i), out var x) ? x.Protein : (double?)null).ToList(), g?.ProteinGoal, m.From, m.To);

        // Dört satır kısa: sayfa sonunda bölünmez.
        col.Item().ShowEntire().Column(block =>
        {
            block.Spacing(8);
            Sub(block, "Öğün dağılımı (kayıtlı gün başına kalori)");
            HorizontalBars(block, m.Meals.Select(x => (MealName(x.Type), x.Share, $"%{Int(100 * x.Share)}  ·  {Int(x.CaloriesPerDay)} kcal")));
        });

        if (m.TopFoods.Count > 0)
        {
            Sub(col, $"En sık yenen {m.TopFoods.Count} besin");
            Table(col, new[] { 1f, -60f, -80f, -80f }, new[] { "Besin", "Kaç kez", "Toplam", "Toplam kalori" },
                m.TopFoods.Select(f => new[] { f.Name, f.Times.ToString(Tr), Grams(f.Grams), $"{Int(f.Calories)} kcal" }));
        }

        if (m.Water is { } w)
            Stats(col,
                ("Su, günlük ortalama", $"{Num(w.LitersPerDay)} L", $"{w.LoggedDays} gün kayıtlı"),
                ("Su hedefi", $"{Num(w.GoalLiters)} L", $"ulaşılan gün {w.GoalDays} / {w.LoggedDays}"));

        EatenLog(col, m);
    }

    /// <summary>
    /// Son 30 günde yenenlerin tamamı (Ozan, 2026-12-19: "son 1 ayda ne yediysem onların gözükmesini istiyorum").
    /// Gün başlığında o günün toplamı, altında her kayıt bir satır. Sütun başlığı her sayfada yinelenir.
    /// </summary>
    private static void EatenLog(ColumnDescriptor col, MonthlyNutrition m)
    {
        Sub(col, $"Son 30 günde yediklerin ({m.Entries.Count} kayıt, {m.LoggedDays} gün)");
        var totals = m.Days.ToDictionary(x => x.Date);

        void Columns(TableColumnsDefinitionDescriptor c)
        {
            c.ConstantColumn(56); c.RelativeColumn(); c.ConstantColumn(50); c.ConstantColumn(50);
            c.ConstantColumn(40); c.ConstantColumn(40); c.ConstantColumn(40);
        }
        IContainer Cell(IContainer cell, int i) => i >= 2 ? cell.AlignRight() : cell; // öğün, besin sola; sayılar sağa

        col.Item().Table(table =>
        {
            table.ColumnsDefinition(Columns);
            var titles = new[] { "Öğün", "Besin", "Miktar", "Kalori", "Protein", "Karb.", "Yağ" };
            for (var i = 0; i < titles.Length; i++)
                Cell(table.Cell().Background(Soft).PaddingVertical(3).PaddingHorizontal(3), i).Text(titles[i]).FontSize(7.5f).Bold();
        });

        // Her gün ayrı tablo: gün başlığı tablo başlığıdır, gün sayfa arasında bölünürse yeni sayfada yinelenir.
        foreach (var day in m.Entries.GroupBy(e => e.Date))
        {
            var t = totals[day.Key];
            col.Item().EnsureSpace(50).Table(table =>
            {
                table.ColumnsDefinition(Columns);
                table.Header(h => h.Cell().ColumnSpan(7).PaddingTop(4).BorderBottom(1).BorderColor(Ink).PaddingBottom(2).Row(r =>
                {
                    r.RelativeItem().Text(day.Key.ToString("d MMMM yyyy, dddd", Tr)).Bold();
                    r.AutoItem().Text($"{Int(t.Calories)} kcal  ·  P {Int(t.Protein)} g  ·  K {Int(t.Carbs)} g  ·  Y {Int(t.Fat)} g").FontColor(Muted);
                }));
                MealType? last = null;
                foreach (var e in day)
                {
                    // Öğün adı yalnız öğünün ilk satırında: aynı kelime alt alta tekrar etmez.
                    var cells = new[] { e.Type == last ? "" : MealName(e.Type), Printable(e.Food), Grams(e.Grams), Int(e.Calories), Num(e.Protein), Num(e.Carbs), Num(e.Fat) };
                    last = e.Type;
                    for (var i = 0; i < cells.Length; i++)
                        Cell(table.Cell().BorderBottom(0.5f).BorderColor(Line).PaddingVertical(2).PaddingHorizontal(3), i)
                            .Text(cells[i]).FontColor(i == 0 ? Muted : Ink);
                }
            });
        }
    }

    /// <summary>Ortalamanın hedefe oranı: "%92 (−12)". Hedef yoksa "—".</summary>
    private static string VersusGoal(double avg, double? goal) =>
        goal is > 0 ? $"%{Int(100 * avg / goal.Value)} ({Signed(Math.Round(avg - goal.Value), "")})" : "—";

    private static string Grams(double g) => g >= 1000 ? $"{Num(g / 1000)} kg" : $"{Int(g)} g";

    // ---- Antrenman ----

    private static IEnumerable<ExerciseSet> CompletedSets(WorkoutSession s) =>
        s.Exercises.SelectMany(e => e.Sets).Where(x => x.IsCompleted);

    /// <summary>Epley tahmini tek tekrar maksimumu. Vücut ağırlığı hareketlerinde (0 kg) hesaplanmaz.</summary>
    private static double? OneRepMax(ExerciseSet s) =>
        s.WeightKg > 0 && s.Reps > 0 ? s.Reps == 1 ? s.WeightKg : s.WeightKg * (1 + s.Reps / 30.0) : null;

    private static void Workouts(ColumnDescriptor col, ReportData d)
    {
        Heading(col, "Antrenman");
        var done = d.Sessions.SelectMany(s => s.Exercises.Select(e => (Session: s, Exercise: e, Sets: e.Sets.Where(x => x.IsCompleted).ToList())))
            .Where(x => x.Sets.Count > 0).ToList();
        if (done.Count == 0)
        {
            Empty(col, "Bu dönemde tamamlanan set yok.");
            return;
        }

        var sessions = done.Select(x => x.Session.Id).Distinct().Count();
        var setCount = done.Sum(x => x.Sets.Count);
        var volume = done.Sum(x => x.Sets.Sum(s => s.WeightKg * s.Reps));
        Stats(col,
            ("Antrenman başına set", Num(setCount / (double)sessions), ""),
            ("Antrenman başına hacim", $"{Int(volume / sessions)} kg", ""),
            ("Ortalama tekrar", Num(done.Sum(x => x.Sets.Sum(s => s.Reps)) / (double)setCount), "set başına"));

        var total = (d.To - d.From).Days + 1;
        if (total > 7)
        {
            BarChart(col, "Haftalık hacim (kg)", Buckets(d, done.Select(x => (x.Session.LoggedAt.Date, x.Sets.Sum(s => s.WeightKg * s.Reps))), weekly: true, average: false), null, d.From, d.To);
        }

        Sub(col, "Kas grubuna göre set sayısı");
        var groups = done.GroupBy(x => string.IsNullOrWhiteSpace(x.Exercise.MuscleGroup) ? "Diğer" : x.Exercise.MuscleGroup)
            .Select(g => (Name: g.Key, Sets: g.Sum(x => x.Sets.Count))).OrderByDescending(g => g.Sets).ToList();
        HorizontalBars(col, groups.Select(g => (g.Name, g.Sets / (double)groups[0].Sets, g.Sets.ToString(Tr))));

        // Gelişim: hareketin ilk ve son seansındaki en iyi setin tahmini tek tekrar maksimumu.
        var progress = done.GroupBy(x => x.Exercise.Name.Trim().ToLower(Tr))
            .Select(g =>
            {
                var perSession = g.GroupBy(x => x.Session.Id).OrderBy(x => x.First().Session.LoggedAt)
                    .Select(x => x.SelectMany(y => y.Sets).Max(s => OneRepMax(s))).Where(v => v.HasValue).Select(v => v!.Value).ToList();
                return (g.First().Exercise.Name, Values: perSession);
            })
            .Where(x => x.Values.Count > 1)
            .OrderByDescending(x => x.Values.Count).ThenBy(x => x.Name, StringComparer.Create(Tr, true))
            .Take(10).ToList();
        if (progress.Count == 0) return;
        Sub(col, "Kuvvet gelişimi (tahmini tek tekrar maksimumu, ilk → son)");
        var max = progress.Max(x => x.Values[^1]);
        HorizontalBars(col, progress.Select(x => (x.Name, x.Values[^1] / max,
            $"{Num(x.Values[0])} → {Num(x.Values[^1])} kg ({Signed(x.Values[^1] - x.Values[0], "")})")));
    }

    // ---- Durum ----

    private static void CheckIns(ColumnDescriptor col, ReportData d)
    {
        Heading(col, "Günlük durum");
        if (d.CheckIns.Count == 0)
        {
            Empty(col, "Bu dönemde durum kaydı yok.");
            return;
        }

        Stats(col,
            ("Ortalama ruh hali", $"{Num(d.CheckIns.Average(c => c.Mood))} / 5", "1 kötü, 5 harika"),
            ("Ortalama enerji", $"{Num(d.CheckIns.Average(c => c.Energy))} / 5", "1 bitkin, 5 enerjik"),
            ("Ortalama tokluk", $"{Num(d.CheckIns.Average(c => c.Hunger))} / 5", "1 çok aç, 5 çok tok"),
            ("Kayıt", d.CheckIns.Count.ToString(Tr), ""));

        // Uzun dönemde gün gün çizgi okunmaz: hafta başına bir nokta.
        var weekly = (d.To - d.From).Days + 1 > 45;
        var byDay = d.CheckIns.GroupBy(c => weekly ? d.From.AddDays((c.LoggedAt.Date - d.From).Days / 7 * 7) : c.LoggedAt.Date)
            .OrderBy(g => g.Key).ToList();
        if (byDay.Count < 2) return;
        LineChart(col, weekly ? "Ruh hali, haftalık ortalama" : "Ruh hali", byDay.Select(g => (g.Key, g.Average(c => c.Mood))).ToList(), d.From, d.To);
        LineChart(col, weekly ? "Enerji, haftalık ortalama" : "Enerji", byDay.Select(g => (g.Key, g.Average(c => c.Energy))).ToList(), d.From, d.To);
    }

    // ---- Alışkanlıklar ----

    private static void Habits(ColumnDescriptor col, ReportData d)
    {
        Heading(col, "Alışkanlıklar");
        var bars = new List<(string, double, string)>();
        foreach (var h in d.Habits)
        {
            var logs = d.HabitLogs.Where(l => l.HabitId == h.Id).ToDictionary(l => l.Day.Date, l => l.Count);
            // Alışkanlık dönemin ortasında açıldıysa öncesi sayılmaz; geriye dönük girilen gün varsa oradan başlar.
            var start = h.CreatedAt.Date;
            if (logs.Count > 0 && logs.Keys.Min() < start) start = logs.Keys.Min();
            if (start < d.From) start = d.From;
            var total = (d.To - start).Days + 1;
            if (total <= 0) continue;
            var done = logs.Count(l => l.Value >= h.Target);
            bars.Add((h.Name, done / (double)total, $"%{Int(100.0 * done / total)} ({done} / {total} gün)"));
        }
        if (bars.Count == 0) Empty(col, "Alışkanlık tanımlanmamış.");
        else HorizontalBars(col, bars);
    }

    // ---- Yapı taşları ----

    private static void Heading(ColumnDescriptor col, string text) =>
        col.Item().EnsureSpace(90).PaddingTop(10).BorderBottom(1).BorderColor(Ink).PaddingBottom(3).Text(text).FontSize(13).Bold();

    private static void Sub(ColumnDescriptor col, string text) =>
        col.Item().EnsureSpace(60).PaddingTop(4).Text(text).FontSize(10).Bold();

    private static void Empty(ColumnDescriptor col, string text) => col.Item().Text(text).FontColor(Muted);

    private static void Stats(ColumnDescriptor col, params (string Label, string Value, string Hint)[] items) =>
        col.Item().ShowEntire().Row(row =>
        {
            row.Spacing(6);
            foreach (var (label, value, hint) in items)
                row.RelativeItem().Background(Soft).Padding(7).Column(c =>
                {
                    c.Item().Text(label).FontSize(7.5f).FontColor(Muted);
                    c.Item().Text(value).FontSize(13).Bold();
                    c.Item().Text(hint).FontSize(7.5f).FontColor(Muted);
                });
        });

    /// <summary>Genişlik: eksi değer sabit punto, artı değer kalan alandan oransal pay. Başlık her sayfada yinelenir.</summary>
    private static void Table(ColumnDescriptor col, float[] widths, string[] header, IEnumerable<string[]> rows) =>
        col.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                foreach (var w in widths)
                    if (w < 0) columns.ConstantColumn(-w);
                    else columns.RelativeColumn(w);
            });
            table.Header(h =>
            {
                foreach (var title in header)
                    h.Cell().Background(Soft).PaddingVertical(3).PaddingHorizontal(3).Text(title).FontSize(7.5f).Bold();
            });
            foreach (var row in rows)
                foreach (var cell in row)
                    table.Cell().BorderBottom(0.5f).BorderColor(Line).PaddingVertical(2.5f).PaddingHorizontal(3).Text(Printable(cell));
        });

    /// <summary>Gün ya da 7 günlük dilim başına bir değer; kayıt olmayan dilim boş (null) kalır.</summary>
    private static List<double?> Buckets(ReportData d, IEnumerable<(DateTime Day, double Value)> values, bool weekly, bool average)
    {
        var size = weekly ? 7 : 1;
        // Dilimler sondan sayılır: eksik kalan kısa dilim en başa düşer, son hafta tam olur.
        var count = ((d.To - d.From).Days + size) / size;
        var groups = values.GroupBy(v => count - 1 - (d.To - v.Day).Days / size)
            .ToDictionary(g => g.Key, g => average ? g.Average(x => x.Value) : g.Sum(x => x.Value));
        return Enumerable.Range(0, count).Select(i => groups.TryGetValue(i, out var v) ? v : (double?)null).ToList();
    }

    private const double ChartWidth = 530, ChartHeight = 100, ChartPad = 5;

    private static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    private static StringBuilder Canvas()
    {
        var svg = new StringBuilder($"<svg xmlns='http://www.w3.org/2000/svg' width='{F(ChartWidth)}' height='{F(ChartHeight)}' viewBox='0 0 {F(ChartWidth)} {F(ChartHeight)}'>");
        foreach (var y in new[] { ChartPad, ChartHeight / 2, ChartHeight - ChartPad })
            svg.Append($"<line x1='0' x2='{F(ChartWidth)}' y1='{F(y)}' y2='{F(y)}' stroke='{Line}' stroke-width='1'/>");
        return svg;
    }

    private static void Framed(ColumnDescriptor col, string title, StringBuilder svg, string top, string bottom, DateTime from, DateTime to,
        (string Label, string Color)[]? legend = null) =>
        col.Item().ShowEntire().Column(c =>
        {
            c.Item().PaddingTop(4).Text(title).FontSize(10).Bold();
            if (legend is not null)
                c.Item().PaddingTop(2).Row(r =>
                {
                    r.Spacing(10);
                    foreach (var (label, color) in legend)
                        r.AutoItem().Row(item =>
                        {
                            item.Spacing(3);
                            item.AutoItem().AlignMiddle().Width(7).Height(7).Background(color);
                            item.AutoItem().Text(label).FontSize(7.5f);
                        });
                });
            c.Item().PaddingTop(3).Text(top).FontSize(7.5f).FontColor(Muted);
            c.Item().Svg(svg.Append("</svg>").ToString());
            c.Item().Row(r =>
            {
                r.RelativeItem().Text($"{bottom}  ·  {Date(from)}").FontSize(7.5f).FontColor(Muted);
                r.RelativeItem().AlignRight().Text(Date(to)).FontSize(7.5f).FontColor(Muted);
            });
        });

    private static void LineChart(ColumnDescriptor col, string title, List<(DateTime At, double Value)> points, DateTime from, DateTime to)
    {
        var min = points.Min(p => p.Value);
        var max = points.Max(p => p.Value);
        if (max - min < 1) { min -= 0.5; max += 0.5; }
        var span = Math.Max((to - from).TotalDays, 1);
        double X(DateTime at) => ChartPad + (at.Date - from).TotalDays / span * (ChartWidth - 2 * ChartPad);
        double Y(double v) => ChartHeight - ChartPad - (v - min) / (max - min) * (ChartHeight - 2 * ChartPad);

        var svg = Canvas();
        svg.Append($"<polyline fill='none' stroke='{Ink}' stroke-width='1.8' stroke-linejoin='round' points='")
           .Append(string.Join(' ', points.Select(p => $"{F(X(p.At))},{F(Y(p.Value))}")))
           .Append("'/>");
        foreach (var p in points)
            svg.Append($"<circle cx='{F(X(p.At))}' cy='{F(Y(p.Value))}' r='2.2' fill='{Ink}'/>");
        Framed(col, title, svg, Num(max), Num(min), from, to);
    }

    /// <summary>Sıfırdan başlayan çubuklar; hedef varsa kesik çizgi.</summary>
    private static void BarChart(ColumnDescriptor col, string title, List<double?> values, double? goal, DateTime from, DateTime to)
    {
        var max = Math.Max(values.Max() ?? 0, goal ?? 0);
        if (max <= 0) max = 1;
        double Y(double v) => ChartHeight - ChartPad - Math.Max(v, 0) / max * (ChartHeight - 2 * ChartPad);
        var slot = ChartWidth / values.Count;

        var svg = Canvas();
        for (var i = 0; i < values.Count; i++)
            if (values[i] is { } v)
                svg.Append($"<rect x='{F(i * slot + slot * 0.15)}' y='{F(Y(v))}' width='{F(slot * 0.7)}' height='{F(ChartHeight - ChartPad - Y(v))}' fill='{Ink}'/>");
        if (goal is > 0)
            svg.Append($"<line x1='0' x2='{F(ChartWidth)}' y1='{F(Y(goal.Value))}' y2='{F(Y(goal.Value))}' stroke='#E8633F' stroke-width='1.5' stroke-dasharray='5 3'/>");
        Framed(col, title, svg, goal is > 0 ? $"{Int(max)}  ·  kesik çizgi: hedef {Int(goal.Value)}" : Int(max), "0", from, to);
    }

    /// <summary>Gün başına üst üste çubuk (alttan üste dizideki sırayla); kayıtsız gün boş kalır.</summary>
    private static void StackedBarChart(ColumnDescriptor col, string title, List<double[]?> values, (string Label, string Color)[] parts,
        double? goal, DateTime from, DateTime to)
    {
        var max = Math.Max(values.Max(v => v?.Sum() ?? 0), goal ?? 0);
        if (max <= 0) max = 1;
        var scale = (ChartHeight - 2 * ChartPad) / max;
        var slot = ChartWidth / values.Count;

        var svg = Canvas();
        for (var i = 0; i < values.Count; i++)
        {
            if (values[i] is not { } stack) continue;
            var y = ChartHeight - ChartPad;
            for (var k = 0; k < stack.Length; k++)
            {
                var h = Math.Max(stack[k], 0) * scale;
                if (h <= 0) continue;
                y -= h;
                svg.Append($"<rect x='{F(i * slot + slot * 0.15)}' y='{F(y)}' width='{F(slot * 0.7)}' height='{F(h)}' fill='{parts[k].Color}'/>");
            }
        }
        if (goal is > 0)
        {
            var gy = ChartHeight - ChartPad - goal.Value * scale;
            svg.Append($"<line x1='0' x2='{F(ChartWidth)}' y1='{F(gy)}' y2='{F(gy)}' stroke='#E8633F' stroke-width='1.5' stroke-dasharray='5 3'/>");
        }
        Framed(col, title, svg, goal is > 0 ? $"{Int(max)}  ·  kesik çizgi: kalori hedefi {Int(goal.Value)}" : Int(max), "0", from, to, parts);
    }

    private static void HorizontalBars(ColumnDescriptor col, IEnumerable<(string Label, double Share, string Value)> bars)
    {
        foreach (var (label, share, value) in bars)
            col.Item().ShowEntire().Row(row =>
            {
                var s = (float)Math.Clamp(share, 0, 1);
                row.Spacing(8);
                row.ConstantItem(130).Text(Printable(label));
                row.RelativeItem().AlignMiddle().Height(8).Background(Soft).Row(bar =>
                {
                    if (s > 0) bar.RelativeItem(s).Background(Accent);
                    if (s < 1) bar.RelativeItem(1 - s);
                });
                row.ConstantItem(150).Text(value);
            });
    }

    // ---- Biçim ----

    /// <summary>Lato'da emoji yok; boş kutu basmak yerine atılır.</summary>
    private static string Printable(string text) => string.Concat(text.EnumerateRunes()
        .Where(r => r.IsBmp && Rune.GetUnicodeCategory(r) is not (UnicodeCategory.OtherSymbol or UnicodeCategory.Format)
            && r.Value is < 0xFE00 or > 0xFE0F)
        .Select(r => r.ToString())).Trim();

    private static string Date(DateTime d) => d.ToString("d MMM yyyy", Tr);
    private static string Num(double v) => v.ToString("#,0.#", Tr);
    private static string Int(double v) => Math.Round(v, MidpointRounding.AwayFromZero).ToString("#,0", Tr);
    private static string Unit(double? v, string unit) => v is null ? "—" : $"{Num(v.Value)} {unit}";
    private static string Goal(double? v) => v is > 0 ? Int(v.Value) : "—";

    private static string Signed(double v, string unit)
    {
        var r = Math.Round(v, 1);
        return $"{(r > 0 ? "+" : r < 0 ? "−" : "")}{Num(Math.Abs(r))} {unit}".TrimEnd();
    }
}
