using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Rabbent.Api.Data;

/// <summary>
/// All timestamps are stored in UTC. SQL Server datetime2 does not keep the kind, so it is restored on read;
/// otherwise JSON omits the "Z" suffix and browsers treat the value as local time.
/// </summary>
public sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    value => value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value,
    value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
