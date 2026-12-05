using Microsoft.Data.SqlClient;
using QRCoder;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using System.Security.Cryptography;

namespace QL_DatVeMayBay.Services
{
    public class PdfDocumentModel
    {
        public string LoaiChungTu { get; set; } = "CHUNG_TU";
        public string MaThamChieu { get; set; } = string.Empty;
        public string TieuDe { get; set; } = string.Empty;
        public string? PhuDe { get; set; }
        public string? NguoiLap { get; set; }
        public string? NguoiDuyet { get; set; }
        public string? NguoiNhan { get; set; }
        public decimal? TongTien { get; set; }
        public List<(string Label, string Value)> ThongTinChung { get; set; } = new();
        public List<string> TableHeaders { get; set; } = new();
        public List<List<string>> TableRows { get; set; } = new();
        public List<string> GhiChuChanTrang { get; set; } = new();
        public string? BaseVerifyUrl { get; set; }
    }

    public interface IPdfDocumentService
    {
        Task<(byte[] PdfBytes, string MaXacThuc)> GenerateAsync(PdfDocumentModel model);
        Task<string> RegisterVerificationAsync(PdfDocumentModel model);
        byte[] GenerateQrPng(string content, int pixelsPerModule = 6);
    }

    public class PdfDocumentService : IPdfDocumentService
    {
        private readonly string _connStr;

        private static readonly string _fontFamily;
        public static string ResolvedFontFamily => _fontFamily;

        static PdfDocumentService()
        {
            QuestPDF.Settings.License = LicenseType.Community;
            QuestPDF.Settings.UseSystemFonts = true;

            _fontFamily = RegisterBestUnicodeFont();
        }

        private static string RegisterBestUnicodeFont()
        {
            var candidates = new List<(string Family, string Dir, string[] Files)>
            {
                ("Arial", Path.Combine(AppContext.BaseDirectory, "App_Data", "fonts"), new[] { "arial.ttf", "arialbd.ttf", "ariali.ttf", "arialbi.ttf" }),
                ("Arial", Path.Combine(Directory.GetCurrentDirectory(), "App_Data", "fonts"), new[] { "arial.ttf", "arialbd.ttf", "ariali.ttf", "arialbi.ttf" }),
                ("Arial", Environment.GetFolderPath(Environment.SpecialFolder.Fonts), new[] { "arial.ttf", "arialbd.ttf", "ariali.ttf", "arialbi.ttf" }),
                ("Segoe UI", Environment.GetFolderPath(Environment.SpecialFolder.Fonts), new[] { "segoeui.ttf", "segoeuib.ttf", "segoeuii.ttf", "segoeuiz.ttf" }),
                ("DejaVu Sans", "/usr/share/fonts/truetype/dejavu", new[] { "DejaVuSans.ttf", "DejaVuSans-Bold.ttf", "DejaVuSans-Oblique.ttf", "DejaVuSans-BoldOblique.ttf" }),
                ("Liberation Sans", "/usr/share/fonts/truetype/liberation", new[] { "LiberationSans-Regular.ttf", "LiberationSans-Bold.ttf", "LiberationSans-Italic.ttf", "LiberationSans-BoldItalic.ttf" }),
                ("Noto Sans", "/usr/share/fonts/truetype/noto", new[] { "NotoSans-Regular.ttf", "NotoSans-Bold.ttf" })
            };

            foreach (var (family, dir, files) in candidates)
            {
                if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) continue;
                bool loadedAny = false;
                foreach (var f in files)
                {
                    string full = Path.Combine(dir, f);
                    if (!File.Exists(full)) continue;
                    using var fs = File.OpenRead(full);
                    FontManager.RegisterFontFromStream(fs);
                    loadedAny = true;
                }
                if (loadedAny) return family;
            }
            return "Lato";
        }

        public PdfDocumentService(IConfiguration config)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
        }

        public byte[] GenerateQrPng(string content, int pixelsPerModule = 6)
        {
            using var qrGenerator = new QRCodeGenerator();
            using var qrData = qrGenerator.CreateQrCode(content, QRCodeGenerator.ECCLevel.Q);
            var qrCode = new PngByteQRCode(qrData);
            return qrCode.GetGraphic(pixelsPerModule);
        }

        public async Task<string> RegisterVerificationAsync(PdfDocumentModel model)
        {
            string summary = string.Join(" | ", model.ThongTinChung.Take(6).Select(kv => $"{kv.Label}: {kv.Value}"));
            if (summary.Length > 980) summary = summary[..980];

            string randomHex = Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
            string maXacThuc = $"DOC-{DateTime.Now:yyMMdd}-{randomHex}";

            using (var conn = new SqlConnection(_connStr))
            {
                await conn.OpenAsync();
                using var tx = conn.BeginTransaction(System.Data.IsolationLevel.Serializable);

                using (var existing = new SqlCommand(@"
                    SELECT TOP (1) MaXacThuc, DuLieuTomTat, TongTien
                    FROM dbo.ChungTuXacThuc WITH (UPDLOCK, HOLDLOCK)
                    WHERE LoaiChungTu = @Loai AND MaThamChieu = @Ref
                    ORDER BY NgayPhatHanh DESC;", conn, tx))
                {
                    existing.Parameters.AddWithValue("@Loai", model.LoaiChungTu);
                    existing.Parameters.AddWithValue("@Ref", model.MaThamChieu);
                    using var rd = await existing.ExecuteReaderAsync();
                    if (await rd.ReadAsync())
                    {
                        string prevCode = rd.GetString(0);
                        string prevSummary = rd.IsDBNull(1) ? "" : rd.GetString(1);
                        decimal? prevTotal = rd.IsDBNull(2) ? (decimal?)null : rd.GetDecimal(2);
                        await rd.CloseAsync();

                        if (string.Equals(prevSummary, summary, StringComparison.Ordinal) && prevTotal == model.TongTien)
                        {
                            tx.Commit();
                            return prevCode;
                        }

                        if (model.LoaiChungTu == "BOARDING_PASS")
                        {
                            using var up = new SqlCommand(@"
                                UPDATE dbo.ChungTuXacThuc
                                SET DuLieuTomTat = @TomTat, NguoiLap = @Lap, NgayPhatHanh = GETDATE()
                                WHERE MaXacThuc = @Ma;", conn, tx);
                            up.Parameters.AddWithValue("@TomTat", summary);
                            up.Parameters.AddWithValue("@Lap", (object?)model.NguoiLap ?? DBNull.Value);
                            up.Parameters.AddWithValue("@Ma", prevCode);
                            await up.ExecuteNonQueryAsync();
                            tx.Commit();
                            return prevCode;
                        }
                    }
                }

                const string sql = @"
                    INSERT INTO dbo.ChungTuXacThuc
                    (MaXacThuc, LoaiChungTu, MaThamChieu, TieuDe, NguoiLap, NguoiDuyet, NguoiNhan, TongTien, NgayPhatHanh, DuLieuTomTat)
                    VALUES
                    (@Ma, @Loai, @Ref, @TieuDe, @Lap, @Duyet, @Nhan, @Tien, GETDATE(), @TomTat);";
                using var cmd = new SqlCommand(sql, conn, tx);
                cmd.Parameters.AddWithValue("@Ma", maXacThuc);
                cmd.Parameters.AddWithValue("@Loai", model.LoaiChungTu);
                cmd.Parameters.AddWithValue("@Ref", model.MaThamChieu);
                cmd.Parameters.AddWithValue("@TieuDe", model.TieuDe);
                cmd.Parameters.AddWithValue("@Lap", (object?)model.NguoiLap ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Duyet", (object?)model.NguoiDuyet ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Nhan", (object?)model.NguoiNhan ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Tien", model.TongTien.HasValue ? model.TongTien.Value : DBNull.Value);
                cmd.Parameters.AddWithValue("@TomTat", summary);
                await cmd.ExecuteNonQueryAsync();
                tx.Commit();
            }

            return maXacThuc;
        }

        public async Task<(byte[] PdfBytes, string MaXacThuc)> GenerateAsync(PdfDocumentModel model)
        {
            string maXacThuc = await RegisterVerificationAsync(model);
            string verifyUrl = string.IsNullOrWhiteSpace(model.BaseVerifyUrl)
                ? $"/Verify/{maXacThuc}"
                : $"{model.BaseVerifyUrl.TrimEnd('/')}/Verify/{maXacThuc}";

            byte[] qrBytes = GenerateQrPng(verifyUrl, 5);

            var doc = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(28);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x.FontFamily(_fontFamily).FontSize(10).FontColor("#1f2937"));

                    page.Header().Column(col =>
                    {
                        col.Item().Background("#b91c1c").Padding(14).Row(row =>
                        {
                            row.RelativeItem().Column(c =>
                            {
                                c.Item().Text("SKYVN AIRLINES").FontSize(18).Bold().FontColor("#facc15");
                                c.Item().Text("CÔNG TY HÀNG KHÔNG SKYVN AIR • HOTLINE 1900 1008").FontSize(8.5f).FontColor("#ffffff");
                            });
                            row.ConstantItem(175).AlignRight().Column(c =>
                            {
                                c.Item().Text(model.TieuDe.ToUpperInvariant()).FontSize(11).Bold().FontColor("#ffffff").AlignRight();
                                if (!string.IsNullOrWhiteSpace(model.PhuDe))
                                    c.Item().Text(model.PhuDe).FontSize(8.5f).FontColor("#fde68a").AlignRight();
                                c.Item().Text($"Mã xác thực: {maXacThuc}").FontSize(8).FontColor("#ffffff").AlignRight();
                            });
                        });
                        col.Item().PaddingTop(6).LineHorizontal(1.5f).LineColor("#facc15");
                    });

                    page.Content().PaddingVertical(12).Column(col =>
                    {
                        col.Spacing(10);

                        // Khối thông tin chung + QR xác thực
                        col.Item().Border(1).BorderColor("#e5e7eb").Padding(10).Row(row =>
                        {
                            row.RelativeItem().Column(info =>
                            {
                                info.Spacing(4);
                                foreach (var kv in model.ThongTinChung)
                                {
                                    info.Item().Text(t =>
                                    {
                                        t.Span(kv.Label + ": ").SemiBold().FontColor("#374151");
                                        t.Span(kv.Value).FontColor("#111827");
                                    });
                                }
                            });
                            row.ConstantItem(96).AlignCenter().Column(q =>
                            {
                                q.Item().Width(84).Height(84).Image(qrBytes);
                                q.Item().PaddingTop(2).Text("Quét xác thực").FontSize(7.5f).FontColor("#6b7280").AlignCenter();
                            });
                        });

                        // Bảng chi tiết (nếu có)
                        if (model.TableHeaders.Count > 0 && model.TableRows.Count > 0)
                        {
                            col.Item().Table(table =>
                            {
                                table.ColumnsDefinition(columns =>
                                {
                                    for (int i = 0; i < model.TableHeaders.Count; i++)
                                        columns.RelativeColumn();
                                });

                                table.Header(header =>
                                {
                                    foreach (var h in model.TableHeaders)
                                    {
                                        header.Cell().Background("#173256").Padding(6)
                                            .Text(h).FontSize(9).Bold().FontColor("#ffffff");
                                    }
                                });

                                for (int r = 0; r < model.TableRows.Count; r++)
                                {
                                    string bg = r % 2 == 0 ? "#ffffff" : "#f8fafc";
                                    var rowVals = model.TableRows[r];
                                    for (int c = 0; c < model.TableHeaders.Count; c++)
                                    {
                                        string val = c < rowVals.Count ? rowVals[c] : "";
                                        table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#e2e8f0").Padding(6)
                                            .Text(val).FontSize(9);
                                    }
                                }
                            });
                        }

                        // Tổng tiền bằng số và chữ
                        if (model.TongTien.HasValue)
                        {
                            col.Item().Background("#fffbeb").Border(1).BorderColor("#eab308").Padding(10).Column(c =>
                            {
                                c.Item().Text($"Tổng số tiền: {model.TongTien.Value:N0} VNĐ").FontSize(12).Bold().FontColor("#b91c1c");
                                c.Item().Text($"Bằng chữ: {VietnameseCurrencyHelper.NumberToVietnameseWords(model.TongTien.Value)}").Italic().FontSize(9.5f);
                            });
                        }

                        // Ghi chú chân trang
                        if (model.GhiChuChanTrang.Count > 0)
                        {
                            col.Item().Column(c =>
                            {
                                c.Item().Text("Ghi chú & Quy định:").Bold().FontSize(9.5f);
                                foreach (var note in model.GhiChuChanTrang)
                                    c.Item().Text("• " + note).FontSize(8.5f).FontColor("#4b5563");
                            });
                        }

                        // Khối chữ ký minh bạch Người lập / Người duyệt / Người nhận
                        col.Item().PaddingTop(14).Row(sig =>
                        {
                            sig.RelativeItem().AlignCenter().Column(c =>
                            {
                                c.Item().Text("NGƯỜI LẬP PHIẾU").Bold().FontSize(9).AlignCenter();
                                c.Item().Text("(Ký, ghi rõ họ tên)").Italic().FontSize(8).FontColor("#6b7280").AlignCenter();
                                c.Item().PaddingTop(26).Text(model.NguoiLap ?? "____________________").SemiBold().FontSize(9.5f).AlignCenter();
                            });
                            sig.RelativeItem().AlignCenter().Column(c =>
                            {
                                c.Item().Text("NGƯỜI PHÊ DUYỆT").Bold().FontSize(9).AlignCenter();
                                c.Item().Text("(Ký, ghi rõ họ tên)").Italic().FontSize(8).FontColor("#6b7280").AlignCenter();
                                c.Item().PaddingTop(26).Text(model.NguoiDuyet ?? "____________________").SemiBold().FontSize(9.5f).AlignCenter();
                            });
                            sig.RelativeItem().AlignCenter().Column(c =>
                            {
                                c.Item().Text("KHÁCH HÀNG / NGƯỜI NHẬN").Bold().FontSize(9).AlignCenter();
                                c.Item().Text("(Ký, xác nhận)").Italic().FontSize(8).FontColor("#6b7280").AlignCenter();
                                c.Item().PaddingTop(26).Text(model.NguoiNhan ?? "____________________").SemiBold().FontSize(9.5f).AlignCenter();
                            });
                        });
                    });

                    page.Footer().AlignCenter().Text(t =>
                    {
                        t.Span($"SkyVN Air • Chứng từ điện tử phát hành lúc {DateTime.Now:HH:mm dd/MM/yyyy} • Kiểm tra tại {verifyUrl} • Trang ");
                        t.CurrentPageNumber();
                        t.Span("/");
                        t.TotalPages();
                    });
                });
            });

            byte[] pdfBytes = doc.GeneratePdf();
            return (pdfBytes, maXacThuc);
        }
    }
}
