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
    }
}
