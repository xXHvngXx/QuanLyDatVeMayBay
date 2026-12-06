using System.Data;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;

namespace QL_DatVeMayBay.Services;

public static class SavedVoucherService
{
    public static DataTable List(string customer) => DatabaseHelper.ExecuteQuery("""
        SELECT k.MaKM,k.TenKM FROM dbo.VoucherDaLuu v JOIN dbo.KhuyenMai k ON v.MaKM=k.MaKM
        WHERE v.MaKH=@KH AND k.TrangThai=1 AND k.SoLuong>0 AND CAST(GETDATE() AS date) BETWEEN k.NgayBatDau AND k.NgayKetThuc
          AND (k.MaKHApDung IS NULL OR k.MaKHApDung=@KH) ORDER BY v.NgayLuu DESC,k.MaKM;
        """, CommandType.Text, new SqlParameter("@KH", customer));

    public static bool Save(string customer,string code) => Convert.ToInt32(DatabaseHelper.ExecuteScalar("""
        SET XACT_ABORT ON;
        BEGIN TRAN;
        DECLARE @ok int=0;
        IF EXISTS (SELECT 1 FROM dbo.KhuyenMai WHERE MaKM=@KM AND TrangThai=1
            AND CAST(GETDATE() AS date) BETWEEN NgayBatDau AND NgayKetThuc AND (MaKHApDung IS NULL OR MaKHApDung=@KH))
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM dbo.VoucherDaLuu WITH (UPDLOCK,HOLDLOCK) WHERE MaKH=@KH AND MaKM=@KM)
                INSERT dbo.VoucherDaLuu (MaKH,MaKM) VALUES (@KH,@KM);
            SET @ok=1;
        END;
        COMMIT;
        SELECT @ok;
        """, CommandType.Text, new SqlParameter("@KH", customer), new SqlParameter("@KM", code)))==1;
}
