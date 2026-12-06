using Microsoft.AspNetCore.WebUtilities;

namespace QL_DatVeMayBay.Security
{
    public sealed class LoginReasonInfo
    {
        public string ActionPhrase { get; init; } = "tiếp tục thao tác";
        public string Benefit { get; init; } = "Đăng nhập để lưu lịch sử đặt chỗ, tích lũy điểm SkyMiles và theo dõi trạng thái xử lý yêu cầu của bạn.";
        public bool PreferStaff { get; init; }
        public bool IsPostOnly { get; init; }
        public string SafeFallbackUrl { get; init; } = "/";
    }

    public static class LoginReasonCatalog
    {
        private static readonly HashSet<string> PostOnlyPaths = new(StringComparer.OrdinalIgnoreCase)
        {
            "/Booking/CancelTicket",
            "/Booking/RescheduleTicket",
            "/Booking/ChangeSeatAfterBooking",
            "/Booking/BuyAddonAfterBooking",
            "/Booking/RequestVatInvoice",
            "/Booking/SubmitInfoEdit",
            "/Booking/WithdrawRequest",
            "/Booking/RateRequest",
            "/Booking/SubmitReview",
            "/Booking/CreateBooking",
            "/Payment/UploadTransferProof",
            "/CheckIn/Process"
        };

        public static bool IsPostOnlyPath(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            string path = url.Split('?')[0].TrimEnd('/');
            return PostOnlyPaths.Contains(path);
        }

        public static string SanitizeReturnUrl(string? returnUrl, string? referer, string currentHost)
        {
            if (string.IsNullOrWhiteSpace(returnUrl)) return "";

            if (!IsPostOnlyPath(returnUrl))
                return returnUrl;

            // Nếu returnUrl trỏ vào action chỉ nhận POST → chuyển sang trang GET trước đó cùng domain
            if (!string.IsNullOrWhiteSpace(referer) && Uri.TryCreate(referer, UriKind.Absolute, out var refUri))
            {
                if (string.Equals(refUri.Authority, currentHost, StringComparison.OrdinalIgnoreCase))
                {
                    string localRef = refUri.PathAndQuery;
                    if (!IsPostOnlyPath(localRef) && !localRef.StartsWith("/Account/Login", StringComparison.OrdinalIgnoreCase))
                        return localRef;
                }
            }

            // Fallback an toàn theo loại action
            string path = returnUrl.Split('?')[0];
            if (path.Contains("Booking/", StringComparison.OrdinalIgnoreCase))
                return "/Booking/Lookup";
            if (path.Contains("CheckIn/", StringComparison.OrdinalIgnoreCase))
                return "/CheckIn";
            return "/";
        }

        public static LoginReasonInfo? Resolve(string? rawTarget)
        {
            if (string.IsNullOrWhiteSpace(rawTarget)) return null;
            string path = rawTarget.Split('?')[0].ToLowerInvariant();

            if (path.StartsWith("/admin"))
            {
                return new LoginReasonInfo
                {
                    ActionPhrase = "truy cập bàn làm việc nhân viên SkyVN Air",
                    Benefit = "Vui lòng chọn đối tượng Nhân viên / Quản trị Đại lý và đăng nhập bằng tài khoản được cấp.",
                    PreferStaff = true,
                    SafeFallbackUrl = "/Admin/ViecCuaToi"
                };
            }
            if (path.Contains("/booking/passengers") || path.Contains("/booking/selectseat") || path.Contains("/booking/createbooking"))
            {
                return new LoginReasonInfo
                {
                    ActionPhrase = "tiếp tục đặt vé máy bay",
                    Benefit = "Thông tin chuyến bay bạn vừa chọn vẫn được giữ nguyên. Đăng nhập để nhập hành khách, chọn ghế và tích lũy điểm SkyMiles.",
                    SafeFallbackUrl = "/"
                };
            }
            if (path.Contains("/booking/cancelticket"))
            {
                return new LoginReasonInfo
                {
                    ActionPhrase = "gửi yêu cầu hủy vé và hoàn tiền",
                    Benefit = "Đăng nhập giúp xác thực chủ vé, theo dõi tiến trình CSKH/Thu ngân xử lý và tải Phiếu hoàn tiền có mã QR.",
                    IsPostOnly = true,
                    SafeFallbackUrl = "/Booking/Lookup"
                };
            }
            if (path.Contains("/booking/rescheduleticket"))
            {
                return new LoginReasonInfo
                {
                    ActionPhrase = "gửi yêu cầu đổi chuyến bay",
                    Benefit = "Đăng nhập để xác nhận chủ sở hữu vé và nhận thông báo kết quả đổi chuyến tức thì.",
                    IsPostOnly = true,
                    SafeFallbackUrl = "/Booking/Lookup"
                };
            }
            if (path.Contains("/booking/changeseatafterbooking"))
            {
                return new LoginReasonInfo
                {
                    ActionPhrase = "đổi ghế ngồi trên chuyến bay",
                    Benefit = "Đăng nhập để đảm bảo chỉ chủ vé mới có thể thay đổi vị trí ghế ngồi.",
                    IsPostOnly = true,
                    SafeFallbackUrl = "/Booking/Lookup"
                };
            }
            if (path.Contains("/booking/buyaddonafterbooking"))
            {
                return new LoginReasonInfo
                {
                    ActionPhrase = "mua thêm hành lý hoặc suất ăn",
                    Benefit = "Đăng nhập để gắn dịch vụ bổ sung vào hồ sơ đặt chỗ và cập nhật hóa đơn điện tử.",
                    IsPostOnly = true,
                    SafeFallbackUrl = "/Booking/Lookup"
                };
            }
            if (path.Contains("/booking/requestvatinvoice") || path.Contains("/booking/invoice"))
            {
                return new LoginReasonInfo
                {
                    ActionPhrase = "xem hoặc yêu cầu xuất hóa đơn VAT",
                    Benefit = "Hóa đơn và mã số thuế là thông tin riêng tư, chỉ hiển thị sau khi đăng nhập tài khoản đặt vé.",
                    IsPostOnly = path.Contains("requestvatinvoice"),
                    SafeFallbackUrl = "/Booking/Lookup"
                };
            }
            if (path.Contains("/booking/submitinfoedit") || path.Contains("/booking/withdrawrequest") || path.Contains("/booking/raterequest"))
            {
                return new LoginReasonInfo
                {
                    ActionPhrase = "gửi hoặc cập nhật yêu cầu hỗ trợ vé",
                    Benefit = "Đăng nhập để gửi yêu cầu sửa thông tin hành khách tới CSKH và theo dõi kết quả xử lý.",
                    IsPostOnly = true,
                    SafeFallbackUrl = "/Booking/Lookup"
                };
            }
            if (path.Contains("/booking/mybookings"))
            {
                return new LoginReasonInfo
                {
                    ActionPhrase = "xem danh sách chuyến bay của bạn",
                    Benefit = "Đăng nhập để xem toàn bộ lịch sử đặt vé, tải vé điện tử PDF và xuất lịch bay (.ics).",
                    SafeFallbackUrl = "/Booking/MyBookings"
                };
            }
            if (path.StartsWith("/hotro"))
            {
                return new LoginReasonInfo
                {
                    ActionPhrase = "nhắn tin trực tiếp với nhân viên CSKH",
                    Benefit = "Mỗi tài khoản có một phòng hỗ trợ riêng được lưu lịch sử đầy đủ để nhân viên theo dõi xuyên suốt.",
                    SafeFallbackUrl = "/HoTro"
                };
            }
            if (path.StartsWith("/taikhoan"))
            {
                return new LoginReasonInfo
                {
                    ActionPhrase = "xem hồ sơ cá nhân và điểm SkyMiles",
                    Benefit = "Quản lý danh bạ hành khách hay đi cùng, theo dõi giá vé và đổi điểm thưởng SkyMiles.",
                    SafeFallbackUrl = "/TaiKhoan"
                };
            }
            if (path.StartsWith("/thongbao"))
            {
                return new LoginReasonInfo
                {
                    ActionPhrase = "xem hộp thư thông báo của bạn",
                    Benefit = "Nhận thông báo tức thì về trạng thái thanh toán, giờ bay thay đổi và kết quả xử lý yêu cầu.",
                    SafeFallbackUrl = "/ThongBao"
                };
            }
            if (path.StartsWith("/chonphuongan"))
            {
                return new LoginReasonInfo
                {
                    ActionPhrase = "chọn phương án xử lý khi chuyến bay thay đổi",
                    Benefit = "Đăng nhập bằng tài khoản đặt vé để chọn đổi chuyến miễn phí hoặc hoàn tiền 100%.",
                    SafeFallbackUrl = "/Booking/MyBookings"
                };
            }
            if (path.Contains("/checkin/boardingpasspdf") || path.Contains("/booking/exporteticketpdf"))
            {
                return new LoginReasonInfo
                {
                    ActionPhrase = "tải chứng từ vé điện tử / thẻ lên máy bay",
                    Benefit = "Đăng nhập bằng tài khoản đặt vé để tải tệp PDF có mã QR xác thực.",
                    SafeFallbackUrl = "/Booking/Lookup"
                };
            }

            return new LoginReasonInfo
            {
                ActionPhrase = "tiếp tục chức năng bạn vừa chọn",
                Benefit = "Đăng nhập để bảo vệ thông tin đặt chỗ, tích lũy SkyMiles và quay lại đúng trang bạn đang thao tác."
            };
        }

        public static Dictionary<string, string>? ExtractTripSummaryFromReturnUrl(string? returnUrl)
        {
            if (string.IsNullOrWhiteSpace(returnUrl) || !returnUrl.Contains("/Booking/Passengers", StringComparison.OrdinalIgnoreCase))
                return null;
            int qIdx = returnUrl.IndexOf('?');
            if (qIdx < 0) return null;
            var q = QueryHelpers.ParseQuery(returnUrl[qIdx..]);
            string cbDi = q.TryGetValue("maChuyenBayDi", out var vDi) ? vDi.ToString() : "";
            if (string.IsNullOrWhiteSpace(cbDi)) return null;

            return new Dictionary<string, string>
            {
                ["MaChuyenBayDi"] = cbDi,
                ["HangGheDi"] = q.TryGetValue("hangGheDi", out var hgDi) ? hgDi.ToString() : "ECO",
                ["MaChuyenBayVe"] = q.TryGetValue("maChuyenBayVe", out var vVe) ? vVe.ToString() : "",
                ["HangGheVe"] = q.TryGetValue("hangGheVe", out var hgVe) ? hgVe.ToString() : "",
                ["NguoiLon"] = q.TryGetValue("nguoiLon", out var nl) ? nl.ToString() : "1",
                ["TreEm"] = q.TryGetValue("treEm", out var te) ? te.ToString() : "0",
                ["EmBe"] = q.TryGetValue("emBe", out var eb) ? eb.ToString() : "0",
                ["MaKM"] = q.TryGetValue("maKM", out var km) ? km.ToString() : ""
            };
        }

        public static string ResolveRequiredRolesForPath(string? returnUrl)
        {
            string p = (returnUrl ?? "").Split('?')[0].ToLowerInvariant();
            if (p.StartsWith("/admin/thungan") || p.StartsWith("/admin/ketca") || p.StartsWith("/admin/hoadonvat") || p.StartsWith("/admin/revenuereport"))
                return "Ban Giám Đốc, Nhân viên Thu ngân";
            if (p.StartsWith("/admin/banvequay"))
                return "Ban Giám Đốc, Nhân viên Bán vé";
            if (p.StartsWith("/admin/yeucau") || p.StartsWith("/admin/hotro"))
                return "Ban Giám Đốc, Nhân viên CSKH";
            if (p.StartsWith("/admin/vanhanh") || p.StartsWith("/admin/suco") || p.StartsWith("/admin/danhmuc"))
                return "Ban Giám Đốc, Quản lý Vận hành";
            if (p.StartsWith("/admin/checkinquay"))
                return "Ban Giám Đốc, Nhân viên Sân bay";
            if (p.StartsWith("/admin/nhansu") || p.StartsWith("/admin/khachhang") || p.StartsWith("/admin/auditlog") || p.StartsWith("/admin/emailqueue") || p.StartsWith("/admin/dashboard") || p.StartsWith("/admin/khuyenmai"))
                return "Ban Giám Đốc (Quản trị hệ thống)";
            return "Bộ phận nghiệp vụ được phân quyền";
        }
    }
}
