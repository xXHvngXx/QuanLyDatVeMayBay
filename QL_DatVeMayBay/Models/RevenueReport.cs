namespace QL_DatVeMayBay.Models;

public sealed record RevenueLine(string Airline, string Route, int TicketCount,
    decimal Fares, decimal Services, decimal Exchange, decimal Refunds)
{
    public decimal Gross => Fares + Services + Exchange;
    public decimal Net => Gross - Refunds;
}

public sealed record RevenueReport(DateTime From, DateTime Through, string Period, string? Airline, string? Route,
    IReadOnlyList<RevenueLine> Lines)
{
    public RevenueLine Total => new("Tổng cộng", "", Lines.Sum(l => l.TicketCount),
        Lines.Sum(l => l.Fares), Lines.Sum(l => l.Services), Lines.Sum(l => l.Exchange), Lines.Sum(l => l.Refunds));
}
