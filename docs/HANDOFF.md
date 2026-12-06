# Bàn giao backend

## Nền tảng

- Build nền với --no-restore thành công, 0 cảnh báo, 0 lỗi. Restore mặc định bị chặn khi đọc cấu hình NuGet của tài khoản Windows.
- Bản mã nguồn được cung cấp thiếu metadata Git. Các mẫu bỏ qua đã được cập nhật. Chưa thể xác nhận trạng thái theo dõi hoặc tạo commit trên lịch sử dự án.
- LocalDB có mặt nhưng sqlcmd không kết nối được do lỗi mã hóa/SSL. Script có lệnh DROP DATABASE nên cần instance kiểm thử riêng.

## Tiến độ

- C0. Cập nhật .gitignore, giữ uploads/.gitkeep, chuyển chuỗi kết nối và bí mật thanh toán Development sang cấu hình riêng. README có hướng dẫn và tệp cấu hình mẫu.
- C1. Gộp POST vận hành và ưu đãi. Dời khóa tài khoản nhân viên và duyệt chuyển khoản sang StaffWorkflowController. Duyệt chuyển khoản giữ thủ tục SQL áp dụng khóa 10 phút, audit và SignalR. Bỏ nút quét thủ công và chuyển batch giải phóng ghế từ SP cursor vào SeatHoldCleanupService để giữ nguyên luồng dọn nền và thông báo.
- C2. Dashboard còn sáu KPI và hai báo cáo. Thêm danh sách đánh giá, bộ phân trang chung và trang 10/20/50 dòng cho Thu ngân (VietQR, VAT, Hoàn tiền), Yêu cầu, Khiếu nại, Khuyến mãi, Nhân sự, Khách hàng, Nhật ký hệ thống. Liên kết phân trang giữ tham số lọc. POST /Admin nhận returnUrl nội bộ để giữ trang và tab.
- C3. Tra cứu các chuyến đổi theo từng mã vé và kiểm tra lại tuyến, chỗ trống, giờ bay và vé em bé khi gửi yêu cầu. Chặn đổi ghế, đổi chuyến, hủy, sửa thông tin vé và check-in khi chuyến đã khởi hành. Đồng nhất điều kiện đọc và gửi đánh giá. BM5 web và PDF dùng giá cũ đã lưu, lấy giá từ vé cho yêu cầu cũ thiếu giá.
- C4. Xóa bốn SP và hai hàm sau khi rà tham chiếu. Giữ sp_TinhVoucherSkyVN do các thủ tục đặt vé và chuyển khoản gọi. Trigger có tác dụng theo sự kiện CSDL. README ghi số đối tượng từ câu lệnh CREATE ở script cài mới. Chưa hoàn tất rà code chết ngoài nhóm đối tượng SQL đã nêu.
- C5. Thuế đọc từ CauHinhThuePhi qua fn_LayThuePhi. PHI_DOI_VE áp dụng mọi hạng cho yêu cầu mới. BM5/PDF dùng phí đã ghi của yêu cầu để khớp giao dịch lịch sử. Với CSDL hiện hữu, dùng BackendCleanupUpgrade.sql thay cho script cài mới có DROP DATABASE.
- C6. Tách BookingLookupController và DocumentController với URL /Booking cũ. Chuyển truy vấn dashboard, nhật ký, email, danh sách quản trị vận hành, một số hàng đợi nhân sự, nghiệp vụ duyệt chuyển khoản và dữ liệu trang thanh toán/hóa đơn vào service. Tách truy vấn Tài khoản, Hỗ trợ, Check-in, Ưu đãi và Khiếu nại ra khỏi controller. Còn SQL trong các controller nghiệp vụ và chưa đạt mục tiêu giới hạn 400 dòng cho mọi controller.

## Route quản trị

| Cũ | Mới |
| --- | --- |
| POST /Admin/AddFlight | POST /Admin/VanHanh/CreateFlight |
| POST /Admin/UpdateFlightStatus | POST /Admin/VanHanh/UpdateStatus |
| POST /Admin/AddPromo | POST /Admin/KhuyenMai/Save |
| POST /Admin/TogglePromo | POST /Admin/KhuyenMai/Toggle |
| POST /Admin/ToggleStaff | POST /Admin/NhanSu/Toggle |
| POST /Admin/ApprovePayment | POST /Admin/ThuNgan/Approve |
| POST /Admin/RunCleanupCursor | Đã bỏ. Tác vụ nền tiếp tục dọn giữ chỗ. |
| /Admin/Dashboard?tab=orders | /Admin/ThuNgan?tab=vietqr |
| /Admin/Dashboard?tab=refunds | /Admin/YeuCau |
| /Admin/Dashboard?tab=flights | /Admin/VanHanh |
| /Admin/Dashboard?tab=promos | /Admin/KhuyenMai |
| /Admin/Dashboard?tab=staff | /Admin/NhanSu |
| /Admin/Dashboard?tab=reviews | GET /Admin/DanhGia |

Đường dẫn Dashboard vẫn mở tổng quan khi truy cập URL có tham số tab cũ. Các đường dẫn /Booking/Lookup, MyBookings, BuyAddonAfterBooking, ChangeSeatAfterBooking, GetAvailableSeats, GetSeatMapStatus, CancelTicket, RescheduleTicket và SubmitReview thuộc BookingLookupController. Invoice, RequestVatInvoice, ExportETicketPdf, ItineraryForm, CancellationForm và ExchangeForm thuộc DocumentController, cùng tiền tố /Booking.

## View đã sửa

- Views/_ViewImports.cshtml
- Admin/Dashboard.cshtml, Admin/AuditLog.cshtml
- Booking/Lookup.cshtml, Booking/MyBookings.cshtml, Booking/_FlightReview.cshtml, Booking/Payment.cshtml, Booking/SelectSeats.cshtml
- Booking/ItineraryForm.cshtml, Booking/CancellationForm.cshtml, Booking/ExchangeForm.cshtml, Booking/Invoice.cshtml
- Complaints/Queue.cshtml, FlightOps/DanhMuc.cshtml, FlightReviews/Index.cshtml
- Home/AccessDenied.cshtml, Home/NotFoundPage.cshtml, HoTro/AdminInbox.cshtml
- Shared/_Layout.cshtml, Shared/_StaffLayout.cshtml, Shared/_Pager.cshtml
- StaffWorkflow/ThuNgan.cshtml, StaffWorkflow/_VatQueue.cshtml, StaffWorkflow/YeuCau.cshtml, StaffWorkflow/NhanSu.cshtml, StaffWorkflow/KhachHang.cshtml, StaffWorkflow/BanVeQuay.cshtml
- UuDai/AdminIndex.cshtml

## Việc giao diện cho lượt sau

- Ẩn thao tác cho vé đã khởi hành trong Lookup và MyBookings. Dùng dropdown Thao tác cho vé.
- Chỉ hiện nút điền tài khoản demo ở Development. Thiết kế lại menu theo vai trò và bố cục tab Thu ngân.
- Làm đẹp _Pager, tách partial/CSS/JS cho Lookup và Home, kiểm tra responsive.

## Cần người dùng quyết định

- Giữ MauTraLoiNhanh, HanhKhachLuuSan và TheoDoiGia vì lần lượt được dùng trong Hỗ trợ, Tài khoản và tác vụ theo dõi giá. Việc ngừng sử dụng các bảng này cần quyết định về nghiệp vụ liên quan.

## Kiểm chứng

- Build bản cuối bằng dotnet build với --no-restore. Lỗi đọc NuGet.Config từ hồ sơ Windows ảnh hưởng restore mặc định.
- Kiểm tra route với Data Protection tạm trong bản build kiểm thử cô lập. Lookup trả 200 và sinh đúng URL form. Các URL có xác thực trả 302 khi vãng lai. POST RunCleanupCursor trả 404.
- Chưa chạy script cài mới hay migration và chưa kiểm thử nghiệp vụ có dữ liệu hoặc phân quyền sau đăng nhập. Kết nối sqlcmd đến SQL Server và LocalDB thất bại do SSL/credentials trong môi trường chạy.
- Không có commit theo bước hoặc commit cuối vì workspace không có lịch sử Git.
