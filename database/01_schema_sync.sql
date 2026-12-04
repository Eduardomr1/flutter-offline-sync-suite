SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'sync')
BEGIN
    EXEC(N'CREATE SCHEMA [sync];');
END;
GO

IF OBJECT_ID(N'sync.FieldWorkOrders', N'U') IS NULL
BEGIN
    CREATE TABLE [sync].[FieldWorkOrders]
    (
        [Id]               UNIQUEIDENTIFIER NOT NULL,
        [OrderCode]        NVARCHAR(40)     NOT NULL,
        [CustomerName]     NVARCHAR(160)    NOT NULL,
        [SiteAddress]      NVARCHAR(300)    NOT NULL,
        [TechnicianName]   NVARCHAR(120)    NOT NULL,
        [Status]           NVARCHAR(32)     NOT NULL,
        [Priority]         NVARCHAR(32)     NOT NULL,
        [Notes]            NVARCHAR(4000)   NOT NULL CONSTRAINT [DF_FieldWorkOrders_Notes] DEFAULT (N''),
        [ChecklistJson]    NVARCHAR(MAX)    NOT NULL CONSTRAINT [DF_FieldWorkOrders_ChecklistJson] DEFAULT (N'[]'),
        [Latitude]         DECIMAL(9, 6)    NULL,
        [Longitude]        DECIMAL(9, 6)    NULL,
        [Version]          BIGINT           NOT NULL CONSTRAINT [DF_FieldWorkOrders_Version] DEFAULT (1),
        [ClientMutationId] NVARCHAR(128)    NULL,
        [UpdatedAtUtc]     DATETIME2(7)     NOT NULL,
        [DeletedAtUtc]     DATETIME2(7)     NULL,
        CONSTRAINT [PK_FieldWorkOrders] PRIMARY KEY CLUSTERED ([Id] ASC),
        CONSTRAINT [CK_FieldWorkOrders_Status] CHECK ([Status] IN (N'Assigned', N'InProgress', N'Completed', N'Cancelled')),
        CONSTRAINT [CK_FieldWorkOrders_Priority] CHECK ([Priority] IN (N'Low', N'Medium', N'High', N'Critical')),
        CONSTRAINT [CK_FieldWorkOrders_Latitude] CHECK ([Latitude] IS NULL OR ([Latitude] BETWEEN -90.000000 AND 90.000000)),
        CONSTRAINT [CK_FieldWorkOrders_Longitude] CHECK ([Longitude] IS NULL OR ([Longitude] BETWEEN -180.000000 AND 180.000000))
    );
END;
GO

IF OBJECT_ID(N'sync.SyncMutationAudits', N'U') IS NULL
BEGIN
    CREATE TABLE [sync].[SyncMutationAudits]
    (
        [Id]               UNIQUEIDENTIFIER NOT NULL,
        [DeviceId]         NVARCHAR(100)    NOT NULL,
        [ClientMutationId] NVARCHAR(128)    NOT NULL,
        [EntityId]         UNIQUEIDENTIFIER NOT NULL,
        [Operation]        NVARCHAR(32)     NOT NULL,
        [Outcome]          NVARCHAR(32)     NOT NULL,
        [ConflictStrategy] NVARCHAR(32)     NULL,
        [ServerVersion]    BIGINT           NOT NULL,
        [ConflictDetails]  NVARCHAR(1000)   NULL,
        [ProcessedAtUtc]   DATETIME2(7)     NOT NULL,
        CONSTRAINT [PK_SyncMutationAudits] PRIMARY KEY CLUSTERED ([Id] ASC),
        CONSTRAINT [CK_SyncMutationAudits_Operation] CHECK ([Operation] IN (N'Create', N'Update', N'Delete')),
        CONSTRAINT [CK_SyncMutationAudits_Outcome] CHECK ([Outcome] IN (N'Applied', N'DuplicateIgnored', N'ConflictResolved')),
        CONSTRAINT [CK_SyncMutationAudits_ConflictStrategy] CHECK ([ConflictStrategy] IS NULL OR [ConflictStrategy] IN (N'ServerWins', N'ClientWins', N'MergeNotes'))
    );
END;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = N'UX_FieldWorkOrders_OrderCode'
      AND object_id = OBJECT_ID(N'sync.FieldWorkOrders')
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UX_FieldWorkOrders_OrderCode]
        ON [sync].[FieldWorkOrders] ([OrderCode] ASC);
END;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = N'IX_FieldWorkOrders_DeltaSync'
      AND object_id = OBJECT_ID(N'sync.FieldWorkOrders')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_FieldWorkOrders_DeltaSync]
        ON [sync].[FieldWorkOrders] ([UpdatedAtUtc] ASC, [Id] ASC)
        INCLUDE ([Version], [DeletedAtUtc], [Status]);
END;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = N'IX_FieldWorkOrders_DeletedAtUtc'
      AND object_id = OBJECT_ID(N'sync.FieldWorkOrders')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_FieldWorkOrders_DeletedAtUtc]
        ON [sync].[FieldWorkOrders] ([DeletedAtUtc] ASC);
END;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = N'UX_SyncMutationAudits_ClientMutationId'
      AND object_id = OBJECT_ID(N'sync.SyncMutationAudits')
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UX_SyncMutationAudits_ClientMutationId]
        ON [sync].[SyncMutationAudits] ([ClientMutationId] ASC);
END;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = N'IX_SyncMutationAudits_DeviceId_ProcessedAtUtc'
      AND object_id = OBJECT_ID(N'sync.SyncMutationAudits')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SyncMutationAudits_DeviceId_ProcessedAtUtc]
        ON [sync].[SyncMutationAudits] ([DeviceId] ASC, [ProcessedAtUtc] DESC);
END;
GO

IF OBJECT_ID(N'sync.OrderAttachments', N'U') IS NULL
BEGIN
    CREATE TABLE [sync].[OrderAttachments]
    (
        [Id]                 UNIQUEIDENTIFIER NOT NULL,
        [WorkOrderId]        UNIQUEIDENTIFIER NOT NULL,
        [ClientAttachmentId] NVARCHAR(128)    NOT NULL,
        [FileName]           NVARCHAR(260)    NOT NULL,
        [ContentType]        NVARCHAR(128)    NOT NULL,
        [SizeBytes]          BIGINT           NOT NULL,
        [Sha256Checksum]     NVARCHAR(64)     NOT NULL,
        [StorageUri]         NVARCHAR(1000)   NOT NULL,
        [DeviceId]           NVARCHAR(100)    NOT NULL,
        [CapturedAtUtc]      DATETIME2(7)     NOT NULL,
        [UploadedAtUtc]      DATETIME2(7)     NOT NULL,
        CONSTRAINT [PK_OrderAttachments] PRIMARY KEY CLUSTERED ([Id] ASC),
        CONSTRAINT [FK_OrderAttachments_FieldWorkOrders_WorkOrderId]
            FOREIGN KEY ([WorkOrderId]) REFERENCES [sync].[FieldWorkOrders] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [CK_OrderAttachments_SizeBytes] CHECK ([SizeBytes] > 0 AND [SizeBytes] <= 26214400),
        CONSTRAINT [CK_OrderAttachments_Sha256Checksum] CHECK (LEN([Sha256Checksum]) = 64 AND [Sha256Checksum] NOT LIKE N'%[^0-9a-fA-F]%')
    );
END;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = N'UX_OrderAttachments_ClientAttachmentId'
      AND object_id = OBJECT_ID(N'sync.OrderAttachments')
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UX_OrderAttachments_ClientAttachmentId]
        ON [sync].[OrderAttachments] ([ClientAttachmentId] ASC);
END;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = N'IX_OrderAttachments_WorkOrderId_CapturedAtUtc'
      AND object_id = OBJECT_ID(N'sync.OrderAttachments')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_OrderAttachments_WorkOrderId_CapturedAtUtc]
        ON [sync].[OrderAttachments] ([WorkOrderId] ASC, [CapturedAtUtc] DESC);
END;
GO

IF OBJECT_ID(N'sync.DeviceProfiles', N'U') IS NULL
BEGIN
    CREATE TABLE [sync].[DeviceProfiles]
    (
        [DeviceId]             NVARCHAR(100) NOT NULL,
        [Platform]             NVARCHAR(32)  NOT NULL,
        [AppVersion]           NVARCHAR(40)  NOT NULL,
        [PendingOutboxCount]   INT           NOT NULL CONSTRAINT [DF_DeviceProfiles_PendingOutboxCount] DEFAULT (0),
        [TotalSyncedMutations] BIGINT        NOT NULL CONSTRAINT [DF_DeviceProfiles_TotalSyncedMutations] DEFAULT (0),
        [BatteryPercent]       INT           NULL,
        [LastHeartbeatAtUtc]   DATETIME2(7)  NOT NULL,
        CONSTRAINT [PK_DeviceProfiles] PRIMARY KEY CLUSTERED ([DeviceId] ASC),
        CONSTRAINT [CK_DeviceProfiles_Platform] CHECK ([Platform] IN (N'Android', N'iOS', N'Web')),
        CONSTRAINT [CK_DeviceProfiles_PendingOutboxCount] CHECK ([PendingOutboxCount] >= 0),
        CONSTRAINT [CK_DeviceProfiles_TotalSyncedMutations] CHECK ([TotalSyncedMutations] >= 0),
        CONSTRAINT [CK_DeviceProfiles_BatteryPercent] CHECK ([BatteryPercent] IS NULL OR ([BatteryPercent] BETWEEN 0 AND 100))
    );
END;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = N'IX_DeviceProfiles_LastHeartbeatAtUtc'
      AND object_id = OBJECT_ID(N'sync.DeviceProfiles')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_DeviceProfiles_LastHeartbeatAtUtc]
        ON [sync].[DeviceProfiles] ([LastHeartbeatAtUtc] DESC);
END;
GO

IF OBJECT_ID(N'sync.SyncConflicts', N'U') IS NULL
BEGIN
    CREATE TABLE [sync].[SyncConflicts]
    (
        [Id]                 UNIQUEIDENTIFIER NOT NULL,
        [WorkOrderId]        UNIQUEIDENTIFIER NOT NULL,
        [DeviceId]           NVARCHAR(100)    NOT NULL,
        [ClientPayloadJson]  NVARCHAR(MAX)    NOT NULL,
        [ServerSnapshotJson] NVARCHAR(MAX)    NOT NULL,
        [ConflictReason]     NVARCHAR(500)    NOT NULL,
        [Status]             NVARCHAR(32)     NOT NULL CONSTRAINT [DF_SyncConflicts_Status] DEFAULT (N'Pending'),
        [ResolutionNotes]    NVARCHAR(2000)   NULL,
        [DetectedAtUtc]      DATETIME2(7)     NOT NULL,
        [ResolvedAtUtc]      DATETIME2(7)     NULL,
        [ResolvedBy]         NVARCHAR(120)    NULL,
        CONSTRAINT [PK_SyncConflicts] PRIMARY KEY CLUSTERED ([Id] ASC),
        CONSTRAINT [FK_SyncConflicts_FieldWorkOrders_WorkOrderId]
            FOREIGN KEY ([WorkOrderId]) REFERENCES [sync].[FieldWorkOrders] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [CK_SyncConflicts_Status]
            CHECK ([Status] IN (N'Pending', N'ResolvedKeepServer', N'ResolvedKeepClient', N'ResolvedMerged'))
    );
END;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = N'IX_SyncConflicts_Status_DetectedAtUtc'
      AND object_id = OBJECT_ID(N'sync.SyncConflicts')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SyncConflicts_Status_DetectedAtUtc]
        ON [sync].[SyncConflicts] ([Status] ASC, [DetectedAtUtc] ASC);
END;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = N'IX_SyncConflicts_WorkOrderId_DetectedAtUtc'
      AND object_id = OBJECT_ID(N'sync.SyncConflicts')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SyncConflicts_WorkOrderId_DetectedAtUtc]
        ON [sync].[SyncConflicts] ([WorkOrderId] ASC, [DetectedAtUtc] DESC);
END;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = N'IX_SyncConflicts_DeviceId_DetectedAtUtc'
      AND object_id = OBJECT_ID(N'sync.SyncConflicts')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SyncConflicts_DeviceId_DetectedAtUtc]
        ON [sync].[SyncConflicts] ([DeviceId] ASC, [DetectedAtUtc] DESC);
END;
GO
