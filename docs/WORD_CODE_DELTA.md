> **Cảnh báo:** Tài liệu lịch sử, có thể không còn khớp phiên bản hiện tại, xem bộ tài liệu chính thức tại docs/BAO_VE/ và mục lục docs/README_TAI_LIEU.md.

# Đối chiếu Sai khác giữa Báo cáo Word (`Nhom10_QLDatVeMayBay.docx`) và Mã nguồn (`QL_DatVeMayBay`)

- **Ngày tổng hợp:** 06/12/2026
- **Nguồn đối chiếu:** Script CSDL hợp nhất `QL_DatVeMayBay/Database/QL_DatVeMayBay.sql`, mã nguồn ASP.NET Core MVC (.NET 8) sau lượt dọn backend (Codex) và lượt dọn giao diện (Gemini).
- **Lưu ý:** Bản Word đồng bộ trong thư mục bài nộp có tên `Nhom10_QLDatVeMayBay_DongBo.docx`. Bảng dưới ghi các điểm đối chiếu để tra cứu.

---

## 1. Các điểm mã nguồn đã chỉnh cho khớp đặc tả Word

| Quy tắc nghiệp vụ | Đặc tả Word (BUC/UC) | Trạng thái trong mã nguồn hiện tại |
|---|---|---|
| **Giữ chỗ thanh toán** | Giữ ghế **15 phút**, quá hạn tự giải phóng ghế | Đã khớp: `PhieuDatCho.HanThanhToan = +15 phút`, `SeatHoldCleanupService` quét nền mỗi 10 giây, tự hủy đơn quá hạn, nhả ghế và hoàn lượt dùng voucher. |
| **Hoàn vé theo mốc 72h / 24h** | **> 72h: 80%**, **24h ≤ Δt ≤ 72h: 50%**, **< 24h: 0%** | Đã khớp trong SQL (`fn_TinhTienHoanTaiThoiDiem`, `fn_TinhTienHoanTraHuyVe`), dịch vụ `RefundService` và nhãn hiển thị ở `Lookup` / `_ChatWidget`. |
| **Đổi chuyến bay (≥ 24h)** | Chỉ cho phép đổi khi còn **≥ 24 giờ** trước giờ bay, cùng tuyến, còn ghế trống | Đã khớp cả backend (`RefundService.SubmitRescheduleRequestAsync`, `BookingLookupController.Lookup`) và UI (`Lookup` khóa mục Đổi chuyến kèm lý do *"Chỉ đổi được trước giờ bay 24 giờ"*). |
| **Phí đổi vé cố định + chênh lệch** | **150.000đ** cố định + chênh lệch giá vé (nếu vé mới cao hơn) | Đã khớp: `CauHinhHeThong` lưu khóa `PHI_DOI_VE = 150000` (áp dụng mọi hạng ghế); `PricingService.GetExchangeFeeAsync()` truyền xuống server/view; BM5 web & PDF đọc đúng phí đã lưu trên yêu cầu. |
| **Cửa sổ Check-in trực tuyến** | Từ **24 giờ đến 60 phút** trước giờ khởi hành | Đã khớp cả `CheckInController` và `Lookup` (`hoursToFlight <= 24 && hoursToFlight >= 1`, đóng khi cổng đã đóng/khởi hành). |
| **Chặn thao tác vé đã khởi hành** | Vé quá giờ bay hoặc chuyến *Đã cất cánh / Đã hạ cánh* không được check-in/đổi/hủy/sửa | Đã khớp cả backend (`RefundService.HasDepartedAsync`, `CheckInService`, `TicketService`) và giao diện `Lookup` + `MyBookings` (chỉ hiện nhãn *"Đã khởi hành"*). |
| **Thuế & phí nội địa** | Thống nhất đọc từ cấu hình CSDL, không gán cứng | Đã khớp: `CauHinhThuePhi` qua `fn_LayThuePhi` (nội địa người lớn 220.000đ, trẻ em 110.000đ, em bé 0đ). |

---

## 2. Các điểm mở rộng vượt báo cáo Word (Nhóm cần bổ sung vào Word)

| Hạng mục | Mô tả hiện tại trong Word | Thực tế triển khai trong mã nguồn | Việc nhóm cần cập nhật vào Word |
|---|---|---|---|
| **Vai trò nhân viên (6 role)** | Ban đầu chỉ nêu nhóm nhân viên cơ bản (Quản trị, Bán vé, CSKH, Thu ngân) | **6 vai trò RBAC** trong bảng `VaiTro`: 1-Ban Giám Đốc (Admin), 2-Thu ngân, 3-Bán vé, 4-CSKH, 5-**Quản lý Vận hành**, 6-**Nhân viên Sân bay** + cờ `LaTruongNhom` & 9 Policy. | Bổ sung đầy đủ tác nhân & ma trận phân quyền cho **Quản lý Vận hành** (`/Admin/VanHanh`, `/Admin/SuCo`, `/Admin/DanhMuc`) và **Nhân viên Sân bay** (`/Admin/CheckInQuay`). |
| **Hạng ghế (3 hạng)** | Ghi 2 hạng **Economy / Business** | Triển khai **3 hạng** trong `HangGhe`: **`ECO`** (Phổ thông ×1.0), **`BUS`** (Thương gia ×2.0), **`FIR`** (Hạng Nhất ×3.5) kèm 5 `GoiGia` (Fare Family). | Bổ sung hạng `FIR` (Hạng Nhất) và bảng gói giá `GoiGia` vào Chương 2 & 3. |
| **Phương thức thanh toán** | Ghi **MoMo / ZaloPay / ATM / VISA** | Triển khai **VietQR chuyển khoản đối soát thủ công** (tải ảnh biên lai + khóa tạm 10p chống duyệt trùng), **Tiền mặt / POS tại quầy**, và **VNPay / MoMo mô phỏng** (chỉ bật ở môi trường `Development`, có ký HMAC-SHA256). Không tích hợp ZaloPay/VISA thật. | Nêu rõ phạm vi thanh toán thực tế (VietQR đối soát + POS quầy + VNPay/MoMo sandbox trong Development) ở Chương 1, UC04 và Chương 4. |
| **Chat hỗ trợ Realtime** | Chưa có hoặc chỉ mô tả hỗ trợ chung | Tích hợp **SignalR `ChatHub`** (`PhongChat`, `TinNhanChat`, `MauTraLoiNhanh`), hộp thư CSKH `/Admin/HoTro` (tiếp quản phòng, xuất PDF) và widget nổi `_ChatWidget` kèm FAQ cho khách chưa đăng nhập. | Bổ sung vào mục thiết kế kiến trúc realtime và màn hình CSKH. |
| **Phân công tự động & SLA** | Chưa mô tả cơ chế phân công và giám sát hạn xử lý | `PhanCongXuLy` (chia việc tự động theo tải + Trưởng nhóm giao lại tại `/Admin/ViecCuaToi`) + `SlaMonitorBackgroundService` cảnh báo quá hạn SLA qua `ThongBao` / `NotificationHub`. | Bổ sung cơ chế phân công SLA vào Chương 3 (thiết kế quy trình vận hành). |
| **Hóa đơn VAT hạn 72 giờ** | Mô tả xuất hóa đơn chung (UC19) | Áp dụng quy định **giới hạn 72 giờ** từ lúc thanh toán (`sp_XuatHoaDonTrong72Gio`), hỗ trợ VAT Cá nhân / Doanh nghiệp (MST 10–13 số), ký hiệu mẫu `SKY/26E`, thuế suất GTGT mô phỏng 10% và quy trình Thu ngân cấp số/điều chỉnh tại `/Admin/ThuNgan?tab=vat`. | Ghi rõ giới hạn 72h và tính chất hóa đơn GTGT mô phỏng ở UC19 & Chương 4. |
| **Số lượng đối tượng CSDL thực tế** | Chương 1/2 ghi 17 bảng, Chương 3 V3 ghi 45 bảng | Đếm trực tiếp câu lệnh `CREATE` trong `QL_DatVeMayBay/Database/QL_DatVeMayBay.sql`: **46 bảng**, **2 Table Type**, **6 View**, **5 Function**, **6 Trigger**, **16 Stored Procedure**. | Cập nhật đồng bộ con số **46 bảng** (và 2 Type / 6 View / 5 Function / 6 Trigger / 16 SP) thay cho 17 hoặc 45 bảng. |
| **Sân bay quốc tế còn trong CSDL** | Phạm vi đề tài ghi **"chỉ nội địa Việt Nam"** | Bảng `SanBay` có **23 sân bay** gồm **20 sân bay nội địa Việt Nam** và **3 sân bay quốc tế** (`BKK` Bangkok, `SIN` Singapore, `ICN` Seoul) cùng 6 tuyến quốc tế (`SGN-SIN`, `SIN-SGN`, `SGN-BKK`, `BKK-SGN`, `HAN-ICN`, `ICN-HAN`) và cấu hình thuế quốc tế trong `CauHinhThuePhi`. Giao diện tìm kiếm `/` đã lọc chỉ hiển thị 20 sân bay nội địa. | Giải thích rõ trong Chương 3/5: CSDL giữ sẵn 3 sân bay quốc tế làm dữ liệu mở rộng tương lai, phạm vi trình diễn và danh mục sân bay trên trang tìm kiếm là nội địa. |

---

## 3. Đồng bộ UC18 và ranh giới hoàn vé

> **Ghi chú đã sửa trong bản Word đồng bộ (UC18):** Tài liệu Word hiện còn ghi chú cũ *"SQL gộp mốc `0 < Δt ≤ 72h` về 50%"*.
> **Thực tế mã nguồn hiện tại:** Hàm `dbo.fn_TinhTienHoanTaiThoiDiem` và `dbo.fn_TinhTienHoanTraHuyVe` đã cài đặt đúng 3 mốc **80% / 50% / 0%** theo ranh giới **72 giờ / 24 giờ** (giới hạn thêm theo `GoiGia.PhanTramHoanToiDa` nếu có):
> - `Δt > 72 giờ` → hoàn **80%** (mặc định).
> - `24 giờ ≤ Δt ≤ 72 giờ` → hoàn **50%**.
> - `Δt < 24 giờ` (hoặc đã khởi hành) → hoàn **0%**.
>
> Bản Word đồng bộ áp dụng ba mốc như trên. Tại đúng 72 giờ, mức hoàn cơ sở là 50%.

---

## 4. Bảng ánh xạ 23 Lớp phân tích → 46 Bảng CSDL thực tế

### 4.1. Ánh xạ 23 lớp phân tích sang CSDL

| STT | Lớp phân tích (Word) | Bảng CSDL thực tế (`QL_DatVeMayBay.sql`) | Ghi chú ánh xạ |
|---:|---|---|---|
| 1 | `SanBay` | `SanBay` | Ánh xạ trực tiếp 1–1 (20 nội địa + 3 quốc tế). |
| 2 | `TuyenBay` | `TuyenBay` | Ánh xạ trực tiếp 1–1. |
| 3 | `BangGiaVe` | `ChuyenBay` (`GiaVeCoBan`) + `HangGhe` + `GoiGia` + `CauHinhThuePhi` | Tách giá cơ bản theo chuyến, hệ số hạng ghế, gói giá và biểu thuế phí động. |
| 4 | `HangHangKhong` | `HangHangKhong` | Ánh xạ trực tiếp 1–1. |
| 5 | `MayBay` | `MayBay` | Ánh xạ trực tiếp 1–1. |
| 6 | `LichBay` | `ChuyenBay` (+ `ChiTietChuyenBay`, `LichSuTrangThaiChuyenBay`) | Đổi tên bảng thực tế thành `ChuyenBay`, bổ sung điểm dừng quá cảnh và lịch sử mốc bay. |
| 7 | `GheNgoi` | `GheNgoi` | Ánh xạ trực tiếp 1–1 theo tàu bay & hạng ghế. |
| 8 | `PhieuDatCho` | `PhieuDatCho` (+ `ChangBayDatCho`) | Ánh xạ trực tiếp, tách thêm `ChangBayDatCho` cho hành trình khứ hồi / nối chuyến. |
| 9 | `HoSoHanhKhach` | Thuộc tính trên `VeMayBay` + `HanhKhachLuuSan` | Thông tin hành khách theo từng vé lưu trực tiếp ở `VeMayBay`; sổ hành khách tái sử dụng ở `HanhKhachLuuSan`. |
| 10 | `VeMayBay` | `VeMayBay` | Ánh xạ trực tiếp 1–1. |
| 11 | `NhanVien` | `NhanVien` (+ `VaiTro`) | Chuẩn hóa 6 vai trò sang bảng `VaiTro`. |
| 12 | `KhachHang` | `KhachHang` (+ `DiemThuong`, `TokenBaoMat`) | Mở rộng tích điểm SkyMiles và token đặt lại mật khẩu. |
| 13 | `KhieuNai` | `KhieuNai` | Ánh xạ trực tiếp 1–1. |
| 14 | `Voucher` | `KhuyenMai` (+ `LichSuDungKhuyenMai`) | Đổi tên bảng thành `KhuyenMai`, bổ sung bảng theo dõi lượt sử dụng theo đơn/khách. |
| 15 | `GiaoDichThanhToan` | `GiaoDichThanhToan` | Ánh xạ trực tiếp 1–1 (hỗ trợ `VE_MAY_BAY`, `DICH_VU`, `DOI_VE`). |
| 16 | `HoaDon` | `HoaDon` | Ánh xạ trực tiếp 1–1 (bổ sung thông tin VAT 72h & `ThueSuatGTGT`). |
| 17 | `DichVuPhuTro` | `DichVuBoSung` (+ `ChiTietDichVuDatVe`) | Danh mục lưu ở `DichVuBoSung`; chi tiết mua theo đơn/vé lưu ở `ChiTietDichVuDatVe`. |
| 18 | `PhieuYeuCauDoi` | `YeuCauHuyDoiVe` (`LoaiYeuCau = N'Đổi vé'`) | Gộp chung bảng yêu cầu hậu mãi `YeuCauHuyDoiVe`. |
| 19 | `TheLenMayBay` | Không tách bảng riêng (sinh từ `VeMayBay` + `ChuyenBay` + `ChungTuXacThuc`) | Trạng thái `Đã Check-in`, cổng/quầy, hành lý ký gửi thực tế lưu trên `VeMayBay`/`ChuyenBay`; mã QR xác thực lưu ở `ChungTuXacThuc`. |
| 20 | `DanhGia` | `DanhGiaChuyenBay` | Đổi tên bảng thành `DanhGiaChuyenBay`. |
| 21 | `PhieuYeuCauHuy` | `YeuCauHuyDoiVe` (`LoaiYeuCau = N'Hủy vé'`) | Gộp chung bảng `YeuCauHuyDoiVe` với yêu cầu đổi vé. |
| 22 | `QuyDinhHoanVe` | `GoiGia` + hàm `fn_TinhTienHoanTaiThoiDiem` / `fn_TinhTienHoanTraHuyVe` | Không tách bảng quy định riêng; quy tắc 80/50/0 cài trong function SQL kết hợp trần hoàn của `GoiGia`. |
| 23 | `ChungTuHoanTien` | `HoanTien` (+ `ChungTuXacThuc`) | Lệnh chi hoàn lưu ở `HoanTien`; mã xác thực phiếu hoàn PDF lưu ở `ChungTuXacThuc`. |

### 4.2. Danh sách 28 bảng CSDL chưa có lớp phân tích tương ứng 1–1 trong Word

Tổng cộng CSDL có **46 bảng** = **18 bảng lõi** ánh xạ trực tiếp tới 23 lớp phân tích trên + **28 bảng mở rộng/hỗ trợ** chưa có lớp phân tích tương ứng trong báo cáo Word:

1. **Nhóm giá, phân quyền & cấu hình (7 bảng):** `HangGhe`, `GoiGia`, `VaiTro`, `CauHinhHeThong`, `CauHinhThuePhi`, `DiemThuong`, `TokenBaoMat`.
2. **Nhóm mở rộng đặt vé, dịch vụ & tài chính (6 bảng):** `ChangBayDatCho`, `ChiTietDichVuDatVe`, `LichSuDungKhuyenMai`, `YeuCauSuaThongTin`, `KetCaThuNgan`, `ChungTuXacThuc`.
3. **Nhóm điều hành bay & xử lý sự cố (4 bảng):** `ChiTietChuyenBay`, `LichSuTrangThaiChuyenBay`, `SuCoChuyenBay`, `KhachBiAnhHuong`.
4. **Nhóm hỗ trợ realtime & tiện ích khách hàng (6 bảng):** `PhongChat`, `TinNhanChat`, `MauTraLoiNhanh`, `HanhKhachLuuSan`, `TheoDoiGia`, `NhacNhoChuyenBayDaGui`.
5. **Nhóm phân công SLA, thông báo & truy vết (5 bảng):** `ThongBao`, `HangDoiEmail`, `NhatKyHeThong`, `PhanCongXuLy`, `LichSuXuLyYeuCau`.

> *Lưu ý nghiệp vụ:* Ba bảng `MauTraLoiNhanh`, `HanhKhachLuuSan` và `TheoDoiGia` hiện đang được dùng trong các chức năng Hỗ trợ CSKH, Hồ sơ khách hàng và tác vụ nền theo dõi giá (chi tiết xem mục *"Quyết định hợp nhất Codex và Gemini"* trong `docs/HANDOFF.md`).
