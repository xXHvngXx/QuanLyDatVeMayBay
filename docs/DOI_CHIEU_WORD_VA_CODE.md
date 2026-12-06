> **Cảnh báo:** Tài liệu lịch sử, có thể không còn khớp phiên bản hiện tại, xem bộ tài liệu chính thức tại docs/BAO_VE/ và mục lục docs/README_TAI_LIEU.md.

# BẢNG ĐỐI CHIẾU BÁO CÁO WORD (`Nhom10_QLDatVeMayBay.docx`) VÀ MÃ NGUỒN SKYVN AIR V3

- **Tệp báo cáo chính:** `D:\Phân tích thiết kế hệ thống thông tin\Đồ án Quản lý đặt vé máy bay\Nhom10_QLDatVeMayBay.docx`
- **Bản sao lưu gốc trước nâng cấp:** `D:\Phân tích thiết kế hệ thống thông tin\Đồ án Quản lý đặt vé máy bay\Nhom10_QLDatVeMayBay_BACKUP_20261201.docx`
- **Ngày đồng bộ:** 01/12/2026

| Chương / Mục trong Word | Nội dung đã cập nhật / bổ sung | Tệp mã nguồn / SQL / Tài liệu đối ứng | Trạng thái khớp |
|---|---|---|---|
| **Chương 1 & 2** (Cập nhật đồng bộ) | Sửa tham chiếu cũ `Crystal Reports` → `Chart.js & QuestPDF`; cập nhật ánh xạ từ `17 bảng` → `45 bảng thực thể V3`. Giữ nguyên bìa, lời cảm ơn, phân công, 11 BUC, 20 UC và 36 hình gốc. | `QL_DatVeMayBay/Database/QL_DatVeMayBay.sql`, `Views/Admin/Dashboard.cshtml`, `Services/PdfDocumentService.cs` | **100% khớp** |
| **Chương 3 — Mục 3.1** (Kiến trúc & 6 Vai trò) | Kiến trúc phân tầng V3 (**Hình 3.1**) và bảng phân quyền 6 vai trò × 9 Policy (**Bảng 3.1**). | `Program.cs`, `Security/AuthPolicies.cs`, `Views/Shared/_StaffLayout.cshtml` | **100% khớp** |
| **Chương 3 — Mục 3.2** (Thiết kế CSDL 45 bảng) | Sơ đồ ERD V3 45 bảng chia 6 cụm (**Hình 3.2**), Từ điển dữ liệu kèm số dòng thực đo (**Bảng 3.2**), danh mục 7 migration idempotent `V3_001 → V3_007` (**Bảng 3.3**) và thống nhất thuế phí 220.000đ/550.000đ. | `QL_DatVeMayBay/Database/Migrations/V3_001..V3_007`, `QL_DatVeMayBay/Database/QL_DatVeMayBay.sql` | **100% khớp** |
| **Chương 3 — Mục 3.3** (Sơ đồ lớp mức thiết kế) | Sơ đồ lớp V3 (**Hình 3.3**) phản ánh refactor `BookingController` sang 16 Service, 3 SignalR Hub và 4 Background Service. | `Controllers/*.cs`, `Services/*.cs`, `Hubs/*.cs` | **100% khớp** |
| **Chương 3 — Mục 3.4** (Thiết kế chi tiết chức năng & Bảo mật) | Xóa hoàn toàn phần mẫu thừa (*Mượn sách / Trả sách*); thay bằng Sơ đồ tuần tự Đặt vé `SERIALIZABLE` + Webhook HMAC (**Hình 3.4**), Swimlane Hủy vé 8 bước (**Hình 3.5**), Xử lý sự cố & Chat Realtime (**Hình 3.6**) và thiết kế Anti-IDOR / QR `/Verify/{ma}`. | `Services/BookingService.cs`, `Services/RefundService.cs`, `Services/StaffWorkflowService.cs`, `Services/FlightOperationService.cs`, `Services/ChatService.cs`, `Controllers/VerifyController.cs` | **100% khớp** |
| **Chương 4 — Mục 4.1 → 4.3** (Cài đặt & 20 Ảnh giao diện thật) | Trình bày công nghệ .NET 8 / SQL Server 2022 / QuestPDF + chèn **20 ảnh chụp màn hình thật** từ Chrome (Desktop 1920×1080, Dark Mode, Mobile 390×844, khách hàng và đủ 6 vai trò nhân viên: **Hình 4.1 → Hình 4.20**). | `docs/screenshots/01_home_desktop_light.png` → `20_sanbay_checkin_counter.png` | **100% khớp** |
| **Chương 4 — Mục 4.4** (Kết quả kiểm thử thực tế) | **Bảng 4.1** (22/22 kịch bản E2E PASS), **Bảng 4.2** (Ma trận RBAC 60/60 PASS) và kết quả kiểm thử đồng thời 5 luồng tranh 1 ghế (`VN510-261211`, ghế `976` → 1/5 thắng). | `docs/KET_QUA_KIEM_THU.md`, `docs/TEST_DONG_THOI.md` | **100% khớp** |
| **Chương 5 & Tài liệu tham khảo** | Đánh giá hoàn thành 15/15 lỗ hổng, đối chiếu 5 câu hỏi hội đồng, hướng phát triển và 8 tài liệu tham khảo chuẩn học thuật. | `CHANGELOG.md`, `docs/QUYET_DINH_THIET_KE.md` | **100% khớp** |
| **Phụ lục A & B** | **Bảng A.1** tra cứu đủ 10 quy trình nghiệp vụ theo 5 câu hỏi hội đồng và **Bảng B.1** hướng dẫn cài đặt + tài khoản demo 6 vai trò. | `docs/BANG_TRA_CUU_QUY_TRINH.md`, `README.md` | **100% khớp** |

> **Lưu ý khi mở file Word trên Microsoft Word:** Báo cáo đã được thiết lập cờ `w:updateFields="true"` trong `word/settings.xml`. Khi mở bằng Microsoft Word lần đầu, bấm **Yes** (hoặc nhấn `Ctrl+A` → `F9` → *Update entire table*) để Word tự động cập nhật lại toàn bộ số trang Mục lục, Danh mục Hình vẽ và Danh mục Bảng biểu.


---

## Cập nhật đối chiếu phiên bản V4 (WS-A → WS-H — 01/12/2026)

- **Bản sao lưu trước đợt cập nhật V4:** `Nhom10_QLDatVeMayBay_BACKUP_20261201_V4.docx`

| Mục bổ sung trong Word | Nội dung thực tế đã chèn tại chỗ | Tệp mã nguồn / Tài liệu đối ứng |
|---|---|---|
| **Chương 4 — Mục 4.5** | Cổng đăng nhập thông minh (`LoginReasonCatalog`, `SkyVN.Draft`), 401/403 JSON cho AJAX, `AccessDenied` 3 biến thể + gửi yêu cầu cấp quyền, thiết kế lại Tra cứu vé dạng thẻ hành động, `_Flash.cshtml`, hiệu ứng chuyển trang Fade, trang chủ ưu tiên 6 vai trò và kết quả Ma trận 4 trạng thái (21/21 dòng ĐẠT). | `Program.cs`, `Security/LoginReasonCatalog.cs`, `Controllers/AccountController.cs`, `Controllers/HomeController.cs`, `Views/Booking/Lookup.cshtml`, `Views/StaffWorkflow/ViecCuaToi.cshtml`, `wwwroot/js/site.js`, `wwwroot/css/site.css`, `docs/MA_TRAN_BAM_THU_V4.md` |
| **Hình 4.21 → Hình 4.25** | 5 ảnh chụp màn hình thật của phiên bản V4 (`22_v4_login_with_reason_and_draft.png` → `27_v4_staff_viec_cua_toi_sanbay.png`), kiểm chứng 0 lỗi JS Console. | `docs/screenshots/21_v4..27_v4*.png` |

### Danh sách mục "Cần nhóm quyết định" trước ngày in nộp báo cáo
1. **Cập nhật Mục lục & Danh mục Hình/Bảng bằng Microsoft Word:** Do máy chạy lệnh không khởi chạy được COM Word (`TYPE_E_CANTLOADLIBRARY`), báo cáo đã bật cờ `w:updateFields="true"`. Nhóm cần mở file trên Microsoft Word, chọn **Yes** (hoặc `Ctrl+A` → `F9`) rồi kiểm tra lại ngắt trang trước khi xuất bản in/PDF nộp hội đồng.
2. **Phạm vi cổng thanh toán & Email khi bảo vệ:** Báo cáo hiện mô tả trung thực đang dùng `SandboxPaymentGateway` (có kiểm chứng webhook HMAC) và `HangDoiEmail` (Outbox DB). Nếu nhóm muốn trình diễn gửi email thật qua Gmail App Password khi bảo vệ, cần cấu hình `Smtp:*` qua `dotnet user-secrets` và bổ sung chú thích ngắn ở Mục 4.4.

---

## Cập nhật đối chiếu số liệu thật sau đợt dọn Backend (Codex) & Frontend (Gemini) — 06/12/2026

> **Chi tiết sai khác và bảng ánh xạ 23 lớp phân tích → 46 bảng CSDL xem tại [`docs/WORD_CODE_DELTA.md`](WORD_CODE_DELTA.md).**

| Hạng mục đối chiếu | Số liệu cũ trong bảng V3/V4 ở trên | Số liệu thực tế trong mã nguồn (06/12/2026) | Ghi chú đồng bộ Word |
|---|---|---|---|
| **Tổng số đối tượng SQL (`QL_DatVeMayBay.sql`)** | 45 bảng (chương 3 V3) | **46 bảng, 2 Table Type, 6 View, 5 Function, 6 Trigger, 16 Stored Procedure** | Cần cập nhật số bảng 45 → **46** (thêm `KhieuNai` và xóa 4 SP / 2 Function thừa ở lượt C4). |
| **Phí đổi chuyến (`PHI_DOI_VE`)** | Theo gói giá / 350.000đ cũ | **150.000đ cố định** mọi hạng + chênh lệch giá, chỉ đổi khi còn **≥ 24h** | Khớp Word sau lượt C5; cần cập nhật ảnh minh họa/số liệu nếu có ghi mức 350.000đ cũ. |
| **Hoàn vé (UC18)** | Word còn ghi chú cũ *"SQL gộp 0 < Δt ≤ 72h về 50%"* | Code chạy đúng **80% (≥72h) / 50% (24h–<72h) / 0% (<24h)** | Cần bỏ ghi chú sai trong UC18 bản Word. |
| **Điều hướng & phân quyền Staff** | Menu phẳng dài, mọi role về `/Admin/ViecCuaToi` | 4 nhóm menu (*Công việc, Bán hàng & Tiền, Vận hành, Hệ thống*), Admin thu gọn được; trang đích sau đăng nhập theo từng role (`/Admin/ThuNgan`, `/Admin/BanVeQuay`, `/Admin/YeuCau`, `/Admin/VanHanh`, `/Admin/CheckInQuay`, `/Admin/Dashboard`). | Cập nhật mô tả màn hình & chụp lại ảnh nếu muốn đồng bộ giao diện mới. |
| **Cấu trúc giao diện Trang chủ & Tra cứu vé** | `Home/Index.cshtml` (~1082 dòng), `Lookup.cshtml` (~741 dòng) chứa script/style inline | Tách thành partial theo khối + `wwwroot/js/home.js`, `wwwroot/js/lookup.js` + dùng chung `_PageHeader`, `_FilterBar`, `_EmptyState`, `_Pager`. Dropdown *Thao tác* trên từng vé, ẩn hoàn toàn thao tác cho vé đã khởi hành ở cả `Lookup` và `MyBookings`. | Phản ánh gọn kiến trúc frontend ở Chương 4. |
| **Sân bay quốc tế trong CSDL** | Word ghi *"chỉ nội địa"* | `SanBay` có **20 nội địa + 3 quốc tế** (`BKK`, `SIN`, `ICN`); trang chủ chỉ hiển thị 20 sân bay nội địa. | Bổ sung chú thích định hướng mở rộng hoặc quyết định xóa 3 sân bay quốc tế khỏi seed. |
