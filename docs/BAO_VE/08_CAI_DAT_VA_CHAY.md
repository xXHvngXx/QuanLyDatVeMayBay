# 08. Hướng Dẫn Cài Đặt & Chạy Từ Bản Nộp — SKYVN AIR

## 1. Yêu cầu môi trường
- Windows 10/11 (hoặc Linux/macOS), **.NET 8 SDK**.
- **SQL Server 2019 / 2022** (bản Default `.`, `.\SQLEXPRESS`, hoặc `(localdb)\MSSQLLocalDB`) kèm `sqlcmd` hoặc SSMS.

## 2. Các bước cài đặt từ file nén `SKYVN_AIR_NopBai.zip`

### Bước 1: Giải nén
Giải nén `SKYVN_AIR_NopBai.zip` vào một thư mục không dấu, ví dụ: `D:\SkyVN_Air\`.

### Bước 2: Khởi tạo cơ sở dữ liệu (chạy đúng thứ tự 2 file SQL)
Mở PowerShell tại thư mục giải nén (hoặc mở từng file bằng SSMS và bấm `F5`):
```powershell
# 1. File chính: tạo CSDL QL_DatVeMayBay (45 bảng, view, function, trigger, SP, dữ liệu gốc)
sqlcmd -S "." -E -C -I -b -f 65001 -i "QL_DatVeMayBay\Database\QL_DatVeMayBay.sql"

# 2. File bổ sung (tùy chọn nhưng khuyên chạy khi bảo vệ): thêm đơn hủy 1 phần, chuyến hãng hủy, 6 tháng doanh thu
sqlcmd -S "." -d QL_DatVeMayBay -E -C -I -b -f 65001 -i "QL_DatVeMayBay\Database\Seed_DemoBoSung.sql"
```
> *Lưu ý:* Nếu máy dùng SQL Express hoặc LocalDB, thay `-S "."` thành `-S ".\SQLEXPRESS"` hoặc `-S "(localdb)\MSSQLLocalDB"`.

### Bước 3: Cấu hình kết nối (tùy chọn)
Ở môi trường `Development`, ứng dụng **tự động dò** SQL Server theo thứ tự `.` → `.\SQLEXPRESS` → `(localdb)\MSSQLLocalDB`, nên **không bắt buộc tạo file cấu hình**. Nếu muốn chỉ định riêng, sao chép `QL_DatVeMayBay\appsettings.Development.example.json` thành `appsettings.Development.json` và điền `ConnectionStrings:DefaultConnection`.

### Bước 4: Khôi phục gói, build và chạy
```powershell
cd QL_DatVeMayBay
dotnet restore
dotnet build
dotnet run
```
- Truy cập web: `http://localhost:5245` (hoặc `https://localhost:7208`).
- Kiểm tra kết nối CSDL: `http://localhost:5245/health` (trả `Healthy`).
- Tài khoản demo xem tại [`docs/TAI_KHOAN_DEMO.md`](../TAI_KHOAN_DEMO.md) (mật khẩu chung: `123456`).

## 3. Xử lý các lỗi thường gặp khi cài / demo

| Lỗi gặp phải | Nguyên nhân | Cách xử lý nhanh |
|---|---|---|
| Trang chủ báo không kết nối được SQL / `/health` trả `Unhealthy` | Chưa chạy `QL_DatVeMayBay.sql` hoặc SQL Server service chưa bật | Mở Services khởi động `SQL Server (MSSQLSERVER/SQLEXPRESS)`, chạy lại Bước 2 hoặc đặt `$env:ConnectionStrings__DefaultConnection` |
| `Address already in use` (cổng 5245/7208 bị chiếm) | Còn tiến trình `QL_DatVeMayBay` cũ chưa tắt | Đóng cửa sổ chạy cũ hoặc chạy `dotnet run --urls http://localhost:5299` |
| Quét QR bằng điện thoại không mở được trang | Máy đang mất Internet hoặc Wi-Fi trường chặn tunnel | Ứng dụng không bị lỗi — bấm nút **"Mở màn hình điện thoại"** ngay dưới mã QR để mô phỏng trực tiếp trên máy tính |
| Lỗi `QUOTED_IDENTIFIER` khi chạy SQL bằng `sqlcmd` | `sqlcmd` mặc định tắt `QUOTED_IDENTIFIER` | Luôn thêm cờ `-I` khi chạy `sqlcmd` (trong SSMS đã bật sẵn) |
