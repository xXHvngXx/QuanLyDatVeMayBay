# Mục Lục Tài Liệu Dự Án — SkyVN Air

## 1. Bộ Tài Liệu CHÍNH THỨC Dùng Để Bảo Vệ (`docs/BAO_VE/`)

| # | Tệp tài liệu | Nội dung chính |
|---:|---|---|
| 01 | [01_MO_TA_HE_THONG.md](BAO_VE/01_MO_TA_HE_THONG.md) | Bài toán, phạm vi, 3 khối vai trò, công nghệ và mục **Phạm vi không làm** |
| 02 | [02_USE_CASE.md](BAO_VE/02_USE_CASE.md) | Danh sách tác nhân, bảng Use Case gắn route thật & sơ đồ Use Case (Mermaid) |
| 03 | [03_DAC_TA_USE_CASE.md](BAO_VE/03_DAC_TA_USE_CASE.md) | Đặc tả chi tiết 12 Use Case cốt lõi (tiền/hậu điều kiện, luồng chính & ngoại lệ) |
| 04 | [04_SO_DO.md](BAO_VE/04_SO_DO.md) | Sơ đồ hoạt động, tuần tự (đặt vé + QR), trạng thái, lớp phân tích & ERD tách 5 nhóm |
| 05 | [05_TU_DIEN_DU_LIEU.md](BAO_VE/05_TU_DIEN_DU_LIEU.md) | Từ điển 45 bảng, 6 view, 5 function, 6 trigger, 14 SP khớp `QL_DatVeMayBay.sql` |
| 06 | [06_QUY_TAC_NGHIEP_VU.md](BAO_VE/06_QUY_TAC_NGHIEP_VU.md) | Quy tắc nghiệp vụ thật kèm vị trí chứng minh trong code/SQL |
| 07 | [07_PHAN_QUYEN.md](BAO_VE/07_PHAN_QUYEN.md) | Ma trận phân quyền Vai trò × Chức năng từ `AuthPolicies.cs` & `[Authorize]` |
| 08 | [08_CAI_DAT_VA_CHAY.md](BAO_VE/08_CAI_DAT_VA_CHAY.md) | Hướng dẫn cài từ bản nộp, chạy 2 file SQL, khắc phục lỗi thường gặp |
| 09 | [09_KICH_BAN_DEMO_10_PHUT.md](BAO_VE/09_KICH_BAN_DEMO_10_PHUT.md) | Kịch bản trình diễn 10 phút theo từng phút + Kế hoạch B khi mất mạng |
| 10 | [10_CAU_HOI_GIANG_VIEN.md](BAO_VE/10_CAU_HOI_GIANG_VIEN.md) | 30 câu hỏi hội đồng hay hỏi + đáp án ngắn + bảng **Điểm yếu thật & cách trả lời trung thực** |
| 11 | [11_CAC_PHAN_PHUC_TAP_GIAI_THICH_DON_GIAN.md](BAO_VE/11_CAC_PHAN_PHUC_TAP_GIAI_THICH_DON_GIAN.md) | Giải thích phần kỹ thuật phức tạp (QR/Tunnel, SignalR, HMAC, SP/Trigger, 6 vai trò) bằng ví dụ đời thường |
| 12 | [12_BANG_TRA_CUU_NHANH.md](BAO_VE/12_BANG_TRA_CUU_NHANH.md) | 1 trang A4 mang vào phòng bảo vệ (tài khoản, URL, mã demo, 10 con số cần nhớ) |

## 2. Tài Liệu Hỗ Trợ Hiện Hành

- [TAI_KHOAN_DEMO.md](TAI_KHOAN_DEMO.md) — Danh sách đầy đủ tài khoản demo & thứ tự demo 3 tài khoản (còn đúng 100%).
- [HANDOFF.md](HANDOFF.md) — Nhật ký bàn giao các đợt nâng cấp (phần cuối từ G2.1 là hiện hành; các mục cũ phía trên ghi nhận lịch sử).

## 3. Rà Soát Tài Liệu Lịch Sử (KHÔNG Xóa — Chỉ Tham Khảo)

| Tệp tài liệu cũ | Trạng thái | Điểm lệch chính so với code hiện tại |
|---|---|---|
| `BANG_TRA_CUU_QUY_TRINH.md` | Lệch | Còn nhắc `/CheckIn`, `/Admin/SuCo`, `/Admin/KetCa` (đã gỡ). |
| `DOI_CHIEU_WORD_VA_CODE.md` | Lệch | Còn nhắc `/CheckIn`, `KhieuNai` (đã gỡ). |
| `KET_QUA_KIEM_THU.md` | Lệch | Ghi số liệu kiểm thử bản V4 cũ có `/CheckIn`, `EmailQueue`, `KetCa`. |
| `MA_TRAN_BAM_THU_V4.md` | Lệch | Còn nhắc `/Admin/SuCo`, `/CheckIn`, `KetCa`. |
| `QUYET_DINH_THIET_KE.md` | Lệch nhẹ | Còn nhắc `EmailQueue` (đã gỡ màn hình quản trị). |
| `SIMPLIFIED_BOOKING.md` | Lệch nhẹ | Còn nhắc `KhieuNai` và giai đoạn trung gian trước khi khôi phục `/Admin/VanHanh`. |
| `UAT_2026-12-03.md` / `UAT_2026-12-04.md` | Lệch | Kiểm thử bản trước khi gỡ `/CheckIn`, `KhieuNai`, `/Admin/DanhMuc` và thêm QR điện thoại. |
| `WORD_CODE_DELTA.md` | Lệch | Ghi 46 bảng (hiện là **45 bảng** sau khi bỏ `KhieuNai`, thêm `PaymentQrSession`), còn nhắc `/Admin/SuCo`, `/Admin/DanhMuc`, `/CheckIn`, `KetCa`. |
| `PHAN_TICH_THAM_KHAO.md` | Tham khảo | Tài liệu phân tích tham khảo ban đầu, không chứa route bị gỡ. |
| `TEST_DONG_THOI.md` | Tham khảo | Báo cáo kiểm thử tranh chấp ghế đồng thời (cơ chế `SERIALIZABLE` + `UPDLOCK` vẫn giữ nguyên). |

## 4. Kết Quả Đối Chiếu Tự Động (`docs/BAO_VE/` vs Code & CSDL)

- **Route:** 38/38 route hoạt động đều khớp `Controllers/*.cs` và `Program.cs` (`/CheckIn` chỉ xuất hiện ở mục "Phạm vi không làm" và Câu 23 giải thích lý do lược bỏ).
- **Phân hệ đã gỡ:** 0 lần nhắc nhầm như tính năng đang hoạt động (`KetCa`, `KhieuNai`, `EmailQueue`, `/Admin/SuCo`, `/Admin/DanhMuc`, `Gantt`).
- **CSDL:** 45/45 bảng trong `05_TU_DIEN_DU_LIEU.md` và 24/24 thực thể trong `04_SO_DO.md` khớp 100% `QL_DatVeMayBay/Database/QL_DatVeMayBay.sql`.
- **Dữ liệu & Tài khoản demo:** 11/11 mã (`DEMO_FULL1`, `DEMO_FULL2`, `DEMO_CANCEL`, `PNRDM_CANC`, `PNRDM_PART`, `DEMO_OFF26`, `HDDM_M1`..`HDDM_M5`) khớp `Seed_DemoBoSung.sql`; 6 tài khoản nhân viên (`admin`, `cskh`, `thungan`, `vanhanh`, `banve`, `sanbay`) + `duyenan@gmail.com` khớp `TAI_KHOAN_DEMO.md` và CSDL.
- **Sơ đồ Mermaid:** 13/13 sơ đồ trong `02_USE_CASE.md` (3) và `04_SO_DO.md` (10) đã biên dịch thật bằng `@mermaid-js/mermaid-cli` (0 lỗi cú pháp) và xuất ảnh PNG tại `docs/BAO_VE/hinh/`.
