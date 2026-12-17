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
            Workouts(col, d);
            CheckIns(col, d);
            Habits(col, d);
            Extras(col, d);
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
            ("En düşük / en yüksek", d.Weights.Count > 0 ? $"{Num(d.Weights.Min(x => x.WeightKg))} / {Num(d.Weights.Max(x => x.WeightKg))}" : "—", "kg"));

        if (d.Weights.Count > 1)
        {
            Sub(col, "Kilo grafiği");
            Chart(col, d.Weights.Select(w => (w.LoggedAt, w.WeightKg)).ToList(), d.From, d.To);
        }

        if (d.Weights.Count > 0)
        {
            Sub(col, "Tüm tartılar");
            double? previous = null;
            var rows = d.Weights.Select(w =>
            {
                var diff = previous is null ? "" : Signed(w.WeightKg - previous.Value, "kg");
                previous = w.WeightKg;
                return new[] { Date(w.LoggedAt), $"{Num(w.WeightKg)} kg", diff, w.Notes ?? "" };
            });
            Table(col, new[] { -80f, -60f, -60f, 1f }, new[] { "Tarih", "Kilo", "Fark", "Not" }, rows);
        }
        else Empty(col, "Bu dönemde tartı kaydı yok.");

        if (d.Measurements.Count == 0)
        {
            Empty(col, "Bu dönemde mezura ölçüsü yok.");
            return;
        }

        var fields = new (string Label, Func<BodyMeasurement, double?> Get)[]
        {
            ("Bel (cm)", m => m.WaistCm), ("Göğüs (cm)", m => m.ChestCm), ("Kalça (cm)", m => m.HipsCm),
            ("Boyun (cm)", m => m.NeckCm), ("Kol (cm)", m => m.ArmCm), ("Bacak (cm)", m => m.ThighCm),
            ("Baldır (cm)", m => m.CalfCm), ("Yağ oranı (%)", m => m.BodyFatPct),
        };

        Sub(col, "Ölçü değişimi");
        Table(col, new[] { 1f, -90f, -90f, -90f }, new[] { "Ölçü", "İlk", "Son", "Değişim" },
            fields.Select(f => (f.Label, Values: d.Measurements.Select(f.Get).Where(v => v.HasValue).Select(v => v!.Value).ToList()))
                .Where(f => f.Values.Count > 0)
                .Select(f => new[] { f.Label, Num(f.Values[0]), Num(f.Values[^1]), f.Values.Count > 1 ? Signed(f.Values[^1] - f.Values[0], "") : "—" }));

        Sub(col, "Tüm ölçüler");
        Table(col, new[] { -62f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f },
            new[] { "Tarih", "Bel", "Göğüs", "Kalça", "Boyun", "Kol", "Bacak", "Baldır", "Yağ %" },
            d.Measurements.Select(m => fields.Select(f => f.Get(m) is { } v ? Num(v) : "—").Prepend(Date(m.LoggedAt)).ToArray()));

        var notes = d.Measurements.Where(m => !string.IsNullOrWhiteSpace(m.Notes)).ToList();
        if (notes.Count > 0)
            Table(col, new[] { -80f, 1f }, new[] { "Tarih", "Ölçü notu" }, notes.Select(m => new[] { Date(m.LoggedAt), m.Notes! }));
    }

    // ---- Beslenme ----

    private sealed record Day(DateTime Date, double Calories, double Protein, double Carbs, double Fat, List<MealEntry> Meals);

    private static List<Day> MealDays(ReportData d) => d.Meals.GroupBy(m => m.LoggedAt.Date).OrderBy(g => g.Key)
        .Select(g => new Day(g.Key, g.Sum(x => x.Calories), g.Sum(x => x.Protein), g.Sum(x => x.Carbs), g.Sum(x => x.Fat), g.ToList()))
        .ToList();

    private static void Nutrition(ColumnDescriptor col, ReportData d)
    {
        Heading(col, "Beslenme");
        var days = MealDays(d);
        if (days.Count == 0)
        {
            Empty(col, "Bu dönemde öğün kaydı yok.");
            return;
        }

        var g = d.Goals;
        var total = (d.To - d.From).Days + 1;
        Table(col, new[] { 1f, -110f, -110f }, new[] { $"Kayıtlı {days.Count} / {total} gün", "Günlük ortalama", "Hedef" }, new[]
        {
            new[] { "Kalori (kcal)", Int(days.Average(x => x.Calories)), Goal(g?.CalorieGoal) },
            new[] { "Protein (g)", Int(days.Average(x => x.Protein)), Goal(g?.ProteinGoal) },
            new[] { "Karbonhidrat (g)", Int(days.Average(x => x.Carbs)), Goal(g?.CarbGoal) },
            new[] { "Yağ (g)", Int(days.Average(x => x.Fat)), Goal(g?.FatGoal) },
        });

        if (g is { CalorieGoal: > 0 })
            col.Item().Text($"Kalori hedefine ±%10 yakın gün: {days.Count(x => x.Calories >= g.CalorieGoal * 0.9 && x.Calories <= g.CalorieGoal * 1.1)} / {days.Count}");
        if (g is { ProteinGoal: > 0 })
            col.Item().Text($"Protein hedefinin en az %90'ına ulaşılan gün: {days.Count(x => x.Protein >= g.ProteinGoal * 0.9)} / {days.Count}");

        Sub(col, "Gün gün toplamlar");
        Table(col, new[] { 1f, -50f, -70f, -60f, -60f, -60f }, new[] { "Tarih", "Kayıt", "Kalori", "Protein", "Karb.", "Yağ" },
            days.Select(x => new[] { DateWithWeekday(x.Date), x.Meals.Count.ToString(Tr), Int(x.Calories), Int(x.Protein), Int(x.Carbs), Int(x.Fat) }));

        Sub(col, "Yenen her şey");
        foreach (var day in days)
        {
            col.Item().EnsureSpace(60).PaddingTop(4).Text($"{DateWithWeekday(day.Date)}  ·  {Int(day.Calories)} kcal").Bold();
            Table(col, new[] { -62f, -40f, 1f, -48f, -48f, -44f, -44f, -44f },
                new[] { "Öğün", "Saat", "Besin", "Gram", "Kcal", "Prot.", "Karb.", "Yağ" },
                day.Meals.OrderBy(m => m.MealType).ThenBy(m => m.LoggedAt).Select(m => new[]
                {
                    MealName(m.MealType), m.LoggedAt.ToString("HH:mm", Tr), m.FoodName,
                    Int(m.Grams), Int(m.Calories), Num(m.Protein), Num(m.Carbs), Num(m.Fat),
                }));
        }
    }

    // ---- Antrenman ----

    private static IEnumerable<ExerciseSet> CompletedSets(WorkoutSession s) =>
        s.Exercises.SelectMany(e => e.Sets).Where(x => x.IsCompleted);

    /// <summary>Epley tahmini tek tekrar maksimumu. Vücut ağırlığı hareketlerinde (0 kg) hesaplanmaz.</summary>
    private static double? OneRepMax(ExerciseSet s) =>
        s.WeightKg > 0 && s.Reps > 0 ? s.Reps == 1 ? s.WeightKg : s.WeightKg * (1 + s.Reps / 30.0) : null;

    private static void Workouts(ColumnDescriptor col, ReportData d)
    {
        Heading(col, "Antrenman");
        if (d.Sessions.Count == 0)
        {
            Empty(col, "Bu dönemde antrenman kaydı yok.");
            return;
        }

        var done = d.Sessions.SelectMany(s => s.Exercises.Select(e => (Session: s, Exercise: e, Sets: e.Sets.Where(x => x.IsCompleted).ToList())))
            .Where(x => x.Sets.Count > 0).ToList();

        if (done.Count > 0)
        {
            Sub(col, "Kas grubuna göre");
            Table(col, new[] { 1f, -90f, -90f, -110f }, new[] { "Kas grubu", "Set", "Tekrar", "Hacim (kg)" },
                done.GroupBy(x => string.IsNullOrWhiteSpace(x.Exercise.MuscleGroup) ? "Diğer" : x.Exercise.MuscleGroup)
                    .OrderByDescending(g => g.Sum(x => x.Sets.Count))
                    .Select(g => new[]
                    {
                        g.Key, g.Sum(x => x.Sets.Count).ToString(Tr), g.Sum(x => x.Sets.Sum(s => s.Reps)).ToString(Tr),
                        Int(g.Sum(x => x.Sets.Sum(s => s.WeightKg * s.Reps))),
                    }));

            Sub(col, "Hareket bazında gelişim");
            Table(col, new[] { 1f, -40f, -82f, -82f, -82f, -54f }, new[] { "Hareket", "Seans", "İlk en iyi set", "Son en iyi set", "Dönem en iyisi", "1TM değişim" },
                done.GroupBy(x => x.Exercise.Name.Trim().ToLower(Tr)).OrderBy(g => g.First().Exercise.Name, StringComparer.Create(Tr, true))
                    .Select(g =>
                    {
                        var perSession = g.GroupBy(x => x.Session.Id).OrderBy(x => x.First().Session.LoggedAt)
                            .Select(x => Best(x.SelectMany(y => y.Sets))).ToList();
                        var first = perSession[0];
                        var last = perSession[^1];
                        var change = perSession.Count > 1 && OneRepMax(first) is { } a && OneRepMax(last) is { } b ? Signed(b - a, "kg") : "—";
                        return new[]
                        {
                            g.First().Exercise.Name, perSession.Count.ToString(Tr), SetText(first), SetText(last), SetText(Best(perSession)), change,
                        };
                    }));
            col.Item().Text("1TM: tahmini tek tekrar maksimumu (Epley formülü). Yalnız tamamlanan setler sayılır.").FontSize(7.5f).FontColor(Muted);
        }

        Sub(col, "Tüm antrenmanlar");
        foreach (var session in d.Sessions)
        {
            var sets = CompletedSets(session).ToList();
            col.Item().EnsureSpace(70).PaddingTop(4).Text(
                $"{DateWithWeekday(session.LoggedAt)} {session.LoggedAt.ToString("HH:mm", Tr)}  ·  {session.Name}  ·  {sets.Count} set, {Int(sets.Sum(s => s.WeightKg * s.Reps))} kg").Bold();
            if (session.Exercises.Count == 0)
            {
                Empty(col, "Hareket eklenmemiş.");
                continue;
            }
            Table(col, new[] { 1f, -90f, 2f }, new[] { "Hareket", "Kas grubu", "Setler (kg × tekrar)" },
                session.Exercises.Select(e => new[]
                {
                    e.Name, e.MuscleGroup,
                    e.Sets.Count == 0 ? "—" : string.Join("   ", e.Sets.Select(s => SetText(s) + (s.IsCompleted ? "" : " (yapılmadı)"))),
                }));
        }
    }

    private static ExerciseSet Best(IEnumerable<ExerciseSet> sets) =>
        sets.OrderByDescending(s => OneRepMax(s) ?? 0).ThenByDescending(s => s.Reps).First();

    private static string SetText(ExerciseSet s) => $"{Num(s.WeightKg)} × {s.Reps}";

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
        Table(col, new[] { -80f, -90f, -40f, -40f, -40f, 1f }, new[] { "Tarih", "Zaman", "Ruh", "Enerji", "Tokluk", "Not" },
            d.CheckIns.Select(c => new[]
            {
                $"{Date(c.LoggedAt)} {c.LoggedAt.ToString("HH:mm", Tr)}", ContextName(c.Context),
                c.Mood.ToString(Tr), c.Energy.ToString(Tr), c.Hunger.ToString(Tr), c.Note ?? "",
            }));
    }

    // ---- Alışkanlıklar ----

    private static void Habits(ColumnDescriptor col, ReportData d)
    {
        Heading(col, "Alışkanlıklar");
        var rows = new List<string[]>();
        foreach (var h in d.Habits)
        {
            var logs = d.HabitLogs.Where(l => l.HabitId == h.Id).ToDictionary(l => l.Day.Date, l => l.Count);
            // Alışkanlık dönemin ortasında açıldıysa öncesi sayılmaz; geriye dönük girilen gün varsa oradan başlar.
            var start = h.CreatedAt.Date;
            if (logs.Count > 0 && logs.Keys.Min() < start) start = logs.Keys.Min();
            if (start < d.From) start = d.From;
            var total = Math.Max((d.To - start).Days + 1, 0);
            if (total == 0) continue;
            var done = logs.Count(l => l.Value >= h.Target);
            rows.Add(new[]
            {
                h.Name + (h.IsArchived ? " (arşivde)" : ""),
                $"{h.Target} {h.Unit}".Trim(),
                $"{done} / {total} gün",
                $"%{Int(100.0 * done / total)}",
                Num(logs.Values.Sum() / (double)total),
            });
        }
        if (rows.Count == 0) Empty(col, "Alışkanlık tanımlanmamış.");
        else Table(col, new[] { 1f, -90f, -90f, -60f, -80f }, new[] { "Alışkanlık", "Günlük hedef", "Tamamlanan", "Oran", "Günlük ort." }, rows);
    }

    // ---- Notlar ve başarımlar ----

    private static void Extras(ColumnDescriptor col, ReportData d)
    {
        if (d.Notes.Count > 0)
        {
            Heading(col, "Koç notları");
            Table(col, new[] { -80f, -90f, 1f }, new[] { "Tarih", "Tür", "Not" },
                d.Notes.Select(n => new[] { Date(n.CreatedAt), NoteName(n.Category), n.Content }));
        }

        var achievements = d.Achievements
            .Select(a => (Row: a, Def: AchievementService.Defs.FirstOrDefault(x => x.Key == a.Key)))
            .Where(a => a.Def is not null && a.Row.Tier <= a.Def.Tiers.Length)
            .ToList();
        if (achievements.Count == 0) return;
        Heading(col, "Bu dönemde açılan başarımlar");
        Table(col, new[] { -80f, -120f, -50f, 1f }, new[] { "Tarih", "Başarım", "Kademe", "Açıklama" },
            achievements.Select(a => new[]
            {
                Date(a.Row.UnlockedAt), a.Def!.Title, a.Row.Tier.ToString(Tr),
                string.Format(Tr, a.Def.Description, a.Def.Tiers[a.Row.Tier - 1].ToString("N0", Tr)),
            }));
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

    private static void Chart(ColumnDescriptor col, List<(DateTime At, double Value)> points, DateTime from, DateTime to)
    {
        const double w = 530, h = 130, pad = 6;
        var min = points.Min(p => p.Value);
        var max = points.Max(p => p.Value);
        if (max - min < 1) { min -= 0.5; max += 0.5; }
        var span = Math.Max((to - from).TotalDays, 1);
        double X(DateTime at) => pad + (at.Date - from).TotalDays / span * (w - 2 * pad);
        double Y(double v) => h - pad - (v - min) / (max - min) * (h - 2 * pad);
        string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

        var svg = new StringBuilder($"<svg xmlns='http://www.w3.org/2000/svg' width='{F(w)}' height='{F(h)}' viewBox='0 0 {F(w)} {F(h)}'>");
        foreach (var y in new[] { pad, h / 2, h - pad })
            svg.Append($"<line x1='0' x2='{F(w)}' y1='{F(y)}' y2='{F(y)}' stroke='{Line}' stroke-width='1'/>");
        svg.Append($"<polyline fill='none' stroke='{Ink}' stroke-width='1.8' stroke-linejoin='round' points='")
           .Append(string.Join(' ', points.Select(p => $"{F(X(p.At))},{F(Y(p.Value))}")))
           .Append("'/>");
        foreach (var p in points)
            svg.Append($"<circle cx='{F(X(p.At))}' cy='{F(Y(p.Value))}' r='2.2' fill='{Ink}'/>");
        svg.Append("</svg>");

        col.Item().ShowEntire().Column(c =>
        {
            c.Item().Text($"{Num(max)} kg").FontSize(7.5f).FontColor(Muted);
            c.Item().Svg(svg.ToString());
            c.Item().Row(r =>
            {
                r.RelativeItem().Text($"{Num(min)} kg  ·  {Date(from)}").FontSize(7.5f).FontColor(Muted);
                r.RelativeItem().AlignRight().Text(Date(to)).FontSize(7.5f).FontColor(Muted);
            });
        });
    }

    // ---- Biçim ----

    /// <summary>Lato'da emoji yok; boş kutu basmak yerine atılır.</summary>
    private static string Printable(string text) => string.Concat(text.EnumerateRunes()
        .Where(r => r.IsBmp && Rune.GetUnicodeCategory(r) is not (UnicodeCategory.OtherSymbol or UnicodeCategory.Format)
            && r.Value is < 0xFE00 or > 0xFE0F)
        .Select(r => r.ToString())).Trim();

    private static string Date(DateTime d) => d.ToString("d MMM yyyy", Tr);
    private static string DateWithWeekday(DateTime d) => d.ToString("d MMM yyyy dddd", Tr);
    private static string Num(double v) => v.ToString("#,0.#", Tr);
    private static string Int(double v) => Math.Round(v, MidpointRounding.AwayFromZero).ToString("#,0", Tr);
    private static string Unit(double? v, string unit) => v is null ? "—" : $"{Num(v.Value)} {unit}";
    private static string Goal(double? v) => v is > 0 ? Int(v.Value) : "—";

    private static string Signed(double v, string unit)
    {
        var r = Math.Round(v, 1);
        return $"{(r > 0 ? "+" : r < 0 ? "−" : "")}{Num(Math.Abs(r))} {unit}".TrimEnd();
    }

    private static string MealName(MealType t) => t switch
    {
        MealType.Breakfast => "Kahvaltı",
        MealType.Lunch => "Öğle",
        MealType.Dinner => "Akşam",
        _ => "Ara öğün",
    };

    private static string ContextName(string? c) => c switch
    {
        "pre-workout" => "Antrenman öncesi",
        "post-workout" => "Antrenman sonrası",
        _ => "Genel",
    };

    private static string NoteName(string c) => c switch
    {
        "injury" => "Sakatlık",
        "preference" => "Tercih",
        "goal" => "Hedef",
        _ => "Bilgi",
    };
}
