# Bàn giao backend

## Nền tảng

- Build nền với --no-restore thành công, 0 cảnh báo, 0 lỗi. Bản cuối đã chạy dotnet build đầy đủ bằng tài khoản Windows có quyền đọc NuGet.Config.
- Bản mã nguồn được cung cấp thiếu metadata Git. Đã khởi tạo Git cục bộ và lưu snapshot của lượt đầu ở commit S0. Các bước làm tiếp có commit riêng. Snapshot này không chứa lịch sử Git gốc.
- Kiểm thử script trên một database SQL Server dùng một lần. Đổi tên cơ sở dữ liệu, các login và job có trong script trước khi chạy để tránh đụng dữ liệu hiện tại.

## Tiến độ

- C0. Cập nhật .gitignore, giữ uploads/.gitkeep, chuyển chuỗi kết nối và bí mật thanh toán Development sang cấu hình riêng. README có hướng dẫn và tệp cấu hình mẫu.
- C1. Gộp POST vận hành và ưu đãi. Dời khóa tài khoản nhân viên và duyệt chuyển khoản sang StaffWorkflowController. Duyệt chuyển khoản giữ thủ tục SQL áp dụng khóa 10 phút, audit và SignalR. Bỏ nút quét thủ công và chuyển batch giải phóng ghế từ SP cursor vào SeatHoldCleanupService để giữ nguyên luồng dọn nền và thông báo.
- C2. Dashboard còn sáu KPI và hai báo cáo. Thêm danh sách đánh giá, bộ phân trang chung và trang 10/20/50 dòng cho Thu ngân (VietQR, VAT, Hoàn tiền), Yêu cầu, Khiếu nại, Khuyến mãi, Nhân sự, Khách hàng, Nhật ký hệ thống. Liên kết phân trang giữ tham số lọc. POST /Admin nhận returnUrl nội bộ để giữ trang và tab.
- C3. Tra cứu các chuyến đổi theo từng mã vé và kiểm tra lại tuyến, chỗ trống, giờ bay và vé em bé khi gửi yêu cầu. Chặn đổi ghế, đổi chuyến, hủy, sửa thông tin vé và check-in khi chuyến đã khởi hành. Đồng nhất điều kiện đọc và gửi đánh giá. BM5 web và PDF dùng giá cũ đã lưu, lấy giá từ vé cho yêu cầu cũ thiếu giá.
- C4. Xóa bốn SP và hai hàm sau khi rà tham chiếu. Giữ sp_TinhVoucherSkyVN do các thủ tục đặt vé và chuyển khoản gọi. Trigger có tác dụng theo sự kiện CSDL. README ghi số đối tượng từ câu lệnh CREATE ở script cài mới. Đã rà tham chiếu toàn mã nguồn và bỏ partial _ValidationScriptsPartial.cshtml vì không có nơi gọi. Giữ các controller, tag helper và extension được framework hoặc DI gọi.
- C5. Thuế đọc từ CauHinhThuePhi qua fn_LayThuePhi. PHI_DOI_VE áp dụng mọi hạng cho yêu cầu mới. BM5/PDF dùng phí đã ghi của yêu cầu để khớp giao dịch lịch sử. Với CSDL hiện hữu, dùng BackendCleanupUpgrade.sql thay cho script cài mới có DROP DATABASE.
- C6. Tách BookingLookupController và DocumentController với URL /Booking cũ. Chuyển truy vấn dashboard, nhật ký, email, danh sách quản trị vận hành, một số hàng đợi nhân sự, nghiệp vụ duyệt chuyển khoản và dữ liệu trang thanh toán/hóa đơn vào service. Tách truy vấn Tài khoản, Hỗ trợ, Check-in, Ưu đãi và Khiếu nại ra khỏi controller. Tách tiếp các action tài khoản, yêu cầu hậu mãi và nghiệp vụ tại quầy sang AccountRecoveryController, StaffRequestsController và CounterOperationsController. Các controller nằm trong giới hạn 400 dòng. StaffWorkflow, CounterOperations, StaffRequests, FlightOps, Admin, Tài khoản, Hỗ trợ, Check-in, Ưu đãi và Khiếu nại dùng service cho SQL. Tra cứu, hồ sơ và xác thực vẫn còn một số truy vấn gắn với action.

## Route quản trị

| Cũ | Mới |
| --- | --- |
| POST /Admin/AddFlight | POST /Admin/VanHanh/CreateFlight |
| POST /Admin/UpdateFlightStatus | POST /Admin/VanHanh/UpdateStatus |
| POST /Admin/AddPromo | POST /Admin/KhuyenMai/Save |
| POST /Admin/TogglePromo | POST /Admin/KhuyenMai/Toggle |
| POST /Admin/ToggleStaff | POST /Admin/NhanSu/Toggle |
| POST /Admin/ApprovePayment | POST /Admin/ThuNgan/Approve |
| POST /Admin/RunCleanupCursor | Đã bỏ. Tác vụ nền tiếp tục dọn giữ chỗ. |
| /Admin/Dashboard?tab=orders | /Admin/ThuNgan?tab=vietqr |
| /Admin/Dashboard?tab=refunds | /Admin/YeuCau |
| /Admin/Dashboard?tab=flights | /Admin/VanHanh |
| /Admin/Dashboard?tab=promos | /Admin/KhuyenMai |
| /Admin/Dashboard?tab=staff | /Admin/NhanSu |
| /Admin/Dashboard?tab=reviews | GET /Admin/DanhGia |

Đường dẫn Dashboard vẫn mở tổng quan khi truy cập URL có tham số tab cũ. Các đường dẫn /Booking/Lookup, MyBookings, BuyAddonAfterBooking, ChangeSeatAfterBooking, GetAvailableSeats, GetSeatMapStatus, CancelTicket, RescheduleTicket và SubmitReview thuộc BookingLookupController. Invoice, RequestVatInvoice, ExportETicketPdf, ItineraryForm, CancellationForm và ExchangeForm thuộc DocumentController, cùng tiền tố /Booking.

Các route công khai /Account/Register, ForgotPassword, ResetPassword, ChangePassword và các URL hiện có cho /Admin/YeuCau, /Admin/BanVeQuay, /Admin/KetCa, /Admin/CheckInQuay được giữ lại khi đổi controller.

## View đã sửa

- Views/_ViewImports.cshtml
- Account/Login.cshtml, Account/Register.cshtml, Account/ForgotPassword.cshtml, Account/ResetPassword.cshtml, TaiKhoan/Index.cshtml
- Admin/Dashboard.cshtml, Admin/AuditLog.cshtml
- Booking/Lookup.cshtml, Booking/MyBookings.cshtml, Booking/_FlightReview.cshtml, Booking/Payment.cshtml, Booking/SelectSeats.cshtml
- Booking/ItineraryForm.cshtml, Booking/CancellationForm.cshtml, Booking/ExchangeForm.cshtml, Booking/Invoice.cshtml
- Complaints/Queue.cshtml, FlightOps/DanhMuc.cshtml, FlightReviews/Index.cshtml
- Home/AccessDenied.cshtml, Home/NotFoundPage.cshtml, Home/Index.cshtml, HoTro/AdminInbox.cshtml
- Shared/_Layout.cshtml, Shared/_StaffLayout.cshtml, Shared/_Pager.cshtml, Shared/_ChatWidget.cshtml. Đã xóa Shared/_ValidationScriptsPartial.cshtml.
- StaffWorkflow/ThuNgan.cshtml, StaffWorkflow/_VatQueue.cshtml, StaffWorkflow/YeuCau.cshtml, StaffWorkflow/NhanSu.cshtml, StaffWorkflow/KhachHang.cshtml, StaffWorkflow/BanVeQuay.cshtml
- UuDai/AdminIndex.cshtml

## Việc giao diện cho lượt sau

- Ẩn thao tác cho vé đã khởi hành trong Lookup và MyBookings. Dùng dropdown Thao tác cho vé.
- Chỉ hiện nút điền tài khoản demo ở Development. Thiết kế lại menu theo vai trò và bố cục tab Thu ngân.
- Làm đẹp _Pager, tách partial/CSS/JS cho Lookup và Home, kiểm tra responsive.

## Quyết định sau bàn giao

Xem mục [Quyết định hợp nhất Codex và Gemini](#quyết-định-hợp-nhất-codex-và-gemini) ở cuối tài liệu.

## Kiểm chứng

- dotnet build bản cuối thành công, 0 lỗi và 0 cảnh báo.
- Chạy cả script cài mới và BackendCleanupUpgrade.sql trên database SQL Server dùng một lần. Kiểm tra 46 bảng, 2 table type, 6 view, 5 function, 6 trigger, 16 SP, thuế nội địa người lớn 220.000đ và phí đổi vé 150.000đ. Dọn database và login kiểm thử sau khi chạy.
- Đăng nhập tài khoản quản trị và khách mẫu. Kiểm tra HTTP 200 cho Dashboard, Đánh giá, ba tab Thu ngân, hai tab Yêu cầu, Khiếu nại, Khuyến mãi, Nhân sự, Khách hàng, AuditLog, Vận hành, Danh mục, Bán vé quầy, Kết ca, Check-in quầy, Việc của tôi, trang tìm chuyến, hồ sơ khách hàng và các trang đăng ký, quên mật khẩu.
- Kiểm tra POST khóa nhân sự giữ tham số lọc và pageSize. Kiểm tra với hồ sơ có dữ liệu cho Lookup, hành trình, hóa đơn, PDF vé điện tử, BM5 và PDF BM5.
- Chưa chạy toàn bộ ma trận UAT BUC01–BUC11 và UC01–UC20 hoặc kiểm thử tải.

---

## Lượt Gemini (Giao diện, Bố cục & Tài liệu — 06/12/2026)

### Đã thực hiện

- **Kiểm tra nền & rà route:** `dotnet build --no-restore` sạch 0 lỗi / 0 cảnh báo ngay từ đầu; rà toàn bộ view và JS xác nhận không còn route quản trị cũ (`AddFlight`, `UpdateFlightStatus`, `AddPromo`, `TogglePromo`, `ToggleStaff`, `ApprovePayment`, `RunCleanupCursor`, `Dashboard?tab=...`).
- **G1 — Menu, bố cục theo vai trò, partial dùng chung & trang Thu ngân:**
  - `Views/Shared/_StaffLayout.cshtml`: gom điều hướng thành 4 nhóm có tiêu đề (**Công việc**, **Bán hàng & Tiền**, **Vận hành**, **Hệ thống**). Mỗi vai trò thường chỉ thấy đúng nhóm/mục của mình (2–4 mục, không vượt 6–7 mục); Admin thấy đủ 4 nhóm và thu gọn được bằng Bootstrap Collapse; sidebar chuyển thành Offcanvas trên màn hình `< lg`.
  - `Controllers/AccountController.cs` (sửa tối thiểu) & `Views/Shared/_Layout.cshtml`: định tuyến đích sau đăng nhập theo vai trò — Thu ngân → `/Admin/ThuNgan`, Bán vé → `/Admin/BanVeQuay`, CSKH → `/Admin/YeuCau`, Vận hành → `/Admin/VanHanh`, Sân bay → `/Admin/CheckInQuay`, Admin → `/Admin/Dashboard`.
  - Tạo 3 partial dùng chung `_PageHeader.cshtml`, `_FilterBar.cshtml`, `_EmptyState.cshtml` và nâng cấp `_Pager.cshtml` (Bootstrap pagination, số dòng 10/20/50, giữ nguyên query lọc). Áp dụng đồng bộ cho toàn bộ trang nhân viên (bao gồm chuyển `Admin/RevenueReport.cshtml` sang `_StaffLayout`) và xóa các nút `← Dashboard` thừa.
  - `Admin/Dashboard.cshtml`: 6 KPI + 6 thẻ *Đi tới nhanh* + 2 biểu đồ Chart.js (tải cục bộ trong trang) + 2 bảng báo cáo đồng nhất `.sky-staff-table`.
  - `StaffWorkflow/ThuNgan.cshtml` & `_VatQueue.cshtml`: 3 tab rõ ràng (**Đối soát VietQR**, **Hóa đơn VAT**, **Hoàn tiền**), bộ lọc `_FilterBar`, bảng cuộn trong khung, `_EmptyState` và `_Pager`.
- **G2 — Sửa giao diện theo lỗi UAT:**
  - Ẩn toàn bộ thao tác trước chuyến (Check-in / Đổi ghế / Đổi chuyến / Hủy vé / Sửa thông tin / Mua thêm dịch vụ) cho vé đã khởi hành (`hoursToFlight <= 0` hoặc chuyến *Đã cất cánh / Đã hạ cánh*), chỉ hiện nhãn **Đã khởi hành** trên cả `Lookup.cshtml` và `MyBookings.cshtml`. Bổ sung cột tính `DaKhoiHanh` (truy vấn đọc nhẹ) trong `BookingLookupController.MyBookings()` và bổ sung `@Html.AntiForgeryToken()` bị thiếu ở modal mua dịch vụ trong `MyBookings.cshtml`.
  - Khung gửi đánh giá (`_FlightReview.cshtml`) hiển thị thống nhất ở cả `MyBookings` lẫn `Lookup` từ `ViewBag.ReviewOptions`.
  - `Views/Account/Login.cshtml`: 3 nút điền nhanh tài khoản demo (**Khách hàng** `duyenan@gmail.com`, **Admin** `admin`, **Thu ngân** `thungan` — mật khẩu `123456`) chỉ render khi `HostEnvironment.IsDevelopment()`, tuyệt đối không hiện ở Production.
  - `Views/Booking/Lookup.cshtml`: thay dãy nút ngang bằng **1 nút chính theo ngữ cảnh** (*Làm thủ tục* trong cửa sổ 24h–60p) + **1 dropdown "Thao tác"** (*Đổi ghế, Đổi chuyến, Sửa thông tin, Hủy vé*), mục bị khóa có lý do ngắn (VD: *"Chỉ đổi được trước giờ bay 24 giờ"*).
  - Form đổi chuyến hiển thị rõ **Phí đổi cố định**, **Chênh lệch giá vé**, **Tổng thu thêm dự kiến** từ số liệu server (`ViewBag.ExchangeFee` + thuế từ `PricingService.GetTaxFeeAsync` truyền qua `BookingLookupController.Lookup()`, không gán cứng).
- **G3 — Gọn Frontend:**
  - Tách `Views/Booking/Lookup.cshtml` (741 → 35 dòng) thành `_LookupSearchForm.cshtml`, `_LookupActionCards.cshtml`, `_LookupTicketList.cshtml`, `_LookupModals.cshtml` và `wwwroot/js/lookup.js`.
  - Tách `Views/Home/Index.cshtml` (1.082 → 34 dòng) thành `_HomeSearchBox.cshtml`, `_HomeFeaturedFlights.cshtml`, `_HomeFlightResults.cshtml`, `_HomeNetworkMap.cshtml` và `wwwroot/js/home.js`.
  - Chuyển style inline lặp lại vào `wwwroot/css/site.css`, gộp các quy tắc Dark Mode trùng lặp, xóa 17 class CSS không sử dụng (đã kiểm tra toàn solution), gỡ `chart.js` thừa khỏi `_Layout.cshtml` và gỡ 3 thẻ tải trùng `signalr.min.js` (v8.0.0) ở `Payment.cshtml`, `SelectSeats.cshtml`, `SelectServices.cshtml`. Sửa nội dung FAQ hoàn vé trong `_ChatWidget.cshtml` cho khớp quy tắc 80/50/0 (72h/24h).
- **G4 — Responsive (390px & 1366px):**
  - Chuyển `body { overflow-x: hidden }` sang `overflow-x: clip` để không phá `sticky-top` trên desktop 1366px mà vẫn chặn tràn ngang trên 390px.
  - Tối ưu mobile 390px: căn giữa nút ≥ 44px, co gọn lưới lịch giá 7 cột, ô hạng vé, sơ đồ ghế `_AircraftSeatMap.cshtml` (`≤ 420px`), `flex-wrap` cho khung tổng tiền/voucher ở `Payment.cshtml` và hàng dịch vụ ở `SelectServices.cshtml`; mọi bảng nhân viên đặt trong `.table-responsive`.
- **G5 — Tài liệu:**
  - Tạo `docs/WORD_CODE_DELTA.md` (4 mục đầy đủ: điểm đã khớp Word, điểm mở rộng vượt Word, lỗi UC18 trong Word cần sửa, bảng ánh xạ 23 lớp phân tích → 46 bảng CSDL thực tế & danh sách 28 bảng chưa có lớp phân tích tương ứng).
  - Cập nhật `README.md`, `docs/DOI_CHIEU_WORD_VA_CODE.md`, `docs/UAT_2026-12-04.md` và rà soát `LoTrinhTest_Update.txt` (ngoài thư mục Git) theo đúng số liệu và luồng mới. Không sửa tệp Word.

### Danh sách tệp đã tạo / sửa ở lượt Gemini

- **Backend tối thiểu (2 tệp):** `Controllers/AccountController.cs`, `Controllers/BookingLookupController.cs`.
- **Layout & Shared Partials (9 tệp):** `Views/Shared/_StaffLayout.cshtml`, `Views/Shared/_Layout.cshtml`, `Views/Shared/_Pager.cshtml`, `Views/Shared/_PageHeader.cshtml` *(mới)*, `Views/Shared/_FilterBar.cshtml` *(mới)*, `Views/Shared/_EmptyState.cshtml` *(mới)*, `Views/Shared/_ChatWidget.cshtml`, `Views/Shared/_AircraftSeatMap.cshtml`.
- **Views Trang chủ, Đặt vé & Đăng nhập (17 tệp):** `Views/Account/Login.cshtml`, `Views/Home/Index.cshtml`, `Views/Home/_HomeSearchBox.cshtml` *(mới)*, `Views/Home/_HomeFeaturedFlights.cshtml` *(mới)*, `Views/Home/_HomeFlightResults.cshtml` *(mới)*, `Views/Home/_HomeNetworkMap.cshtml` *(mới)*, `Views/Booking/Lookup.cshtml`, `Views/Booking/_LookupSearchForm.cshtml` *(mới)*, `Views/Booking/_LookupActionCards.cshtml` *(mới)*, `Views/Booking/_LookupTicketList.cshtml` *(mới)*, `Views/Booking/_LookupModals.cshtml` *(mới)*, `Views/Booking/MyBookings.cshtml`, `Views/Booking/_FlightReview.cshtml`, `Views/Booking/Passengers.cshtml`, `Views/Booking/SelectSeats.cshtml`, `Views/Booking/SelectServices.cshtml`, `Views/Booking/Payment.cshtml`.
- **Views Nhân viên & Quản trị (15 tệp):** `Views/Admin/Dashboard.cshtml`, `Views/Admin/AuditLog.cshtml`, `Views/Admin/EmailQueue.cshtml`, `Views/Admin/RevenueReport.cshtml`, `Views/Complaints/Queue.cshtml`, `Views/FlightReviews/Index.cshtml`, `Views/UuDai/AdminIndex.cshtml`, `Views/HoTro/AdminInbox.cshtml`, `Views/FlightOps/VanHanh.cshtml`, `Views/FlightOps/SuCo.cshtml`, `Views/FlightOps/DanhMuc.cshtml`, `Views/StaffWorkflow/ThuNgan.cshtml`, `Views/StaffWorkflow/_VatQueue.cshtml`, `Views/StaffWorkflow/YeuCau.cshtml`, `Views/StaffWorkflow/ChiTietYeuCau.cshtml`, `Views/StaffWorkflow/ViecCuaToi.cshtml`, `Views/StaffWorkflow/BanVeQuay.cshtml`, `Views/StaffWorkflow/CheckInQuay.cshtml`, `Views/StaffWorkflow/KetCa.cshtml`, `Views/StaffWorkflow/NhanSu.cshtml`, `Views/StaffWorkflow/KhachHang.cshtml`.
- **Static assets (3 tệp):** `wwwroot/css/site.css`, `wwwroot/js/home.js` *(mới)*, `wwwroot/js/lookup.js` *(mới)*.
- **Tài liệu (5 tệp trong repo + 1 tệp ngoài repo):** `docs/WORD_CODE_DELTA.md` *(mới)*, `README.md`, `docs/DOI_CHIEU_WORD_VA_CODE.md`, `docs/UAT_2026-12-04.md`, `docs/HANDOFF.md` (và `LoTrinhTest_Update.txt` ở thư mục gốc bài nộp).

### Còn tồn đọng / Chưa kiểm chứng ở lượt Gemini

- **Chưa chạy ứng dụng và kiểm thử trình duyệt trực tiếp ở 390px / 1366px** (kiểm tra responsive G4 thực hiện qua đọc mã HTML/CSS và build tĩnh; cần mở trình duyệt kiểm tra thực tế và chụp lại ảnh màn hình cho Chương 4 báo cáo nếu nhóm muốn thay bộ ảnh cũ trong `docs/screenshots/`).
- **Chưa chạy lại toàn bộ kịch bản UAT động trên SQL Server** sau các sửa giao diện (đặc biệt: dropdown thao tác trên `Lookup`, ước tính phí đổi chuyến live với nhiều loại hành khách, modal mua dịch vụ trên `MyBookings` sau khi thêm `@Html.AntiForgeryToken()`, và đăng nhập từng role điều hướng đúng trang đích).
- **Thư mục `wwwroot/lib/`** (jQuery, Bootstrap local mặc định của template MVC) hiện không còn được tham chiếu bởi layout nào (ứng dụng dùng Bootstrap 5.3.3 CDN); tạm giữ nguyên để tránh làm phình lịch sử Git và phòng trường hợp chạy demo không có Internet.

### Quyết định hợp nhất Codex và Gemini

1. **Giữ ba bảng hỗ trợ.** MauTraLoiNhanh phục vụ CSKH, HanhKhachLuuSan lưu hành khách dùng lại khi đặt vé và TheoDoiGia hỗ trợ thông báo giá. Báo cáo ghi các bảng này ở thiết kế triển khai bên cạnh mô hình 23 lớp phân tích.
2. **Giữ dữ liệu mẫu quốc tế.** BKK, SIN, ICN, các tuyến tương ứng và cấu hình thuế quốc tế phục vụ khả năng mở rộng. Phạm vi đồ án và danh mục tìm kiếm trên trang chủ là nội địa Việt Nam.
3. **Dùng bản Word đồng bộ.** Nhom10_QLDatVeMayBay_DongBo.docx được tạo từ bản có đủ Chương 3–5 trong thư mục bài nộp. Bản đồng bộ sửa UC18, ghi rõ 46 bảng, sáu vai trò, ba hạng ghế và phạm vi VietQR, tiền mặt/POS và VNPay/MoMo mô phỏng trong Development.
4. **Trình diễn có Internet.** Giữ cách nạp thư viện giao diện hiện tại qua CDN. Buổi trình diễn cần kết nối mạng để nạp đầy đủ thư viện và phông chữ. Chế độ offline là phương án dự phòng nếu địa điểm bảo vệ không có mạng.


---

## G2.1 — Hủy chuyến tự sinh hoàn tiền 100% & Sắp xếp thống nhất (06/12/2026)

- **Luồng "Hãng hủy chuyến":** Khi Admin/Vận hành hủy chuyến chưa khởi hành tại `/Admin/VanHanh`, trong cùng 1 SQL Transaction (`SERIALIZABLE`), hệ thống đổi `ChuyenBay.TrangThai = N'Đã hủy'`, tự tạo yêu cầu hoàn 100% (giá vé + thuế phí + dịch vụ đã mua, `PhiPhat = 0`, `DoSuCoChuyenBay = 1`, `LyDo = N'Hãng huỷ chuyến <MaCB>'`, chống trùng), giải phóng ghế (`VeMayBay.TrangThai = N'Đã hủy'` kích hoạt trigger nhả ghế & đồng bộ PNR), gửi thông báo khách và hiện link sang `/Admin/YeuCau?chuyenBay=<MaCB>`.
- **Duyệt hàng loạt 1 lần bấm:** Tại `/Admin/YeuCau`, nút **"Duyệt tất cả yêu cầu của chuyến X"** (`POST /Admin/YeuCau/BatchApproveFlightCancel`, policy `CSKH` gồm Admin/CSKH) duyệt gọn & ghi giao dịch hoàn `HoanTien` (`Đã chi`) + audit + timeline + thông báo khách. Luồng khách tự hủy vẫn giữ nguyên tách biệt người duyệt (CSKH) và người chi tiền (Thu ngân).
- **Sắp xếp thống nhất:** `_FilterBar.cshtml` thêm chọn **Sắp xếp** (Mặc định / Mới nhất / Cũ nhất) bằng danh sách trắng (`StaffQueueService.NormalizeSort`), `_Pager.cshtml` giữ tham số khi chuyển trang; các hàng đợi công việc ưu tiên trạng thái khẩn cấp + thời gian mới nhất + ID giảm dần; chuyến bay ưu tiên chuyến sắp tới gần nhất.
