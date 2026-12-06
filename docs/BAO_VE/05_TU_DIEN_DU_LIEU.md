# 05. Từ Điển Dữ Liệu — SKYVN AIR (45 Bảng, 6 View, 5 Function, 6 Trigger, 14 SP)

## 1. Danh mục 45 bảng trong `QL_DatVeMayBay.sql`

### Nhóm A: Danh mục & Chuyến bay (9 bảng)
| Bảng | Ý nghĩa nghiệp vụ | Khóa chính / Khóa ngoại & Cột quan trọng |
|---|---|---|
| `HangHangKhong` | Danh mục hãng bay | PK `MaHang` (`varchar`); `TenHang`, `Logo` |
| `SanBay` | Danh mục sân bay (20 nội địa + 3 quốc tế) | PK `MaSanBay` (`varchar`); `TenSanBay`, `ThanhPho`, `QuocGia`, `TrangThai` |
| `TuyenBay` | Tuyến bay nối 2 sân bay | PK `MaTuyenBay`; FK `MaSanBayDi`, `MaSanBayDen` → `SanBay`; `KhoangCachKm` |
| `MayBay` | Đội tàu bay theo hãng | PK `MaMayBay`; FK `MaHang` → `HangHangKhong`; `TenMayBay`, `TongSoGhe`, `TrangThai` |
| `HangGhe` | Hạng ghế (ECO/BUS/FIR) | PK `MaHangGhe`; `TenHangGhe`, `HeSoGia` (`1.00 / 2.00 / 3.50`) |
| `GoiGia` | Gói giá theo hạng (Tiết kiệm / Tiêu chuẩn / Linh hoạt) | PK `MaGoiGia`; FK `MaHangGhe`; `HanhLyKyGuiKg`, `PhiDoiVe` |
| `GheNgoi` | Sơ đồ từng ghế trên máy bay | PK `MaGhe`; FK `MaMayBay`, `MaHangGhe`; `SoGhe`, `ViTri`, `PhuPhiGhe`, `TrangThai` |
| `ChuyenBay` | Lịch chuyến bay mở bán | PK `MaChuyenBay`; FK `MaTuyenBay`, `MaMayBay`; `NgayGioBay`, `NgayGioDenDK`, `GiaVeCoBan`, `SoGheTrong`, `TrangThai`, `LyDoHoanHuy` |
| `ChiTietChuyenBay` | Chặng dừng kỹ thuật / nối chuyến của chuyến bay | PK `MaChiTiet`; FK `MaChuyenBay`, `MaSanBayDung` |

### Nhóm B: Người dùng, Phân quyền & Cấu hình (6 bảng)
| Bảng | Ý nghĩa nghiệp vụ | Khóa chính / Khóa ngoại & Cột quan trọng |
|---|---|---|
| `VaiTro` | 6 vai trò nhân viên (1..6) | PK `RoleID` (`int`); `TenRole`, `MoTa` |
| `NhanVien` | Hồ sơ & tài khoản nhân viên | PK `MaNV`; FK `RoleID` → `VaiTro`; `TaiKhoan` (UK), `MatKhauHash`, `LaTruongNhom`, `TrangThai` |
| `KhachHang` | Hồ sơ & tài khoản khách hàng | PK `MaKH`; `TenKH`, `Email` (UK), `SDT`, `CCCD`, `MatKhauHash`, `TrangThaiKhoa`, `SoLanSaiMatKhau`, `KhoaDenLuc` |
| `TokenBaoMat` | Token đặt lại mật khẩu dùng 1 lần | PK `MaToken`; `LoaiNguoiDung`, `MaNguoiDung`, `TokenHash`, `HanSuDung` |
| `CauHinhHeThong` | Tham số nghiệp vụ (phí đổi, SLA, ngưỡng duyệt...) | PK `MaCauHinh`; `GiaTri`, `MoTa` |
| `CauHinhThuePhi` | Bảng thuế phí sân bay theo nội địa/quốc tế & độ tuổi | PK `MaCauHinh`; `Loai`, `DoiTuong`, `SoTien`, `TrangThai` |

### Nhóm C: Đặt vé, Khuyến mãi, Dịch vụ & Thanh toán (12 bảng)
| Bảng | Ý nghĩa nghiệp vụ | Khóa chính / Khóa ngoại & Cột quan trọng |
|---|---|---|
| `KhuyenMai` | Chương trình mã giảm giá / Voucher | PK `MaKM`; `TenKM`, `LoaiKM`, `PhanTramGiam`, `GiaTriGiam`, `GiamToiDa`, `SoLuong`, `NgayBatDau`, `NgayKetThuc`, `TrangThai` |
| `PhieuDatCho` | Đơn đặt chỗ (PNR) | PK `MaDatCho`; FK `MaKH`, `MaKM`; `NgayDat`, `HanThanhToan`, `LoaiHanhTrinh`, `TongTienGoc`, `TienGiam`, `TongTienSauGiam`, `TrangThai`, `KenhDat` |
| `VoucherDaLuu` | Ví voucher khách đã lưu | PK (`MaKH`, `MaKM`); FK `MaKH`, `MaKM` |
| `LichSuDungKhuyenMai` | Theo dõi lượt dùng & hoàn lượt voucher | PK `MaLS`; FK `MaKM`, `MaDatCho`, `MaKH`; `SoTienGiam`, `TrangThai` |
| `DiemThuong` | Lịch sử tích & đổi điểm thành viên | PK `MaDiem`; FK `MaKH`; `SoDiem`, `LoaiGiaoDich`, `NgayTao` |
| `ChangBayDatCho` | Liên kết chặng đi/về trong PNR | PK `MaChang`; FK `MaDatCho`, `MaChuyenBay`; `HuongBay`, `ThuTuChang` |
| `VeMayBay` | Từng vé hành khách | PK `MaVe`; FK `MaDatCho`, `MaChuyenBay`, `MaGhe`, `MaHangGhe`; `TenHanhKhach`, `LoaiHanhKhach`, `SoGiayTo`, `GiaVe`, `TrangThai` |
| `DichVuBoSung` | Danh mục hành lý, suất ăn, bảo hiểm | PK `MaDV`; `TenDV`, `LoaiDV`, `DonGia`, `TrangThai` |
| `ChiTietDichVuDatVe` | Dịch vụ khách mua kèm theo PNR/vé | PK `MaCTDV`; FK `MaDatCho`, `MaDV`; `SoLuong`, `ThanhTien`, `TrangThaiThanhToan` |
| `GiaoDichThanhToan` | Giao dịch thu tiền (đặt vé, dịch vụ, đổi vé) | PK `MaGiaoDich`; FK `MaDatCho`; `LoaiGiaoDich`, `SoTien`, `TrangThai`, `Signature`, `HanThanhToan` |
| `PaymentQrSession` | Phiên token 1 lần cho mã QR điện thoại | PK `MaSession`; FK `MaGiaoDich`, `MaDatCho`; `TokenHash` (UK), `ExpiresAtUtc`, `ConsumedAtUtc`, `Status` |
| `HoaDon` | Hóa đơn thanh toán & VAT 72h | PK `MaHD`; FK `MaDatCho` (UK), `MaNV`; `TienVe`, `TienDichVu`, `TongTien`, `NgayThanhToan`, `TrangThai`, `DaXuatHoaDon` |

### Nhóm D: Hậu mãi, Hủy/Đổi, Hoàn tiền & Sự cố (6 bảng)
| Bảng | Ý nghĩa nghiệp vụ | Khóa chính / Khóa ngoại & Cột quan trọng |
|---|---|---|
| `YeuCauHuyDoiVe` | Yêu cầu hủy vé / đổi chuyến (khách hoặc hãng hủy) | PK `MaYeuCau`; FK `MaVe`, `MaNVXuLy`, `MaNVDuyet`; `LoaiYeuCau`, `DoSuCoChuyenBay`, `PhanTramHoan`, `PhiPhat`, `SoTienHoan`, `TrangThai` |
| `HoanTien` | Lệnh chi hoàn tiền cho khách | PK `MaHoanTien`; FK `MaYeuCau`, `MaDatCho`, `MaVe`, `MaNVChi`; `SoTienHoan`, `PhuongThucHoan`, `MaGiaoDichChi`, `TrangThai`, `NgayChi` |
| `YeuCauSuaThongTin` | Yêu cầu sửa chính tả tên/giấy tờ/liên hệ | PK `MaYeuCauSua`; FK `MaDatCho`, `MaVe`, `MaKH`, `MaNVXuLy`; `LoaiSua`, `GiaTriCu`, `GiaTriMoi`, `TrangThai` |
| `LichSuTrangThaiChuyenBay` | Lưu vết đổi trạng thái chuyến bay | PK `MaLS`; FK `MaChuyenBay` *(bảng lưu lịch sử)* |
| `SuCoChuyenBay` | Lưu sự cố chuyến bay *(CSDL giữ cấu trúc, UI đã gọn)* | PK `MaSuCo`; FK `MaChuyenBay` |
| `KhachBiAnhHuong` | Khách bị ảnh hưởng sự cố *(CSDL giữ cấu trúc)* | PK `MaAnhHuong`; FK `MaSuCo`, `MaVe` |

### Nhóm E: Hỗ trợ, Tiện ích, Thông báo & Truy vết (12 bảng)
| Bảng | Ý nghĩa nghiệp vụ | Khóa chính / Khóa ngoại & Cột quan trọng |
|---|---|---|
| `DanhGiaChuyenBay` | Đánh giá sao & nhận xét sau chuyến bay | PK `MaDanhGia`; FK `MaKH`, `MaDatCho`, `MaChuyenBay`; `SoSao`, `NoiDung` |
| `PhongChat` | Phòng chat hỗ trợ riêng của mỗi khách | PK `MaPhong`; FK `MaKH`, `MaNVPhuTrach`; `ChuDe`, `MaDatChoLienQuan`, `TrangThai` |
| `TinNhanChat` | Tin nhắn & ảnh đính kèm trong phòng chat | PK `MaTin`; FK `MaPhong`; `NguoiGuiLoai`, `NoiDung`, `TepDinhKemUrl`, `DaXem` |
| `MauTraLoiNhanh` | Câu trả lời mẫu cho CSKH | PK `MaMau`; `TieuDe`, `NoiDung` |
| `HanhKhachLuuSan` | Danh bạ hành khách lưu sẵn của khách | PK `MaHKLuu`; FK `MaKH`; `HoTen`, `SoGiayTo` |
| `TheoDoiGia` | Đăng ký theo dõi giá tuyến bay | PK `MaTheoDoi`; FK `MaKH`, `MaTuyenBay`; `GiaMucTieu` |
| `NhacNhoChuyenBayDaGui` | Chống gửi trùng thông báo nhắc bay 24h/3h | PK `MaNhac`; FK `MaVe`; `LoaiNhac` |
| `ThongBao` | Hộp thông báo chuông realtime | PK `MaThongBao`; `LoaiNguoiNhan`, `MaNguoiNhan`, `LoaiThongBao`, `TieuDe`, `DaDoc`, `NgayTao` |
| `NhatKyHeThong` | Nhật ký truy vết thao tác quan trọng (Audit Log) | PK `MaNhatKy`; `HanhDong`, `BangTacDong`, `KhoaBanGhi`, `MaNguoiThucHien`, `NgayTao` |
| `PhanCongXuLy` | Giao việc tự động theo tải & SLA cho nhân viên | PK `MaPhanCong`; `LoaiDoiTuong`, `MaDoiTuong`, `MaNVDuocGiao`, `HanXuLy`, `TrangThai` |
| `LichSuXuLyYeuCau` | Dòng thời gian xử lý từng yêu cầu | PK `MaLichSu`; `LoaiDoiTuong`, `MaDoiTuong`, `HanhDong`, `TrangThaiMoi` |
| `ChungTuXacThuc` | Mã QR xác thực chứng từ PDF (`/Verify/{ma}`) | PK `MaXacThuc`; `LoaiChungTu`, `MaThamChieu`, `TongTien`, `NgayPhatHanh` |

---

## 2. Danh sách View (6), Function (5), Trigger (6), Stored Procedure (14)

- **View (6):** `vw_DanhSachChuyenBayChiTiet` (chuyến bay kèm hãng/tuyến/ảnh), `vw_LichSuDatVeKhachHang` (tổng hợp PNR + tiền dịch vụ + hạn VAT 72h), `vw_ChiTietVeVaHanhKhach` (chi tiết vé kèm ghế/chặng), `vw_GheGiuChoDoiVe` (ghế đang giữ cho yêu cầu đổi vé), `vw_BaoCaoDoanhThuTheoHang` (tổng hợp doanh thu theo hãng), `vw_TopTuyenBayDatNhieuNhat` (tuyến bán chạy nhất).
- **Function (5):** `fn_LayThuePhi` (lấy thuế phí từ `CauHinhThuePhi`), `fn_TinhGiaVeThucTe` (nhân `GiaVeCoBan` với `HeSoGia` hạng ghế), `fn_TinhTienHoanTaiThoiDiem` & `fn_TinhTienHoanTraHuyVe` (tính hoàn 80/50/0% theo giờ còn lại), `fn_DemSoGheTrongTheoHang` (đếm ghế trống theo hạng).
- **Trigger (6):** `trg_VeMayBay_AfterInsert` (trừ ghế trống khi đặt vé), `trg_VeMayBay_AfterUpdate` (nhả ghế trống khi hủy/đổi vé), `trg_CapNhatTongTienPhieuDatCho` (tính lại tổng tiền PNR & tự đổi PNR sang `Đã hủy` khi mọi vé trong đơn đều hủy), `tr_VoucherTheoThanhToan` (chốt hoặc hoàn lượt dùng voucher theo trạng thái PNR), `tr_HoaDonThueSuatMoPhong` (ghi nhận thuế suất mô phỏng trên hóa đơn), `tr_HuyDichVuDonKetThuc` (hủy dịch vụ chờ khi PNR kết thúc/hết hạn).
- **Stored Procedure (14):** `sp_TimChuyenQuaCanh` (tìm hành trình nối chuyến 1 điểm dừng), `sp_TinhVoucherSkyVN` (kiểm tra & tính giảm giá voucher), `sp_DatVeMayBay_Batch` (đặt vé nhiều hành khách + khóa ghế chống trùng `SERIALIZABLE`), `sp_DoiVoucherDonCho` (đổi mã giảm giá trước khi thanh toán), `sp_KetThucDonCho` (hủy đơn giữ chỗ hết hạn), `sp_ThanhToanDonVe` / `sp_XacNhanThanhToanGiaoDich` / `sp_ThanhToanMoPhong` (chốt thanh toán, xuất vé & tạo hóa đơn), `sp_HoanTatYeuCauDoiVe` (hoàn tất đổi sang chuyến/ghế mới), `sp_XuatHoaDonTrong72Gio` (xuất hóa đơn VAT trong 72h), `sp_DoiGheSauDatVe` (đổi ghế sau khi đặt), `sp_DangKyKhachHang` & `sp_DangNhapKhachHang` (đăng ký/đăng nhập khách), `sp_GetOrCreatePhongChat` (tạo hoặc mở lại phòng chat riêng của khách).
