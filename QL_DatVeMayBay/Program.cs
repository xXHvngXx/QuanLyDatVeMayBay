using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.WebEncoders;
using QL_DatVeMayBay.Data;
using QL_DatVeMayBay.Hubs;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;
using System.Text.Encodings.Web;
using System.Text.Unicode;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<WebEncoderOptions>(options =>
{
    options.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All);
});

builder.Services.AddScoped<QL_DatVeMayBay.Services.AdminReportingService>();
builder.Services.AddScoped<QL_DatVeMayBay.Services.BookingPaymentPageService>();
builder.Services.AddScoped<QL_DatVeMayBay.Services.InvoiceDocumentService>();
builder.Services.AddScoped<QL_DatVeMayBay.Services.StaffQueueService>();
builder.Services.AddScoped<QL_DatVeMayBay.Services.CustomerAccountService>();
builder.Services.AddScoped<QL_DatVeMayBay.Services.SupportDeskQueries>();
builder.Services.AddScoped<QL_DatVeMayBay.Services.PromotionCatalogService>();
builder.Services.AddScoped<QL_DatVeMayBay.Services.BookingSelectionService>();
builder.Services.AddControllersWithViews(options =>
    options.Filters.Add<QL_DatVeMayBay.Controllers.AdminReturnUrlFilter>());
builder.Services.AddHttpContextAccessor();
builder.Services.AddSignalR();

// Cookie Authentication & Role-based Authorization Policies
static bool IsAjaxOrJsonRequest(HttpRequest req)
{
    if (string.Equals(req.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase))
        return true;
    string accept = req.Headers["Accept"].ToString();
    if (!string.IsNullOrWhiteSpace(accept) && accept.Contains("application/json", StringComparison.OrdinalIgnoreCase) && !accept.Contains("text/html", StringComparison.OrdinalIgnoreCase))
        return true;
    string p = req.Path.Value ?? "";
    return p.StartsWith("/ThongBao/Latest", StringComparison.OrdinalIgnoreCase)
        || p.StartsWith("/ThongBao/MarkReadAjax", StringComparison.OrdinalIgnoreCase)
        || p.StartsWith("/HoTro/WidgetInit", StringComparison.OrdinalIgnoreCase)
        || p.StartsWith("/HoTro/SyncMessages", StringComparison.OrdinalIgnoreCase)
        || p.StartsWith("/HoTro/UploadImage", StringComparison.OrdinalIgnoreCase)
        || p.StartsWith("/Booking/GetAvailableSeats", StringComparison.OrdinalIgnoreCase);
}

builder.Services.AddAuthentication(AuthSchemes.Cookie)
    .AddCookie(AuthSchemes.Cookie, options =>
    {
        options.Cookie.Name = "SkyVN.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Home/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Events = new CookieAuthenticationEvents
        {
            OnValidatePrincipal = async ctx =>
            {
                var principal = ctx.Principal;
                if (principal == null || !principal.IsStaff()) return;
                var config = ctx.HttpContext.RequestServices.GetRequiredService<IConfiguration>();
                try
                {
                    using var conn = new SqlConnection(config.GetConnectionString("DefaultConnection"));
                    await conn.OpenAsync(ctx.HttpContext.RequestAborted);
                    using var cmd = new SqlCommand("SELECT RoleID,LaTruongNhom FROM dbo.NhanVien WHERE MaNV=@NV AND TrangThai=1;", conn);
                    cmd.Parameters.AddWithValue("@NV", principal!.GetUserId()!);
                    using var reader = await cmd.ExecuteReaderAsync(ctx.HttpContext.RequestAborted);
                    if (await reader.ReadAsync(ctx.HttpContext.RequestAborted) && reader.GetInt32(0) == principal.GetRoleId() &&
                        reader.GetBoolean(1) == (principal.FindFirst(SkyClaimTypes.LaTruongNhom)?.Value == "1"))
                        return;
                }
                catch (SqlException)
                {
                    // Không cấp quyền nhân viên khi không kiểm tra được trạng thái tài khoản.
                }
                ctx.RejectPrincipal();
            },
            OnRedirectToLogin = ctx =>
            {
                string origPathAndQuery = ctx.Request.Path + ctx.Request.QueryString;
                string safeReturn = LoginReasonCatalog.SanitizeReturnUrl(origPathAndQuery, ctx.Request.Headers["Referer"].ToString(), ctx.Request.Host.Value);
                string loginUrl = $"/Account/Login?returnUrl={Uri.EscapeDataString(string.IsNullOrEmpty(safeReturn) ? "/" : safeReturn)}";
                if (LoginReasonCatalog.IsPostOnlyPath(origPathAndQuery) || HttpMethods.IsPost(ctx.Request.Method))
                    loginUrl += $"&postAction={Uri.EscapeDataString(ctx.Request.Path.Value ?? "")}";

                if (IsAjaxOrJsonRequest(ctx.Request))
                {
                    ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    ctx.Response.ContentType = "application/json; charset=utf-8";
                    return ctx.Response.WriteAsJsonAsync(new
                    {
                        code = "LOGIN_REQUIRED",
                        message = "Phiên đăng nhập đã hết hoặc bạn chưa đăng nhập. Vui lòng đăng nhập để tiếp tục.",
                        loginUrl
                    });
                }

                ctx.Response.Redirect(loginUrl);
                return Task.CompletedTask;
            },
            OnRedirectToAccessDenied = ctx =>
            {
                string origPathAndQuery = ctx.Request.Path + ctx.Request.QueryString;
                string accessDeniedUrl = $"/Home/AccessDenied?returnUrl={Uri.EscapeDataString(origPathAndQuery)}";

                if (IsAjaxOrJsonRequest(ctx.Request))
                {
                    ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                    ctx.Response.ContentType = "application/json; charset=utf-8";
                    return ctx.Response.WriteAsJsonAsync(new
                    {
                        code = "WRONG_ROLE",
                        message = "Tài khoản hiện tại không thuộc nhóm quyền được phép thực hiện thao tác này.",
                        accessDeniedUrl
                    });
                }

                ctx.Response.Redirect(accessDeniedUrl);
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(AuthPolicies.KhachHang, p => p.RequireClaim(SkyClaimTypes.UserType, "KH"));
    options.AddPolicy(AuthPolicies.NhanVien, p => p.RequireClaim(SkyClaimTypes.UserType, "NV"));
    options.AddPolicy(AuthPolicies.QuanTri, p => p.RequireAssertion(ctx => ctx.User.HasStaffRole(1)));
    options.AddPolicy(AuthPolicies.ThuNgan, p => p.RequireAssertion(ctx => ctx.User.HasStaffRole(2)));
    options.AddPolicy(AuthPolicies.BanVe, p => p.RequireAssertion(ctx => ctx.User.HasStaffRole(3)));
    options.AddPolicy(AuthPolicies.CSKH, p => p.RequireAssertion(ctx => ctx.User.HasStaffRole(4)));
    options.AddPolicy(AuthPolicies.VanHanh, p => p.RequireAssertion(ctx => ctx.User.HasStaffRole(5)));
    options.AddPolicy(AuthPolicies.SanBay, p => p.RequireAssertion(ctx => ctx.User.HasStaffRole(6)));
    options.AddPolicy(AuthPolicies.TruongNhom, p => p.RequireAssertion(ctx => ctx.User.IsTeamLead()));
});

// Core Services
builder.Services.AddScoped<IPaymentGateway, SandboxPaymentGateway>();
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddScoped<PasswordResetMailer>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<ITimelineService, TimelineService>();
builder.Services.AddScoped<IAssignmentService, AssignmentService>();
builder.Services.AddScoped<IPdfDocumentService, PdfDocumentService>();
builder.Services.AddScoped<IPricingService, PricingService>();
builder.Services.AddScoped<ISeatService, SeatService>();
builder.Services.AddScoped<IBookingService, BookingService>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<ITicketService, TicketService>();
builder.Services.AddScoped<IRefundService, RefundService>();
builder.Services.AddScoped<IPromotionLoyaltyService, PromotionLoyaltyService>();
builder.Services.AddScoped<IChatService, ChatService>();
builder.Services.AddScoped<IStaffWorkflowService, StaffWorkflowService>();

// Background Services
builder.Services.AddSingleton<PublicTunnelService>();
builder.Services.AddSingleton<IPublicTunnelService>(sp => sp.GetRequiredService<PublicTunnelService>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<PublicTunnelService>());
builder.Services.AddSingleton<SeatHoldCleanupService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<SeatHoldCleanupService>());
builder.Services.AddHostedService<SlaMonitorBackgroundService>();
builder.Services.AddHostedService<FlightReminderBackgroundService>();

// Health Check (kiểm tra kết nối SQL Server)
builder.Services.AddHealthChecks()
    .AddCheck("sqlserver", () =>
    {
        try
        {
            string? connStr = builder.Configuration.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(connStr))
                return HealthCheckResult.Unhealthy("Thiếu chuỗi kết nối DefaultConnection.");
            using var conn = new SqlConnection(connStr);
            conn.Open();
            using var cmd = new SqlCommand("SELECT 1;", conn);
            cmd.ExecuteScalar();
            return HealthCheckResult.Healthy("SQL Server sẵn sàng.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Không kết nối được SQL Server.", ex);
        }
    });

builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

// Tự động dò SQL Server trên máy tính hiện tại khi chạy Development (hỗ trợ ., .\SQLEXPRESS, (localdb)\MSSQLLocalDB)
static bool CanConnectSql(string connStr)
{
    if (string.IsNullOrWhiteSpace(connStr)) return false;
    try
    {
        var csb = new SqlConnectionStringBuilder(connStr) { ConnectTimeout = 2 };
        using var conn = new SqlConnection(csb.ConnectionString);
        conn.Open();
        using var cmd = new SqlCommand("SELECT 1;", conn);
        cmd.ExecuteScalar();
        return true;
    }
    catch
    {
        return false;
    }
}

string? configuredConn = builder.Configuration.GetConnectionString("DefaultConnection");
if (builder.Environment.IsDevelopment() && !CanConnectSql(configuredConn ?? string.Empty))
{
    string[] fallbacks =
    {
        "Server=.;Database=QL_DatVeMayBay;Integrated Security=True;TrustServerCertificate=True;",
        "Server=.\\SQLEXPRESS;Database=QL_DatVeMayBay;Integrated Security=True;TrustServerCertificate=True;",
        "Server=(localdb)\\MSSQLLocalDB;Database=QL_DatVeMayBay;Integrated Security=True;TrustServerCertificate=True;"
    };
    foreach (var candidate in fallbacks)
    {
        if (CanConnectSql(candidate))
        {
            builder.Configuration["ConnectionStrings:DefaultConnection"] = candidate;
            break;
        }
    }
    if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("DefaultConnection")))
        builder.Configuration["ConnectionStrings:DefaultConnection"] = fallbacks[0];
}

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

DatabaseHelper.Initialize(builder.Configuration);

var app = builder.Build();

// Tự tạo các thư mục cần thiết để không lỗi trên máy mới
Directory.CreateDirectory(Path.Combine(app.Environment.ContentRootPath, "App_Data", "fonts"));
Directory.CreateDirectory(Path.Combine(app.Environment.WebRootPath, "uploads", "chat"));

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}
else
{
    app.UseExceptionHandler("/Home/Error");
}

app.UseForwardedHeaders();
app.UseStatusCodePagesWithReExecute("/Home/StatusCodeError", "?code={0}");
// Không redirect HTTPS khi chạy sau Public Tunnel (Cloudflare/localhost.run đã terminate SSL sẵn)
if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}
app.UseStaticFiles();

app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = async (context, report) =>
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        var payload = new
        {
            status = report.Status.ToString(),
            timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            checks = report.Entries.Select(e => new { name = e.Key, status = e.Value.Status.ToString(), description = e.Value.Description })
        };
        await context.Response.WriteAsJsonAsync(payload);
    }
});

app.MapHub<SeatHub>("/seatHub");
app.MapHub<NotificationHub>("/notificationHub");
app.MapHub<ChatHub>("/chatHub");

app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}");

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
