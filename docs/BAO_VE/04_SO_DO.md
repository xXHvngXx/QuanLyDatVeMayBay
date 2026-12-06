# 04. Bộ Sơ Đồ Phân Tích & Thiết Kế — SKYVN AIR

> *Ghi chú:* Các sơ đồ dưới đây viết bằng Mermaid khớp trực tiếp với code và `QL_DatVeMayBay.sql` hiện tại (đã rà cú pháp thủ công; môi trường chưa cài `mermaid-cli` nên chưa render thử sang PNG tự động).

## (a) Sơ đồ hoạt động — Luồng đặt vé
```mermaid
flowchart TD
    A["Khách truy cập Trang chủ (/)"] --> B["Tìm chuyến & xem Lịch giá rẻ"]
    B --> C{"Có chuyến phù hợp?"}
    C -- "Không" --> B
    C -- "Có" --> D["Chọn chuyến & Hạng ghế (ECO/BUS/FIR)"]
    D --> E{"Đã đăng nhập?"}
    E -- "Chưa" --> F["Đăng nhập (/Account/Login)"] --> G["Nhập hành khách (/Booking/Passengers)"]
    E -- "Rồi" --> G
    G --> H["Chọn ghế & Dịch vụ + Voucher (/Booking/SelectServices)"]
    H --> I["Gọi sp_DatVeMayBay_Batch (Khóa ghế 15 phút)"]
    I --> J{"Đặt giữ chỗ thành công?"}
    J -- "Trùng ghế" --> H
    J -- "Thành công" --> K["Hiển thị mã QR thanh toán (/Booking/Payment)"]
    K --> L{"Thanh toán trong 15 phút?"}
    L -- "Hết hạn" --> M["Job nền hủy đơn & nhả ghế"]
    L -- "Xác nhận QR" --> N["Xuất vé điện tử PDF & Hóa đơn VAT"]
```

## (b) Sơ đồ tuần tự — Đặt vé & Giữ ghế chống trùng
```mermaid
sequenceDiagram
    actor KH as Khách hàng
    participant Web as BookingController
    participant SQL as SQL Server (sp_DatVeMayBay_Batch)
    participant Hub as SignalR (SeatHub)

    KH->>Web: Xác nhận ghế & dịch vụ
    Web->>SQL: BEGIN TRAN (SERIALIZABLE)
    SQL->>SQL: Khóa dòng ghế (UPDLOCK, HOLDLOCK)
    alt Ghế đã có người đặt/giữ
        SQL-->>Web: Ném lỗi trùng ghế (51001)
        Web-->>KH: Báo ghế đã bị chọn, mời chọn lại
    else Ghế còn trống
        SQL->>SQL: INSERT PhieuDatCho (15p) + VeMayBay + trừ SoGheTrong
        SQL-->>Web: Trả MaDatCho (PNR)
        Web->>Hub: BroadcastSeatChangeAsync (ghế đã giữ)
        Web-->>KH: Chuyển sang /Booking/Payment
    end
```

## (c) Sơ đồ tuần tự — Thanh toán QR bằng điện thoại
```mermaid
sequenceDiagram
    actor PC as Trình duyệt PC
    participant Srv as PaymentController + Tunnel
    participant DB as SQL Server
    actor Phone as Điện thoại khách

    PC->>Srv: GET /Payment/QrImage (MaGiaoDich, MaDatCho)
    Srv->>DB: INSERT PaymentQrSession (TokenHash SHA-256, hạn 15p)
    Srv-->>PC: Trả ảnh PNG chứa link HTTPS công khai
    Phone->>Srv: Quét QR -> GET /Payment/MobileConfirm?token=...
    Srv-->>Phone: Hiển thị số tiền, nội dung CK & nút Xác nhận
    Phone->>Srv: POST /Payment/MobileConfirm (AntiForgery + token)
    Srv->>DB: Đánh dấu token đã dùng (atomic) + EXEC sp_XacNhanThanhToanGiaoDich
    DB-->>Srv: Trạng thái = Thành công (PNR Đã thanh toán, tạo HoaDon)
    Srv-->>PC: SignalR PaymentStatusUpdated (kèm polling 2.5s dự phòng)
    Srv-->>Phone: Hiển thị "Chuyển khoản thành công"
    PC-->>PC: Hiện overlay Fade & chuyển sang chi tiết vé
```

## (d) Sơ đồ trạng thái các thực thể chính
```mermaid
stateDiagram-v2
    state "Phiếu đặt chỗ (PhieuDatCho)" as PNR {
        [*] --> ChoTT: Tạo đơn (giữ 15p)
        ChoTT --> DaTT: Thanh toán QR / Quầy
        ChoTT --> HetHan: Quá 15p (Job nền)
        DaTT --> DaHuy: Hủy toàn bộ vé / Hãng hủy chuyến
    }
    state "Chuyến bay (ChuyenBay)" as CB {
        [*] --> MoBan: Tạo chuyến
        MoBan --> HetVe: Hết ghế / Đánh dấu đầy
        MoBan --> DaCatCanh: Khởi hành
        MoBan --> HuyChuyen: Hủy chuyến (tự sinh hoàn 100%)
    }
    state "Yêu cầu Hủy/Đổi (YeuCauHuyDoiVe)" as YC {
        [*] --> ChoTN: Khách gửi / Hãng tự sinh
        ChoTN --> ChoDuyet: Vượt 5tr trình Trưởng nhóm
        ChoTN --> ChoChi: CSKH duyệt hủy
        ChoDuyet --> ChoChi: Trưởng nhóm duyệt
        ChoChi --> HoanTat: Thu ngân chi hoàn
        ChoTN --> HoanTat: Duyệt hàng loạt (Hãng hủy)
        ChoTN --> TuChoi: Bị từ chối
    }
```

## (e) Sơ đồ lớp mức phân tích (thực thể chính)
```mermaid
classDiagram
    KhachHang "1" --> "0..*" PhieuDatCho : đặt
    PhieuDatCho "1" --> "1..*" VeMayBay : gồm
    ChuyenBay "1" --> "0..*" VeMayBay : chở
    TuyenBay "1" --> "0..*" ChuyenBay : thuộc
    MayBay "1" --> "0..*" ChuyenBay : khai thác
    PhieuDatCho "1" --> "0..*" GiaoDichThanhToan : thanh toán
    PhieuDatCho "1" --> "0..1" HoaDon : xuất
    VeMayBay "1" --> "0..*" YeuCauHuyDoiVe : phát sinh
    YeuCauHuyDoiVe "1" --> "0..1" HoanTien : tạo lệnh
    VaiTro "1" --> "0..*" NhanVien : phân quyền
    NhanVien "1" --> "0..*" YeuCauHuyDoiVe : xử lý/duyệt
```

## (f) Sơ đồ ERD chia theo 5 nhóm nghiệp vụ (khớp `QL_DatVeMayBay.sql`)

### Nhóm 1: Người dùng & Phân quyền
```mermaid
erDiagram
    VaiTro ||--o{ NhanVien : "RoleID"
    VaiTro { int RoleID PK
             nvarchar TenRole }
    NhanVien { varchar MaNV PK
               varchar TaiKhoan UK
               int RoleID FK
               bit LaTruongNhom
               bit TrangThai }
    KhachHang { varchar MaKH PK
                nvarchar TenKH
                varchar Email UK
                varchar SDT
                bit TrangThaiKhoa }
    TokenBaoMat { int MaToken PK
                  varchar LoaiNguoiDung
                  varchar MaNguoiDung
                  varchar TokenHash }
```

### Nhóm 2: Chuyến bay & Danh mục
```mermaid
erDiagram
    HangHangKhong ||--o{ MayBay : "MaHang"
    SanBay ||--o{ TuyenBay : "MaSanBayDi/Den"
    TuyenBay ||--o{ ChuyenBay : "MaTuyenBay"
    MayBay ||--o{ ChuyenBay : "MaMayBay"
    MayBay ||--o{ GheNgoi : "MaMayBay"
    HangGhe ||--o{ GheNgoi : "MaHangGhe"
    HangHangKhong { varchar MaHang PK
                    nvarchar TenHang }
    SanBay { varchar MaSanBay PK
             nvarchar TenSanBay
             nvarchar ThanhPho }
    TuyenBay { varchar MaTuyenBay PK
               varchar MaSanBayDi FK
               varchar MaSanBayDen FK }
    MayBay { varchar MaMayBay PK
             varchar MaHang FK
             int TongSoGhe }
    ChuyenBay { varchar MaChuyenBay PK
                varchar MaTuyenBay FK
                varchar MaMayBay FK
                datetime NgayGioBay
                money GiaVeCoBan
                int SoGheTrong
                nvarchar TrangThai }
    HangGhe { varchar MaHangGhe PK
              decimal HeSoGia }
    GheNgoi { int MaGhe PK
              varchar MaMayBay FK
              varchar MaHangGhe FK
              varchar SoGhe }
```

### Nhóm 3: Đặt vé, Dịch vụ & Thanh toán
```mermaid
erDiagram
    KhachHang ||--o{ PhieuDatCho : "MaKH"
    KhuyenMai ||--o{ PhieuDatCho : "MaKM"
    PhieuDatCho ||--o{ VeMayBay : "MaDatCho"
    PhieuDatCho ||--o{ ChiTietDichVuDatVe : "MaDatCho"
    DichVuBoSung ||--o{ ChiTietDichVuDatVe : "MaDV"
    PhieuDatCho ||--o{ GiaoDichThanhToan : "MaDatCho"
    GiaoDichThanhToan ||--o{ PaymentQrSession : "MaGiaoDich"
    PhieuDatCho ||--o| HoaDon : "MaDatCho"
    PhieuDatCho { varchar MaDatCho PK
                  varchar MaKH FK
                  money TongTienSauGiam
                  nvarchar TrangThai
                  datetime HanThanhToan }
    VeMayBay { varchar MaVe PK
               varchar MaDatCho FK
               varchar MaChuyenBay FK
               int MaGhe FK
               money GiaVe
               nvarchar TrangThai }
    GiaoDichThanhToan { varchar MaGiaoDich PK
                        varchar MaDatCho FK
                        varchar LoaiGiaoDich
                        money SoTien
                        nvarchar TrangThai }
    PaymentQrSession { int MaSession PK
                       varchar MaGiaoDich FK
                       varchar TokenHash UK
                       datetime ExpiresAtUtc }
    HoaDon { varchar MaHD PK
             varchar MaDatCho FK
             money TongTien
             nvarchar TrangThai }
    KhuyenMai { varchar MaKM PK
                varchar LoaiKM
                bit TrangThai }
    DichVuBoSung { int MaDV PK
                   nvarchar TenDV
                   money DonGia }
    ChiTietDichVuDatVe { int MaCTDV PK
                         varchar MaDatCho FK
                         int MaDV FK
                         money ThanhTien }
```

### Nhóm 4: Hủy – Đổi – Hoàn tiền & Sửa thông tin
```mermaid
erDiagram
    VeMayBay ||--o{ YeuCauHuyDoiVe : "MaVe"
    YeuCauHuyDoiVe ||--o| HoanTien : "MaYeuCau"
    PhieuDatCho ||--o{ YeuCauSuaThongTin : "MaDatCho"
    YeuCauHuyDoiVe { int MaYeuCau PK
                     varchar MaVe FK
                     nvarchar LoaiYeuCau
                     bit DoSuCoChuyenBay
                     money PhiPhat
                     money SoTienHoan
                     nvarchar TrangThai }
    HoanTien { int MaHoanTien PK
               int MaYeuCau FK
               varchar MaDatCho FK
               varchar MaVe FK
               money SoTienHoan
               nvarchar TrangThai }
    YeuCauSuaThongTin { int MaYeuCauSua PK
                        varchar MaDatCho FK
                        varchar MaVe FK
                        nvarchar LoaiSua
                        nvarchar TrangThai }
```

### Nhóm 5: Hỗ trợ, Thông báo & Nhật ký
```mermaid
erDiagram
    KhachHang ||--o| PhongChat : "MaKH"
    PhongChat ||--o{ TinNhanChat : "MaPhong"
    KhachHang ||--o{ DanhGiaChuyenBay : "MaKH"
    PhongChat { int MaPhong PK
                varchar MaKH FK
                varchar MaNVPhuTrach FK
                nvarchar TrangThai }
    TinNhanChat { int MaTin PK
                  int MaPhong FK
                  varchar NguoiGuiLoai
                  nvarchar NoiDung }
    ThongBao { int MaThongBao PK
               varchar LoaiNguoiNhan
               varchar MaNguoiNhan
               nvarchar TieuDe
               bit DaDoc }
    NhatKyHeThong { int MaNhatKy PK
                    varchar HanhDong
                    varchar BangTacDong
                    varchar KhoaBanGhi
                    datetime NgayTao }
    ChungTuXacThuc { varchar MaXacThuc PK
                     varchar LoaiChungTu
                     varchar MaThamChieu }
```
