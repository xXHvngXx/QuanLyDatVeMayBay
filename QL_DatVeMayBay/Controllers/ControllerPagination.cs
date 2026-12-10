using System.Data;
using Microsoft.AspNetCore.Mvc;
using QL_DatVeMayBay.Models;

namespace QL_DatVeMayBay.Controllers;

internal static class ControllerPagination
{
    public static DataTable ShowPage(this Controller controller, PagedResult result)
    {
        controller.ViewBag.Page = result.Page;
        controller.ViewBag.PageSize = result.PageSize;
        controller.ViewBag.TotalPages = result.TotalPages;
        controller.ViewBag.TotalRows = result.TotalRows;
        return result.Rows;
    }
}
