# 12. Bảng Tra Cứu Nhanh 1 Trang A4 (Mang Vào Phòng Bảo Vệ)

## 1. Tài khoản Demo nhanh (Mật khẩu chung: `123456`)
| Vai trò demo | Tài khoản | Trang đích | Dùng demo gì |
|---|---|---|---|
| **Khách hàng** | `duyenan@gmail.com` | `/` | Đặt vé + QR, xem `PNRDM_PART` (hủy 1/2), `PNRDM_CANC` (hãng hủy), chat `/HoTro` |
| **CSKH (Trưởng nhóm)** | `cskh` | `/Admin/YeuCau` | Duyệt hàng loạt `DEMO_CANCEL`, duyệt sửa TT, chat `/Admin/HoTro` |
| **Thu ngân** | `thungan` | `/Admin/ThuNgan` | Chi hoàn tiền, xem `/Admin/RevenueReport` |
| **Bán vé / Sân bay** | `banve` / `sanbay` | `/Admin/BanVeQuay` / `/Admin/CheckInQuay` | POS quầy, Check-in quầy, test chặn 403 khi vào `/Admin/Dashboard` |
| **Admin (Toàn quyền)** | `admin` | `/Admin/Dashboard` | KPI, `/Admin/VanHanh`, `/Admin/KhuyenMai`, `/Admin/NhanSu`, `/Admin/RevenueReport`, `/Admin/AuditLog` |

## 2. Đường dẫn (URL) các màn hình chính
- **Khách:** `/` (Trang chủ & Lịch giá) • `/Booking/MyBookings` (Chuyến bay của tôi) • `/HoTro` (Chat CSKH) • `/UuDai` (Ưu đãi) • `/TrangThaiChuyenBay` • `/Verify/{ma}` (Xác thực QR) • `/health` (Kiểm tra DB).
- **Quản trị & Nhân viên:** `/Admin/Dashboard` • `/Admin/VanHanh` (Chuyến bay) • `/Admin/YeuCau` (Hủy/Đổi/Sửa) • `/Admin/ThuNgan` (Hoàn tiền) • `/Admin/RevenueReport` (Doanh thu Excel/PDF) • `/Admin/BanVeQuay` • `/Admin/CheckInQuay` • `/Admin/HoTro` • `/Admin/KhuyenMai` • `/Admin/NhanSu` • `/Admin/KhachHang` • `/Admin/AuditLog` • `/Admin/ViecCuaToi`.

## 3. Mã dữ liệu Demo sẵn (sau khi chạy `Seed_DemoBoSung.sql`)
- `DEMO_FULL1` / `DEMO_FULL2`: chuyến bay gần đầy (còn **2 ghế**) trong 7–10 ngày tới.
- `DEMO_CANCEL` + `PNRDM_CANC`: chuyến bị hãng hủy, đã tự sinh yêu cầu hoàn **100%** chờ duyệt hàng loạt tại `/Admin/YeuCau`.
- `PNRDM_PART`: đơn 2 vé của `duyenan@gmail.com` đã hủy 1 vé → hiện **Còn 1/2 vé hiệu lực** + 1 vé **Đã hoàn tiền**.
- `DEMO_OFF26`: mã khuyến mãi ở trạng thái **đã tắt** tại `/Admin/KhuyenMai`.
- `HDDM_M1`..`HDDM_M5`: 5 hóa đơn rải đều 5 tháng trước (cộng tháng hiện tại = **6 tháng doanh thu**).

## 4. 10 Con Số Cần Nhớ Khi Trả Lời Hội Đồng
1. **Quy mô CSDL:** **45 bảng**, **6 view**, **5 function**, **6 trigger**, **14 stored procedure**.
2. **Phân quyền:** **6 vai trò nhân viên** (gom 3 khối) + Khách hàng, bảo vệ bằng **9 Policy**.
3. **Giữ chỗ:** **15 phút** (job nền quét dọn mỗi **10 giây**); đóng bán trước giờ bay **60 phút**.
4. **Hạng ghế:** ECO (**×1.0**), BUS (**×2.0**), FIR (**×3.5**); Trẻ em **75%**, Em bé **10%** giá cơ bản.
5. **Thuế phí nội địa:** Người lớn **220.000đ**, Trẻ em **110.000đ**, Em bé **0đ**.
6. **Hoàn vé khách tự hủy:** **80%** (≥72h) / **50%** (24–72h) / **0%** (<24h); **Hãng hủy chuyến: 100%** (phí phạt **0đ**).
7. **Đổi vé:** trước bay **≥24h**, phí đổi cố định **150.000đ** + chênh lệch giá (nếu có).
8. **Ngưỡng duyệt cấp cao:** tiền hoàn **> 5.000.000đ** phải trình Trưởng nhóm/Quản trị.
9. **Chống trùng tàu bay & Check-in quầy:** cách nhau tối thiểu **45 phút**; đóng quầy nội địa trước **40 phút**; xuất VAT trong **72 giờ** (thuế suất mô phỏng **10%**).
10. **Bảo mật:** băm **PBKDF2-SHA256** (100.000 vòng); đăng nhập sai **5 lần** khóa **15 phút**.
