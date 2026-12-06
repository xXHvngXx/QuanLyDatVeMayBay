using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Routing;

namespace QL_DatVeMayBay.Controllers;

internal sealed class AdminReturnUrlFilter(IUrlHelperFactory urls) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var request = context.HttpContext.Request;
        if (!HttpMethods.IsPost(request.Method) || !request.Path.StartsWithSegments("/Admin"))
        {
            await next();
            return;
        }

        string? returnUrl = request.HasFormContentType
            ? (await request.ReadFormAsync(request.HttpContext.RequestAborted))["returnUrl"].FirstOrDefault()
            : null;
        returnUrl ??= request.Query["returnUrl"].FirstOrDefault();
        var result = await next();
        if (result.Result is RedirectToActionResult or RedirectToRouteResult or RedirectResult
            && urls.GetUrlHelper(context).IsLocalUrl(returnUrl))
            result.Result = new LocalRedirectResult(returnUrl!);
    }
}
