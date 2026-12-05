using System.Security.Claims;

namespace QL_DatVeMayBay.Security
{
    public static class AuthSchemes
    {
        public const string Cookie = "SkyVNCookieAuth";
    }

    public static class SkyClaimTypes
    {
        public const string UserType = "UserType";         // "KH" | "NV"
        public const string UserId = "UserId";             // MaKH | MaNV
        public const string RoleId = "RoleID";             // "1".."6" (for NV)
        public const string RoleName = "RoleName";
        public const string HoTen = "HoTen";
        public const string LaTruongNhom = "LaTruongNhom"; // "1" | "0"
        public const string Email = "Email";
        public const string SDT = "SDT";
    }

    public static class AuthPolicies
    {
        public const string KhachHang = "KhachHang";
        public const string NhanVien = "NhanVien";
        public const string QuanTri = "QuanTri";
        public const string ThuNgan = "ThuNgan";
        public const string BanVe = "BanVe";
        public const string CSKH = "CSKH";
        public const string VanHanh = "VanHanh";
        public const string SanBay = "SanBay";
        public const string TruongNhom = "TruongNhom";
        public const string TaiChinhBaoCao = "TaiChinhBaoCao";
        public const string XemYeuCau = "XemYeuCau";
        public const string DanhMucCauHinh = "DanhMucCauHinh";
        public const string DuyetKetCa = "DuyetKetCa";
    }

    public static class ClaimsPrincipalExtensions
    {
        public static bool IsCustomer(this ClaimsPrincipal? user) =>
            user?.Identity?.IsAuthenticated == true &&
            string.Equals(user.FindFirstValue(SkyClaimTypes.UserType), "KH", StringComparison.OrdinalIgnoreCase);

        public static bool IsStaff(this ClaimsPrincipal? user) =>
            user?.Identity?.IsAuthenticated == true &&
            string.Equals(user.FindFirstValue(SkyClaimTypes.UserType), "NV", StringComparison.OrdinalIgnoreCase);

        public static string? GetUserType(this ClaimsPrincipal? user) =>
            user?.FindFirstValue(SkyClaimTypes.UserType);

        public static string? GetUserId(this ClaimsPrincipal? user) =>
            user?.FindFirstValue(SkyClaimTypes.UserId);

        public static string GetDisplayName(this ClaimsPrincipal? user) =>
            user?.FindFirstValue(SkyClaimTypes.HoTen) ?? user?.Identity?.Name ?? string.Empty;

        public static int GetRoleId(this ClaimsPrincipal? user) =>
            int.TryParse(user?.FindFirstValue(SkyClaimTypes.RoleId), out int r) ? r : 0;

        public static string GetRoleName(this ClaimsPrincipal? user) =>
            user?.FindFirstValue(SkyClaimTypes.RoleName) ?? string.Empty;

        /// <summary>
        /// Chỉ nhân viên được cấp cờ LaTruongNhom = 1 mới là Trưởng nhóm (không tự nâng Role 5 thành Trưởng nhóm).
        /// </summary>
        public static bool IsTeamLead(this ClaimsPrincipal? user)
        {
            if (!user.IsStaff()) return false;
            return user?.FindFirstValue(SkyClaimTypes.LaTruongNhom) == "1";
        }

        /// <summary>
        /// Kiểm tra chặt chẽ theo danh sách RoleID được phép (không dùng wildcard cho Admin RoleID=1 thực hiện thay nghiệp vụ nhân viên).
        /// </summary>
        public static bool HasStaffRole(this ClaimsPrincipal? user, params int[] allowedRoles)
        {
            if (!user.IsStaff()) return false;
            int role = user.GetRoleId();
            return allowedRoles.Contains(role);
        }
    }
}
