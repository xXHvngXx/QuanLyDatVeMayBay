> **Cảnh báo:** Tài liệu lịch sử, có thể không còn khớp phiên bản hiện tại, xem bộ tài liệu chính thức tại docs/BAO_VE/ và mục lục docs/README_TAI_LIEU.md.

# BÁO CÁO KẾT QUẢ KIỂM THỬ THỰC TẾ — SKYVN AIR V3

- **Ngày thực hiện:** 01/12/2026
- **Môi trường:** Windows, .NET 8 (`QL_DatVeMayBay`), SQL Server 2022 (Instance `.`, Database `QL_DatVeMayBay`), Google Chrome Headless (CDP)
- **Kết quả biên dịch (`dotnet build --no-restore`):** **0 Error(s), 0 Warning(s)**
- **Kiểm tra JavaScript Console trên toàn bộ 21 màn hình thật:** **0 Page Errors, 0 Console Errors**
- **Kiểm thử tự động E2E + Bảo mật + Đồng thời (`run_e2e_v3.py`):** **22 / 22 PASS (100%)** (bao gồm **60 / 60** ô ma trận phân quyền RBAC 6 vai trò × 10 màn hình)

---

## 1. Thống kê đối tượng CSDL thực tế sau khi chạy đủ 7 Migration (`V3_001` → `V3_007`)

Mỗi file migration đã được kiểm chứng **idempotent** (chạy lặp lại 2 lần liên tiếp không lỗi, không mất dữ liệu):

| Hạng mục CSDL | Số lượng thực tế (SQL Server) |
|---|---:|
| Tổng số bảng (`BASE TABLE`) | **45** |
| Stored Procedures | **16** |
| Functions | **5** |
| Views | **5** |
| Triggers | **3** |
| Vai trò (`VaiTro`) | **6** (Ban Giám Đốc, Thu ngân, Bán vé, CSKH, Quản lý Vận hành, Nhân viên Sân bay) |
| Nhân viên (`NhanVien`) | **14** (đủ 6 vai trò + Trưởng nhóm) |
| Khách hàng (`KhachHang`) | **70** (đủ 4 hạng SkyMiles: Thành viên, Bạc, Vàng, Bạch Kim) |
| Sân bay (`SanBay`) / Tuyến bay (`TuyenBay`) | **23** sân bay / **54** tuyến bay |
| Hãng hàng không (`HangHangKhong`) / Tàu bay (`MayBay`) | **5** hãng / **22** tàu bay |
| Ghế ngồi (`GheNgoi`) / Gói giá (`GoiGia`) | **1.448** ghế / **5** gói giá |
| Chuyến bay (`ChuyenBay`) | **4.787** chuyến |
| Phiếu đặt chỗ (`PhieuDatCho`) / Vé (`VeMayBay`) | **155** phiếu / **210** vé |
| Yêu cầu Hủy/Đổi (`YeuCauHuyDoiVe`) / Sửa TT (`YeuCauSuaThongTin`) | **37** yêu cầu hủy/đổi / **2** yêu cầu sửa thông tin |
| Sự cố chuyến bay (`SuCoChuyenBay`) | **10** sự cố |
| Phòng Chat (`PhongChat` UNIQUE) / Tin nhắn (`TinNhanChat`) | **9** phòng / **17** tin nhắn |
| Nhật ký hệ thống (`NhatKyHeThong`) / Phân công (`PhanCongXuLy`) | **256** bản ghi audit / **29** phân công |
| Chứng từ PDF đã cấp QR xác thực (`ChungTuXacThuc`) | **20** chứng từ |

---

## 2. Bảng kết quả 22 kịch bản kiểm thử E2E, Bảo mật & Đồng thời

| # | Mã kịch bản | Nội dung kiểm thử | Kết quả | Bằng chứng thực tế từ lần chạy |
|---|---|---|---|---|
| 1 | `V3_01_HealthCheck` | Health check `/health` kết nối SQL Server | **PASS** | `HTTP 200`, `"status": "Healthy"` |
| 2 | `T1_HomeAndImagery_V3` | Trang chủ 1 chiều/Khứ hồi, không có Nhiều chặng, Bản đồ SVG, Flip-card, ảnh thật `DLI.jpg` | **PASS** | `Home=200`, `DLI.jpg=200 (17.844 B)` |
| 3 | `T2_LowestPriceCalendarAPI` | API lịch giá rẻ nhất theo tháng `/Home/GiaTheoThang` (12/2026) | **PASS** | Trả về đủ `31 ngày`, đánh dấu `7 ngày rẻ nhất` |
| 4 | `T3_SearchAndTransit` | Tìm chuyến bay & nối chuyến (`PQC → HPH` qua `SGN/HAN`) | **PASS** | `HTTP 200`, trả về hành trình nối chuyến |
| 5 | `SEC_01_NoKH00001Fallback` | Sửa lỗ hổng #1: Chặn khách chưa đăng nhập vào `MyBookings` / `Passengers` / `Admin` | **PASS** | Tất cả trả `302 → /Account/Login` (không còn fallback `KH00001`) |
| 6 | `SEC_02_LookupRequiresVerify` | Sửa lỗ hổng #2: Tra cứu PNR công khai bắt buộc khớp chính xác Họ tên/SĐT | **PASS** | `HTTP 200`, chặn hiển thị hồ sơ `PNR00001` khi thiếu thông tin xác minh |
| 7 | `SEC_03_AntiIDOR` | Chống IDOR: `KH00003` truy cập Hóa đơn, E-Ticket PDF, file `.ics` của `KH00001` | **PASS** | Cả 3 endpoint đều chặn (`302 → /Home/AccessDenied` trả `HTTP 403`) |
| 8 | `SEC_04_RBAC_6Roles_Matrix` | Ma trận phân quyền **6 vai trò × 10 màn hình nội bộ** | **PASS** | **60/60 ô** khớp tuyệt đối (`200` đúng quyền / `403` sai quyền) |
| 9 | `SEC_05_BruteForceLockout` | Khóa tạm tài khoản 15 phút sau 5 lần nhập sai mật khẩu | **PASS** | Lần 5 báo khóa tạm 15 phút; lần 6 nhập đúng mật khẩu vẫn bị chặn |
| 10 | `SEC_06_ForgotPasswordToken` | Quên mật khẩu tạo token hết hạn 30 phút (`TokenBaoMat`) + xếp `HangDoiEmail` | **PASS** | `HTTP 200`, bản ghi token hợp lệ ghi vào `TokenBaoMat` |
| 11 | `WS1_PDF_ETicket_And_QRVerify` | Xuất Vé điện tử PDF (QuestPDF Arial Unicode + QRCoder) và xác thực `/Verify/{ma}` | **PASS** | `PDF=200 (96.539 B)`, mã `DOC-2612011147-5B478A58`, `/Verify` trả `200` |
| 12 | `WS1_WebhookAntiReplay` | Endpoint `/api/payment/webhook` tách khỏi CSRF, chặn replay quá 5 phút | **PASS** | Request timestamp quá hạn 900s bị từ chối `HTTP 401` |
| 13 | `T4_Concurrency_5Threads_SameSeat` | Kiểm thử đồng thời **5 luồng song song tranh đúng 1 ghế** (`VN510-261211`, ghế `976`) | **PASS** | **Đúng 1/5 thắng** (`PNR2612015357`), 4/5 từ chối sạch, `DBActiveTickets=1` |
| 14 | `WS2_FlightOps_ConflictAndStatus` | Trạng thái chuyến bay công khai + Chặn xung đột tàu bay quay đầu <45p + Sự cố & 10 Danh mục | **PASS** | `Status=200`, `SuCo=200`, `DanhMuc=200`, phát hiện xung đột tàu `VN-A888` |
| 15 | `WS3_UuDai_VoucherEval` | Trang `/UuDai` SkyMiles + API `/UuDai/KiemTraMa` đánh giá chi tiết từng mã | **PASS** | `HTTP 200`, đánh giá đủ `13` mã khuyến mãi kèm lý do đạt/không đạt |
| 16 | `WS5_ChatIsolationAndConcurrency` | Chat UNIQUE 1 phòng/khách, chống IDOR phòng khác, 2 tab mở đồng thời không trùng phòng | **PASS** | `KH1Room=1`, `KH2Room=3`, `IDOR=403/AccessDenied`, `2TabsConcurrent: 9 == 9` |
| 17 | `WS4_Full8Step_CancelRefund` | Quy trình 8 bước hoàn chỉnh: KH gửi hủy → CSKH nhận & duyệt → Thu ngân chi hoàn → In Phiếu PDF | **PASS** | `PNR2612018975`, `YC #37`, `HT #7`, `Disburse=True`, `PDF=97.660 B` |
| 18 | `WS4_CounterSale_And_AirportBoardingPass` | Bán vé quầy POS + Phiếu thu PDF + Check-in sân bay + Boarding Pass PDF | **PASS** | `PNR2612018672`, `CashReceiptPDF=94.804 B`, `BoardingPassPDF=91.757 B` |
| 19 | `WS4_CashierShift_HandoverPDF` | Mở ca → Chốt ca → Ban Giám Đốc xác nhận → Biên bản bàn giao ca PDF | **PASS** | `MaKetCa=#2`, `ShiftPDF=200 (93.404 B)` |
| 20 | `WS4_InfoEdit_LevenshteinRule` | Sửa tên hành khách: chặn >3 ký tự (chống sang tên), cho phép ≤3 ký tự vào hàng đợi CSKH | **PASS** | Vé `PNR2611249991-01`: `>3charsBlocked=True`, `<=3charsAccepted=True` |
| 21 | `WS6_Profile_ICS_Notifications_Policy` | Hồ sơ SkyMiles (`/TaiKhoan`) + Xuất lịch `.ics` + Thông báo (`/ThongBao`) + Chính sách | **PASS** | `TaiKhoan=200`, `ICS=427 B (BEGIN:VCALENDAR)`, `ThongBao=200`, `ChinhSach=200` |
| 22 | `WS1_AuditLog_And_EmailQueue` | Nhật ký thao tác hệ thống (`/Admin/AuditLog`) & Hàng đợi Email (`/Admin/EmailQueue`) | **PASS** | `AuditLog=200`, `EmailQueue=200` |

---

## 3. Ma trận kiểm thử phân quyền 6 vai trò × 10 màn hình (60/60 PASS)

| Màn hình / Endpoint | Ban Giám Đốc (1) | Thu ngân (2) | Bán vé (3) | CSKH (4) | Vận hành (5) | Sân bay (6) |
|---|:---:|:---:|:---:|:---:|:---:|:---:|
| `/Admin/ViecCuaToi` | 200 | 200 | 200 | 200 | 200 | 200 |
| `/Admin/NhanSu` | 200 | 403 | 403 | 403 | 403 | 403 |
| `/Admin/AuditLog` | 200 | 403 | 403 | 403 | 403 | 403 |
| `/Admin/ThuNgan` | 200 | 200 | 403 | 403 | 403 | 403 |
| `/Admin/KetCa` | 200 | 200 | 403 | 403 | 403 | 403 |
| `/Admin/BanVeQuay` | 200 | 403 | 200 | 403 | 403 | 403 |
| `/Admin/YeuCau` | 200 | 403 | 403 | 200 | 403 | 403 |
| `/Admin/HoTro` | 200 | 403 | 403 | 200 | 403 | 403 |
| `/Admin/VanHanh` | 200 | 403 | 403 | 403 | 200 | 403 |
| `/Admin/CheckInQuay` | 200 | 403 | 403 | 403 | 403 | 200 |

---

## 4. Bộ 22 ảnh chụp màn hình thật (`docs/screenshots/`)

- **Khách hàng (Desktop 1920×1080, Dark Mode & Mobile 390×844):**
  - `01_home_desktop_light.png`, `01b_home_full_map_cards.png`, `02_home_desktop_dark.png`, `03_home_mobile_390.png`
  - `04_search_flights_results.png`, `05_live_flight_status.png`, `06_customer_my_bookings.png`, `07_customer_uudai_skymiles.png`, `08_customer_profile_skymiles.png`, `09_customer_realtime_chat.png`
- **Nhân viên nội bộ (đủ 6 vai trò trên `_StaffLayout`):**
  - Ban Giám Đốc: `10_admin_dashboard_kpi.png`, `11_admin_audit_log.png`
  - CSKH: `12_staff_viec_cua_toi_sla.png`, `13_cskh_yeu_cau_queue.png`, `13b_cskh_chitiet_yeucau_timeline.png`, `14_cskh_chat_inbox.png`
  - Thu ngân: `15_thungan_transfers_refunds.png`, `16_thungan_ket_ca.png`
  - Bán vé quầy POS: `17_banve_pos_counter.png`
  - Quản lý Vận hành: `18_vanhanh_flight_ops.png`, `19_vanhanh_incidents.png`
  - Nhân viên Sân bay: `20_sanbay_checkin_counter.png`
