# 01. Mô Tả Hệ Thống — SKYVN AIR

## 1. Bài toán & Mục tiêu
**SkyVN Air** là hệ thống quản lý đặt vé máy bay nội địa Việt Nam phục vụ đồ án môn *Phân tích Thiết kế Hệ thống Thông tin (HUIT)*, số hóa toàn bộ vòng đời một chuyến bay từ lúc khách tìm chuyến, chọn ghế/dịch vụ, thanh toán qua mã QR điện thoại cho tới hậu mãi (đổi/hủy vé, hoàn tiền, hóa đơn VAT, check-in tại quầy, báo cáo doanh thu).

## 2. Phạm vi hệ thống
- **Phạm vi địa lý & tuyến bay:** Tập trung bán vé **20 sân bay nội địa Việt Nam** trên trang tìm kiếm chính (CSDL có thêm 3 sân bay quốc tế `BKK`, `SIN`, `ICN` để minh họa khả năng mở rộng).
- **Kênh bán:** Kênh trực tuyến cho khách hàng và kênh bán vé tại quầy (POS) cho nhân viên.
- **Chứng từ điện tử:** Xuất PDF tiếng Việt kèm mã QR xác thực công khai tại `/Verify/{ma}` (Vé điện tử, Thẻ lên máy bay, Hóa đơn VAT, Phiếu hủy/hoàn tiền, Phiếu thu quầy).

## 3. Đối tượng sử dụng (3 khối vai trò)

| Khối | Vai trò cụ thể (`RoleID`) | Nhiệm vụ chính |
|---|---|---|
| **1. Khách hàng** | Khách vãng lai & Khách có tài khoản | Tìm chuyến, xem lịch giá rẻ, đặt vé 1 chiều/khứ hồi/nối chuyến, chọn ghế & dịch vụ, thanh toán QR điện thoại, quản lý *Chuyến bay của tôi*, gửi yêu cầu hủy/đổi/sửa vé, chat CSKH |
| **2. Nhân viên (6 vai trò)** | Thu ngân (`2`), Bán vé (`3`), CSKH & Trưởng nhóm CSKH (`4`), Vận hành (`5`), Sân bay (`6`) | Thu ngân chi hoàn tiền & xem báo cáo; Bán vé bán POS tại quầy; CSKH xử lý yêu cầu hủy/đổi/sửa vé & chat realtime; Vận hành quản lý chuyến bay & hủy chuyến; Sân bay check-in quầy & in Boarding Pass |
| **3. Quản trị** | Ban Giám Đốc / Admin (`1`) | Toàn quyền theo dõi Dashboard KPI, quản lý chuyến bay, khuyến mãi, nhân sự, khóa/mở khách hàng, xem báo cáo doanh thu Excel/PDF và nhật ký hệ thống (`AuditLog`) |

## 4. Công nghệ sử dụng & Lý do lựa chọn
- **ASP.NET Core 8 MVC (C#):** Ổn định, có sẵn Cookie Authentication, Policy phân quyền rõ ràng, dễ tách Controller – Service – View để giải thích theo kiến trúc nhiều lớp.
- **SQL Server + ADO.NET + Stored Procedure / Trigger:** Kiểm soát giao dịch `SERIALIZABLE` + khóa dòng (`UPDLOCK, HOLDLOCK`) để chống 2 người đặt trùng 1 ghế và đảm bảo tính toàn vẹn tiền tệ.
- **SignalR:** Đồng bộ trạng thái ghế, kết quả thanh toán QR từ điện thoại về máy tính, thông báo chuông và chat CSKH mà không cần tải lại trang.
- **QuestPDF, ClosedXML, QRCoder:** Xuất hóa đơn/vé PDF tiếng Việt, xuất báo cáo Excel và sinh mã QR trực tiếp không phụ thuộc dịch vụ trả phí.

## 5. Phạm vi KHÔNG làm (nói thẳng khi bảo vệ)
1. **Không kết nối cổng ngân hàng/VNPay/MoMo thật:** Thanh toán QR bằng điện thoại là luồng mô phỏng xác nhận chuyển khoản (có token 1 lần, có chữ ký HMAC) để trình diễn an toàn trong môi trường đồ án.
2. **Không làm Check-in trực tuyến (`/CheckIn`):** Thủ tục lên tàu được thực hiện tại quầy sân bay (`/Admin/CheckInQuay`) để gọn luồng demo và sát nghiệp vụ nhân viên sân bay.
3. **Không làm tra cứu vé công khai không đăng nhập trên thanh menu:** Khách đăng nhập để xem và thao tác đơn trong *Chuyến bay của tôi* (`/Booking/MyBookings`) nhằm bảo vệ dữ liệu hành khách (CCCD/SĐT).
4. **Không gửi hóa đơn điện tử lên Tổng cục Thuế thật:** Hóa đơn VAT sử dụng thuế suất mô phỏng (`10%`) và dãy số tuần tự nội bộ.
5. **Không giữ lại các phân hệ phụ gây loãng demo:** Khiếu nại riêng, kết ca thu ngân, hàng đợi email quản trị, sơ đồ Gantt vận hành đã được lược bỏ để tập trung vào 5 luồng nghiệp vụ cốt lõi.
