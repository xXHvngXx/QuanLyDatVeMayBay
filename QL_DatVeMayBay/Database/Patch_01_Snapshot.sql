-- ============================================================================
-- Patch_01_Snapshot.sql (Idempotent)
-- Bật READ_COMMITTED_SNAPSHOT cho CSDL QL_DatVeMayBay để truy vấn đọc (Trang chủ,
-- Tra cứu vé) không bị block/timeout khi tiến trình nền SeatHoldCleanupService
-- đang cập nhật/giải phóng đơn giữ chỗ quá hạn.
-- KHÔNG thay đổi bất kỳ bảng, cột, khóa, view hay stored procedure nào.
-- ============================================================================
USE master;
GO

IF DB_ID(N'QL_DatVeMayBay') IS NULL
BEGIN
    RAISERROR(N'Chưa tồn tại CSDL QL_DatVeMayBay. Vui lòng chạy QL_DatVeMayBay.sql trước.', 16, 1);
    RETURN;
END
GO

IF EXISTS (
    SELECT 1
    FROM sys.databases
    WHERE name = N'QL_DatVeMayBay'
      AND is_read_committed_snapshot_on = 0
)
BEGIN
    ALTER DATABASE [QL_DatVeMayBay]
        SET READ_COMMITTED_SNAPSHOT ON
        WITH ROLLBACK IMMEDIATE;
    PRINT N'Đã bật READ_COMMITTED_SNAPSHOT ON cho QL_DatVeMayBay.';
END
ELSE
BEGIN
    PRINT N'QL_DatVeMayBay đã bật READ_COMMITTED_SNAPSHOT ON từ trước (không cần thay đổi).';
END
GO
