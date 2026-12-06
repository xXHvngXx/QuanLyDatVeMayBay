using System.Data;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
using QL_DatVeMayBay.Models;
using QL_DatVeMayBay.Security;
using QuestPDF.Fluent;
using QuestPDF.Helpers;

namespace QL_DatVeMayBay.Controllers;

[Authorize(Policy = AuthPolicies.ThuNgan)]
public sealed class RevenueReportController : Controller
{
    private static readonly string[] Columns =
        ["Hãng", "Tuyến", "Vé bán", "Tiền vé", "Dịch vụ", "Thu đổi vé", "Doanh thu gộp", "Hoàn đã chi", "Thực thu"];

    [HttpGet("/Admin/RevenueReport")]
    public IActionResult Report(string? ky, DateTime? tuNgay, DateTime? denNgay, string? maHang, string? maTuyen,
        int? thang, int? nam, string? tai)
    {
        var today = DateTime.Today;
        if (!ModelState.IsValid || thang is < 1 or > 12 || nam is < 1753 or > 9998)
            return BadRequest("Kỳ báo cáo không hợp lệ.");

        string period = ky ?? (thang.HasValue ? "thang" : tuNgay.HasValue && denNgay.HasValue ? "tuy-chon" : "thang");
        DateTime anchor = tuNgay?.Date ?? (thang.HasValue ? new DateTime(nam ?? today.Year, thang.Value, 1) : today);
        if (anchor.Year is < 1753 or > 9998)
            return BadRequest("Ngày báo cáo không hợp lệ.");

        var (from, through) = period switch
        {
            "ngay" => (anchor, anchor),
            "thang" => (new DateTime(anchor.Year, anchor.Month, 1),
                new DateTime(anchor.Year, anchor.Month, DateTime.DaysInMonth(anchor.Year, anchor.Month))),
            "quy" => Quarter(anchor),
            "nam" => (new DateTime(anchor.Year, 1, 1), new DateTime(anchor.Year, 12, 31)),
            "tuy-chon" => (anchor, denNgay?.Date ?? anchor),
            _ => (DateTime.MinValue, DateTime.MinValue)
        };
        if (from.Year < 1753 || through < from || through.Year > 9998)
            return BadRequest("Khoảng ngày báo cáo không hợp lệ.");

        maHang = string.IsNullOrWhiteSpace(maHang) ? null : maHang.Trim();
        maTuyen = string.IsNullOrWhiteSpace(maTuyen) ? null : maTuyen.Trim();
        if (tai == "hoadon")
            return File(ExportInvoices(from, through.AddDays(1), maHang, maTuyen),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"HoaDon_{from:yyyyMMdd}_{through:yyyyMMdd}.xlsx");
        var lines = ReadLines(from, through.AddDays(1), maHang, maTuyen);
        var report = new RevenueReport(from, through, period, maHang, maTuyen, lines);
        string filename = $"DoanhThu_{from:yyyyMMdd}_{through:yyyyMMdd}";
        if (tai == "xlsx")
            return File(Excel(report), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", filename + ".xlsx");
        if (tai == "pdf")
            return File(Pdf(report), "application/pdf", filename + ".pdf");

        ViewBag.Airlines = Choices("SELECT MaHang, TenHang FROM dbo.HangHangKhong ORDER BY MaHang", maHang);
        ViewBag.Routes = Choices("SELECT MaTuyenBay, MaSanBayDi + ' → ' + MaSanBayDen FROM dbo.TuyenBay ORDER BY MaSanBayDi, MaSanBayDen", maTuyen);
        return View("~/Views/Admin/RevenueReport.cshtml", report);
    }

    private static byte[] ExportInvoices(DateTime from, DateTime until, string? airline, string? route)
    {
        var rows = DatabaseHelper.ExecuteQuery("""
            SELECT h.MaHD AS [Mã hóa đơn], h.MaDatCho AS [Mã đặt chỗ], h.NgayThanhToan AS [Ngày thanh toán],
                h.PhuongThuc AS [Phương thức], h.TongTien AS [Tổng hóa đơn], h.TrangThai AS [Trạng thái]
            FROM dbo.HoaDon h WHERE h.NgayThanhToan >= @From AND h.NgayThanhToan < @Until
              AND ((@Airline IS NULL AND @Route IS NULL) OR EXISTS (SELECT 1 FROM dbo.VeMayBay v
                    JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay JOIN dbo.MayBay mb ON mb.MaMayBay=cb.MaMayBay
                    WHERE v.MaDatCho=h.MaDatCho AND (@Airline IS NULL OR mb.MaHang=@Airline) AND (@Route IS NULL OR cb.MaTuyenBay=@Route)))
            ORDER BY h.NgayThanhToan,h.MaHD;
            """, CommandType.Text, new SqlParameter("@From", from), new SqlParameter("@Until", until),
            new SqlParameter("@Airline", (object?)airline ?? DBNull.Value), new SqlParameter("@Route", (object?)route ?? DBNull.Value));
        using var workbook = new XLWorkbook();
        workbook.Worksheets.Add(rows, "Hóa đơn");
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static (DateTime From, DateTime Through) Quarter(DateTime anchor)
    {
        var start = new DateTime(anchor.Year, ((anchor.Month - 1) / 3) * 3 + 1, 1);
        return (start, start.AddMonths(3).AddDays(-1));
    }

    private static List<SelectListItem> Choices(string query, string? selected) =>
        DatabaseHelper.ExecuteQuery(query).Rows.Cast<DataRow>()
            .Select(r => new SelectListItem(r[1].ToString(), r[0].ToString(), Equals(r[0], selected))).ToList();

    private static List<RevenueLine> ReadLines(DateTime from, DateTime until, string? airline, string? route)
    {
        // Allocate booking-level receipts over original tickets before applying route/airline filters.
        var rows = DatabaseHelper.ExecuteQuery("""
            WITH Original AS (
                SELECT v.MaVe, v.MaDatCho, v.MaChuyenBay, v.GiaVe,
                    SUM(v.GiaVe) OVER (PARTITION BY v.MaDatCho) AS FareTotal,
                    ROW_NUMBER() OVER (PARTITION BY v.MaDatCho ORDER BY v.MaVe) AS RowNo
                FROM dbo.VeMayBay v
                WHERE NOT EXISTS (SELECT 1 FROM dbo.YeuCauHuyDoiVe y WHERE y.MaVeMoi = v.MaVe)
            ), UnassignedService AS (
                SELECT d.MaCTDV, v.MaChuyenBay, v.RowNo,
                    COALESCE(d.NgayThanhToan, h.NgayThanhToan) AS Ngay,
                    CAST(d.ThanhTien AS decimal(19,4)) AS SoTien,
                    CAST(ROUND(d.ThanhTien * CAST(v.GiaVe AS decimal(19,4)) / NULLIF(v.FareTotal, 0), 0, 1) AS decimal(19,4)) AS PhanBo
                FROM dbo.ChiTietDichVuDatVe d
                JOIN dbo.HoaDon h ON h.MaDatCho = d.MaDatCho
                JOIN Original v ON d.MaDatCho = v.MaDatCho
                WHERE d.TrangThaiThanhToan = N'Đã thanh toán'
                  AND COALESCE(d.NgayThanhToan, h.NgayThanhToan) >= @Tu
                  AND COALESCE(d.NgayThanhToan, h.NgayThanhToan) < @Den
                  AND NOT EXISTS (SELECT 1 FROM dbo.VeMayBay direct WHERE direct.MaVe = d.MaVe)
                UNION ALL
                SELECT -DENSE_RANK() OVER (ORDER BY h.MaDatCho), v.MaChuyenBay, v.RowNo,
                    h.NgayThanhToan, CAST(h.TienDichVu AS decimal(19,4)),
                    CAST(ROUND(h.TienDichVu * CAST(v.GiaVe AS decimal(19,4)) / NULLIF(v.FareTotal, 0), 0, 1) AS decimal(19,4))
                FROM dbo.HoaDon h JOIN Original v ON v.MaDatCho = h.MaDatCho
                WHERE h.TrangThai IN (N'Đã thanh toán',N'Đã hoàn tiền') AND h.TienDichVu > 0
                  AND h.NgayThanhToan >= @Tu AND h.NgayThanhToan < @Den
                  AND NOT EXISTS (SELECT 1 FROM dbo.ChiTietDichVuDatVe d
                      WHERE d.MaDatCho = h.MaDatCho AND d.TrangThaiThanhToan = N'Đã thanh toán')
            ), Fare AS (
                SELECT v.MaDatCho, v.MaChuyenBay, v.RowNo, CAST(h.TienVe AS decimal(19,4)) AS SoTien,
                    CAST(ROUND(h.TienVe * CAST(v.GiaVe AS decimal(19,4)) / NULLIF(v.FareTotal, 0), 0, 1) AS decimal(19,4)) AS PhanBo
                FROM dbo.HoaDon h JOIN Original v ON v.MaDatCho = h.MaDatCho
                WHERE h.TrangThai IN (N'Đã thanh toán',N'Đã hoàn tiền')
                  AND h.NgayThanhToan >= @Tu AND h.NgayThanhToan < @Den
            ), Ledger AS (
                SELECT MaChuyenBay, 1 AS SoVe,
                    PhanBo + CASE WHEN RowNo = 1 THEN SoTien - SUM(PhanBo) OVER (PARTITION BY MaDatCho) ELSE 0 END AS TienVe,
                    0 AS DichVu, 0 AS DoiVe, 0 AS Hoan
                FROM Fare
                UNION ALL
                SELECT v.MaChuyenBay, 0, 0, d.ThanhTien, 0, 0
                FROM dbo.ChiTietDichVuDatVe d JOIN dbo.HoaDon h ON h.MaDatCho = d.MaDatCho
                JOIN dbo.VeMayBay v ON v.MaVe = d.MaVe
                WHERE d.TrangThaiThanhToan = N'Đã thanh toán'
                  AND COALESCE(d.NgayThanhToan, h.NgayThanhToan) >= @Tu
                  AND COALESCE(d.NgayThanhToan, h.NgayThanhToan) < @Den
                UNION ALL
                SELECT MaChuyenBay, 0, 0,
                    PhanBo + CASE WHEN RowNo = 1 THEN SoTien - SUM(PhanBo) OVER (PARTITION BY MaCTDV) ELSE 0 END, 0, 0
                FROM UnassignedService
                UNION ALL
                SELECT v.MaChuyenBay, 0, 0, 0, g.SoTien, 0
                FROM dbo.GiaoDichThanhToan g
                JOIN dbo.YeuCauHuyDoiVe y ON y.MaGiaoDichThuThem = g.MaGiaoDich
                JOIN dbo.VeMayBay v ON v.MaVe = COALESCE(y.MaVeMoi, y.MaVe)
                WHERE g.LoaiGiaoDich = 'DOI_VE' AND g.TrangThai = N'Thành công'
                  AND COALESCE(g.NgayCapNhat, g.NgayDuyet) >= @Tu AND COALESCE(g.NgayCapNhat, g.NgayDuyet) < @Den
                UNION ALL
                SELECT v.MaChuyenBay, 0, 0, 0, 0, r.SoTienHoan
                FROM dbo.HoanTien r JOIN dbo.VeMayBay v ON v.MaVe = r.MaVe
                WHERE r.TrangThai = N'Đã chi' AND r.NgayChi >= @Tu AND r.NgayChi < @Den
            )
            SELECT a.MaHang, a.TenHang, t.MaTuyenBay,
                   SUM(l.SoVe), SUM(l.TienVe), SUM(l.DichVu), SUM(l.DoiVe), SUM(l.Hoan)
            FROM Ledger l JOIN dbo.ChuyenBay c ON c.MaChuyenBay = l.MaChuyenBay
            JOIN dbo.MayBay mb ON mb.MaMayBay = c.MaMayBay
            JOIN dbo.HangHangKhong a ON a.MaHang = mb.MaHang
            JOIN dbo.TuyenBay t ON t.MaTuyenBay = c.MaTuyenBay
            WHERE (@Hang IS NULL OR a.MaHang = @Hang) AND (@Tuyen IS NULL OR t.MaTuyenBay = @Tuyen)
            GROUP BY a.MaHang, a.TenHang, t.MaTuyenBay
            ORDER BY a.MaHang, t.MaTuyenBay;
            """, CommandType.Text, new SqlParameter("@Tu", from), new SqlParameter("@Den", until),
            new SqlParameter("@Hang", SqlDbType.VarChar, 10) { Value = (object?)airline ?? DBNull.Value },
            new SqlParameter("@Tuyen", SqlDbType.VarChar, 15) { Value = (object?)route ?? DBNull.Value });

        return rows.Rows.Cast<DataRow>().Select(r => new RevenueLine($"{r[0]} · {r[1]}", r[2].ToString()!,
            (int)r[3], Convert.ToDecimal(r[4]), Convert.ToDecimal(r[5]), Convert.ToDecimal(r[6]), Convert.ToDecimal(r[7]))).ToList();
    }

    private static string Caption(RevenueReport report) =>
        $"{report.From:dd/MM/yyyy} – {report.Through:dd/MM/yyyy} | Hãng {report.Airline ?? "tất cả"} | Tuyến {report.Route ?? "tất cả"} | VNĐ";

    private static string[] Format(RevenueLine line) =>
        [line.Airline, line.Route, line.TicketCount.ToString("N0"), line.Fares.ToString("N0"), line.Services.ToString("N0"),
            line.Exchange.ToString("N0"), line.Gross.ToString("N0"), line.Refunds.ToString("N0"), line.Net.ToString("N0")];

    private static byte[] Excel(RevenueReport report)
    {
        using var book = new XLWorkbook();
        var sheet = book.Worksheets.Add("Doanh thu");
        sheet.Cell(1, 1).Value = "Báo cáo doanh thu";
        sheet.Cell(2, 1).Value = Caption(report);
        sheet.Range(2, 1, 2, Columns.Length).Merge();
        for (int c = 0; c < Columns.Length; c++)
            sheet.Cell(4, c + 1).Value = Columns[c];
        sheet.Row(4).Style.Font.Bold = true;
        int row = 5;
        foreach (var item in report.Lines.Append(report.Total))
        {
            sheet.Cell(row, 1).Value = item.Airline;
            sheet.Cell(row, 2).Value = item.Route;
            sheet.Cell(row, 3).Value = item.TicketCount;
            sheet.Cell(row, 4).Value = item.Fares;
            sheet.Cell(row, 5).Value = item.Services;
            sheet.Cell(row, 6).Value = item.Exchange;
            sheet.Cell(row, 7).Value = item.Gross;
            sheet.Cell(row, 8).Value = item.Refunds;
            sheet.Cell(row++, 9).Value = item.Net;
        }
        sheet.Row(row - 1).Style.Font.Bold = true;
        sheet.Range(5, 3, row - 1, Columns.Length).Style.NumberFormat.Format = "#,##0";
        sheet.Columns(1, Columns.Length).AdjustToContents(4, row - 1);
        sheet.SheetView.FreezeRows(4);
        using var output = new MemoryStream();
        book.SaveAs(output);
        return output.ToArray();
    }

    private static byte[] Pdf(RevenueReport report) => Document.Create(doc =>
    {
        doc.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(32);
            page.DefaultTextStyle(s => s.FontSize(10));
            page.Header().Column(c =>
            {
                c.Item().Text("Báo cáo doanh thu").FontSize(20).Bold();
                c.Item().PaddingBottom(14).Text(Caption(report));
            });
            page.Content().Table(table =>
            {
                table.ColumnsDefinition(c =>
                {
                    c.RelativeColumn(2);
                    c.RelativeColumn(1.1f);
                    c.RelativeColumn(0.7f);
                    for (int i = 3; i < Columns.Length; i++) c.RelativeColumn();
                });
                table.Header(h =>
                {
                    foreach (var label in Columns)
                        h.Cell().Background(Colors.Grey.Lighten2).Padding(5).Text(label).Bold();
                });
                foreach (var line in report.Lines.Append(report.Total))
                    foreach (var value in Format(line))
                        table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5).Text(value);
            });
            page.Footer().AlignRight().Text(t => { t.Span("Trang "); t.CurrentPageNumber(); });
        });
    }).GeneratePdf();
}
