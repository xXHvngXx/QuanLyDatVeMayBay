# 11. Giải Thích Các Phần Phức Tạp Bằng Ví Dụ Đời Thường

## 1. Mã QR điện thoại + Đường hầm công khai (Cloudflare Tunnel)
Hãy tưởng tượng máy tính chạy web giống như một **quầy bán vé nằm trong nhà riêng** — điện thoại ở ngoài đường (4G/5G) không tự gõ cửa vào được. Đường hầm HTTPS công khai giống như **một chiếc cầu tạm nối thẳng từ ngoài phố vào quầy**; còn mã QR chính là **tấm thẻ hẹn dùng 1 lần** (có hạn 15 phút). Khi người thân ở xa quét QR và bấm xác nhận, hệ thống gạch bỏ tấm thẻ đó ngay để không dùng lại được lần hai và báo về quầy chốt vé.

## 2. SignalR (Cập nhật realtime không cần F5)
Bình thường web giống như **gửi thư bưu điện**: muốn biết có kết quả chưa bạn phải tự ra hòm thư kiểm tra (bấm F5). SignalR giống như **mở sẵn một cuộc gọi điện thoại** giữa trình duyệt và máy chủ: ngay khi điện thoại bấm xác nhận chuyển khoản hoặc có người chọn ghế, máy chủ "nói" ngay cho trình duyệt biết để đổi màu ghế, hiện thông báo thành công và rung chuông thông báo tức thì.

## 3. Chữ ký HMAC trong thanh toán
HMAC giống như **dấu giáp lai niêm phong trên phong bì tiền**. Trước khi gửi thông tin giao dịch (mã đơn, số tiền), hai bên dùng một chìa khóa bí mật chung để tính ra một mã niêm phong. Nếu ai đó dọc đường cố sửa số tiền từ 1.500.000đ thành 1.000đ, dấu niêm phong sẽ không khớp và hệ thống từ chối ngay.

## 4. Stored Procedure & Trigger trong SQL Server
- **Stored Procedure** giống như **bảng quy trình thao tác chuẩn** của nhân viên giao dịch: khi đặt vé, phải làm trọn gói (kiểm tra ghế trống → tạo PNR → tạo vé → trừ ghế) trong một lần; nếu hỏng ở bước nào thì hủy toàn bộ để không bị "mất tiền mà không có vé".
- **Trigger** giống như **cảm biến tự động**: hễ có vé đổi sang *Đã hủy*, cảm biến tự cộng lại ghế trống, tự tính lại tổng tiền đơn, và nếu cả đơn không còn vé nào thì tự đánh dấu đơn là *Đã hủy* mà không sợ lập trình viên quên.

## 5. Khóa giữ ghế chống trùng (`SERIALIZABLE` + `UPDLOCK`)
Giống như khi 2 người cùng chạy tới mua **chiếc ghế cuối cùng trên rạp chiếu phim**: hệ thống đặt một **tấm biển "Đang có người giao dịch"** lên đúng chiếc ghế đó trong vài mili-giây. Người đầu tiên giữ được ghế trong 15 phút; người thứ hai nhìn thấy biển báo ngay và được mời chọn ghế khác, không bao giờ xảy ra chuyện 2 vé trùng 1 ghế.

## 6. Phân chia 6 vai trò nhân viên (gom thành 3 khối)
Giống một **phòng vé hàng không thật**: không để một người vừa bán vé, vừa duyệt hoàn tiền, vừa tự chi tiền mặt ra khỏi két. Chia vai trò giúp người duyệt (CSKH) và người giữ két chi tiền (Thu ngân) kiểm soát chéo nhau, còn Ban Giám Đốc (Admin) nhìn được toàn cảnh và xem nhật ký ai đã làm gì lúc nào.
