using FitTrack.API.Data;
using FitTrack.API.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FitTrack.API.Controllers;

[ApiController]
[Route("api/measurements")]
public class MeasurementsController : ControllerBase
{
    private readonly AppDbContext _db;
    public MeasurementsController(AppDbContext db) => _db = db;

    // POST /api/measurements  → o günün ölçüsünü yazar; gün doluysa günceller (kilo kaydıyla aynı kural).
    [HttpPost]
    public async Task<ActionResult<BodyMeasurement>> Log(LogMeasurementRequest req)
    {
        if (req.IsEmpty) return BadRequest(new { error = "En az bir ölçü gir." });
        var day = (req.LoggedAt ?? DateTime.Now).Date;
        if (!DataRules.InWindow(day)) return BadRequest(new { error = "Tarih geçersiz: gelecek ya da çok eski bir gün olamaz." });

        var row = await _db.BodyMeasurements.FirstOrDefaultAsync(m => m.LoggedAt >= day && m.LoggedAt < day.AddDays(1));
        if (row is null)
        {
            row = new BodyMeasurement { Id = Guid.NewGuid(), LoggedAt = day };
            _db.BodyMeasurements.Add(row);
        }
        Apply(row, req);
        await _db.SaveChangesAsync();
        return Ok(row);
    }

    // GET /api/measurements?days=365  → artan tarih sırası (grafik ve liste ikisi de bunu kullanır)
    [HttpGet]
    public async Task<ActionResult<List<BodyMeasurement>>> List([FromQuery] int days = 365)
    {
        days = days <= 0 ? 365 : Math.Min(days, DataRules.MaxDaysBack);
        var since = DateTime.Now.Date.AddDays(-days + 1);
        return await _db.BodyMeasurements
            .Where(m => m.LoggedAt >= since)
            .OrderBy(m => m.LoggedAt)
            .ToListAsync();
    }

    // PUT /api/measurements/{id}  → geçmiş bir ölçüyü düzelt (tarih sabit kalır)
    [HttpPut("{id:guid}")]
    public async Task<ActionResult<BodyMeasurement>> Update(Guid id, LogMeasurementRequest req)
    {
        if (req.IsEmpty) return BadRequest(new { error = "En az bir ölçü gir." });
        var row = await _db.BodyMeasurements.FirstOrDefaultAsync(m => m.Id == id);
        if (row is null) return NotFound();
        Apply(row, req);
        await _db.SaveChangesAsync();
        return Ok(row);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var row = await _db.BodyMeasurements.FirstOrDefaultAsync(m => m.Id == id);
        if (row is null) return NotFound();
        _db.BodyMeasurements.Remove(row);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private static void Apply(BodyMeasurement row, LogMeasurementRequest req)
    {
        row.WaistCm = req.WaistCm;
        row.ChestCm = req.ChestCm;
        row.HipsCm = req.HipsCm;
        row.NeckCm = req.NeckCm;
        row.ArmCm = req.ArmCm;
        row.ThighCm = req.ThighCm;
        row.CalfCm = req.CalfCm;
        row.BodyFatPct = req.BodyFatPct;
        row.Notes = string.IsNullOrWhiteSpace(req.Notes) ? null : req.Notes.Trim();
    }
}
