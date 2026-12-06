# CHANGELOG — SKYVN AIR (V3 PRODUCTION UPGRADE)

## [V3.0 - Giai đoạn A: WS1 Nền tảng & Bảo mật] - 2026-12-01
### Cơ sở dữ liệu (Migration Idempotent)
- Thêm `Database/Migrations/V3_001_Core_Auth_Notifications_Audit_Assignment_Tax.sql`:
  - Mở rộng `VaiTro` lên 6 vai trò (thêm `5: Quản Lý Vận Hành`, `6: Nhân Viên Sân Bay`).
  - Mở rộng `NhanVien` (`LaTruongNhom`, `SoLanSaiMatKhau`, `KhoaDenLuc`, `LanDangNhapCuoi`, `CaLamViec`) và `KhachHang` (`SoLanSaiMatKhau`, `KhoaDenLuc`, `LanDangNhapCuoi`, `EmailDaXacNhan`, `HangThanhVien`, `TongDiem`, `LyDoKhoa`).
  - Thêm 7 bảng hạ tầng dùng chung: `TokenBaoMat`, `CauHinhHeThong`, `CauHinhThuePhi`, `ThongBao`, `HangDoiEmail`, `NhatKyHeThong`, `PhanCongXuLy`, `LichSuXuLyYeuCau`, `ChungTuXacThuc`.
  - Cập nhật `fn_TinhChiTietGiaVe` đọc thuế phí động từ `CauHinhThuePhi`.

### Bảo mật & Xác thực
- Chuyển sang ASP.NET Core Cookie Authentication (`SkyVNCookieAuth`) + 9 Policy (`KhachHang`, `NhanVien`, `QuanTri`, `ThuNgan`, `BanVe`, `CSKH`, `VanHanh`, `SanBay`, `TruongNhom`).
- Loại bỏ hoàn toàn fallback `"KH00001"` trong `BookingController`; bổ sung chống IDOR (`CanAccessBookingAsync`, `CanAccessTicketAsync`, `CanAccessRequestAsync`) và ghi nhật ký `IDOR_BLOCKED`.
- Khóa tạm tài khoản 15 phút sau 5 lần đăng nhập sai; bổ sung Quên mật khẩu (token 1 lần hạn 30 phút) và Đổi mật khẩu.
- Bắt buộc xác minh Họ tên / SĐT khớp chính xác cho tra cứu PNR công khai + giới hạn 5 lần sai/15 phút/IP.
- Tách `POST /api/payment/webhook` (HMAC + chống replay timestamp + IP allow-list + idempotent).
- Chuyển chuỗi kết nối và `HmacSecret` mẫu sang `appsettings.Development.json`.

### Hạ tầng dùng chung & Refactor
- Tách `BookingController` (~1.586 dòng) sang kiến trúc Services: `BookingService`, `PricingService`, `SeatService`, `PaymentService`, `TicketService`, `RefundService`, `NotificationService`, `EmailQueueService`, `AuditService`, `AssignmentService`, `TimelineService`, `PdfDocumentService`.
- Triển khai `NotificationHub` (`/notificationHub`) + chuông thông báo realtime trên navbar + trang `/ThongBao`.
- Triển khai `EmailSenderBackgroundService` và `SlaMonitorBackgroundService` (quét SLA quá hạn mỗi 60 giây).
- Triển khai xuất PDF A4 tiếng Việt bằng QuestPDF + mã QR xác thực offline (QRCoder) trỏ tới `/Verify/{ma}`.
- Bổ sung trang lỗi toàn cục `/Home/Error` (mã tham chiếu), `/Home/AccessDenied` (403), `/Home/StatusCodeError` (404), `/health`.


## [V3.0 - Giai đoạn B: WS2 Vận hành · WS3 Khuyến mãi/SkyMiles · WS5 Chat Realtime] - 2026-12-01
### Cơ sở dữ liệu
- Thêm `V3_002_WS2_Flights_Operations_FareFamilies.sql`: mở rộng `ChuyenBay` (nhà ga, cổng ra tàu, quầy check-in, giờ thực tế, số phút trễ, lý do), thêm `LichSuTrangThaiChuyenBay`, `GoiGia` (5 gói giá), `SuCoChuyenBay`, `KhachBiAnhHuong`; cập nhật `fn_TinhTienHoanTraHuyVe` & `vw_DanhSachChuyenBayChiTiet`.
- Thêm `V3_003_WS3_Promotions_SkyMiles.sql`: nâng cấp `KhuyenMai` (hạn mức/khách, tuyến, hãng, gói giá), thêm `LichSuDungKhuyenMai`, `DiemThuong`; cập nhật `sp_DatVeMayBay_Batch` và `sp_TuDongHuyDonGiuChoHetHan_Cursor` (hoàn lại lượt dùng mã khi đơn hết hạn 15 phút).
- Thêm `V3_004_WS5_Realtime_Support_Chat.sql`: thêm `PhongChat` (`UNIQUE(MaKH)`), `TinNhanChat`, `MauTraLoiNhanh`, và `sp_GetOrCreatePhongChat` (chống trùng phòng khi mở nhiều tab).

### Tính năng
- **WS2 (`FlightOpsController`, `FlightOperationService`)**: Trang công khai `/TrangThaiChuyenBay`, điều hành chuyến bay `/Admin/VanHanh` (kiểm tra xung đột tàu bay & thời gian quay đầu tối thiểu 45 phút), xử lý sự cố hoãn/hủy `/Admin/SuCo` kèm tự động báo 100% khách bị ảnh hưởng & trang chọn phương án `/ChonPhuongAn/{id}`, quản trị 10 danh mục + tự sinh sơ đồ ghế `/Admin/DanhMuc`.
- **WS3 (`UuDaiController`, `PromotionLoyaltyService`)**: Trang `/UuDai` + tích điểm & đổi voucher SkyMiles 4 hạng (Thành viên, Bạc, Vàng, Bạch Kim), API `/UuDai/KiemTraMa` giải thích chi tiết lý do từng mã đạt/không đạt, quản trị khuyến mãi `/Admin/KhuyenMai`.
- **WS5 (`HoTroController`, `ChatHub`, `ChatService`)**: Widget Chat nổi `_ChatWidget.cshtml` + trang `/HoTro` + Hộp thư CSKH `/Admin/HoTro` (giao phiên tự động, mẫu trả lời nhanh, tiếp quản phiên có ghi audit, đính kèm ảnh, đánh giá hài lòng 1–5★).

## [V3.0 - Giai đoạn C: WS4 Toàn bộ 10 Quy trình Nghiệp vụ Nhân viên] - 2026-12-01
### Cơ sở dữ liệu
- Thêm `V3_005_WS4_Staff_Workflows.sql`: mở rộng `YeuCauHuyDoiVe`, thêm `HoanTien`, `YeuCauSuaThongTin`, `KetCaThuNgan`, cột bán vé quầy trên `PhieuDatCho`, khóa tạm duyệt chuyển khoản trên `GiaoDichThanhToan`, số hóa đơn VAT liên tục (`Filtered Unique Index`) trên `HoaDon`, và cột check-in sân bay trên `VeMayBay`.

### Tính năng (`StaffWorkflowController`, `StaffWorkflowService`, `RefundService`, `_StaffLayout`)
- Quy trình **8 bước Hủy vé & Hoàn tiền** + Đổi chuyến + Leo thang tự động Ban Giám Đốc/Vận hành khi hoàn > 5.000.000đ + Phiếu hoàn tiền PDF có QR.
- Duyệt chuyển khoản thủ công kèm **khóa tạm 10 phút** chống duyệt trùng (`/Admin/ThuNgan`).
- Sửa thông tin hành khách theo luật **Levenshtein ≤ 3 ký tự** (`/Booking/SubmitInfoEdit` → CSKH duyệt).
- Bán vé tại quầy POS (`/Admin/BanVeQuay`) + Phiếu thu tiền mặt PDF; Mở/Chốt/Xác nhận ca thu ngân (`/Admin/KetCa`) + Biên bản bàn giao ca PDF.
- Quản lý Hóa đơn VAT 72h (`/Admin/HoaDonVAT`), Check-in tại quầy sân bay (`/Admin/CheckInQuay`) + Boarding Pass PDF, Quản trị Nhân sự & Khách hàng (`/Admin/NhanSu`, `/Admin/KhachHang`), Hàng đợi **Việc của tôi & Việc của nhóm** (`/Admin/ViecCuaToi`).

## [V3.0 - Giai đoạn D & E: WS6 Trải nghiệm khách · WS7 UI/UX · WS8 Seed & Kiểm thử toàn diện] - 2026-12-01
- Thêm `V3_006_WS6_Customer_Experience.sql` (`HanhKhachLuuSan`, `TheoDoiGia`, `NhacNhoChuyenBayDaGui`) và `V3_007_Seed_V3_RichDemoData.sql` (14 nhân viên đủ 6 vai trò, 70 khách hàng, 37 yêu cầu, 10 sự cố, 9 phòng chat).
- Cập nhật `Database/QL_DatVeMayBay.sql` thành bản dựng mới hoàn chỉnh V3 (45 bảng, 16 SP, 5 Function, 5 View, 3 Trigger).
- Triển khai `TaiKhoanController` (Hồ sơ SkyMiles, Hành khách lưu sẵn, Theo dõi giá, xuất lịch `.ics`, trang Chính sách) và `FlightReminderBackgroundService` (nhắc bay trước 24h & 3h).
- Nâng cấp UI/UX (`site.css`, `Home/Index.cshtml`, `_StaffLayout.cshtml`): Hero ảnh thật, Bản đồ đường bay Việt Nam SVG, Flip-card 6 điểm đến, Dark Mode toàn cục, WCAG focus & `prefers-reduced-motion`.
- Sửa 2 lỗi runtime phát hiện khi kiểm thử live (`ViecCuaToi.cshtml` ép kiểu `double?` cho `AvgRating`; đăng ký font hệ thống Arial Unicode cho QuestPDF 2026.9.2; cấu hình `WebEncoderOptions(UnicodeRanges.All)`).
- Kiểm thử thực tế đạt **22/22 PASS (100%)**, **60/60** ma trận RBAC 6 vai trò, **0 lỗi biên dịch / 0 cảnh báo**, **0 lỗi JS console**, chụp **22 ảnh màn hình thật** và hoàn thiện `docs/BANG_TRA_CUU_QUY_TRINH.md`, `docs/KET_QUA_KIEM_THU.md`, `docs/TEST_DONG_THOI.md`.


## [V4.0 - Cổng đăng nhập thông minh, UX dễ dùng, Hiệu ứng Fade & Ma trận QA 4 trạng thái (WS-A → WS-H)] - 2026-12-01
### Khắc phục dứt điểm 8 lỗi người dùng thực tế (L1–L8)
- **L1 (POST `[Authorize]` chưa đăng nhập gây 404/405):**
  - Thêm `Security/LoginReasonCatalog.cs` (`SanitizeReturnUrl`, `IsPostOnlyPath`, `Resolve`).
  - Cập nhật `Program.cs` (dòng 48–69): `OnRedirectToLogin` tự đổi `returnUrl` về trang GET Referer an toàn kèm `postAction` giải thích lý do.
  - Cập nhật `Controllers/AccountController.cs` (dòng 42–150): khôi phục ngữ cảnh `LoginReason`, lưu/khôi phục giỏ chuyến bay `SkyVN.Draft` qua `POST /Account/SaveBookingDraft`.
- **L2 (Trang Tra cứu PNR vẫn hiện form POST khi chưa đăng nhập):**
  - Thiết kế lại `Views/Booking/Lookup.cshtml` (dòng 1–460): ẩn toàn bộ form POST với khách chưa đăng nhập, thay bằng nút *"Đăng nhập để Đổi / Hủy / Sửa vé"* trỏ về `Login` có `returnUrl` an toàn; tổ chức lại toàn bộ chức năng thành lưới thẻ hành động *"Bạn muốn làm gì?"* + Accordion + tóm tắt quy trình/SLA.
- **L3 (AJAX chuông, chat, đồng bộ tin nhắn, upload ảnh nuốt lỗi 302 HTML im lặng):**
  - Cập nhật `Program.cs` (dòng 24–87): `OnRedirectToLogin` trả `401 JSON (LOGIN_REQUIRED)` và `OnRedirectToAccessDenied` trả `403 JSON (WRONG_ROLE)` cho request AJAX/JSON.
  - Xây dựng `wwwroot/js/site.js` (`skyFetch`, `skyShowAuthModal`, `skyShowToast`, `escapeHtml`) và thay toàn bộ `fetch` + xóa `catch { }` rỗng tại `_Layout.cshtml`, `_StaffLayout.cshtml`, `_ChatWidget.cshtml`, `HoTro/Index.cshtml`, `HoTro/AdminInbox.cshtml`, `Booking/Lookup.cshtml`, `Home/Index.cshtml`.
- **L4 (Nút "Đi tiếp" ở Trang chủ và các nút `disabled` không giải thích lý do):**
  - Cập nhật `Views/Home/Index.cshtml` (dòng 676–685, 932–950): thêm `#btnNextHint` luôn hiển thị lý do khóa và đổi xanh khi sẵn sàng; bổ sung `.sky-disabled-hint` tại `Views/Booking/Lookup.cshtml` và `Views/Booking/MyBookings.cshtml` (dòng 83–90).
- **L5 (Mất chuyến bay đã chọn khi chưa đăng nhập bấm "Đi tiếp"):**
  - Cập nhật `Views/Home/Index.cshtml` (`goToPassengers`) gọi `POST /Account/SaveBookingDraft` lưu cookie `SkyVN.Draft` → `Views/Account/Login.cshtml` hiển thị thẻ tóm tắt chuyến bay đang chọn và tự khôi phục sau khi đăng nhập.
- **L6 (Nhân viên hoặc khách nhận trang "403" chung chung khó hiểu):**
  - Cập nhật `Controllers/HomeController.cs` (`AccessDenied`, `POST /Home/RequestRoleAccess`, dòng 234–290) và `Views/Home/AccessDenied.cshtml`: 3 biến thể thân thiện (Nhân viên vào mục khách, Khách vào mục nhân viên, Nhân viên sai vai trò kèm nút gửi yêu cầu cấp quyền cho Ban Giám Đốc).
- **L7 (Menu ẩn hẳn mục cần đăng nhập & trộn menu khách/nhân viên):**
  - Cập nhật `Views/Shared/_Layout.cshtml`: hiển thị đầy đủ `Chuyến bay của tôi` và `Hỗ trợ` kèm biểu tượng ổ khóa nhỏ cho khách chưa ĐN; tách riêng thanh điều hướng nhân viên (*Về bàn làm việc*); mở hộp thông báo gợi ý ĐN cho chuông khách chưa ĐN; đổi nút chat khách chưa ĐN trong `_ChatWidget.cshtml` thành popup có 4 câu hỏi FAQ trả lời ngay.
- **L8 (Thiếu hiển thị `TempData` thống nhất ở Layout chung):**
  - Tạo `Views/Shared/_Flash.cshtml` nhúng một lần trong `_Layout.cshtml` và `_StaffLayout.cshtml`; xóa **53 khối `TempData` trùng lặp** trên 29 view.

### Giao diện, Hiệu ứng Fade, Bàn làm việc 6 vai trò & Sửa lỗi phát hiện bởi QA (WS-C, WS-E, WS-F, WS-G, WS-H)
- Bổ sung hiệu ứng chuyển trang Fade kiểu PowerPoint (`@view-transition { navigation: auto; }` + fallback `site.js`), thanh tiến trình tải trang, khóa chống bấm đúp form, thanh tiến trình đặt vé 5 bước `_BookingStepper.cshtml` và hoàn thiện tương phản Dark Mode trong `wwwroot/css/site.css`.
- Nâng cấp `StaffWorkflowController.ViecCuaToi` & `Views/StaffWorkflow/ViecCuaToi.cshtml` thành trang chủ công việc ưu tiên riêng cho đủ **6 vai trò** kèm màu SLA (Xanh > 2h / Vàng ≤ 2h / Đỏ quá hạn).
- QA thực thi ma trận 4 trạng thái phát hiện và sửa ngay 3 lỗi thật: sửa `KenhBan` → `KenhDat` trong `StaffWorkflowController.ViecCuaToi` (Role 3), siết `[Authorize(Policy = AuthPolicies.QuanTri)]` cho `AdminController.Dashboard`, siết `[Authorize(Policy = AuthPolicies.VanHanh)]` cho `FlightOpsController.SuCo`.
- Kết quả kiểm chứng sau sửa: **0 lỗi / 0 cảnh báo biên dịch**, **21/21 dòng Ma trận 4 trạng thái (84/84 ô) ĐẠT** (`docs/MA_TRAN_BAM_THU_V4.md`), **22/22 hồi quy E2E + đồng thời ĐẠT**, **0 lỗi JS Console**, cập nhật tại chỗ báo cáo Word `Nhom10_QLDatVeMayBay.docx` (có sao lưu `Nhom10_QLDatVeMayBay_BACKUP_20261201_V4.docx`).
