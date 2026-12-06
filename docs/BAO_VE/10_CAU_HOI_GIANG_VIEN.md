# 10. 30 Câu Hỏi Hội Đồng Hay Hỏi & Bảng Điểm Yếu Thật

## Phần A — 30 Câu Hỏi & Đáp Án Ngắn (2–4 câu dễ nói)

1. **Vì sao chọn ASP.NET Core 8 MVC + SQL Server?**  
   ASP.NET Core MVC hỗ trợ mạnh kiến trúc 3 lớp, Cookie Auth, Policy phân quyền và SignalR tích hợp sẵn. SQL Server cho phép dùng Stored Procedure, Trigger và mức cô lập `SERIALIZABLE` để bảo vệ dữ liệu tiền tệ và ghế ngồi. *(Xem `01_MO_TA_HE_THONG.md`)*
2. **Vì sao chia tới 6 vai trò nhân viên, có phức tạp quá không?**  
   6 vai trò phản ánh đúng thực tế hãng bay nhưng nhóm gom thành 3 khối dễ hiểu: Quản trị (Admin), Bán hàng & Tiền (Thu ngân, Bán vé), Hậu mãi & Vận hành (CSKH, Vận hành, Sân bay). Khi demo chỉ cần 3 tài khoản (Khách, CSKH, Admin). *(Xem `07_PHAN_QUYEN.md`)*
3. **Làm sao chống 2 người đặt trùng 1 ghế cùng lúc?**  
   Thủ tục `sp_DatVeMayBay_Batch` chạy trong transaction `SERIALIZABLE` kết hợp khóa dòng `UPDLOCK, HOLDLOCK` và Filtered Unique Index trên `VeMayBay(MaChuyenBay, MaGhe)` cho các vé còn hiệu lực. Người đến sau lập tức nhận thông báo ghế đã bị chọn. *(Xem `04_SO_DO.md` mục b)*
4. **Khách giữ ghế rồi không thanh toán thì xử lý thế nào?**  
   Mỗi đơn đặt mới chỉ giữ chỗ 15 phút (`HanThanhToan`). Dịch vụ nền `SeatHoldCleanupService` quét mỗi 10 giây, gọi `sp_KetThucDonCho` hủy đơn quá hạn, nhả ghế trống và hoàn lại lượt dùng voucher. *(Xem `06_QUY_TAC_NGHIEP_VU.md` #1)*
5. **Thanh toán QR điện thoại hoạt động ra sao và vì sao cần Internet?**  
   Server tạo token ngẫu nhiên 256-bit (lưu bản băm SHA-256 dùng 1 lần trong `PaymentQrSession`) rồi đóng gói link HTTPS công khai qua Cloudflare Tunnel thành mã QR. Cần Internet để điện thoại 4G/5G từ xa truy cập được; nếu mất mạng thì dùng nút **Mở màn hình điện thoại** trên máy tính. *(Xem `11_CAC_PHAN_PHUC_TAP_GIAI_THICH_DON_GIAN.md`)*
6. **HMAC và Webhook trong hệ thống dùng để làm gì?**  
   Chữ ký HMAC-SHA256 giúp xác minh gói tin kết quả thanh toán không bị sửa số tiền hay mã đơn trên đường truyền, kết hợp kiểm tra độ lệch thời gian và chống phát lại (replay). Trong đồ án, luồng này dùng để minh họa chuẩn bảo mật cổng thanh toán. *(Xem `PaymentGatewayService.cs`)*
7. **Vì sao tách người duyệt hủy vé (CSKH) và người chi hoàn tiền (Thu ngân)?**  
   Đây là nguyên tắc **bất kiêm nhiệm** trong kiểm soát nội bộ tài chính: tránh một nhân viên vừa tự duyệt hủy vừa tự chi tiền ra tài khoản ngoài. Riêng trường hợp **Hãng hủy chuyến** (hoàn cố định 100%, không tranh chấp) mới cho duyệt và chi hoàn hàng loạt 1 lần bấm. *(Xem `03_DAC_TA_USE_CASE.md` UC06A & UC13A)*
8. **Hãng hủy chuyến khác gì với khách tự hủy vé?**  
   Khách tự hủy chịu mức hoàn 80/50/0% theo mốc 72h/24h và qua 2 bước CSKH → Thu ngân. Hãng hủy chuyến tự sinh yêu cầu hoàn **100%** (gồm vé, thuế phí, dịch vụ đã mua, phí phạt 0đ) trong cùng transaction, chống trùng và cho phép duyệt hàng loạt 1 lần bấm. *(Xem `FlightOperationsQueries.cs`)*
9. **Nếu Admin bấm hủy chuyến 2 lần có bị tạo trùng yêu cầu hoàn tiền không?**  
   Không. Trước khi tạo mỗi yêu cầu, hệ thống kiểm tra `NOT EXISTS` trong `YeuCauHuyDoiVe` cho `MaVe` đó với `DoSuCoChuyenBay = 1`, đồng thời vé đã chuyển sang `Đã hủy` ngay ở lần hủy đầu tiên. *(Xem `FlightOperationsQueries.cs`)*
10. **Một đơn PNR có 2 vé, khách hủy 1 vé thì hệ thống hiển thị thế nào?**  
    Đơn PNR vẫn giữ `Đã thanh toán` và hiện nhãn **Còn 1/2 vé hiệu lực**, bên dưới tách rõ từng vé (vé hiệu lực vẫn in PDF/đổi được, vé đã hủy hiện *Đã hủy / Đã hoàn tiền* và chỉ xem). Chỉ khi hủy hết mọi vé thì trigger mới đổi PNR sang `Đã hủy`. *(Xem `MyBookings.cshtml`)*
11. **Làm sao đảm bảo vé đã hủy không còn dùng để in hoặc qua cửa được?**  
    Backend `DocumentController.ExportETicketPdf` và `BoardingPassPdf` kiểm tra lại trạng thái DB và chặn xuất PDF nếu vé/PNR đã hủy. Nếu ai đó cầm bản PDF in cũ quét mã QR `/Verify/{ma}`, hệ thống đối soát DB và hiện cảnh báo đỏ **KHÔNG CÒN HIỆU LỰC**. *(Xem `VerifyController.cs`)*
12. **Trigger và Stored Procedure trong CSDL dùng làm gì?**  
    SP xử lý các nghiệp vụ nhiều bước cần nguyên tử (đặt vé batch, chốt thanh toán, hoàn tất đổi vé). Trigger tự động đồng bộ ghế trống (`trg_VeMayBay_AfterInsert/Update`), tính lại tổng tiền & trạng thái PNR (`trg_CapNhatTongTienPhieuDatCho`), và hoàn lượt voucher (`tr_VoucherTheoThanhToan`). *(Xem `05_TU_DIEN_DU_LIEU.md`)*
13. **Mật khẩu được lưu thế nào? Có chống brute-force không?**  
    Mật khẩu băm bằng **PBKDF2-SHA256** (100.000 vòng kèm salt riêng), không lưu dạng rõ. Nhập sai 5 lần liên tiếp hệ thống tự khóa tạm 15 phút (`SoLanSaiToiDa = 5`, `ThoiGianKhoaPhut = 15`). *(Xem `06_QUY_TAC_NGHIEP_VU.md` #15)*
14. **Chống IDOR (xem trộm vé/hóa đơn người khác) bằng cách nào?**  
    Mọi action xem PNR, tải Vé PDF, Hóa đơn VAT, Phiếu hoàn tiền và Phòng chat đều gọi `CanAccessBookingAsync` / `CanAccessTicketAsync` kiểm tra `MaKH` của người đăng nhập khớp chủ đơn (hoặc đúng vai trò nhân viên); sai quyền trả `403 Forbidden` và ghi `NhatKyHeThong`. *(Xem `07_PHAN_QUYEN.md`)*
15. **Chống SQL Injection ở phần lọc và sắp xếp thế nào?**  
    Toàn bộ giá trị lọc truyền qua `SqlParameter`. Phần `ORDER BY` (Mặc định / Mới nhất / Cũ nhất) dùng **danh sách trắng (`NormalizeSort`)** ánh xạ sang chuỗi SQL cố định trong C#, tuyệt đối không nối chuỗi người dùng nhập. *(Xem `StaffQueueService.cs`)*
16. **CSDL có đạt chuẩn hóa 3NF không? Vì sao có 45 bảng?**  
    Các thực thể cốt lõi (Sân bay, Tuyến bay, Máy bay, Chuyến bay, Phiếu đặt chỗ, Vé, Hóa đơn, Hoàn tiền) đều tách chuẩn 3NF để tránh dư thừa và bất thường cập nhật. 45 bảng bao gồm thêm các bảng cấu hình, truy vết (`NhatKyHeThong`, `PhanCongXuLy`), chat và chứng từ QR. *(Xem `04_SO_DO.md` mục f)*
17. **Giá vé tính như thế nào (hạng ghế, trẻ em, em bé, thuế phí)?**  
    `Giá hạng = GiaVeCoBan × HeSoGia` (ECO ×1, BUS ×2, FIR ×3.5). Người lớn tính 100%, Trẻ em 75%, Em bé 10% giá cơ bản; cộng thuế phí nội địa từ `CauHinhThuePhi` (220k / 110k / 0đ), trừ giảm giá Voucher và cộng dịch vụ thêm. *(Xem `06_QUY_TAC_NGHIEP_VU.md` #3–6)*
18. **Khi nào yêu cầu hủy vé phải trình Trưởng nhóm duyệt?**  
    Khi số tiền hoàn vượt **5.000.000đ** (`NguongDuyetHoanTien`) hoặc nhân viên CSKH điều chỉnh ngoại lệ phí phạt. Hệ thống tự chuyển sang trạng thái `Chờ duyệt` và phân công Trưởng nhóm. *(Xem `RefundService.cs`)*
19. **Tại sao chuyến bay đã có vé đặt không cho sửa giờ/giá?**  
    Để bảo vệ hợp đồng giá và lịch trình đã cam kết với hành khách; tránh thay đổi giá vé làm sai lệch đối soát hóa đơn đã thu. Nếu cần thay đổi khai thác, Vận hành chỉ được đổi trạng thái hoặc hủy chuyến (tự hoàn 100%). *(Xem `FlightOperationsQueries.cs`)*
20. **Tại sao 2 chuyến của cùng 1 máy bay phải cách nhau ít nhất 45 phút?**  
    Để phản ánh thời gian quay đầu tàu bay (turnaround: trả khách, vệ sinh, tiếp nhiên liệu, đón khách mới) và ngăn lỗi xếp trùng lịch tàu bay ở khâu nhập liệu. *(Xem `06_QUY_TAC_NGHIEP_VU.md` #12)*
21. **Vì sao không dùng Entity Framework mà dùng ADO.NET?**  
    ADO.NET giúp nhóm gọi trực tiếp Stored Procedure, kiểm soát rõ mức cô lập `SERIALIZABLE` và khóa `UPDLOCK, HOLDLOCK`, đồng thời giúp sinh viên hiểu sâu SQL và tối ưu từng truy vấn (như tối ưu Lịch giá rẻ dưới 1 giây). *(Xem `01_MO_TA_HE_THONG.md`)*
22. **SignalR được dùng ở những chỗ nào?**  
    3 Hub: `SeatHub` (đồng bộ ghế đang giữ/trống và kết quả thanh toán QR realtime), `NotificationHub` (chuông thông báo cho khách và nhân viên), `ChatHub` (nhắn tin trực tiếp giữa khách và CSKH). *(Xem `Program.cs`)*
23. **Vì sao lược bỏ Check-in trực tuyến (`/CheckIn`) và Tra cứu vé công khai?**  
    Để tập trung vào luồng nghiệp vụ trọng tâm, bảo vệ dữ liệu hành khách (buộc đăng nhập vào `MyBookings`) và làm rõ vai trò Nhân viên Sân bay tại quầy (`/Admin/CheckInQuay`). *(Xem `01_MO_TA_HE_THONG.md` mục 5)*
24. **Nhân viên bị Admin khóa tài khoản khi đang đăng nhập thì sao?**  
    Sự kiện `OnValidatePrincipal` trong Cookie Auth kiểm tra lại `NhanVien.TrangThai = 1` và `RoleID` trong DB ở mỗi request, nên tài khoản bị khóa lập tức bị từ chối ở thao tác kế tiếp. *(Xem `Program.cs:65-86`)*
25. **Đổi vé có thanh toán phụ phí qua QR điện thoại được không?**  
    Có. Khi CSKH duyệt yêu cầu đổi vé có tổng phí đổi (150.000đ) + chênh lệch > 0, hệ thống tạo giao dịch loại `DOI_VE` dùng chung màn hình `/Booking/Payment` và mã QR điện thoại. *(Xem `ExchangeForm.cshtml`)*
26. **Hệ thống có hỗ trợ chuyến nối chuyến / khứ hồi không?**  
    Có. Trang chủ cho chọn Một chiều / Khứ hồi và chế độ Thẳng & Nối chuyến (`sp_TimChuyenQuaCanh`), lưu đủ chặng đi/về trong `ChangBayDatCho` và `VeMayBay(HuongBay, ThuTuChang)`. *(Xem `05_TU_DIEN_DU_LIEU.md`)*
27. **Tại sao có thể chạy ngay trên máy khác mà không cần sửa cấu hình?**  
    Trong `Development`, `Program.cs` tự dò lần lượt SQL Server mặc định `.` → `.\SQLEXPRESS` → `(localdb)\MSSQLLocalDB`, tự tạo thư mục cần thiết và dùng font hệ thống dự phòng khi xuất PDF. *(Xem `08_CAI_DAT_VA_CHAY.md`)*
28. **Hệ thống mở rộng lên thực tế cần làm thêm gì?**  
    Thay luồng QR mô phỏng bằng API cổng thanh toán thật (VNPay/MoMo/VietQR ngân hàng có đối soát webhook), kết nối SMTP gửi email thật, tích hợp nhà cung cấp hóa đơn điện tử thật (VNPT/Viettel/MISA) và đưa SignalR/Cache lên Redis khi chạy nhiều server.
29. **Những phần nào trong đồ án hiện đang là giả lập?**  
    Thanh toán chuyển khoản QR (xác nhận mô phỏng thay vì trừ tiền ngân hàng thật), thuế suất VAT 10% mô phỏng và gửi email ở chế độ local/dev khi chưa cấu hình SMTP. *(Xem Phần B bên dưới)*
30. **Hạn chế lớn nhất của hệ thống hiện tại là gì?**  
    Thanh toán và hóa đơn VAT là mô phỏng, quét QR từ điện thoại xa phụ thuộc Internet (Cloudflare Tunnel), và giao diện mobile mới kiểm tra qua CSS chưa kiểm thử tự động bằng Playwright trên thiết bị thật.

---

## Phần B — Bảng Điểm Yếu Thật & Cách Trả Lời Trung Thực

| Điểm yếu thật của hệ thống | Cách trả lời trung thực trước hội đồng |
|---|---|
| **Thanh toán QR & chi hoàn tiền là giả lập** | *"Do là đồ án học thuật không có tài khoản merchant ngân hàng, nhóm mô phỏng bước xác nhận chuyển khoản bằng token 1 lần + HMAC để chứng minh đúng luồng nghiệp vụ và đồng bộ realtime; kiến trúc `IPaymentGateway` đã tách sẵn để cắm cổng thật sau này."* |
| **Quét QR từ xa phụ thuộc Internet (Cloudflare Tunnel)** | *"Khi chạy trên localhost cần tunnel công khai để điện thoại 4G truy cập được; nếu mất mạng hoặc tường lửa chặn, hệ thống không lỗi mà chuyển sang nút mô phỏng trực tiếp trên máy tính."* |
| **Mật khẩu demo đơn giản (`123456`)** | *"Chỉ dùng để tiện trình diễn; trong CSDL mật khẩu vẫn được băm PBKDF2-SHA256 100.000 vòng và có cơ chế khóa sau 5 lần sai."* |
| **Chưa có kiểm thử tải lớn & chụp tự động Playwright** | *"Nhóm đã kiểm thử luồng nghiệp vụ thực tế và khóa đồng thời `SERIALIZABLE`, nhưng chưa chạy kiểm thử tải hàng nghìn người dùng đồng thời — đây là hướng phát triển tiếp theo."* |
| **Một số bảng phụ trong SQL (như `SuCoChuyenBay`) chưa có màn hình riêng** | *"Nhóm cố ý đóng băng tính năng và lược gọn giao diện để tập trung làm chắc 5 luồng chính, giữ cấu trúc bảng trong CSDL để dễ mở rộng về sau."* |
