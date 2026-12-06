using System.Data;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Hubs;

namespace QL_DatVeMayBay.Services
{
    public sealed class CashierTransferService(
        IConfiguration config, IHubContext<SeatHub> hubContext, INotificationService notification,
        ISeatService seatService, IAuditService _audit, IAssignmentService _assignment, ITimelineService _timeline)
    {
        private readonly string _connStr = config.GetConnectionString("DefaultConnection")!;

        public async Task<(string Status, string Message)> ApproveAsync(
            string maGiaoDich, bool? chapNhan, string? lyDoTuChoi, string maNV, string tenNV, string? ip)
        {
            if (chapNhan == null || (!chapNhan.Value && string.IsNullOrWhiteSpace(lyDoTuChoi)))
            {
                return ("Error", "Chọn duyệt hoặc ghi rõ lý do từ chối.");
            }

            string newHd = "HD" + DateTime.Now.ToString("yyMMddHHmm") + Random.Shared.Next(100, 999);
            if (newHd.Length > 15) newHd = newHd[..15];

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            try
            {
                string maDatCho = "";
                string transactionType = "";
                string state = "";
                bool replay = false;
                using (var cmd = new SqlCommand("sp_DuyetThanhToanChuyenKhoan", conn))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@MaGiaoDich", maGiaoDich);
                    cmd.Parameters.AddWithValue("@MaNV", maNV);
                    cmd.Parameters.AddWithValue("@ChapNhan", chapNhan.Value);
                    cmd.Parameters.AddWithValue("@LyDoTuChoi", string.IsNullOrWhiteSpace(lyDoTuChoi) ? DBNull.Value : lyDoTuChoi.Trim());
                    cmd.Parameters.AddWithValue("@MaHDMoi", newHd);
                    using var rd = await cmd.ExecuteReaderAsync();
                    do
                    {
                        if (rd.FieldCount >= 4 && await rd.ReadAsync())
                        {
                            maDatCho = rd.GetString(0);
                            transactionType = rd.GetString(1);
                            state = rd.GetString(2);
                            replay = rd.GetInt32(3) == 1;
                            break;
                        }
                    } while (await rd.NextResultAsync());
                }

                if (string.IsNullOrEmpty(maDatCho) || state != (chapNhan.Value ? "Thành công" : "Chờ thanh toán"))
                {
                    return ("Error", "Giao dịch chưa ghi nhận kết quả yêu cầu.");
                }
                if (replay)
                {
                    return ("Info", "Giao dịch đã được duyệt trước đó.");
                }

                if (!string.IsNullOrEmpty(maDatCho))
                {
                    string? maKH = null;
                    using (var qKH = new SqlCommand("SELECT MaKH FROM PhieuDatCho WHERE MaDatCho = @Ma;", conn))
                    {
                        qKH.Parameters.AddWithValue("@Ma", maDatCho);
                        maKH = (await qKH.ExecuteScalarAsync())?.ToString();
                    }

                    await _assignment.CapNhatTrangThaiAsync("DUYET_CHUYEN_KHOAN", maGiaoDich, "Hoàn tất", maNV,
                        chapNhan.Value ? $"Đã duyệt bởi {tenNV}" : $"Từ chối: {lyDoTuChoi}");

                    await _audit.LogAsync("NV", maNV, tenNV, chapNhan.Value ? "APPROVE_PAYMENT" : "REJECT_PAYMENT",
                        "GiaoDichThanhToan", maGiaoDich, null, new { maDatCho, chapNhan, lyDoTuChoi }, ip);

                    if (state == "Thành công")
                    {
                        await seatService.BroadcastPaymentSeatsAsync(maDatCho, maGiaoDich, transactionType);
                        string detailUrl = $"/Booking/Lookup?maDatCho={maDatCho}";
                        string resultMessage = "Đã xác nhận chuyển khoản và xuất vé, hóa đơn.";
                        if (transactionType == "DOI_VE")
                        {
                            using var request = new SqlCommand("SELECT MaYeuCau FROM dbo.YeuCauHuyDoiVe WHERE MaGiaoDichThuThem = @GD;", conn);
                            request.Parameters.AddWithValue("@GD", maGiaoDich);
                            var requestId = (await request.ExecuteScalarAsync())?.ToString();
                            if (requestId != null)
                            {
                                detailUrl = $"/Booking/ExchangeForm?maYeuCau={requestId}";
                                await _timeline.AddAsync("HUY_DOI_VE", requestId, "NV", maNV, tenNV,
                                    "Xác nhận phụ phí và phát hành vé đổi", "Đã hoàn tất", maGiaoDich, true);
                            }
                            resultMessage = "Đã xác nhận phụ phí, chuyển trạng thái vé cũ và phát hành vé mới.";
                        }
                        else if (transactionType == "DICH_VU")
                        {
                            resultMessage = "Đã xác nhận chuyển khoản cho dịch vụ bổ sung.";
                        }

                        await hubContext.Clients.Group($"PAYMENT_{maDatCho}").SendAsync("PaymentStatusUpdated", new
                        {
                            maDatCho,
                            maGiaoDich,
                            status = "Thành công",
                            message = resultMessage
                        });

                        if (!string.IsNullOrEmpty(maKH))
                        {
                            await notification.GuiAsync("KH", maKH, transactionType == "VE_MAY_BAY" ? "THANH_TOAN_THANH_CONG" : "DUYET_CHUYEN_KHOAN",
                                $"Chuyển khoản PNR {maDatCho} đã được duyệt",
                                resultMessage,
                                detailUrl,
                                maDatCho,
                                "Thông tin",
                                guiEmail: true);
                        }

                        return ("Success", resultMessage);
                    }
                    else
                    {
                        string reasonText = string.IsNullOrWhiteSpace(lyDoTuChoi)
                            ? "Ảnh xác nhận chuyển khoản chưa hợp lệ, vui lòng gửi lại!"
                            : $"Minh chứng bị từ chối: {lyDoTuChoi.Trim()}";

                        await hubContext.Clients.Group($"PAYMENT_{maDatCho}").SendAsync("PaymentStatusUpdated", new
                        {
                            maDatCho,
                            maGiaoDich,
                            status = "Từ chối",
                            message = reasonText
                        });

                        if (!string.IsNullOrEmpty(maKH))
                        {
                            await notification.GuiAsync("KH", maKH, "TU_CHOI_CHUYEN_KHOAN",
                                $"Minh chứng chuyển khoản PNR {maDatCho} bị từ chối",
                                $"{reasonText} (Người kiểm tra: {tenNV}). Vui lòng tải lại ảnh biên lai trong 15 phút.",
                                $"/Booking/Payment?maDatCho={maDatCho}&maGD={maGiaoDich}",
                                maDatCho,
                                "Cảnh báo",
                                guiEmail: true);
                        }

                        return ("Success", $"Đã từ chối minh chứng {maGiaoDich} và thông báo khách tải lại ảnh.");
                    }
                }
            }
            catch (SqlException ex)
            {
                return ("Error", "Lỗi xử lý duyệt chuyển khoản: " + ex.Message);
            }

            return ("Error", "Giao dịch chưa ghi nhận kết quả yêu cầu.");
        }
    }
}
