# BÁO CÁO KIỂM THỬ ĐỒNG THỜI (CONCURRENCY TEST) — SKYVN AIR V3

- **Ngày kiểm thử:** 01/12/2026
- **Cơ chế bảo vệ tầng CSDL & Ứng dụng:**
  1. Mức cô lập `SET TRANSACTION ISOLATION LEVEL SERIALIZABLE` kết hợp gợi ý khóa `WITH (UPDLOCK, HOLDLOCK)` khi kiểm tra và ghi vé vào `VeMayBay`.
  2. **Filtered Unique Index** `UX_VeMayBay_ChuyenBay_Ghe_Active` trên `(MaChuyenBay, MaGhe)` với điều kiện `TrangThai IN (N'Đang giữ chỗ', N'Đã xuất vé', N'Đã Check-in')` chặn trùng ghế ở mức vật lý ngay cả khi có truy cập ngoài luồng.
  3. **UNIQUE Constraint** `UQ_PhongChat_MaKH` kết hợp khóa giao dịch trong `sp_GetOrCreatePhongChat` chống tạo 2 phòng chat trùng khi khách mở nhiều tab đồng thời.
  4. **Khóa tạm 10 phút** (`MaNV_DangXuLy`, `KhoaXuLyDen`) khi Thu ngân nhận duyệt chuyển khoản thủ công tránh 2 thu ngân duyệt trùng 1 giao dịch.

---

## Kịch bản 1: 5 luồng song song tranh mua đúng 1 ghế trên cùng 1 chuyến bay

- **Thông số chạy thật:**
  - Chuyến bay: `VN510-261211`
  - Mã ghế mục tiêu: `MaGhe = 976`
  - Số luồng đồng thời: **5 thread** (`ThreadPoolExecutor(max_workers=5)`) gọi đồng thời `POST /Admin/BanVeQuay/Create` với 5 hành khách khác nhau tranh đúng ghế `976`.
- **Kết quả thực đo:**
  - Số luồng đặt thành công: **1 / 5** (`PNR2612015357`)
  - Số luồng bị từ chối an toàn (ghế đã bị người khác giữ/mua): **4 / 5**
  - Truy vấn xác minh trực tiếp trên SQL Server:
    ```sql
    SELECT COUNT(*) FROM dbo.VeMayBay
    WHERE MaChuyenBay = 'VN510-261211' AND MaGhe = 976
      AND TrangThai IN (N'Đang giữ chỗ', N'Đã xuất vé', N'Đã Check-in');
    -- Kết quả: 1 (0 vé trùng ghế)
    ```
- **Kết luận:** **PASS** — Đảm bảo tính nhất quán tuyệt đối (ACID), không xảy ra overbooking / double-booking.

---

## Kịch bản 2: 2 tab trình duyệt của cùng 1 khách hàng mới khởi tạo Chat hỗ trợ đồng thời

- **Thông số chạy thật:**
  - Tài khoản khách mới chưa có phòng chat: `KH00050` (`thanhvien50@skyvn.vn`)
  - Số luồng đồng thời: **2 thread** gọi song song `GET /HoTro/WidgetInit` → `sp_GetOrCreatePhongChat`.
- **Kết quả thực đo:**
  - Luồng 1 trả về: `MaPhong = 9`
  - Luồng 2 trả về: `MaPhong = 9`
  - Số dòng `PhongChat` của `KH00050` trong SQL Server: **1 phòng duy nhất**.
- **Kết luận:** **PASS** — Không tạo phòng chat trùng lặp và đảm bảo cô lập tuyệt đối dữ liệu hội thoại giữa các khách hàng (`KH1Room=1`, `KH2Room=3`, truy cập chéo trả `403 Forbidden`).
