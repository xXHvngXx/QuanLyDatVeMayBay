using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace QL_DatVeMayBay.TagHelpers;

[HtmlTargetElement("form", Attributes = "method")]
public sealed class AdminReturnUrlTagHelper : TagHelper
{
    [ViewContext]
    [HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = null!;

    public override int Order => 1000;

    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        var request = ViewContext.HttpContext.Request;
        if (!request.Path.StartsWithSegments("/Admin")
            || !string.Equals(output.Attributes["method"]?.Value?.ToString(), "post", StringComparison.OrdinalIgnoreCase)
            || output.Attributes["action"]?.Value?.ToString()?.StartsWith(request.PathBase + "/Admin/", StringComparison.OrdinalIgnoreCase) != true)
            return;

        var content = await output.GetChildContentAsync();
        if (content.GetContent().Contains("name=\"returnUrl\"", StringComparison.OrdinalIgnoreCase))
            return;

        output.PostContent.AppendHtml("<input type=\"hidden\" name=\"returnUrl\" value=\"");
        output.PostContent.Append(request.PathBase + request.Path + request.QueryString);
        output.PostContent.AppendHtml("\" />");
    }
}
