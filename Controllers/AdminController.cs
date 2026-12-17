using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rabbent.Api.Data;
using Rabbent.Api.DTOs;
using Rabbent.Api.Helpers;
using Rabbent.Api.Models;

namespace Rabbent.Api.Controllers;

[ApiController]
[Route("api/admin")]
[Authorize(Roles = Roles.Admin)]
public class AdminController : ControllerBase
{
    private readonly AppDbContext _db;

    public AdminController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard()
    {
        var now = DateTime.UtcNow;
        var todayStart = now.Date;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        var orders = _db.Orders.AsNoTracking();
        var nonCancelled = orders.Where(o => o.Status != OrderStatus.Cancelled);

        var totalRevenue = await nonCancelled.SumAsync(o => (decimal?)o.TotalAmount) ?? 0;
        var todayRevenue = await nonCancelled
            .Where(o => o.CreatedAt >= todayStart)
            .SumAsync(o => (decimal?)o.TotalAmount) ?? 0;
        var monthRevenue = await nonCancelled
            .Where(o => o.CreatedAt >= monthStart)
            .SumAsync(o => (decimal?)o.TotalAmount) ?? 0;

        var nonCancelledCount = await nonCancelled.CountAsync();

        var statusCounts = await orders
            .GroupBy(o => o.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync();

        var statusLookup = statusCounts.ToDictionary(x => x.Status, x => x.Count);

        var recentOrders = await orders
            .Include(o => o.Items)
            .OrderByDescending(o => o.CreatedAt)
            .Take(5)
            .ToListAsync();

        var weekStart = todayStart.AddDays(-6);
        var weekOrders = await nonCancelled
            .Where(o => o.CreatedAt >= weekStart)
            .Select(o => new { o.CreatedAt, o.TotalAmount })
            .ToListAsync();

        var revenueLast7Days = Enumerable.Range(0, 7).Select(offset =>
        {
            var date = weekStart.AddDays(offset);
            var dayOrders = weekOrders.Where(o => o.CreatedAt.Date == date).ToList();
            return new RevenuePointDto
            {
                Date = date,
                Revenue = dayOrders.Sum(o => o.TotalAmount),
                Orders = dayOrders.Count
            };
        }).ToList();

        var stats = new DashboardStatsDto
        {
            TotalCustomers = await _db.Users.CountAsync(u => u.Role == Roles.Customer),
            TotalProducts = await _db.Products.CountAsync(),
            TotalCategories = await _db.Categories.CountAsync(),
            TotalOrders = await orders.CountAsync(),
            PendingOrders = statusLookup.GetValueOrDefault(OrderStatus.Pending),
            DeliveredOrders = statusLookup.GetValueOrDefault(OrderStatus.Delivered),
            CancelledOrders = statusLookup.GetValueOrDefault(OrderStatus.Cancelled),
            TotalRevenue = Math.Round(totalRevenue, 2),
            TodayRevenue = Math.Round(todayRevenue, 2),
            MonthRevenue = Math.Round(monthRevenue, 2),
            AverageOrderValue = nonCancelledCount == 0 ? 0 : Math.Round(totalRevenue / nonCancelledCount, 2),
            LowStockVariants = await _db.Inventories.CountAsync(i => i.Quantity <= i.LowStockThreshold),
            RecentOrders = recentOrders.Select(DtoMapper.ToSummaryDto).ToList(),
            OrdersByStatus = Enum.GetNames<OrderStatus>().Select(name =>
            {
                Enum.TryParse<OrderStatus>(name, out var status);
                return new StatusCountDto
                {
                    Status = name,
                    Count = statusLookup.GetValueOrDefault(status)
                };
            }).ToList(),
            RevenueLast7Days = revenueLast7Days
        };

        return Ok(stats);
    }

    [HttpGet("revenue")]
    public async Task<IActionResult> GetRevenue([FromQuery] int days = 30)
    {
        days = Math.Clamp(days, 1, 365);
        var now = DateTime.UtcNow;
        var todayStart = now.Date;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var rangeStart = todayStart.AddDays(-(days - 1));

        var allOrders = _db.Orders.AsNoTracking();
        var nonCancelled = allOrders.Where(o => o.Status != OrderStatus.Cancelled);

        var totalRevenue = await nonCancelled.SumAsync(o => (decimal?)o.TotalAmount) ?? 0;
        var todayRevenue = await nonCancelled
            .Where(o => o.CreatedAt >= todayStart)
            .SumAsync(o => (decimal?)o.TotalAmount) ?? 0;
        var monthRevenue = await nonCancelled
            .Where(o => o.CreatedAt >= monthStart)
            .SumAsync(o => (decimal?)o.TotalAmount) ?? 0;

        var totalOrders = await allOrders.CountAsync();
        var cancelledOrders = await allOrders.CountAsync(o => o.Status == OrderStatus.Cancelled);
        var nonCancelledCount = await nonCancelled.CountAsync();

        var rangeOrders = await nonCancelled
            .Where(o => o.CreatedAt >= rangeStart)
            .Select(o => new { o.CreatedAt, o.TotalAmount })
            .ToListAsync();

        var dailyRevenue = Enumerable.Range(0, days).Select(offset =>
        {
            var date = rangeStart.AddDays(offset);
            var dayOrders = rangeOrders.Where(o => o.CreatedAt.Date == date).ToList();
            return new RevenuePointDto
            {
                Date = date,
                Revenue = dayOrders.Sum(o => o.TotalAmount),
                Orders = dayOrders.Count
            };
        }).ToList();

        return Ok(new RevenueStatsDto
        {
            TotalRevenue = Math.Round(totalRevenue, 2),
            TodayRevenue = Math.Round(todayRevenue, 2),
            MonthRevenue = Math.Round(monthRevenue, 2),
            TotalOrders = totalOrders,
            CancelledOrders = cancelledOrders,
            AverageOrderValue = nonCancelledCount == 0 ? 0 : Math.Round(totalRevenue / nonCancelledCount, 2),
            DailyRevenue = dailyRevenue
        });
    }
}
