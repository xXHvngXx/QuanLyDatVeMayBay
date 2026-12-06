using System.Data;
using Microsoft.Data.SqlClient;

namespace QL_DatVeMayBay.Services
{
    public sealed record BookingPaymentPage(PaymentInitiationResult Transaction, DataTable Tickets, int RemainingSeconds,
        string Status, string? ProofUrl, DateTime? ProofTime, string? RejectReason);

    public sealed class BookingPaymentPageService(IConfiguration config, IPaymentGateway _paymentGateway)
    {
        private readonly string _connStr = config.GetConnectionString("DefaultConnection")!;

        public async Task<(BookingPaymentPage? Page, string? Reason)> LoadAsync(
            string pnr, string? maGD, Dictionary<string, object> don)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            PaymentInitiationResult? txn = null;
            string? status = null, proofUrl = null, rejectReason = null;
            DateTime? proofTime = null;
            if (!string.IsNullOrWhiteSpace(maGD))
            {
                const string qTxn = @"
                    SELECT MaGiaoDich, MaDatCho, LoaiGiaoDich, SoTien, NoiDungCK, QrImageUrl, Signature, HanThanhToan, TrangThai,
                           AnhChuyenKhoanUrl, NgayGuiMinhChung, LyDoTuChoi
                    FROM GiaoDichThanhToan WHERE MaGiaoDich = @GD AND MaDatCho = @PNR;";
                using var cmd = new SqlCommand(qTxn, conn);
                cmd.Parameters.AddWithValue("@GD", maGD);
                cmd.Parameters.AddWithValue("@PNR", pnr);
                using var rd = await cmd.ExecuteReaderAsync();
                if (await rd.ReadAsync())
                {
                    status = rd.GetString(8);
                    proofUrl = rd.IsDBNull(9) ? null : rd.GetString(9);
                    proofTime = rd.IsDBNull(10) ? (DateTime?)null : rd.GetDateTime(10);
                    rejectReason = rd.IsDBNull(11) ? null : rd.GetString(11);
                    txn = new PaymentInitiationResult(
                        rd.GetString(0), rd.GetString(1), rd.GetString(2), rd.GetDecimal(3),
                        rd.IsDBNull(4) ? pnr : rd.GetString(4),
                        rd.IsDBNull(5) ? "" : rd.GetString(5),
                        rd.IsDBNull(6) ? "" : rd.GetString(6),
                        rd.GetDateTime(7));
                }
            }

            if (txn == null)
            {
                string trangThaiDon = don["TrangThaiDonHang"].ToString() ?? "";
                if (trangThaiDon != "Chờ thanh toán" && trangThaiDon != "Chờ duyệt thanh toán")
                {
                    return (null, $"Đơn đặt chỗ {pnr} hiện ở trạng thái: {trangThaiDon}.");
                }

                decimal tienVe = Convert.ToDecimal(don["TongTienSauGiam"]);
                decimal tienDvCho;
                using (var cmdDv = new SqlCommand("SELECT ISNULL(SUM(ThanhTien), 0) FROM ChiTietDichVuDatVe WHERE MaDatCho = @Ma AND TrangThaiThanhToan = N'Chờ thanh toán'", conn))
                {
                    cmdDv.Parameters.AddWithValue("@Ma", pnr);
                    tienDvCho = Convert.ToDecimal(await cmdDv.ExecuteScalarAsync());
                }

                txn = await _paymentGateway.CreateOrGetTransactionAsync(
                    conn, pnr, "VE_MAY_BAY", "Chuyển khoản ngân hàng (VietQR)",
                    tienVe + tienDvCho, Convert.ToDateTime(don["HanThanhToan"]));

                using var qMeta = new SqlCommand("SELECT TrangThai, AnhChuyenKhoanUrl, NgayGuiMinhChung, LyDoTuChoi FROM GiaoDichThanhToan WHERE MaGiaoDich = @GD;", conn);
                qMeta.Parameters.AddWithValue("@GD", txn.MaGiaoDich);
                using var rdMeta = await qMeta.ExecuteReaderAsync();
                if (await rdMeta.ReadAsync())
                {
                    status = rdMeta.GetString(0);
                    proofUrl = rdMeta.IsDBNull(1) ? null : rdMeta.GetString(1);
                    proofTime = rdMeta.IsDBNull(2) ? (DateTime?)null : rdMeta.GetDateTime(2);
                    rejectReason = rdMeta.IsDBNull(3) ? null : rdMeta.GetString(3);
                }
            }

            var dtVe = new DataTable();
            using (var da = new SqlDataAdapter("SELECT * FROM vw_ChiTietVeVaHanhKhach WHERE MaDatCho = @Ma ORDER BY HuongBay, ThuTuChang", conn))
            {
                da.SelectCommand.Parameters.AddWithValue("@Ma", pnr);
                da.Fill(dtVe);
            }

            string curTxnStatus = status ?? "Chờ thanh toán";
            int remainingSec = curTxnStatus == "Chờ duyệt"
                ? Math.Max(600, (int)(txn.HanThanhToan - DateTime.Now).TotalSeconds)
                : Math.Max(0, (int)(txn.HanThanhToan - DateTime.Now).TotalSeconds);

            if (curTxnStatus is not ("Chờ thanh toán" or "Chờ duyệt") || (!curTxnStatus.Equals("Chờ duyệt") && remainingSec == 0))
            {
                return (null, curTxnStatus == "Chờ thanh toán" ? "Giao dịch đã hết thời gian thanh toán." : $"Giao dịch hiện {curTxnStatus.ToLowerInvariant()}.");
            }
            return (new BookingPaymentPage(txn, dtVe, remainingSec, curTxnStatus, proofUrl, proofTime, rejectReason), null);
        }
    }
}
