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

        public static bool IsTeamLead(this ClaimsPrincipal? user)
        {
            if (!user.IsStaff()) return false;
            int role = user.GetRoleId();
            if (role == 1 || role == 5) return true;
            return user?.FindFirstValue(SkyClaimTypes.LaTruongNhom) == "1";
        }

        public static bool HasStaffRole(this ClaimsPrincipal? user, params int[] allowedRoles)
        {
            if (!user.IsStaff()) return false;
            int role = user.GetRoleId();
            return role == 1 || allowedRoles.Contains(role);
        }
    }
}
