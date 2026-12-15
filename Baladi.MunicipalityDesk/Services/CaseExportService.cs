using System.Globalization;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.ViewModels;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using PdfSharpCore.Drawing;
using PdfSharpCore.Pdf;

namespace Baladi.MunicipalityDesk.Services;

public sealed class CaseExportService
{
    private readonly MunicipalityDbContext _context;

    public CaseExportService(MunicipalityDbContext context) => _context = context;

    public async Task<byte[]> ExportExcelAsync(DashboardFilterViewModel filter, CancellationToken cancellationToken)
    {
        var cases = await QueryCases(filter, cancellationToken);
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Cases");
        var headers = new[] { "CaseNumber", "Category", "Department", "Status", "Version", "Location", "CreatedUtc", "UpdatedUtc" };
        for (var i = 0; i < headers.Length; i++)
        {
            sheet.Cell(1, i + 1).Value = headers[i];
            sheet.Cell(1, i + 1).Style.Font.Bold = true;
        }

        var row = 2;
        foreach (var item in cases)
        {
            sheet.Cell(row, 1).Value = item.CaseNumber;
            sheet.Cell(row, 2).Value = item.Category;
            sheet.Cell(row, 3).Value = item.Department;
            sheet.Cell(row, 4).Value = item.Status.ToString();
            sheet.Cell(row, 5).Value = item.Version;
            sheet.Cell(row, 6).Value = item.Location;
            sheet.Cell(row, 7).Value = item.CreatedAtUtc.UtcDateTime;
            sheet.Cell(row, 8).Value = item.UpdatedAtUtc?.UtcDateTime;
            row++;
        }

        sheet.Columns().AdjustToContents();
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public async Task<byte[]> ExportPdfAsync(DashboardFilterViewModel filter, CancellationToken cancellationToken)
    {
        var cases = await QueryCases(filter, cancellationToken);
        using var document = new PdfDocument();
        var page = document.AddPage();
        var gfx = XGraphics.FromPdfPage(page);
        var fontTitle = new XFont("Arial", 16, XFontStyle.Bold);
        var fontBody = new XFont("Arial", 10, XFontStyle.Regular);
        var generated = DateTimeOffset.UtcNow.ToString("u", CultureInfo.InvariantCulture);

        var y = 40d;
        gfx.DrawString("Baladi Municipal Cases Report", fontTitle, XBrushes.Black, new XPoint(40, y));
        y += 24;
        gfx.DrawString($"Generated (UTC): {generated}", fontBody, XBrushes.Black, new XPoint(40, y));
        y += 16;
        gfx.DrawString($"Total cases: {cases.Count}", fontBody, XBrushes.Black, new XPoint(40, y));
        y += 24;

        foreach (var item in cases.Take(40))
        {
            var line = $"{item.CaseNumber} | {item.Category} | {item.Department} | {item.Status}";
            gfx.DrawString(line, fontBody, XBrushes.Black, new XPoint(40, y));
            y += 14;
            if (y > page.Height - 40)
            {
                page = document.AddPage();
                gfx = XGraphics.FromPdfPage(page);
                y = 40;
            }
        }

        if (cases.Count > 40)
        {
            gfx.DrawString("Showing first 40 rows. Use Excel export for the full filtered set.", fontBody, XBrushes.Gray, new XPoint(40, y + 6));
        }

        using var pdfStream = new MemoryStream();
        document.Save(pdfStream, false);
        return pdfStream.ToArray();
    }

    private Task<List<Models.MunicipalCase>> QueryCases(DashboardFilterViewModel filter,
        CancellationToken cancellationToken)
    {
        var from = filter.FromUtc?.ToUniversalTime();
        var to = filter.ToUtc?.ToUniversalTime().AddDays(1).AddTicks(-1);
        IQueryable<Models.MunicipalCase> query = _context.Cases.AsNoTracking().OrderByDescending(item => item.CreatedAtUtc);
        if (from.HasValue) query = query.Where(item => item.CreatedAtUtc >= from);
        if (to.HasValue) query = query.Where(item => item.CreatedAtUtc <= to);
        if (!string.IsNullOrWhiteSpace(filter.Department)) query = query.Where(item => item.Department == filter.Department);
        if (!string.IsNullOrWhiteSpace(filter.Category)) query = query.Where(item => item.Category == filter.Category);
        return query.ToListAsync(cancellationToken);
    }
}