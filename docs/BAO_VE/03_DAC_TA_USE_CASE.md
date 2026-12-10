# 03. Đặc Tả Chi Tiết Các Use Case Cốt Lõi

## UC01. Tìm chuyến bay & Lịch giá rẻ
- **Tiền điều kiện:** Chuyến bay trạng thái `Đang mở bán`, còn ghế và cách giờ khởi hành > 60 phút.
- **Luồng chính:** Khách chọn điểm đi/đến, ngày đi (tùy chọn khứ hồi), số hành khách → Hệ thống truy vấn chuyến thẳng (và nối chuyến nếu bật) + hiển thị Lịch giá rẻ theo tháng (`/Home/GiaTheoThang`) → Khách chọn chuyến & hạng ghế (ECO/BUS/FIR).
- **Ngoại lệ:** Không có chuyến phù hợp → hiển thị trạng thái trống và gợi ý đổi ngày trên lịch giá rẻ.
- **Hậu điều kiện:** Chuyển sang bước nhập hành khách (`/Booking/Passengers`).

## UC03. Đặt vé (Hành khách → Ghế → Dịch vụ)
- **Tiền điều kiện:** Khách đã đăng nhập (`AuthPolicies.KhachHang`) và chọn chuyến hợp lệ.
- **Luồng chính:** (1) Nhập thông tin hành khách (kiểm tra định dạng CCCD/Hộ chiếu, ngày sinh theo loại Người lớn/Trẻ em/Em bé, chống trùng giấy tờ trên cùng chuyến) → (2) Chọn ghế trên sơ đồ máy bay (`/Booking/SelectSeats` hoặc ngăn kéo chọn ghế) → (3) Chọn hành lý/suất ăn, nhập mã khuyến mãi (`/Booking/SelectServices`) → (4) Hệ thống gọi `sp_DatVeMayBay_Batch` trong transaction `SERIALIZABLE` khóa ghế, giữ chỗ **15 phút** và sinh mã PNR.
- **Ngoại lệ:** Ghế vừa bị người khác chọn cùng lúc → hệ thống báo lỗi, cập nhật sơ đồ ghế realtime qua SignalR và yêu cầu chọn ghế khác; quá 15 phút chưa trả tiền → `SeatHoldCleanupService` tự hủy giữ chỗ và nhả ghế.
- **Hậu điều kiện:** Tạo `PhieuDatCho` (`Chờ thanh toán`), `VeMayBay` (`Đã đặt chỗ`), `GiaoDichThanhToan` (`Chờ thanh toán`).

## UC04. Thanh toán QR bằng điện thoại
- **Tiền điều kiện:** Đơn hàng ở trạng thái `Chờ thanh toán` và còn trong hạn 15 phút.
- **Luồng chính:** Trang `/Booking/Payment` sinh ảnh QR chứa link HTTPS công khai (`/Payment/MobileConfirm?token=...`, token 256-bit băm SHA-256 dùng 1 lần) → Khách quét QR trên điện thoại bất kỳ (hoặc bấm nút mô phỏng trên máy) → Bấm **Xác nhận chuyển khoản ngay** → Server xác nhận atomic token + gọi `sp_XacNhanThanhToanGiaoDich` → Chuyển PNR sang `Đã thanh toán`, vé sang `Đã xuất vé`, tạo `HoaDon` → Bắn SignalR để màn hình máy tính lập tức hiện "Chuyển khoản thành công" và chuyển sang chi tiết vé.
- **Ngoại lệ:** Token hết hạn hoặc đã dùng → báo lỗi, không trừ/xác nhận trùng; không có Internet → dùng nút mô phỏng trên máy.
- **Hậu điều kiện:** Đơn `Đã thanh toán`, vé `Đã xuất vé`, gửi thông báo cho khách, Admin và Thu ngân.

## UC06A. Khách hủy vé & Hoàn tiền (tách người duyệt – người chi)
- **Tiền điều kiện:** Vé ở trạng thái `Đã xuất vé`, chuyến chưa khởi hành, chưa có yêu cầu đang xử lý.
- **Luồng chính:** Khách mở `/Booking/MyBookings` → Chi tiết PNR → bấm Hủy vé (nhập lý do & tài khoản nhận hoàn, xác nhận hộp thoại) → Tạo `YeuCauHuyDoiVe` (`Chờ tiếp nhận`, tính hoàn **80% / 50% / 0%** theo mốc ≥72h / 24–72h / <24h) → CSKH duyệt tại `/Admin/YeuCau/ChiTiet/{id}` (nếu tiền hoàn > 5.000.000đ hoặc sửa phí phải trình Trưởng nhóm) → Vé chuyển `Đã hủy`, nhả ghế, tạo `HoanTien` (`Chờ chi`) → Thu ngân xác nhận chi hoàn tại `/Admin/ThuNgan` → `HoanTien` sang `Đã chi`, yêu cầu sang `Đã hoàn tất`.
- **Ngoại lệ:** Hủy 1 trong nhiều vé → PNR giữ `Đã thanh toán` và hiện `Còn X/Y vé hiệu lực`; hủy hết vé → trigger tự đổi PNR sang `Đã hủy` và chặn in E-Ticket PDF.

## UC06B. Đổi vé (Đổi chuyến bay)
- **Tiền điều kiện:** Vé `Đã xuất vé`, không phải em bé đi kèm, còn **≥ 24 giờ** trước giờ bay.
- **Luồng chính:** Khách chọn chuyến mới cùng tuyến & ghế trống → Hệ thống tính phí đổi cố định **150.000đ** + chênh lệch giá vé (nếu có) → Tạo yêu cầu `Đổi vé` → CSKH duyệt: nếu tổng thu thêm = 0 thì xuất vé mới ngay; nếu > 0 thì tạo giao dịch `DOI_VE` để khách quét QR thanh toán phụ phí, sau khi thanh toán hệ thống tự hoàn tất đổi vé.

## UC13A. Hãng hủy chuyến & Hoàn tiền hàng loạt
- **Tiền điều kiện:** Nhân viên Vận hành hoặc Admin (`AuthPolicies.VanHanh`), chuyến bay chưa khởi hành.
- **Luồng chính:** Tại `/Admin/VanHanh`, chọn **Hủy** trên chuyến bay → Nhập lý do & xác nhận → Trong 1 transaction SQL: đổi `ChuyenBay` sang `Đã hủy`, tự tạo yêu cầu hoàn **100%** (gồm giá vé + thuế phí + dịch vụ đã mua, phí phạt = 0, chống trùng) cho mọi vé hợp lệ, đổi vé sang `Đã hủy` để giải phóng ghế, gửi thông báo tới từng khách → Mở `/Admin/YeuCau?chuyenBay=...` → Bấm **Duyệt tất cả yêu cầu của chuyến X** → Trong 1 lần bấm: duyệt toàn bộ yêu cầu sang `Đã hoàn tất`, ghi `HoanTien` (`Đã chi`), ghi nhật ký và thông báo khách.
- **Ngoại lệ:** Chuyến đã khởi hành → từ chối hủy; bấm hủy lại lần 2 → không sinh yêu cầu trùng; chuyến chưa có vé → hủy sạch, 0 yêu cầu.

## UC10. Check-in tại quầy sân bay
- **Tiền điều kiện:** Nhân viên Sân bay/Admin (`AuthPolicies.SanBay`), vé ở trạng thái `Đã xuất vé`, chuyến chưa đóng quầy.
- **Luồng chính:** Tìm hành khách theo chuyến/PNR/CCCD tại `/Admin/CheckInQuay` → Nhập cân nặng hành lý ký gửi thực tế (hệ thống tự tính phí quá cước nếu vượt tiêu chuẩn) → Xác nhận Check-in → Vé sang `Đã Check-in` → In Thẻ lên máy bay PDF (`/Booking/BoardingPassPdf`).

## UC09. Bán vé tại quầy (POS)
- **Tiền điều kiện:** Nhân viên Bán vé/Admin (`AuthPolicies.BanVe`).
- **Luồng chính:** Tại `/Admin/BanVeQuay`, chọn chuyến, nhập hành khách & ghế → Thu tiền mặt/chuyển khoản tại quầy → Xác nhận hoàn tất → Xuất vé ngay và in Phiếu thu PDF (`/Admin/BanVeQuay/ReceiptPdf`).

## UC12A. Duyệt / Chi hoàn tiền & Thống kê doanh thu
- **Tiền điều kiện:** Thu ngân/Admin (`AuthPolicies.ThuNgan`).
- **Luồng chính:** (1) Tại `/Admin/ThuNgan`, kiểm tra danh sách lệnh hoàn tiền `Chờ chi`, nhập mã giao dịch chi → Chuyển sang `Đã chi` và ghi `AuditLog`. (2) Tại `/Admin/RevenueReport`, chọn kỳ (Ngày/Tháng/Quý/Năm/Tùy chọn), lọc hãng/tuyến → Xem tổng hợp doanh thu gộp, hoàn đã chi, thực thu → Xuất Excel (`.xlsx`) hoặc PDF (`.pdf`).

## UC13B. Quản lý chuyến bay (Thêm / Sửa)
- **Tiền điều kiện:** Vận hành/Admin (`AuthPolicies.VanHanh`).
- **Luồng chính:** Thêm chuyến mới (chọn tuyến, hãng, máy bay, giờ đi/đến, giá) → Kiểm tra giờ đến > giờ đi, giờ đi ở tương lai, giá > 0, tàu bay không trùng lịch trong biên độ **45 phút** → Lưu và ghi nhật ký. Nếu chuyến **chưa có vé đặt**, cho phép sửa giờ/giá; nếu **đã có vé**, khóa sửa giờ/giá, chỉ cho đổi trạng thái.

## UC14. Khóa / Mở khóa tài khoản (Nhân sự & Khách hàng)
- **Tiền điều kiện:** Admin (`AuthPolicies.QuanTri`).
- **Luồng chính:** Tại `/Admin/NhanSu` hoặc `/Admin/KhachHang`, bấm Khóa/Mở khóa (có hộp xác nhận nêu rõ hậu quả; nhập lý do nếu khóa khách) → Cập nhật trạng thái trong DB, ghi `AuditLog`. Nhân viên bị khóa sẽ bị `OnValidatePrincipal` từ chối ngay ở request kế tiếp.
- **Ngoại lệ:** Không cho phép tự khóa chính mình hoặc khóa tài khoản quản trị gốc `NV001`.
