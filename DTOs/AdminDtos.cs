namespace Rabbent.Api.DTOs;

public class DashboardStatsDto
{
    public int TotalCustomers { get; set; }
    public int TotalProducts { get; set; }
    public int TotalCategories { get; set; }
    public int TotalOrders { get; set; }
    public int PendingOrders { get; set; }
    public int DeliveredOrders { get; set; }
    public int CancelledOrders { get; set; }
    public decimal TotalRevenue { get; set; }
    public decimal TodayRevenue { get; set; }
    public decimal MonthRevenue { get; set; }
    public decimal AverageOrderValue { get; set; }
    public int LowStockVariants { get; set; }
    public List<OrderSummaryDto> RecentOrders { get; set; } = new();
    public List<StatusCountDto> OrdersByStatus { get; set; } = new();
    public List<RevenuePointDto> RevenueLast7Days { get; set; } = new();
}

public class StatusCountDto
{
    public string Status { get; set; } = string.Empty;
    public int Count { get; set; }
}

public class RevenuePointDto
{
    public DateTime Date { get; set; }
    public decimal Revenue { get; set; }
    public int Orders { get; set; }
}

public class RevenueStatsDto
{
    public decimal TotalRevenue { get; set; }
    public decimal TodayRevenue { get; set; }
    public decimal MonthRevenue { get; set; }
    public int TotalOrders { get; set; }
    public int CancelledOrders { get; set; }
    public decimal AverageOrderValue { get; set; }
    public List<RevenuePointDto> DailyRevenue { get; set; } = new();
}
