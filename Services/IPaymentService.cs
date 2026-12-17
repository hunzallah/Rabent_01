using Microsoft.AspNetCore.Http;
using Rabbent.Api.DTOs;

namespace Rabbent.Api.Services;

public interface IPaymentService
{
    Task<PaymentSettingsDto> GetPublicSettingsAsync();
    Task<PaymentSettingsDto> GetAdminSettingsAsync();
    Task<ManualPaymentMethodDto> UpdateSettingAsync(UpdatePaymentSettingRequest request);
    Task<OrderDto> SubmitReceiptAsync(int userId, int orderId, IFormFile? file, string? reference, DateTime? transferredAt);
    Task<(byte[] Content, string ContentType, string FileName)> GetReceiptAsync(int actorUserId, bool isAdmin, int orderId);
    Task<OrderDto> VerifyPaymentAsync(int adminUserId, string adminName, int orderId, string? notes);
    Task<OrderDto> RejectPaymentAsync(int adminUserId, string adminName, int orderId, string reason);
}
