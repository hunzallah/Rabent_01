using System.ComponentModel.DataAnnotations;

namespace Rabbent.Api.DTOs;

public class CreateReviewRequest
{
    [Range(1, int.MaxValue)]
    public int ProductId { get; set; }

    [Range(1, 5)]
    public int Rating { get; set; }

    [MaxLength(1200)]
    public string? Comment { get; set; }
}

public class ReviewDto
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public int UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public int Rating { get; set; }
    public string? Comment { get; set; }
    public bool IsApproved { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class ModerateReviewRequest
{
    public bool IsApproved { get; set; }
}
