<img src="docs/skyvn_banner.svg" alt="SkyVN Air" width="100%" />

# Hệ Thống Quản Lý Đặt Vé Máy Bay Nội Địa Việt Nam — SkyVN Air V4 (`QL_DatVeMayBay`)

Đồ án môn **Phân tích Thiết kế Hệ thống Thông tin (PTTK HTTT) — Nhóm 10 (HUIT)** xây dựng trên nền tảng **ASP.NET Core MVC (.NET 8) + SQL Server (ADO.NET / Stored Procedures) + SignalR + QuestPDF + QRCoder**.

Bản V4 dùng để trình diễn và kiểm thử đồ án với sáu vai trò nhân viên. Thanh toán trực tuyến gồm đối soát VietQR, VNPay và MoMo mô phỏng trong Development. Chứng từ GTGT dùng dữ liệu và thuế suất mô phỏng.

---

## 1. Hướng dẫn cài đặt & chạy nhanh

### Yêu cầu môi trường
- .NET 8 SDK
- SQL Server 2019 / 2022 (hoặc SQL Express) + `sqlcmd` / SSMS

### Bước 1: Khởi tạo hoặc nâng cấp cơ sở dữ liệu
Profile Development mặc định kết nối CSDL `QL_DatVeMayBay` trên instance SQL Server `.` bằng xác thực Windows. Dùng cùng tên instance khi chạy `sqlcmd` và khi cấu hình ứng dụng.

- **Dựng CSDL V4_010 mới và nạp dữ liệu mẫu (Khuyến nghị — 1 file hợp nhất duy nhất)**
  File `QL_DatVeMayBay\Database\QL_DatVeMayBay.sql` đã hợp nhất sạch toàn bộ cấu trúc và dữ liệu từ nền gốc + các migration `V3_001` → `V4_010` (**46 bảng, 2 Table Type, 6 View, 5 Function, 6 Trigger, 16 Stored Procedure**). Cài mới chỉ cần chạy đúng 1 lệnh này, không cần chạy thêm file trong `Migrations\`:
  ```powershell
  sqlcmd -S "." -E -C -b -I -f 65001 -i "QL_DatVeMayBay\Database\QL_DatVeMayBay.sql"
  ```
- **Nâng cấp CSDL đời cũ đang có dữ liệu (giữ nguyên thư mục `Migrations\`):** tạo bản sao lưu rồi chạy các file nâng cấp tăng dần `V4_008`, `V4_009`, `V4_010` theo thứ tự trên đúng CSDL đích (nếu CSDL còn trước V3, áp dụng đủ `V3_001` → `V3_007` trước). Các script đều idempotent, hỗ trợ chạy lại.
  ```powershell
  sqlcmd -S "." -E -C -b -I -f 65001 -d "QL_DatVeMayBay" -i "QL_DatVeMayBay\Database\Migrations\V4_008_ExchangeRefundPayment.sql"
  sqlcmd -S "." -E -C -b -I -f 65001 -d "QL_DatVeMayBay" -i "QL_DatVeMayBay\Database\Migrations\V4_009_VoucherInsuranceComplaints.sql"
  sqlcmd -S "." -E -C -b -I -f 65001 -d "QL_DatVeMayBay" -i "QL_DatVeMayBay\Database\Migrations\V4_010_WordWorkflowParity.sql"
  ```

Chạy script hợp nhất `QL_DatVeMayBay.sql` sẽ xóa và tạo lại CSDL cùng tên. Kết quả kiểm tra từng dòng và đối chiếu Word nằm trong [UAT ngày 04/12](docs/UAT_2026-12-04.md).

**Máy dùng SQL Express.** Thay `-S "."` bằng `-S ".\SQLEXPRESS"` trong các lệnh SQL. Đặt chuỗi kết nối trong phiên PowerShell dùng để chạy ứng dụng.

```powershell
$env:ConnectionStrings__DefaultConnection = 'Server=.\SQLEXPRESS;Database=QL_DatVeMayBay;Integrated Security=True;TrustServerCertificate=True'
```

Với instance hoặc tên CSDL khác, thay `Server` và `Database` bằng giá trị tương ứng. Khi trang chủ báo chưa tải được dữ liệu, kiểm tra `/health` để xác nhận kết nối, rồi kiểm tra CSDL đã được cài hoặc nâng cấp đến V4_010. Thuộc tính `TrustServerCertificate=True` trong ví dụ dùng cho môi trường phát triển cục bộ.

Với cơ sở dữ liệu hiện hữu, chạy `QL_DatVeMayBay/Database/BackendCleanupUpgrade.sql` để bổ sung khóa phí đổi vé và nâng cấp các đối tượng SQL liên quan mà giữ dữ liệu.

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

---

## 2. Tài khoản Demo đủ 6 Vai trò Nhân viên & Khách hàng

> Mật khẩu dùng chung cho toàn bộ tài khoản mẫu: **`123456`** (băm PBKDF2-SHA256 100.000 vòng; nhập sai 5 lần liên tiếp tự khóa tạm 15 phút).

| Phân hệ | RoleID | Tài khoản / Email | Trang đích sau ĐN & Màn hình làm việc chính |
|---|:---:|---|---|
| **Khách hàng** | — | `duyenan@gmail.com` / `ngocnhu@gmail.com` | `/` — Đặt vé, `/Booking/MyBookings`, `/Booking/Lookup`, `/UuDai`, `/TaiKhoan`, `/HoTro` (Chat), `/CheckIn` |
| **Ban Giám Đốc (Admin)** | 1 | `admin` (Trưởng nhóm) | **`/Admin/Dashboard`** — Toàn quyền 4 nhóm menu (thu gọn được): KPI, `/Admin/KhuyenMai`, `/Admin/DanhGia`, `/Admin/NhanSu`, `/Admin/KhachHang`, `/Admin/AuditLog`, `/Admin/EmailQueue` |
| **Thu ngân** | 2 | `thungan` (Trưởng nhóm) / `thungan02` | **`/Admin/ThuNgan`** (3 tab: Đối soát VietQR, Hóa đơn VAT, Hoàn tiền), `/Admin/KetCa`, `/Admin/RevenueReport` |
| **Nhân viên Bán vé** | 3 | `banve` (Trưởng nhóm) / `banve02` | **`/Admin/BanVeQuay`** (POS quầy + Phiếu thu PDF), `/Admin/ViecCuaToi` |
| **Nhân viên CSKH** | 4 | `cskh` (Trưởng nhóm) / `cskh02` | **`/Admin/YeuCau`** (Hủy/Đổi/Sửa TT), `/Admin/HoTro` (Hộp thư Chat realtime), `/Admin/KhieuNai`, `/Admin/ViecCuaToi` |
| **Quản lý Vận hành** | 5 | `vanhanh` (Trưởng nhóm) / `vanhanh02` | **`/Admin/VanHanh`** (lịch bay + chống xung đột 45p), `/Admin/SuCo` (hoãn/hủy chuyến), `/Admin/DanhMuc` |
| **Nhân viên Sân bay** | 6 | `sanbay` (Trưởng nhóm) / `sanbay02` | **`/Admin/CheckInQuay`** (làm thủ tục quầy, cân hành lý quá cước, in Boarding Pass PDF) |

> *Ghi chú Development:* Ở môi trường `Development`, trang `/Account/Login` hiển thị 3 nút điền nhanh tài khoản mẫu (**Khách hàng**, **Admin**, **Thu ngân**). Các nút này tự động ẩn hoàn toàn ở môi trường `Production`.

---

## 3. Kiến trúc và quy tắc nghiệp vụ V4

1. **Xác thực & Phân quyền (Cookie Auth + 9 Policies + Anti-IDOR):**
   - Dùng `SkyVNCookieAuth` (`HttpOnly`, `SameSite=Lax`, 8h sliding), không còn fallback `KH00001`.
   - Tra cứu PNR công khai bắt buộc khớp chính xác Họ tên/SĐT (giới hạn 5 lần sai/15p/IP).
   - Mọi trang hóa đơn, E-Ticket PDF, `.ics`, phòng chat đều kiểm tra quyền sở hữu (Anti-IDOR, trả `403 Forbidden` + ghi `NhatKyHeThong`).
2. **Thuế, Phí & Quy tắc hậu mãi từ bảng cấu hình `CauHinhThuePhi`:**
   - Thuế phí chặng nội địa: **220.000đ** (Người lớn), **110.000đ** (Trẻ em), **0đ** (Em bé — giá vé 10% giá cơ bản). Cấu hình quốc tế mẫu: **550.000đ** / **275.000đ**; trang tìm kiếm `/` chỉ liệt kê **20 sân bay nội địa** (3 sân bay quốc tế `BKK`/`SIN`/`ICN` vẫn giữ sẵn trong CSDL).
   - **Hoàn vé:** **80%** (≥ 72h trước bay), **50%** (24h ≤ Δt < 72h), **0%** (< 24h hoặc đã khởi hành).
   - **Đổi chuyến:** chỉ khi còn **≥ 24h** trước bay; **phí đổi cố định 150.000đ** (`PHI_DOI_VE`, áp dụng mọi hạng) + chênh lệch giá vé (nếu có).
   - **Check-in trực tuyến:** mở từ **24 giờ đến 60 phút** trước giờ bay; vé đã khởi hành ẩn toàn bộ nút thao tác.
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

1. **Khách đặt vé & Bảo mật (1 phút):** Mở `/` (xem Hero ảnh thật, Bản đồ SVG, Flip-card, Dark Mode) → kiểm chứng vào `/Booking/MyBookings` chưa đăng nhập bị chuyển `/Account/Login` → tra cứu `/Booking/Lookup?maDatCho=PNR00001` bị yêu cầu xác minh Họ tên/SĐT.
2. **Quy trình Hủy vé & Hoàn tiền 8 bước (2 phút):** Đăng nhập `duyenan@gmail.com` → gửi yêu cầu hủy vé → đăng nhập `cskh` thấy chuông realtime & `/Admin/ViecCuaToi` → tiếp nhận & duyệt → đăng nhập `thungan` chi hoàn tiền tại `/Admin/ThuNgan` → tải **Phiếu hoàn tiền PDF** (ghi đủ tên CSKH, Người duyệt, Thu ngân) và quét link `/Verify/DOC-...`.
3. **Vận hành chuyến bay & Sự cố (1.5 phút):** Đăng nhập `vanhanh` → thử tạo chuyến trùng tàu bay `VN-A888` để thấy cảnh báo xung đột 45 phút → xem `/Admin/SuCo` danh sách khách bị ảnh hưởng.
4. **Chat hỗ trợ Realtime & Bán vé quầy / Sân bay (1.5 phút):** Mở chat khách hàng `/HoTro` song song với hộp thư CSKH `/Admin/HoTro`; đăng nhập `banve` bán vé POS in Phiếu thu PDF; đăng nhập `sanbay` check-in tại `/Admin/CheckInQuay` in Boarding Pass PDF.
5. **Quản trị & Truy vết (1 phút):** Đăng nhập `admin` xem KPI `/Admin/Dashboard`, ma trận 6 vai trò và toàn bộ nhật ký thao tác tại `/Admin/AuditLog`.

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
