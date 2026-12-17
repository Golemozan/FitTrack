using FitTrack.API.Data;
using FitTrack.API.Security;
using FitTrack.API.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FitTrack.API.Controllers;

[ApiController]
[Route("api/report")]
public class ReportController : ControllerBase
{
    /// <summary>Arayüzdeki dönem seçenekleri. Üst sınır bir yıl: daha uzunu yüzlerce sayfa ve küçük sunucuda ağır iş.</summary>
    private static readonly int[] Periods = { 7, 30, 90, 180, 365 };

    private readonly AppDbContext _db;
    public ReportController(AppDbContext db) => _db = db;

    // GET /api/report/pdf?days=30  → dönemin sonuç raporu
    [HttpGet("pdf")]
    [EnableRateLimiting(RateLimits.Report)]
    public async Task<IActionResult> Pdf([FromQuery] int days = 30, CancellationToken ct = default)
    {
        if (!Periods.Contains(days)) return BadRequest(new { error = "Geçersiz dönem." });
        var data = await ReportData.LoadAsync(_db, CurrentUser.FromPrincipal(User)!.Value, days, ct);
        Response.Headers.CacheControl = "no-store";
        return File(ReportPdf.Render(data), "application/pdf", $"fittrack-rapor-{data.To:yyyy-MM-dd}-{days}gun.pdf");
    }
}
