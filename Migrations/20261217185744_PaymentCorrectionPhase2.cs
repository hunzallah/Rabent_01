using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rabbent.Api.Migrations
{
    /// <inheritdoc />
    public partial class PaymentCorrectionPhase2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "PaymentCollectedAt",
                table: "Orders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentReferenceKey",
                table: "Orders",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "Orders",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            // Existing rows. EXEC defers name resolution, because a generated script puts these statements in the
            // same batch as the ALTER TABLE statements above. Every converted order also gets a payment history entry.
            // Transfers without a stored receipt were labelled AwaitingVerification by the previous version.
            migrationBuilder.Sql("""
                EXEC(N'INSERT INTO [OrderPaymentAudits] ([OrderId], [ActorName], [Action], [OldPaymentStatus], [NewPaymentStatus], [Notes], [CreatedAt])
                SELECT [Id], N''System upgrade'', N''StatusConverted'', [PaymentStatus], N''AwaitingReceipt'', N''No receipt was stored.'', SYSUTCDATETIME()
                FROM [Orders] WHERE [PaymentMethod] IN (N''JazzCash'', N''Easypaisa'') AND [PaymentStatus] = N''AwaitingVerification'' AND [PaymentReceiptPath] IS NULL AND [Status] <> N''Cancelled'';
                UPDATE [Orders] SET [PaymentStatus] = N''AwaitingReceipt'' WHERE [PaymentMethod] IN (N''JazzCash'', N''Easypaisa'') AND [PaymentStatus] = N''AwaitingVerification'' AND [PaymentReceiptPath] IS NULL AND [Status] <> N''Cancelled'';');
                """);

            // Cash orders already delivered were collected; the last update is the best known time.
            migrationBuilder.Sql("""
                EXEC(N'INSERT INTO [OrderPaymentAudits] ([OrderId], [ActorName], [Action], [OldPaymentStatus], [NewPaymentStatus], [Notes], [CreatedAt])
                SELECT [Id], N''System upgrade'', N''CashCollected'', [PaymentStatus], N''Collected'', N''Delivered before the upgrade. Collection time is the last order update.'', SYSUTCDATETIME()
                FROM [Orders] WHERE [PaymentMethod] = N''COD'' AND [PaymentStatus] = N''AwaitingCollection'' AND [Status] = N''Delivered'';
                UPDATE [Orders] SET [PaymentStatus] = N''Collected'', [PaymentCollectedAt] = [UpdatedAt] WHERE [PaymentMethod] = N''COD'' AND [PaymentStatus] = N''AwaitingCollection'' AND [Status] = N''Delivered'';');
                """);

            migrationBuilder.Sql("""
                EXEC(N'INSERT INTO [OrderPaymentAudits] ([OrderId], [ActorName], [Action], [OldPaymentStatus], [NewPaymentStatus], [Notes], [CreatedAt])
                SELECT [Id], N''System upgrade'', N''StatusConverted'', [PaymentStatus], N''Cancelled'', N''Order was cancelled before payment was confirmed.'', SYSUTCDATETIME()
                FROM [Orders] WHERE [Status] = N''Cancelled'' AND [PaymentStatus] <> N''Verified'';
                UPDATE [Orders] SET [PaymentStatus] = N''Cancelled'' WHERE [Status] = N''Cancelled'' AND [PaymentStatus] <> N''Verified'';');
                """);

            // Claim existing references. If the old version accepted the same one twice, the verified (then oldest)
            // order keeps the claim and the others stay unclaimed, so they cannot be approved without a new reference.
            // Keeps only ASCII letters and digits, exactly like PaymentRules.ReferenceKey.
            migrationBuilder.Sql("""
                EXEC(N'WITH [Positions] AS (
                    SELECT TOP (80) ROW_NUMBER() OVER (ORDER BY [object_id]) AS [N] FROM [sys].[all_objects]
                ), [Keys] AS (
                    SELECT [o].[Id], [o].[PaymentReferenceKey], [o].[PaymentStatus],
                        UPPER([o].[PaymentMethod]) + N'':'' + UPPER([c].[Clean]) AS [NewKey]
                    FROM [Orders] AS [o]
                    CROSS APPLY (
                        SELECT STRING_AGG([x].[Character], N'''') WITHIN GROUP (ORDER BY [x].[N]) AS [Clean]
                        FROM (SELECT [N], SUBSTRING([o].[PaymentReference], [N], 1) AS [Character] FROM [Positions]) AS [x]
                        WHERE [x].[Character] COLLATE Latin1_General_BIN2 LIKE N''[0-9A-Za-z]''
                    ) AS [c]
                    WHERE [o].[PaymentMethod] IN (N''JazzCash'', N''Easypaisa'') AND [c].[Clean] IS NOT NULL
                      AND [o].[PaymentStatus] IN (N''AwaitingReceipt'', N''AwaitingVerification'', N''Verified'')
                ), [Ranked] AS (
                    SELECT [PaymentReferenceKey], [NewKey], ROW_NUMBER() OVER (PARTITION BY [NewKey]
                        ORDER BY CASE WHEN [PaymentStatus] = N''Verified'' THEN 0 ELSE 1 END, [Id]) AS [Position]
                    FROM [Keys]
                )
                UPDATE [Ranked] SET [PaymentReferenceKey] = [NewKey] WHERE [Position] = 1;');
                """);

            // Written as SQL rather than CreateIndex: the filter names a column added in this same batch, which
            // SQL Server refuses in a generated non-idempotent script.
            migrationBuilder.Sql("""
                EXEC(N'CREATE UNIQUE INDEX [IX_Orders_PaymentReferenceKey] ON [Orders] ([PaymentReferenceKey]) WHERE [PaymentReferenceKey] IS NOT NULL;');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Entries written by this upgrade would be duplicated if it were applied again.
            migrationBuilder.Sql("DELETE FROM [OrderPaymentAudits] WHERE [ActorName] = N'System upgrade' AND [ActorUserId] IS NULL;");

            // The previous version does not know these values.
            migrationBuilder.Sql("UPDATE [Orders] SET [PaymentStatus] = N'AwaitingVerification' WHERE [PaymentStatus] = N'AwaitingReceipt';");
            migrationBuilder.Sql("UPDATE [Orders] SET [PaymentStatus] = CASE WHEN [PaymentMethod] = N'COD' THEN N'AwaitingCollection' ELSE N'AwaitingVerification' END WHERE [PaymentStatus] IN (N'Collected', N'Cancelled');");

            migrationBuilder.DropIndex(
                name: "IX_Orders_PaymentReferenceKey",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaymentCollectedAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaymentReferenceKey",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "Orders");
        }
    }
}
