<img src="docs/skyvn_banner.svg" alt="SkyVN Air" width="100%" />

Xem [phạm vi hiện tại, nâng cấp SQL và cấu hình VietQR tự động](docs/SIMPLIFIED_BOOKING.md).

# Hệ Thống Quản Lý Đặt Vé Máy Bay Nội Địa Việt Nam — SkyVN Air V4 (`QL_DatVeMayBay`)

Đồ án môn **Phân tích Thiết kế Hệ thống Thông tin (PTTK HTTT) — Nhóm 10 (HUIT)** xây dựng trên nền tảng **ASP.NET Core MVC (.NET 8) + SQL Server (ADO.NET / Stored Procedures) + SignalR + QuestPDF + QRCoder**.

Bản V4 dùng để trình diễn và kiểm thử đồ án với sáu vai trò nhân viên. Thanh toán trực tuyến gồm đối soát VietQR, VNPay và MoMo mô phỏng trong Development. Chứng từ GTGT dùng dữ liệu và thuế suất mô phỏng.

---

## 1. Hướng dẫn cài đặt & chạy nhanh

### Yêu cầu môi trường
- .NET 8 SDK
- SQL Server 2019 / 2022 (hoặc SQL Express) + `sqlcmd` / SSMS

### Bước 1: Khởi tạo cơ sở dữ liệu
Thư mục `QL_DatVeMayBay\Database` gồm:
- **`QL_DatVeMayBay.sql`**: file chính (toàn bộ 45 bảng, 2 table type, 6 view, 5 function, 6 trigger, 14 stored procedure, dữ liệu gốc và đã bật sẵn `READ_COMMITTED_SNAPSHOT ON`).
- **`Patch_01_Snapshot.sql`** *(idempotent)*: chỉ bật `READ_COMMITTED_SNAPSHOT ON` cho máy đã tạo CSDL từ bản cũ trước đó (không đổi bất kỳ bảng/cột/SP nào, chạy lại nhiều lần an toàn).
- **`Patch_02_HoanVe72h.sql`** *(idempotent)*: cập nhật hàm `dbo.fn_TinhTienHoanTaiThoiDiem` (`CREATE OR ALTER FUNCTION`) cho máy đã có CSDL để mốc đúng 72 giờ hoàn 80% (`>= 72h`).
- **`Seed_DemoBoSung.sql`** *(tùy chọn)*: thêm dữ liệu mẫu 6 tháng doanh thu, đơn hủy 1 phần, chuyến hãng hủy, yêu cầu sửa thông tin — chạy nhiều lần không trùng.

Mở `QL_DatVeMayBay\Database\QL_DatVeMayBay.sql` bằng **SSMS** và bấm **Execute (F5)** (hoặc chạy `Patch_01_Snapshot.sql` + `Patch_02_HoanVe72h.sql` nếu CSDL đã tồn tại), hoặc chạy PowerShell:
  ```powershell
  sqlcmd -S "." -E -C -I -b -f 65001 -i "QL_DatVeMayBay\Database\QL_DatVeMayBay.sql"
  sqlcmd -S "." -E -C -I -b -f 65001 -i "QL_DatVeMayBay\Database\Patch_01_Snapshot.sql"
  sqlcmd -S "." -d QL_DatVeMayBay -E -C -I -b -f 65001 -i "QL_DatVeMayBay\Database\Patch_02_HoanVe72h.sql"
  sqlcmd -S "." -d QL_DatVeMayBay -E -C -I -b -f 65001 -i "QL_DatVeMayBay\Database\Seed_DemoBoSung.sql"
  ```
- Ở môi trường Development, ứng dụng tự động dò chuỗi kết nối trên máy tính hiện tại theo thứ tự: `DefaultConnection` đã cấu hình → `.` → `.\SQLEXPRESS` → `(localdb)\MSSQLLocalDB`. Nếu cần tùy chỉnh riêng, sao chép `QL_DatVeMayBay\appsettings.Development.example.json` thành `appsettings.Development.json` (đã nằm trong `.gitignore`) và điền thông số.

Chạy script hợp nhất `QL_DatVeMayBay.sql` sẽ xóa và tạo lại CSDL cùng tên. Kết quả kiểm tra từng dòng và đối chiếu Word nằm trong [UAT ngày 04/12](docs/UAT_2026-12-04.md).

**3 mẫu chuỗi kết nối phổ biến trên Windows (chọn đúng instance SQL Server trên máy bạn):**

```powershell
# 1. SQL Server mặc định (Default Instance):
$env:ConnectionStrings__DefaultConnection = 'Server=.;Database=QL_DatVeMayBay;Integrated Security=True;TrustServerCertificate=True'

# 2. SQL Server Express:
$env:ConnectionStrings__DefaultConnection = 'Server=.\SQLEXPRESS;Database=QL_DatVeMayBay;Integrated Security=True;TrustServerCertificate=True'

# 3. Visual Studio LocalDB:
$env:ConnectionStrings__DefaultConnection = 'Server=(localdb)\MSSQLLocalDB;Database=QL_DatVeMayBay;Integrated Security=True;TrustServerCertificate=True'
```

Với instance hoặc tên CSDL khác, thay `Server` và `Database` bằng giá trị tương ứng. Khi trang chủ báo chưa tải được dữ liệu, kiểm tra `/health` để xác nhận kết nối. Thuộc tính `TrustServerCertificate=True` trong ví dụ dùng cho môi trường phát triển cục bộ.

Cấu hình chuỗi kết nối và bí mật thanh toán bằng biến môi trường PowerShell.

~~~powershell
$env:ConnectionStrings__DefaultConnection = '<chuỗi kết nối SQL Server>'
$env:PaymentGateway__HmacSecret = '<bí mật do cổng thanh toán cấp>'
~~~

Có thể dùng dotnet user-secrets init --project QL_DatVeMayBay, sau đó dùng dotnet user-secrets set với khóa ConnectionStrings:DefaultConnection và PaymentGateway:HmacSecret. Xem QL_DatVeMayBay/appsettings.Development.example.json để biết cấu trúc.

### Bước 2: Biên dịch & Chạy ứng dụng Web
```powershell
cd QL_DatVeMayBay
dotnet build
dotnet run
```
Truy cập ứng dụng tại `http://localhost:5245` (kiểm tra sức khỏe DB tại `http://localhost:5245/health`).

> **Thanh toán QR bằng điện thoại:** Cần kết nối Internet để ứng dụng tự tải `cloudflared` (lần chạy đầu) và mở đường hầm HTTPS công khai. Nếu máy không có mạng hoặc bị chặn tường lửa, ứng dụng không lỗi — tự chuyển sang chế độ nội bộ và dùng nút **"Mở màn hình điện thoại"** ngay dưới mã QR để mô phỏng trực tiếp trên máy tính.

Xem bảng tài khoản chi tiết và thứ tự demo gợi ý (3 tài khoản) tại [`docs/TAI_KHOAN_DEMO.md`](docs/TAI_KHOAN_DEMO.md).

---

## 2. Tài khoản Demo đủ 6 Vai trò Nhân viên & Khách hàng

> Mật khẩu dùng chung cho toàn bộ tài khoản mẫu: **`123456`** (băm PBKDF2-SHA256 100.000 vòng; nhập sai 5 lần liên tiếp tự khóa tạm 15 phút).

| Phân hệ | RoleID | Tài khoản / Email | Trang đích sau ĐN & Màn hình làm việc chính |
|---|:---:|---|---|
| **Khách hàng** | — | `duyenan@gmail.com` / `ngocnhu@gmail.com` | `/` — Đặt vé & QR điện thoại realtime, `/Booking/MyBookings`, `/UuDai`, `/TaiKhoan`, `/HoTro` (Chat) |
| **Ban Giám Đốc (Admin)** | 1 | `admin` (Trưởng nhóm) | **`/Admin/Dashboard`** — Toàn quyền 4 nhóm menu: KPI, `/Admin/VanHanh`, `/Admin/KhuyenMai`, `/Admin/DanhGia`, `/Admin/NhanSu`, `/Admin/KhachHang`, `/Admin/AuditLog` |
| **Thu ngân** | 2 | `thungan` (Trưởng nhóm) / `thungan02` | **`/Admin/ThuNgan`** (Đối soát & Hoàn tiền), `/Admin/RevenueReport` (Báo cáo doanh thu Excel/PDF) |
| **Nhân viên Bán vé** | 3 | `banve` (Trưởng nhóm) / `banve02` | **`/Admin/BanVeQuay`** (POS quầy + Phiếu thu PDF), `/Admin/ViecCuaToi` |
| **Nhân viên CSKH** | 4 | `cskh` (Trưởng nhóm) / `cskh02` | **`/Admin/YeuCau`** (Hủy/Đổi/Sửa TT), `/Admin/HoTro` (Hộp thư Chat realtime), `/Admin/ViecCuaToi` |
| **Quản lý Vận hành** | 5 | `vanhanh` (Trưởng nhóm) / `vanhanh02` | **`/Admin/VanHanh`** (Quản lý chuyến bay: thêm/sửa/đổi trạng thái/hủy + danh mục chỉ xem) |
| **Nhân viên Sân bay** | 6 | `sanbay` (Trưởng nhóm) / `sanbay02` | **`/Admin/CheckInQuay`** (làm thủ tục quầy, cân hành lý quá cước, in Boarding Pass PDF) |

> *Ghi chú Development:* Ở môi trường `Development`, trang `/Account/Login` hiển thị 3 nút điền nhanh tài khoản mẫu (**Khách hàng**, **Admin**, **Thu ngân**). Các nút này tự động ẩn hoàn toàn ở môi trường `Production`.

---

## 3. Kiến trúc và quy tắc nghiệp vụ V4

1. **Xác thực & Phân quyền (Cookie Auth + 9 Policies + Anti-IDOR):**
   - Dùng `SkyVNCookieAuth` (`HttpOnly`, `SameSite=Lax`, 8h sliding), không còn fallback `KH00001`.
   - Tra cứu PNR công khai bắt buộc khớp chính xác Họ tên/SĐT (giới hạn 5 lần sai/15p/IP).
   - Mọi trang hóa đơn, E-Ticket PDF, `.ics`, phòng chat đều kiểm tra quyền sở hữu (Anti-IDOR, trả `403 Forbidden` + ghi `NhatKyHeThong`).
2. **Thuế, Phí & Quy tắc hậu mãi từ bảng cấu hình `CauHinhThuePhi`:**
   - Thuế phí & giá vé theo đối tượng: **Người lớn** 100% giá vé hạng ghế + thuế phí **220.000đ** nội địa (**550.000đ** quốc tế); **Trẻ em (2–11 tuổi)** **75%** giá vé hạng ghế + **110.000đ** nội địa (**275.000đ** quốc tế); **Em bé (<2 tuổi)** **10%** giá cơ bản + **0đ** thuế phí. Trang tìm kiếm `/` chỉ liệt kê **20 sân bay nội địa** (3 sân bay quốc tế `BKK`/`SIN`/`ICN` vẫn giữ sẵn trong CSDL).
   - **Hoàn vé:** **80%** (≥ 72h trước bay), **50%** (24h ≤ Δt < 72h), **0%** (< 24h hoặc đã khởi hành).
   - **Đổi chuyến:** chỉ khi còn **≥ 24h** trước bay; **phí đổi cố định 150.000đ** (`PHI_DOI_VE`, áp dụng mọi hạng) + chênh lệch giá vé (nếu có).
   - **Thủ tục lên tàu:** Thực hiện tại quầy sân bay (`/Admin/CheckInQuay`); vé đã khởi hành hoặc đã hủy ẩn toàn bộ nút thao tác và chặn in E-Ticket PDF.
   - **Quy mô CSDL (`QL_DatVeMayBay.sql`):** **45 bảng**, **2 table type**, **6 view**, **5 function**, **6 trigger**, **14 stored procedure**.
3. **Đặt vé, Giữ chỗ 15 phút & Chống tranh chấp ghế:**
   - `SERIALIZABLE` + `WITH (UPDLOCK, HOLDLOCK)` + Filtered Unique Index chống trùng ghế; SignalR `SeatHub` cập nhật 4 trạng thái ghế realtime; `SeatHoldCleanupService` quét 10 giây giải phóng đơn quá hạn và tự hoàn lượt dùng voucher.
4. **Hạ tầng Nhân viên & Truy vết (5 Câu hỏi Hội đồng):**
   - `PhanCongXuLy` (giao việc tự động theo tải + Trưởng nhóm giao lại + `SlaMonitorBackgroundService` cảnh báo quá hạn SLA).
   - `ThongBao` + `NotificationHub` (chuông realtime) + `HangDoiEmail` + `LichSuXuLyYeuCau` + `NhatKyHeThong`.
   - **6 loại chứng từ PDF A4 tiếng Việt (QuestPDF Arial Unicode + mã QR QRCoder)** xác thực công khai tại `/Verify/{maXacThuc}`: *Vé điện tử E-Ticket, Thẻ lên máy bay Boarding Pass, Phiếu Xác nhận Hủy/Hoàn tiền, Phiếu thu tiền mặt tại quầy, Biên bản bàn giao kết ca Thu ngân, Hóa đơn VAT 72h*.
5. **Tích hợp thanh toán:**
   - VNPay và MoMo mô phỏng chỉ xuất hiện trong Development. Webhook đối tác mặc định tắt. Khi bật cần cấu hình IP được phép và khóa HMAC riêng.

---

## 4. Kịch bản Demo nhanh cho Hội đồng (7 phút)

1. **Khách đặt vé & Bảo mật (1 phút):** Mở `/` (xem 9 tuyến bay nổi bật, Lịch giá rẻ) → kiểm chứng vào `/Booking/MyBookings` chưa đăng nhập bị chuyển `/Account/Login` → đặt vé và thanh toán mã QR điện thoại realtime.
2. **Quy trình Hủy vé & Hoàn tiền (2 phút):** Đăng nhập `duyenan@gmail.com` → vào `/Booking/MyBookings` gửi yêu cầu hủy vé → đăng nhập `cskh` duyệt tại `/Admin/YeuCau` → đăng nhập `thungan` chi hoàn tiền tại `/Admin/ThuNgan` → kiểm chứng vé đã hủy không còn in được PDF và `/Verify/{ma}` báo hết hiệu lực.
3. **Quản lý chuyến bay (1.5 phút):** Đăng nhập `admin` hoặc `vanhanh` tại `/Admin/VanHanh` → tạo chuyến bay mới (có chống trùng tàu bay 45 phút) → sửa giờ/giá chuyến chưa có vé → đổi trạng thái / hủy chuyến.
4. **Chat hỗ trợ Realtime & Bán vé quầy / Sân bay (1.5 phút):** Mở chat khách hàng `/HoTro` song song với hộp thư CSKH `/Admin/HoTro`; đăng nhập `banve` bán vé POS in Phiếu thu PDF; đăng nhập `sanbay` check-in tại `/Admin/CheckInQuay` in Boarding Pass PDF.
5. **Quản trị & Báo cáo (1 phút):** Đăng nhập `admin` xem KPI `/Admin/Dashboard`, Báo cáo doanh thu Excel/PDF `/Admin/RevenueReport` và nhật ký thao tác `/Admin/AuditLog`.

---

## 5. Danh mục Tài liệu Dự án

- Đối chiếu sai khác Word ↔ Code & ánh xạ 23 lớp phân tích → 46 bảng CSDL: [`docs/WORD_CODE_DELTA.md`](docs/WORD_CODE_DELTA.md)
- Bàn giao kỹ thuật (Backend Codex & Frontend Gemini): [`docs/HANDOFF.md`](docs/HANDOFF.md)
- Bảng đối chiếu chương mục Word & mã nguồn: [`docs/DOI_CHIEU_WORD_VA_CODE.md`](docs/DOI_CHIEU_WORD_VA_CODE.md)
- Bảng tra cứu 10 quy trình nghiệp vụ (5 câu hỏi hội đồng): [`docs/BANG_TRA_CUU_QUY_TRINH.md`](docs/BANG_TRA_CUU_QUY_TRINH.md)
- Đối chiếu hai checklist, 20 ca sử dụng và kết quả UAT: [`docs/UAT_2026-12-04.md`](docs/UAT_2026-12-04.md)
- Báo cáo kết quả kiểm thử thực tế (22/22 PASS, 60/60 RBAC): [`docs/KET_QUA_KIEM_THU.md`](docs/KET_QUA_KIEM_THU.md)
- Báo cáo kiểm thử đồng thời (5 luồng tranh 1 ghế & Chat): [`docs/TEST_DONG_THOI.md`](docs/TEST_DONG_THOI.md)
- Nhật ký quyết định thiết kế: [`docs/QUYET_DINH_THIET_KE.md`](docs/QUYET_DINH_THIET_KE.md)
- Lịch sử thay đổi chi tiết V3: [`CHANGELOG.md`](CHANGELOG.md)
- Bộ ảnh chụp màn hình thật: `docs/screenshots/`
