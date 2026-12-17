using System.ComponentModel.DataAnnotations;

namespace Rabbent.Api.Models;

public class OrderPaymentAudit
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order? Order { get; set; }
    public int? ActorUserId { get; set; }
    public User? ActorUser { get; set; }

    [MaxLength(120)]
    public string ActorName { get; set; } = string.Empty;

    [MaxLength(30)]
    public string Action { get; set; } = string.Empty;

    [MaxLength(30)]
    public string? OldPaymentStatus { get; set; }

    [MaxLength(30)]
    public string? NewPaymentStatus { get; set; }

    [MaxLength(600)]
    public string? Notes { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
