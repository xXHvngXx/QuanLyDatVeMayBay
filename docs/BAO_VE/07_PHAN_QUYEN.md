# 07. Ma Trận Phân Quyền — SKYVN AIR

> Nguồn đối chiếu trực tiếp: `QL_DatVeMayBay/Security/AuthPolicies.cs`, `Program.cs` (9 Policies), và thuộc tính `[Authorize]` trên toàn bộ Controllers.
> Quy tắc cốt lõi trong `AuthPolicies.HasStaffRole(allowedRoles)`: **Role 1 (Admin / Ban Giám Đốc) có toàn quyền nhân viên (`role == 1 || allowedRoles.Contains(role)`)**; khách hàng (`UserType = "KH"`) bị chặn `403 Forbidden` ở mọi trang `/Admin/*`; mỗi request của nhân viên được `OnValidatePrincipal` kiểm tra lại trạng thái `TrangThai = 1` và `RoleID` trong CSDL.

## Ma trận Vai trò × Chức năng

| Chức năng / Route | Policy | Khách vãng lai | Khách hàng (KH) | Admin (1) | Thu ngân (2) | Bán vé (3) | CSKH (4) | Vận hành (5) | Sân bay (6) |
|---|---|:---:|:---:|:---:|:---:|:---:|:---:|:---:|:---:|
| Tìm chuyến, Lịch giá, Trạng thái chuyến (`/`, `/TrangThaiChuyenBay`, `/UuDai`) | Công khai | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| Xác thực QR chứng từ (`/Verify/{ma}`) | Công khai | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| Đặt vé, Chọn ghế/dịch vụ, Thanh toán (`/Booking/Passengers..Payment`) | `KhachHang` | ❌ (Login) | ✅ | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ |
| Chuyến bay của tôi, Hủy/Đổi/Sửa vé, Đánh giá (`/Booking/MyBookings`, `/Booking/Lookup?maDatCho=...`) | `KhachHang` + Anti-IDOR | ❌ | ✅ *(chỉ đơn của mình)* | ✅ *(xem chi tiết)* | ❌ | ❌ | ✅ *(xem)* | ❌ | ❌ |
| Hộp thư Chat khách hàng (`/HoTro`) | `KhachHang` | ❌ | ✅ *(phòng riêng)* | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ |
| Việc của tôi (`/Admin/ViecCuaToi`) | `NhanVien` | ❌ | ❌ (403) | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| Giao lại việc nhóm (`/Admin/ViecCuaToi/Reassign`) | `TruongNhom` | ❌ | ❌ (403) | ✅ | ✅ *(nếu TN)* | ✅ *(nếu TN)* | ✅ *(nếu TN)* | ✅ *(nếu TN)* | ✅ *(nếu TN)* |
| Xử lý Yêu cầu Hủy/Đổi/Sửa & Duyệt hàng loạt (`/Admin/YeuCau`, `/Admin/YeuCau/BatchApproveFlightCancel`) | `CSKH` | ❌ | ❌ (403) | ✅ | ❌ (403) | ❌ (403) | ✅ | ❌ (403) | ❌ (403) |
| Hộp thư Chat CSKH (`/Admin/HoTro`) | `CSKH` | ❌ | ❌ (403) | ✅ | ❌ (403) | ❌ (403) | ✅ | ❌ (403) | ❌ (403) |
| Chi hoàn tiền & Báo cáo doanh thu Excel/PDF (`/Admin/ThuNgan`, `/Admin/RevenueReport`) | `ThuNgan` | ❌ | ❌ (403) | ✅ | ✅ | ❌ (403) | ❌ (403) | ❌ (403) | ❌ (403) |
| Bán vé tại quầy POS (`/Admin/BanVeQuay`) | `BanVe` | ❌ | ❌ (403) | ✅ | ❌ (403) | ✅ | ❌ (403) | ❌ (403) | ❌ (403) |
| Quản lý chuyến bay & Hủy chuyến (`/Admin/VanHanh`) | `VanHanh` | ❌ | ❌ (403) | ✅ | ❌ (403) | ❌ (403) | ❌ (403) | ✅ | ❌ (403) |
| Check-in tại quầy & Boarding Pass (`/Admin/CheckInQuay`) | `SanBay` | ❌ | ❌ (403) | ✅ | ❌ (403) | ❌ (403) | ❌ (403) | ❌ (403) | ✅ |
| Dashboard KPI, Khuyến mãi, Đánh giá, Nhân sự, Khách hàng, Nhật ký (`/Admin/Dashboard`, `/Admin/KhuyenMai`, `/Admin/DanhGia`, `/Admin/NhanSu`, `/Admin/KhachHang`, `/Admin/AuditLog`) | `QuanTri` | ❌ | ❌ (403) | ✅ | ❌ (403) | ❌ (403) | ❌ (403) | ❌ (403) | ❌ (403) |
