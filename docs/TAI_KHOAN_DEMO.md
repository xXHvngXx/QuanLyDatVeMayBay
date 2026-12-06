# Danh Sách Tài Khoản Demo — SkyVN Air

> **Lưu ý bảo mật:** Mật khẩu **`123456`** dưới đây **chỉ dùng cho môi trường đồ án / trình diễn học thuật**, không sử dụng trong môi trường vận hành thực tế.

## 1. Bảng Tài Khoản Đầy Đủ Theo Vai Trò

| Vai trò | Tài khoản / Email | Mật khẩu | Trang đích sau ĐN | Dùng để demo việc gì |
|---|---|---|---|---|
| **Khách hàng 1** | `duyenan@gmail.com` | `123456` | `/` | Tìm & đặt vé, thanh toán QR điện thoại, xem `MyBookings` (có đơn hủy 1 phần `PNRDM_PART`, đơn hãng hủy `PNRDM_CANC`), hủy/đổi vé, chat CSKH |
| **Khách hàng 2** | `ngocnhu@gmail.com` | `123456` | `/` | Kiểm chứng Anti-IDOR (không xem được đơn/hóa đơn của Khách 1), có dữ liệu hóa đơn 6 tháng |
| **Ban Giám Đốc (Admin)** | `admin` *(Trưởng nhóm)* | `123456` | `/Admin/Dashboard` | Toàn quyền: KPI, Quản lý chuyến bay `/Admin/VanHanh`, Khuyến mãi `/Admin/KhuyenMai`, Nhân sự `/Admin/NhanSu`, Khách hàng `/Admin/KhachHang`, Báo cáo doanh thu Excel/PDF `/Admin/RevenueReport`, Nhật ký `/Admin/AuditLog` |
| **Thu ngân** | `thungan` *(Trưởng nhóm)* / `thungan02` | `123456` | `/Admin/ThuNgan` | Xác nhận chi hoàn tiền cho yêu cầu hủy vé đã duyệt, xem Báo cáo doanh thu |
| **Nhân viên Bán vé** | `banve` *(Trưởng nhóm)* / `banve02` | `123456` | `/Admin/BanVeQuay` | Bán vé POS tại quầy, in Phiếu thu PDF; kiểm chứng RBAC bị chặn 403 khi vào `/Admin/Dashboard` hoặc `/Admin/VanHanh` |
| **Trưởng nhóm CSKH** | `cskh` *(Trưởng nhóm)* | `123456` | `/Admin/YeuCau` | Duyệt yêu cầu hủy/đổi/sửa vé (kể cả > 5 triệu), duyệt hàng loạt yêu cầu do hãng hủy chuyến, giao lại việc ở `/Admin/ViecCuaToi`, chat khách ở `/Admin/HoTro` |
| **Nhân viên CSKH** | `cskh02` | `123456` | `/Admin/YeuCau` | Xử lý yêu cầu thường, minh họa trình Trưởng nhóm khi vượt hạn mức |
| **Quản lý Vận hành** | `vanhanh` *(Trưởng nhóm)* / `vanhanh02` | `123456` | `/Admin/VanHanh` | Tạo chuyến bay (chống trùng tàu bay 45p), sửa giờ/giá chuyến chưa có vé, hủy chuyến tự sinh hoàn tiền 100% |
| **Nhân viên Sân bay** | `sanbay` *(Trưởng nhóm)* / `sanbay02` | `123456` | `/Admin/CheckInQuay` | Làm thủ tục Check-in tại quầy, tính hành lý quá cước, xuất Boarding Pass PDF |

## 2. Thứ Tự Demo Gợi Ý (Chỉ Cần 3 Tài Khoản)

1. **Khách hàng (`duyenan@gmail.com` / `123456`):**
   - Tìm chuyến trên `/` (xem Lịch giá rẻ) → chọn chuyến → nhập hành khách → chọn ghế & dịch vụ → thanh toán **QR điện thoại realtime** (hoặc nút mô phỏng) → xem vé trong **Chuyến bay của tôi** (`/Booking/MyBookings`, chỉ ra đơn hủy 1 phần `Còn 1/2 vé hiệu lực` và vé đã hủy không in được PDF).
2. **Nhân viên (`cskh` / `123456` — hoặc `thungan` / `banve`):**
   - Vào `/Admin/YeuCau` xem yêu cầu hủy/đổi, bấm **Duyệt tất cả yêu cầu của chuyến DEMO_CANCEL** (luồng hãng hủy chuyến 1 lần bấm), xem tab **Sửa thông tin vé** và hộp thư chat `/Admin/HoTro`.
3. **Admin (`admin` / `123456`):**
   - Xem tổng quan `/Admin/Dashboard` → mở `/Admin/VanHanh` (tạo/sửa/hủy chuyến + danh mục chỉ xem) → xem `/Admin/KhuyenMai`, `/Admin/NhanSu`, xuất Excel/PDF tại `/Admin/RevenueReport` và đối chiếu nhật ký tại `/Admin/AuditLog`.
