# 02. Danh Sách & Sơ Đồ Use Case — SKYVN AIR

## 1. Bảng Use Case theo tác nhân (khớp route thực tế)

| Mã UC | Tên Use Case | Tác nhân | Mô tả ngắn | Màn hình / Route thực tế |
|---|---|---|---|---|
| UC01 | Tìm chuyến bay & Lịch giá rẻ | Khách | Tìm chuyến 1 chiều/khứ hồi/nối chuyến, lọc hãng/hạng/giờ, xem giá theo tháng | `/`, `/Home/GiaTheoThang` |
| UC02 | Đăng ký / Đăng nhập / Quên mật khẩu | Khách, Nhân viên | Tạo tài khoản, đăng nhập theo vai trò, khóa tạm khi sai 5 lần | `/Account/Register`, `/Account/Login`, `/Account/ForgotPassword` |
| UC03 | Đặt vé (Hành khách → Ghế → Dịch vụ) | Khách | Nhập thông tin hành khách, chọn ghế sơ đồ máy bay, chọn hành lý/suất ăn, áp voucher | `/Booking/Passengers`, `/Booking/SelectSeats`, `/Booking/SelectServices` |
| UC04 | Thanh toán QR điện thoại realtime | Khách | Quét QR mở trang xác nhận trên điện thoại, cập nhật PC tức thì qua SignalR | `/Booking/Payment`, `/Payment/QrImage`, `/Payment/MobileConfirm` |
| UC05 | Xem lịch sử & Chi tiết đơn đặt chỗ | Khách | Xem danh sách PNR, trạng thái từng vé (kể cả hủy 1 phần), tải Vé PDF/Hóa đơn VAT | `/Booking/MyBookings`, `/Booking/Lookup?maDatCho=...`, `/Booking/Invoice` |
| UC06 | Gửi yêu cầu Hủy / Đổi / Sửa thông tin vé | Khách | Yêu cầu hủy (hoàn 80/50/0%), đổi chuyến (≥24h), đổi ghế, sửa chính tả tên | `/Booking/CancelTicket`, `/Booking/RescheduleTicket`, `/Booking/Lookup` |
| UC07 | Chat hỗ trợ trực tuyến & Đánh giá | Khách | Nhắn tin realtime với CSKH, gửi ảnh, đánh giá chuyến bay sau khi bay | `/HoTro`, `/Booking/SubmitReview` |
| UC08 | Xác thực chứng từ QR | Mọi người | Quét QR trên PDF kiểm tra vé/chứng từ còn hiệu lực hay đã hủy | `/Verify/{ma}` |
| UC09 | Bán vé tại quầy (POS) | NV Bán vé, Admin | Tạo đặt chỗ và thu tiền trực tiếp tại quầy, in Phiếu thu PDF | `/Admin/BanVeQuay` |
| UC10 | Check-in tại quầy sân bay | NV Sân bay, Admin | Làm thủ tục, cân hành lý quá cước, in Thẻ lên máy bay PDF | `/Admin/CheckInQuay`, `/Booking/BoardingPassPdf` |
| UC11 | Xử lý yêu cầu Hủy/Đổi/Sửa & Chat CSKH | CSKH, Trưởng nhóm, Admin | Thẩm định yêu cầu khách, duyệt hàng loạt khi hãng hủy chuyến, trả lời chat | `/Admin/YeuCau`, `/Admin/YeuCau/ChiTiet/{id}`, `/Admin/HoTro` |
| UC12 | Chi hoàn tiền & Báo cáo doanh thu | Thu ngân, Admin | Chi hoàn tiền cho yêu cầu đã duyệt, xem & xuất báo cáo Excel/PDF | `/Admin/ThuNgan`, `/Admin/RevenueReport` |
| UC13 | Quản lý chuyến bay & Danh mục | Vận hành, Admin | Thêm/sửa giờ-giá (chưa có vé), đổi trạng thái, hủy chuyến tự sinh hoàn 100%, xem danh mục | `/Admin/VanHanh` |
| UC14 | Quản trị hệ thống | Admin | Xem KPI Dashboard, quản lý Khuyến mãi, Nhân sự, khóa/mở Khách hàng, Nhật ký | `/Admin/Dashboard`, `/Admin/KhuyenMai`, `/Admin/NhanSu`, `/Admin/KhachHang`, `/Admin/AuditLog` |

## 2. Sơ đồ Use Case theo từng khối tác nhân

### Khối Khách hàng
```mermaid
flowchart LR
    KH(["Khách hàng"])
    KH --> UC01["UC01: Tìm chuyến & Lịch giá rẻ"]
    KH --> UC02["UC02: Đăng ký / Đăng nhập"]
    KH --> UC03["UC03: Đặt vé (HK, Ghế, Dịch vụ)"]
    KH --> UC04["UC04: Thanh toán QR điện thoại"]
    KH --> UC05["UC05: Chuyến bay của tôi & Vé/VAT PDF"]
    KH --> UC06["UC06: Hủy vé / Đổi chuyến / Sửa TT"]
    KH --> UC07["UC07: Chat hỗ trợ & Đánh giá"]
    UC03 -.->|"include"| UC04
```

### Khối Nhân viên nghiệp vụ
```mermaid
flowchart LR
    BV(["NV Bán vé"]) --> UC09["UC09: Bán vé tại quầy & Phiếu thu PDF"]
    SB(["NV Sân bay"]) --> UC10["UC10: Check-in quầy & Boarding Pass PDF"]
    CSKH(["CSKH / Trưởng nhóm"]) --> UC11["UC11: Duyệt Hủy/Đổi/Sửa & Duyệt hàng loạt"]
    CSKH --> UC11B["Trả lời Hộp thư Chat CSKH"]
    TN(["Thu ngân"]) --> UC12["UC12: Chi hoàn tiền & Báo cáo doanh thu"]
    VH(["Vận hành"]) --> UC13["UC13: Quản lý chuyến bay & Hủy chuyến"]
```

### Khối Quản trị (Ban Giám Đốc)
```mermaid
flowchart LR
    AD(["Admin / Ban Giám Đốc"])
    AD --> D1["Xem Dashboard KPI & Báo cáo Excel/PDF"]
    AD --> D2["Quản lý Chuyến bay (/Admin/VanHanh)"]
    AD --> D3["Quản lý Khuyến mãi (/Admin/KhuyenMai)"]
    AD --> D4["Quản lý Nhân sự & Khóa/Mở Khách hàng"]
    AD --> D5["Tra cứu Nhật ký hệ thống (/Admin/AuditLog)"]
    AD --> D6["Toàn quyền giám sát các hàng đợi nhân viên"]
```
