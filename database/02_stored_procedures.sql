SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE [sync].[usp_GetDeviceSyncSummary]
    @DeviceId NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @ActiveWorkOrderCount INT;
    DECLARE @TombstoneCount INT;

    SELECT
        @ActiveWorkOrderCount = COUNT(CASE WHEN [DeletedAtUtc] IS NULL THEN 1 END),
        @TombstoneCount       = COUNT(CASE WHEN [DeletedAtUtc] IS NOT NULL THEN 1 END)
    FROM [sync].[FieldWorkOrders];

    SELECT
        COUNT(*) AS [TotalMutations],
        COALESCE(SUM(CASE WHEN [Outcome] = N'Applied' THEN 1 ELSE 0 END), 0) AS [AppliedCount],
        COALESCE(SUM(CASE WHEN [Outcome] = N'DuplicateIgnored' THEN 1 ELSE 0 END), 0) AS [DuplicateIgnoredCount],
        COALESCE(SUM(CASE WHEN [Outcome] = N'ConflictResolved' THEN 1 ELSE 0 END), 0) AS [ConflictResolvedCount],
        @ActiveWorkOrderCount AS [ActiveWorkOrderCount],
        @TombstoneCount AS [TombstoneCount],
        MAX([ProcessedAtUtc]) AS [LastSyncedAtUtc]
    FROM [sync].[SyncMutationAudits]
    WHERE [DeviceId] = @DeviceId;
END;
GO

CREATE OR ALTER PROCEDURE [sync].[usp_GetDeltaWorkOrders]
    @SinceUtc DATETIME2(7) = NULL,
    @Limit    INT          = 100
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @SafeLimit INT = CASE
        WHEN @Limit IS NULL OR @Limit < 1 THEN 100
        WHEN @Limit > 500 THEN 500
        ELSE @Limit
    END;

    SELECT TOP (@SafeLimit)
        [Id],
        [OrderCode],
        [CustomerName],
        [SiteAddress],
        [TechnicianName],
        [Status],
        [Priority],
        [Notes],
        [ChecklistJson],
        [Latitude],
        [Longitude],
        [Version],
        [ClientMutationId],
        [UpdatedAtUtc],
        [DeletedAtUtc]
    FROM [sync].[FieldWorkOrders]
    WHERE (@SinceUtc IS NULL OR [UpdatedAtUtc] >= @SinceUtc)
    ORDER BY [UpdatedAtUtc] ASC, [Id] ASC;
END;
GO
