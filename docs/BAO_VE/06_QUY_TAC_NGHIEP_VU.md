# 06. Quy Tắc Nghiệp Vụ — SKYVN AIR (Đối Chiếu Code & CSDL Thật)

| # | Quy tắc nghiệp vụ | Giá trị / Công thức thực tế | Vị trí chứng minh trong code / SQL |
|---:|---|---|---|
| 1 | **Thời hạn giữ chỗ** | **15 phút** từ lúc tạo đơn; quá hạn hệ thống tự hủy giữ chỗ & nhả ghế (quét mỗi 10 giây) | `BookingController.cs`, `SeatHoldCleanupService.cs`, `sp_KetThucDonCho` |
| 2 | **Thời điểm đóng bán vé** | Đóng bán trước giờ khởi hành **60 phút** (`DongBanTruocPhut = 60`) | `CauHinhHeThong`, `FlightSearchQueries.cs` |
| 3 | **Giá vé theo hạng ghế** | `GiaHang = GiaVeCoBan × HeSoGia` (**ECO: ×1.0**, **BUS: ×2.0**, **FIR: ×3.5**) | `HangGhe`, `fn_TinhGiaVeThucTe` |
| 4 | **Giá theo độ tuổi hành khách** | Người lớn: **100%** giá hạng; Trẻ em (2–12t): **75%** giá hạng; Em bé (<2t): **10%** giá cơ bản, không chiếm ghế riêng | `FlightPricingHelper`, `PricingService.cs` |
| 5 | **Thuế & phí sân bay** | Nội địa: Người lớn **220.000đ**, Trẻ em **110.000đ**, Em bé **0đ**. Quốc tế: **550.000đ / 275.000đ / 0đ** | `CauHinhThuePhi`, `fn_LayThuePhi`, `PricingService.cs` |
| 6 | **Dịch vụ & Khuyến mãi** | Tổng thanh toán = `Tổng giá vé + Thuế phí - Giảm giá Voucher + Dịch vụ mua thêm`. Voucher kiểm tra hạn dùng, giá trị đơn tối thiểu, lượt dùng tối đa | `sp_TinhVoucherSkyVN`, `sp_DatVeMayBay_Batch` |
| 7 | **Hoàn tiền khi khách tự hủy** | Trước giờ bay **≥ 72h: hoàn 80%** (phạt 20%); **24h đến <72h: hoàn 50%**; **< 24h: hoàn 0%**. Chuyến đã khởi hành không cho hủy | `fn_TinhTienHoanTraHuyVe`, `RefundService.cs` |
| 8 | **Ngưỡng duyệt cấp cao** | Tiền hoàn **> 5.000.000đ** (`NguongDuyetHoanTien`) hoặc có ngoại lệ điều chỉnh phí phạt bắt buộc trình **Trưởng nhóm / Quản trị** duyệt | `CauHinhHeThong`, `RefundService.cs:420` |
| 9 | **Đổi chuyến bay** | Chỉ đổi khi còn **≥ 24 giờ** trước bay, sang chuyến cùng tuyến còn **> 60 phút**, không áp dụng tự đổi lẻ vé em bé. Phí đổi cố định **150.000đ** (`PHI_DOI_VE`) + chênh lệch giá (nếu giá mới cao hơn) | `CauHinhHeThong`, `RefundService.cs:179-236` |
| 10 | **Hãng hủy chuyến** | Chuyến đã khởi hành không cho hủy. Hủy chuyến hợp lệ tự sinh yêu cầu hoàn **100%** (vé + thuế phí + dịch vụ đã mua, phí phạt **0đ**), chống tạo trùng, giải phóng ghế & cho phép duyệt + chi hoàn hàng loạt 1 lần bấm | `FlightOperationsQueries.cs` (`UpdateFlightStatusAsync`, `BatchApproveAirlineCancelAsync`) |
| 11 | **Hủy vé toàn bộ / một phần** | Hủy 1 phần → PNR hiện *Còn X/Y vé hiệu lực*, chỉ vé còn hiệu lực được thao tác; hủy toàn bộ → trigger tự đổi PNR sang `Đã hủy`, chặn in E-Ticket PDF & `/Verify/{ma}` báo **KHÔNG CÒN HIỆU LỰC** | `trg_CapNhatTongTienPhieuDatCho`, `DocumentController.cs`, `VerifyController.cs` |
| 12 | **Chống trùng tàu bay** | Cùng một máy bay (`MaMayBay`) không được xếp 2 chuyến chồng chéo hoặc cách nhau dưới **45 phút** (`QuayDauTauPhut = 45`). Chuyến đã có vé đặt không cho sửa giờ/giá | `CauHinhHeThong`, `FlightOperationsQueries.cs` |
| 13 | **Check-in tại quầy** | Đóng quầy nội địa trước giờ bay **40 phút** (`DongCheckInQuayPhut = 40`); phí hành lý quá cước tính phía server | `CauHinhHeThong`, `CounterOperationsController.cs`, `StaffWorkflowService.cs` |
| 14 | **Xuất hóa đơn VAT** | Chỉ yêu cầu xuất hóa đơn VAT trong vòng **72 giờ** kể từ lúc thanh toán (`DuocXuatHoaDon72h`), thuế suất mô phỏng **10%** (`VAT_DEMO_RATE`) | `sp_XuatHoaDonTrong72Gio`, `DocumentController.cs` |
| 15 | **Bảo mật tài khoản & chống dò** | Mật khẩu băm **PBKDF2-SHA256** (100.000 vòng); sai **5 lần** (`SoLanSaiToiDa`) tự khóa **15 phút** (`ThoiGianKhoaPhut`); tra cứu PNR sai quá **5 lần / 15 phút / IP** bị tạm chặn; mọi chứng từ kiểm tra Anti-IDOR | `AccountController.cs`, `BookingLookupController.cs`, `BookingService.cs` |
