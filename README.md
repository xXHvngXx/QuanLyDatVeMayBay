# SkyVN Air — Hệ thống Quản lý & Đặt Vé Máy Bay (V5)

Ứng dụng web đặt vé máy bay và điều hành nghiệp vụ hàng không viết trên **ASP.NET Core 8 MVC**, **SQL Server (ADO.NET / Stored Procedures)**, **SignalR**, **QuestPDF** và **QRCoder**.

## 1. Yêu cầu môi trường trên máy mới
- **.NET 8 SDK** (`dotnet --version` >= 8.0)
- **SQL Server 2019 / 2022+** (hoặc SQL Server Express / LocalDB) + công cụ `sqlcmd` (hoặc SSMS)
- Font hệ thống hỗ trợ tiếng Việt có dấu cho xuất PDF:
  - Windows: tự động sử dụng `Arial` / `Segoe UI`.
  - Linux / macOS: tự động dùng `DejaVu Sans` / `Liberation Sans` / `Noto Sans`, hoặc chép trực tiếp `arial.ttf` vào thư mục `QL_DatVeMayBay/App_Data/fonts/`.

## 2. Cài đặt CSDL nhanh (1 file SQL duy nhất)
Mở file `QL_DatVeMayBay/Database/QL_DatVeMayBay.sql` trong **SQL Server Management Studio (SSMS)** và bấm **Execute (F5)** — hoặc chạy trực tiếp 1 lệnh trong PowerShell:

```powershell
# Nếu máy dùng SQL Server mặc định (Server=.)
sqlcmd -S "." -E -C -b -f 65001 -i "QL_DatVeMayBay\Database\QL_DatVeMayBay.sql"

# Hoặc nếu máy dùng SQL Express:
sqlcmd -S ".\SQLEXPRESS" -E -C -b -f 65001 -i "QL_DatVeMayBay\Database\QL_DatVeMayBay.sql"
```

File duy nhất `QL_DatVeMayBay.sql` đã tích hợp sẵn toàn bộ schema (49 bảng, sequences, filtered indexes), 43 Stored Procedures / Functions / Triggers / Views, dữ liệu mẫu và toàn bộ bản nâng cấp V5.1.

## 3. Cấu hình chạy ứng dụng
Kiểm tra `QL_DatVeMayBay/appsettings.Development.json`:
```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=.;Database=QL_DatVeMayBay;Trusted_Connection=True;TrustServerCertificate=True;"
  },
  "PaymentGateway": {
    "HmacSecret": "SkyVNAir_Dev_HMAC_Secret_2026_UseUserSecretsInProd"
  }
}
```
> **Lưu ý Production/Staging:** Ứng dụng kiểm tra **fail-fast** khi khởi động ở môi trường khác Development — bắt buộc cấu hình `ConnectionStrings:DefaultConnection` và `PaymentGateway:HmacSecret` (>= 32 ký tự, không dùng khóa mẫu Dev) qua User Secrets hoặc biến môi trường.

Chạy web server:
```powershell
cd QL_DatVeMayBay
dotnet restore
dotnet run
```

## 4. Quét QR xác nhận trên điện thoại qua mạng LAN
- Mặc định mã QR xác nhận (`/Payment/QrImage`) trỏ tới `Scheme://Host` của yêu cầu hiện tại.
- Để quét bằng camera điện thoại thật trong cùng Wi-Fi, thêm `"App": { "PublicBaseUrl": "https://<IP-MAY-TINH>:7208" }` (hoặc `http://<IP>:5245`) vào `appsettings.Development.json` và chạy `--urls "http://0.0.0.0:5245"`.
- Khi điện thoại mở `/Payment/MobileConfirm?token=...` và bấm xác nhận, màn hình thanh toán trên PC nhận sự kiện **SignalR realtime** ngay lập tức và chuyển giao dịch cho **Thu ngân** đối soát sao kê ngân hàng (`Chờ xác nhận ngân hàng`).

## 5. Phân quyền nghiệp vụ & Kiểm soát Maker-Checker
| Vai trò (`RoleID`) | Tài khoản demo | Quyền nghiệp vụ chính |
|---|---|---|
| Admin Hệ thống (`1`) | `admin` / `123456` | Dashboard KPI, Báo cáo Doanh thu (xem/xuất), Quản trị Nhân sự, Khuyến mãi, Audit Log (không tự duyệt CK/hủy vé/bán quầy) |
| Thu ngân (`2`) | `thungan`, `thungan02` (Trưởng nhóm) | Khóa tạm & Duyệt chuyển khoản (yêu cầu mã GD ngân hàng + thực nhận), Chi hoàn tiền, Xuất/Điều chỉnh VAT, Mở/Đóng/Duyệt Kết ca |
| Bán vé Quầy (`3`) | `banve`, `banve02` | Tạo & thu tiền vé trực tiếp tại quầy |
| CSKH (`4`) | `cskh`, `cskh02` (Trưởng nhóm) | Tiếp nhận/Duyệt/Từ chối yêu cầu Hủy-Đổi vé (Maker-Checker & ngưỡng > 5tr), Chat hỗ trợ, Khiếu nại |
| Vận hành Bay (`5`) | `vanhanh`, `vanhanh02` | Lịch bay, Sự cố/Hoãn/Hủy chuyến, Danh mục Sân bay/Tàu bay/Ghế |
| Sân bay (`6`) | `sanbay`, `sanbay02` | Check-in tại quầy (phí quá cước do server tính), Đóng/Mở cổng lên tàu |
