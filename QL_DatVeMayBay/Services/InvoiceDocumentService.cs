using System.Data;
using Microsoft.Data.SqlClient;

namespace QL_DatVeMayBay.Services
{
    public sealed record InvoiceDocumentData(DataRow Invoice, DataTable Tickets, DataTable Addons);

    public sealed class InvoiceDocumentService(IConfiguration config)
    {
        private readonly string _connStr = config.GetConnectionString("DefaultConnection")!;

        public async Task IssueAsync(string maDatCho, string loaiHoaDonVAT, string? tenCongTyVAT, string? maSoThueVAT, string? diaChiCongTyVAT, string? emailNhanHoaDon)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using (var cmdCheck = new SqlCommand("sp_XuatHoaDonTrong72Gio", conn))
            {
                cmdCheck.CommandType = CommandType.StoredProcedure;
                cmdCheck.Parameters.AddWithValue("@MaDatCho", maDatCho);
                cmdCheck.Parameters.AddWithValue("@LoaiHoaDonVAT", loaiHoaDonVAT);
                cmdCheck.Parameters.AddWithValue("@TenCongTyVAT", string.IsNullOrWhiteSpace(tenCongTyVAT) ? DBNull.Value : tenCongTyVAT.Trim());
                cmdCheck.Parameters.AddWithValue("@MaSoThueVAT", string.IsNullOrWhiteSpace(maSoThueVAT) ? DBNull.Value : maSoThueVAT.Trim());
                cmdCheck.Parameters.AddWithValue("@DiaChiCongTyVAT", string.IsNullOrWhiteSpace(diaChiCongTyVAT) ? DBNull.Value : diaChiCongTyVAT.Trim());
                cmdCheck.Parameters.AddWithValue("@EmailNhanHoaDon", string.IsNullOrWhiteSpace(emailNhanHoaDon) ? DBNull.Value : emailNhanHoaDon.Trim());
                await cmdCheck.ExecuteNonQueryAsync();
            }
        }

        public async Task<InvoiceDocumentData?> LoadAsync(string maDatCho)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            const string sqlHD = @"
                SELECT hd.*, ISNULL(hd.MaGiaoDichNganHang, 'TXN_ONLINE') AS MaGiaoDich,
                       pdc.TongTienGoc, pdc.MaKM, pdc.TienGiam, pdc.TongTienSauGiam,
                       km.PhanTramGiam,
                       CASE WHEN DATEDIFF(HOUR, hd.NgayThanhToan, GETDATE()) <= 72 THEN 1 ELSE 0 END AS Within72h,
                       kh.TenKH, kh.CCCD, kh.SDT, kh.Email, kh.DiaChi
                FROM HoaDon hd
                JOIN PhieuDatCho pdc ON hd.MaDatCho = pdc.MaDatCho
                LEFT JOIN KhuyenMai km ON pdc.MaKM = km.MaKM
                JOIN KhachHang kh ON pdc.MaKH = kh.MaKH
                WHERE hd.MaDatCho = @Ma;";
            var dtHD = new DataTable();
            using (var da = new SqlDataAdapter(sqlHD, conn))
            {
                da.SelectCommand.Parameters.AddWithValue("@Ma", maDatCho);
                da.Fill(dtHD);
            }
            if (dtHD.Rows.Count == 0) return null;

            var dtVe = new DataTable();
            using (var daVe = new SqlDataAdapter("SELECT v.* FROM vw_ChiTietVeVaHanhKhach v WHERE v.MaDatCho = @Ma                 AND NOT EXISTS (SELECT 1 FROM dbo.YeuCauHuyDoiVe y WHERE y.MaVeMoi = v.MaVe)                 ORDER BY v.HuongBay,v.ThuTuChang", conn))
            {
                daVe.SelectCommand.Parameters.AddWithValue("@Ma", maDatCho);
                daVe.Fill(dtVe);
            }

            var dtDV = new DataTable();
            using (var daDV = new SqlDataAdapter(@"
                SELECT dv.TenDV, dv.LoaiDV, ct.SoLuong, ct.ThanhTien, ct.MaGiaoDich
                FROM ChiTietDichVuDatVe ct
                JOIN DichVuBoSung dv ON ct.MaDV = dv.MaDV
                WHERE ct.MaDatCho = @Ma AND ct.TrangThaiThanhToan = N'Đã thanh toán';", conn))
            {
                daDV.SelectCommand.Parameters.AddWithValue("@Ma", maDatCho);
                daDV.Fill(dtDV);
            }
            return new InvoiceDocumentData(dtHD.Rows[0], dtVe, dtDV);
        }

        public async Task<DataTable> LoadCancellationAsync(string? maVe, int? maYeuCau)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            const string sql = @"
                SELECT TOP 1
                       yc.MaYeuCau, yc.MaVe, yc.LoaiYeuCau, yc.NgayYeuCau, yc.LyDo,
                       yc.PhanTramHoan, yc.SoTienGoc, yc.PhiPhat, yc.SoTienHoan,
                       yc.TrangThai AS TrangThaiYeuCau, yc.NgayXuLy, yc.GhiChu,
                       yc.MaGiaoDichThuThem, yc.MaNVXuLy, ISNULL(nv.TenNV + N' (' + yc.MaNVXuLy + N')', N'Đang chờ CSKH tiếp nhận') AS TenNVXuLy,
                       v.MaDatCho, v.TenHanhKhach, v.SoGiayTo, v.LoaiGiayTo,
                       v.MaChuyenBay, v.NgayGioBay, v.MaSanBayDi, v.MaSanBayDen, v.ThanhPhoDi, v.ThanhPhoDen,
                       ISNULL(v.SoGhe, '---') AS SoGhe, v.TenHangGhe,
                       DATEDIFF(SECOND, yc.NgayYeuCau, v.NgayGioBay) / 3600.0 AS GioTruocBay,
                       ISNULL(h.PhuongThucHoan, N'Chưa ghi nhận') AS PhuongThucHoan, h.TrangThai AS TrangThaiChi, h.NgayChi
                FROM YeuCauHuyDoiVe yc
                JOIN vw_ChiTietVeVaHanhKhach v ON yc.MaVe = v.MaVe
                LEFT JOIN NhanVien nv ON yc.MaNVXuLy = nv.MaNV
                 OUTER APPLY (SELECT TOP (1) ht.PhuongThucHoan, ht.TrangThai, ht.NgayChi FROM dbo.HoanTien ht
                     WHERE ht.MaYeuCau=yc.MaYeuCau ORDER BY ht.MaHoanTien DESC) h
                WHERE yc.LoaiYeuCau = N'Hủy vé'
                  AND ((@MaYC IS NOT NULL AND yc.MaYeuCau = @MaYC)
                       OR (@MaVe IS NOT NULL AND yc.MaVe = @MaVe))
                ORDER BY yc.MaYeuCau DESC;";

            var dt = new DataTable();
            using (var da = new SqlDataAdapter(sql, conn))
            {
                da.SelectCommand.Parameters.AddWithValue("@MaYC", maYeuCau.HasValue ? maYeuCau.Value : DBNull.Value);
                da.SelectCommand.Parameters.AddWithValue("@MaVe", string.IsNullOrWhiteSpace(maVe) ? DBNull.Value : maVe.Trim());
                da.Fill(dt);
            }
            return dt;
        }

        public async Task<DataTable> LoadExchangeAsync(string? maVeCu, int? maYeuCau)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            const string sql = @"
                SELECT TOP 1
                       yc.MaYeuCau, yc.MaVe AS MaVeCu, yc.LoaiYeuCau, yc.NgayYeuCau, yc.NgayXuLy, yc.LyDo,
                       COALESCE(NULLIF(yc.SoTienGoc, 0), vOld.GiaVe) AS GiaVeCu, yc.PhiPhat AS PhiDoi, yc.PhiChenhLech, yc.TrangThai AS TrangThaiYeuCau,
                       yc.MaGiaoDichThuThem, yc.MaNVXuLy, ISNULL(nv.TenNV + N' (' + yc.MaNVXuLy + N')', N'Đang chờ CSKH tiếp nhận') AS TenNVXuLy,
                       vOld.MaDatCho, vOld.TenHanhKhach, vOld.MaChuyenBay AS MaCBCu, vOld.NgayGioBay AS GioBayCu,
                       vOld.MaSanBayDi AS SanBayDiCu, vOld.MaSanBayDen AS SanBayDenCu,
                       ISNULL(vOld.SoGhe, '---') AS SoGheCu,
                       ISNULL(yc.MaChuyenBayMoi, '') AS MaCBMoi,
                       cbNew.NgayGioBay AS GioBayMoi,
                       tbNew.MaSanBayDi AS SanBayDiMoi, tbNew.MaSanBayDen AS SanBayDenMoi,
                       ISNULL(gNew.SoGhe, '---') AS SoGheMoi,
                       COALESCE(yc.MaVeMoi, vNew.MaVe) AS MaVeMoi,
                       COALESCE(vNew.GiaVe, yc.GiaVeMoi, COALESCE(NULLIF(yc.SoTienGoc, 0), vOld.GiaVe) + yc.PhiChenhLech) AS GiaVeMoi,
                       kh.Email AS EmailKhach
                FROM YeuCauHuyDoiVe yc
                JOIN vw_ChiTietVeVaHanhKhach vOld ON yc.MaVe = vOld.MaVe
                JOIN PhieuDatCho pdc ON vOld.MaDatCho = pdc.MaDatCho
                JOIN KhachHang kh ON pdc.MaKH = kh.MaKH
                LEFT JOIN NhanVien nv ON yc.MaNVXuLy = nv.MaNV
                LEFT JOIN ChuyenBay cbNew ON yc.MaChuyenBayMoi = cbNew.MaChuyenBay
                LEFT JOIN TuyenBay tbNew ON cbNew.MaTuyenBay = tbNew.MaTuyenBay
                LEFT JOIN GheNgoi gNew ON yc.MaGheMoi = gNew.MaGhe
                OUTER APPLY (
                    SELECT TOP 1 vn.MaVe, vn.GiaVe
                    FROM VeMayBay vn
                    WHERE yc.TrangThai = N'Đã hoàn tất' AND (
                        vn.MaVe = yc.MaVeMoi OR (yc.MaVeMoi IS NULL AND vn.MaDatCho = vOld.MaDatCho
                        AND vn.MaChuyenBay = yc.MaChuyenBayMoi AND vn.MaGhe = yc.MaGheMoi AND vn.MaVe <> yc.MaVe))
                    ORDER BY vn.MaVe DESC
                ) vNew
                WHERE yc.LoaiYeuCau = N'Đổi vé'
                  AND ((@MaYC IS NOT NULL AND yc.MaYeuCau = @MaYC)
                       OR (@MaVe IS NOT NULL AND yc.MaVe = @MaVe))
                ORDER BY yc.MaYeuCau DESC;";

            var dt = new DataTable();
            using (var da = new SqlDataAdapter(sql, conn))
            {
                da.SelectCommand.Parameters.AddWithValue("@MaYC", maYeuCau.HasValue ? maYeuCau.Value : DBNull.Value);
                da.SelectCommand.Parameters.AddWithValue("@MaVe", string.IsNullOrWhiteSpace(maVeCu) ? DBNull.Value : maVeCu.Trim());
                da.Fill(dt);
            }
            return dt;
        }
    }
}
