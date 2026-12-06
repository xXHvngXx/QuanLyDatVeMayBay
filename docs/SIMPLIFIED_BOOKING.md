> **Cảnh báo:** Tài liệu lịch sử, có thể không còn khớp phiên bản hiện tại, xem bộ tài liệu chính thức tại docs/BAO_VE/ và mục lục docs/README_TAI_LIEU.md.

# Đặt vé nội địa sau khi rút gọn

## Nâng cấp cơ sở dữ liệu hiện có

Áp dụng QL_DatVeMayBay/Database/SimplifiedBookingUpgrade.sql sau BackendCleanupUpgrade.sql. Sao lưu trước khi chạy vì bản nâng cấp xóa cột lương nhân viên, bảng kết ca và bảng hàng đợi email. Script cài mới đã có cấu trúc mới. Đối chiếu các chuyển khoản cũ còn chờ duyệt trước khi triển khai bản này.

## Thanh toán VietQR tự động

- Điền thông tin tài khoản nhận thực vào PaymentGateway__BankCode, PaymentGateway__BankAccount và PaymentGateway__AccountName. Bật PaymentGateway__EnableWebhook và đặt PaymentGateway__WebhookSecret riêng tối thiểu 32 ký tự. Thiết lập PaymentGateway__AllowedWebhookIps__0 và các mục tiếp theo cho địa chỉ máy chủ được phép.
- Cổng thu hộ hoặc cầu nối do nhóm vận hành gửi POST /api/payment/webhook sau khi xác nhận giao dịch ngân hàng. Dữ liệu JSON gồm maGiaoDich, maDatCho, loaiGiaoDich, soTien (số nguyên VNĐ), ketQua (SUCCESS), timestamp (Unix giây) và signature (hex). Tạo HMAC-SHA256 bằng WebhookSecret trên UTF-8 của chuỗi timestamp|maGiaoDich|maDatCho|loaiGiaoDich|soTien|SUCCESS. Chữ ký trên báo giá của khách không dùng cho webhook.
- Khớp nội dung chuyển khoản với đúng giao dịch và gửi số tiền thực nhận. Máy chủ so khớp số tiền, PNR và loại giao dịch trước khi ghi nhận. Quét mã chỉ mở thông tin chuyển khoản trong ứng dụng ngân hàng. Trang thanh toán tự theo dõi trạng thái sau khi nhận webhook.
- Để thử từ Internet, cần URL HTTPS ổn định trỏ đến endpoint. Tunnel không xác nhận được tiền vào tài khoản. Khi dùng proxy hoặc tunnel, cấu hình địa chỉ đáng tin của cầu nối theo cách triển khai. Chỉ mở đường dẫn cần thiết và dùng dữ liệu demo.

## Phạm vi chức năng

- Bỏ Điều hành bay, danh mục sân bay/tàu bay/ghế, duyệt chuyển khoản, ca thu ngân, VAT quản trị và hàng đợi email. Thông báo trong ứng dụng và email đặt lại mật khẩu gửi trực tiếp vẫn hoạt động theo cấu hình.
- CSKH có thể phê duyệt hoặc từ chối từ hàng chờ. Thu ngân giữ quyền xác nhận chi hoàn. Khách vẫn xem và in hóa đơn của mình.
- Khiếu nại đang có form khách hàng ở /HoTro/KhieuNai. Giữ form và danh sách quản trị trong khi nhóm quyết định có bỏ nghiệp vụ phân loại khiếu nại hay không.
