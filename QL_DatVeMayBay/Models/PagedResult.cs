using System.Data;

namespace QL_DatVeMayBay.Models;

public sealed record PagedResult(DataTable Rows, int Page, int PageSize, int TotalRows)
{
    public int TotalPages => (int)Math.Ceiling((double)TotalRows / PageSize);
}
