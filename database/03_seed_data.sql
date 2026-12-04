SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

MERGE [sync].[FieldWorkOrders] AS target
USING (
    VALUES
        (
            CAST('11111111-1111-1111-1111-111111111001' AS UNIQUEIDENTIFIER),
            N'WO-2026-0101',
            N'Sierra Power Grid',
            N'1450 Substation Parkway, Sector 4',
            N'Elena Rivera',
            N'Assigned',
            N'High',
            N'Inspect transformer cooling fans and verify phase balance.',
            N'[{"label":"Thermal camera scan","completed":false},{"label":"Verify grounding lug","completed":false}]',
            CAST(32.715736 AS DECIMAL(9,6)),
            CAST(-117.161087 AS DECIMAL(9,6)),
            CAST(1 AS BIGINT),
            N'seed-mut-0101',
            CAST('2026-11-28T08:00:00.0000000' AS DATETIME2(7)),
            CAST(NULL AS DATETIME2(7))
        ),
        (
            CAST('11111111-1111-1111-1111-111111111002' AS UNIQUEIDENTIFIER),
            N'WO-2026-0102',
            N'Coastal Water District',
            N'88 Pump Station Road, North Basin',
            N'Carlos Mendez',
            N'InProgress',
            N'Critical',
            N'Pressure transducer fluctuating intermittently under peak load.',
            N'[{"label":"Isolate bypass valve","completed":true},{"label":"Calibrate sensor 4-20mA","completed":false}]',
            CAST(33.448376 AS DECIMAL(9,6)),
            CAST(-112.074036 AS DECIMAL(9,6)),
            CAST(2 AS BIGINT),
            N'seed-mut-0102',
            CAST('2026-11-28T09:15:00.0000000' AS DATETIME2(7)),
            CAST(NULL AS DATETIME2(7))
        ),
        (
            CAST('11111111-1111-1111-1111-111111111003' AS UNIQUEIDENTIFIER),
            N'WO-2026-0103',
            N'Highland Telecom Relay',
            N'2900 Ridge Line Tower Access',
            N'Sofia Kim',
            N'Completed',
            N'Medium',
            N'Replaced backup lithium pack and verified microwave backhaul latency.',
            N'[{"label":"Battery load test","completed":true},{"label":"Seal weatherproof cabinet","completed":true}]',
            CAST(34.052235 AS DECIMAL(9,6)),
            CAST(-118.243683 AS DECIMAL(9,6)),
            CAST(3 AS BIGINT),
            N'seed-mut-0103',
            CAST('2026-11-28T10:30:00.0000000' AS DATETIME2(7)),
            CAST(NULL AS DATETIME2(7))
        ),
        (
            CAST('11111111-1111-1111-1111-111111111004' AS UNIQUEIDENTIFIER),
            N'WO-2026-0104',
            N'Redwood Solar Microgrid',
            N'412 Inverter Field Loop',
            N'Diego Morales',
            N'Cancelled',
            N'Low',
            N'Duplicate maintenance ticket superseded by WO-2026-0101.',
            N'[]',
            CAST(37.774929 AS DECIMAL(9,6)),
            CAST(-122.419418 AS DECIMAL(9,6)),
            CAST(2 AS BIGINT),
            N'seed-mut-0104-tombstone',
            CAST('2026-11-28T11:00:00.0000000' AS DATETIME2(7)),
            CAST('2026-11-28T11:00:00.0000000' AS DATETIME2(7))
        )
) AS source (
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
)
ON target.[Id] = source.[Id]
WHEN MATCHED THEN
    UPDATE SET
        target.[CustomerName]     = source.[CustomerName],
        target.[SiteAddress]      = source.[SiteAddress],
        target.[TechnicianName]   = source.[TechnicianName],
        target.[Status]           = source.[Status],
        target.[Priority]         = source.[Priority],
        target.[Notes]            = source.[Notes],
        target.[ChecklistJson]    = source.[ChecklistJson],
        target.[Latitude]         = source.[Latitude],
        target.[Longitude]        = source.[Longitude],
        target.[Version]          = source.[Version],
        target.[ClientMutationId] = source.[ClientMutationId],
        target.[UpdatedAtUtc]     = source.[UpdatedAtUtc],
        target.[DeletedAtUtc]     = source.[DeletedAtUtc]
WHEN NOT MATCHED THEN
    INSERT (
        [Id], [OrderCode], [CustomerName], [SiteAddress], [TechnicianName],
        [Status], [Priority], [Notes], [ChecklistJson], [Latitude], [Longitude],
        [Version], [ClientMutationId], [UpdatedAtUtc], [DeletedAtUtc]
    )
    VALUES (
        source.[Id], source.[OrderCode], source.[CustomerName], source.[SiteAddress], source.[TechnicianName],
        source.[Status], source.[Priority], source.[Notes], source.[ChecklistJson], source.[Latitude], source.[Longitude],
        source.[Version], source.[ClientMutationId], source.[UpdatedAtUtc], source.[DeletedAtUtc]
    );
GO

MERGE [sync].[SyncMutationAudits] AS target
USING (
    VALUES
        (
            CAST('22222222-2222-2222-2222-222222222001' AS UNIQUEIDENTIFIER),
            N'field-tablet-01',
            N'seed-mut-0101',
            CAST('11111111-1111-1111-1111-111111111001' AS UNIQUEIDENTIFIER),
            N'Create',
            N'Applied',
            CAST(NULL AS NVARCHAR(32)),
            CAST(1 AS BIGINT),
            CAST(NULL AS NVARCHAR(1000)),
            CAST('2026-11-28T08:00:00.0000000' AS DATETIME2(7))
        ),
        (
            CAST('22222222-2222-2222-2222-222222222002' AS UNIQUEIDENTIFIER),
            N'field-tablet-01',
            N'seed-mut-0102',
            CAST('11111111-1111-1111-1111-111111111002' AS UNIQUEIDENTIFIER),
            N'Update',
            N'Applied',
            CAST(NULL AS NVARCHAR(32)),
            CAST(2 AS BIGINT),
            CAST(NULL AS NVARCHAR(1000)),
            CAST('2026-11-28T09:15:00.0000000' AS DATETIME2(7))
        ),
        (
            CAST('22222222-2222-2222-2222-222222222003' AS UNIQUEIDENTIFIER),
            N'field-tablet-02',
            N'seed-mut-0103',
            CAST('11111111-1111-1111-1111-111111111003' AS UNIQUEIDENTIFIER),
            N'Update',
            N'ConflictResolved',
            N'MergeNotes',
            CAST(3 AS BIGINT),
            N'Merged offline technician notes into authoritative server state (v2 -> v3).',
            CAST('2026-11-28T10:30:00.0000000' AS DATETIME2(7))
        ),
        (
            CAST('22222222-2222-2222-2222-222222222004' AS UNIQUEIDENTIFIER),
            N'field-tablet-02',
            N'seed-mut-0104-tombstone',
            CAST('11111111-1111-1111-1111-111111111004' AS UNIQUEIDENTIFIER),
            N'Delete',
            N'Applied',
            CAST(NULL AS NVARCHAR(32)),
            CAST(2 AS BIGINT),
            CAST(NULL AS NVARCHAR(1000)),
            CAST('2026-11-28T11:00:00.0000000' AS DATETIME2(7))
        )
) AS source (
    [Id],
    [DeviceId],
    [ClientMutationId],
    [EntityId],
    [Operation],
    [Outcome],
    [ConflictStrategy],
    [ServerVersion],
    [ConflictDetails],
    [ProcessedAtUtc]
)
ON target.[ClientMutationId] = source.[ClientMutationId]
WHEN MATCHED THEN
    UPDATE SET
        target.[Outcome]          = source.[Outcome],
        target.[ConflictStrategy] = source.[ConflictStrategy],
        target.[ServerVersion]    = source.[ServerVersion],
        target.[ConflictDetails]  = source.[ConflictDetails],
        target.[ProcessedAtUtc]   = source.[ProcessedAtUtc]
WHEN NOT MATCHED THEN
    INSERT (
        [Id], [DeviceId], [ClientMutationId], [EntityId], [Operation],
        [Outcome], [ConflictStrategy], [ServerVersion], [ConflictDetails], [ProcessedAtUtc]
    )
    VALUES (
        source.[Id], source.[DeviceId], source.[ClientMutationId], source.[EntityId], source.[Operation],
        source.[Outcome], source.[ConflictStrategy], source.[ServerVersion], source.[ConflictDetails], source.[ProcessedAtUtc]
    );
GO

MERGE [sync].[OrderAttachments] AS target
USING (
    VALUES
        (
            CAST('33333333-3333-3333-3333-333333333001' AS UNIQUEIDENTIFIER),
            CAST('11111111-1111-1111-1111-111111111001' AS UNIQUEIDENTIFIER),
            N'seed-att-0101',
            N'transformer_thermal_scan.jpg',
            N'image/jpeg',
            CAST(428192 AS BIGINT),
            N'2cf24dba5fb0a30e26e83b2ac5b9e29e1b161e5c1fa7425e73043362938b9824',
            N'https://storage.fieldsync.local/orders/11111111-1111-1111-1111-111111111001/transformer_thermal_scan.jpg',
            N'field-tablet-01',
            CAST('2026-12-01T08:15:00.0000000' AS DATETIME2(7)),
            CAST('2026-12-01T08:18:10.0000000' AS DATETIME2(7))
        ),
        (
            CAST('33333333-3333-3333-3333-333333333002' AS UNIQUEIDENTIFIER),
            CAST('11111111-1111-1111-1111-111111111002' AS UNIQUEIDENTIFIER),
            N'seed-att-0102',
            N'pump_station_pressure_log.pdf',
            N'application/pdf',
            CAST(184320 AS BIGINT),
            N'486ea46224d1bb4fb680f34f7c9ad96a8f24ec88be73ea8e5a6c65260e9cb8a7',
            N'https://storage.fieldsync.local/orders/11111111-1111-1111-1111-111111111002/pump_station_pressure_log.pdf',
            N'field-tablet-02',
            CAST('2026-12-01T09:20:00.0000000' AS DATETIME2(7)),
            CAST('2026-12-01T09:25:45.0000000' AS DATETIME2(7))
        )
) AS source (
    [Id],
    [WorkOrderId],
    [ClientAttachmentId],
    [FileName],
    [ContentType],
    [SizeBytes],
    [Sha256Checksum],
    [StorageUri],
    [DeviceId],
    [CapturedAtUtc],
    [UploadedAtUtc]
)
ON target.[ClientAttachmentId] = source.[ClientAttachmentId]
WHEN MATCHED THEN
    UPDATE SET
        target.[FileName]       = source.[FileName],
        target.[ContentType]    = source.[ContentType],
        target.[SizeBytes]      = source.[SizeBytes],
        target.[Sha256Checksum] = source.[Sha256Checksum],
        target.[StorageUri]     = source.[StorageUri],
        target.[DeviceId]       = source.[DeviceId],
        target.[CapturedAtUtc]  = source.[CapturedAtUtc],
        target.[UploadedAtUtc]  = source.[UploadedAtUtc]
WHEN NOT MATCHED THEN
    INSERT (
        [Id], [WorkOrderId], [ClientAttachmentId], [FileName], [ContentType],
        [SizeBytes], [Sha256Checksum], [StorageUri], [DeviceId], [CapturedAtUtc], [UploadedAtUtc]
    )
    VALUES (
        source.[Id], source.[WorkOrderId], source.[ClientAttachmentId], source.[FileName], source.[ContentType],
        source.[SizeBytes], source.[Sha256Checksum], source.[StorageUri], source.[DeviceId], source.[CapturedAtUtc], source.[UploadedAtUtc]
    );
GO

MERGE [sync].[DeviceProfiles] AS target
USING (
    VALUES
        (
            N'field-tablet-01',
            N'Android',
            N'1.1.0+12',
            0,
            CAST(42 AS BIGINT),
            86,
            CAST('2026-12-01T10:45:00.0000000' AS DATETIME2(7))
        ),
        (
            N'field-tablet-02',
            N'iOS',
            N'1.1.0+12',
            2,
            CAST(31 AS BIGINT),
            64,
            CAST('2026-12-01T10:50:00.0000000' AS DATETIME2(7))
        ),
        (
            N'dispatch-console-web',
            N'Web',
            N'1.1.0',
            0,
            CAST(118 AS BIGINT),
            CAST(NULL AS INT),
            CAST('2026-12-01T11:00:00.0000000' AS DATETIME2(7))
        )
) AS source (
    [DeviceId],
    [Platform],
    [AppVersion],
    [PendingOutboxCount],
    [TotalSyncedMutations],
    [BatteryPercent],
    [LastHeartbeatAtUtc]
)
ON target.[DeviceId] = source.[DeviceId]
WHEN MATCHED THEN
    UPDATE SET
        target.[Platform]             = source.[Platform],
        target.[AppVersion]           = source.[AppVersion],
        target.[PendingOutboxCount]   = source.[PendingOutboxCount],
        target.[TotalSyncedMutations] = source.[TotalSyncedMutations],
        target.[BatteryPercent]       = source.[BatteryPercent],
        target.[LastHeartbeatAtUtc]   = source.[LastHeartbeatAtUtc]
WHEN NOT MATCHED THEN
    INSERT (
        [DeviceId], [Platform], [AppVersion], [PendingOutboxCount],
        [TotalSyncedMutations], [BatteryPercent], [LastHeartbeatAtUtc]
    )
    VALUES (
        source.[DeviceId], source.[Platform], source.[AppVersion], source.[PendingOutboxCount],
        source.[TotalSyncedMutations], source.[BatteryPercent], source.[LastHeartbeatAtUtc]
    );
GO

MERGE [sync].[SyncConflicts] AS target
USING (
    VALUES
        (
            CAST('44444444-4444-4444-4444-444444444001' AS UNIQUEIDENTIFIER),
            CAST('11111111-1111-1111-1111-111111111002' AS UNIQUEIDENTIFIER),
            N'field-tablet-02',
            N'{"status":"Completed","notes":"Sensor recalibrated offline during shift B.","version":1}',
            N'{"status":"InProgress","notes":"Pressure transducer fluctuating intermittently under peak load.","version":2}',
            N'Optimistic version mismatch: client baseVersion=1 vs serverVersion=2.',
            N'Pending',
            CAST(NULL AS NVARCHAR(2000)),
            CAST('2026-12-03T14:20:00.0000000' AS DATETIME2(7)),
            CAST(NULL AS DATETIME2(7)),
            CAST(NULL AS NVARCHAR(120))
        ),
        (
            CAST('44444444-4444-4444-4444-444444444002' AS UNIQUEIDENTIFIER),
            CAST('11111111-1111-1111-1111-111111111003' AS UNIQUEIDENTIFIER),
            N'field-tablet-01',
            N'{"status":"Completed","notes":"Verified backhaul latency at 14ms.","version":2}',
            N'{"status":"Completed","notes":"Replaced backup lithium pack and verified microwave backhaul latency.","version":3}',
            N'Concurrent note edits detected on WO-2026-0103.',
            N'ResolvedMerged',
            N'Combined dispatch log and technician latency measurement.',
            CAST('2026-12-02T10:15:00.0000000' AS DATETIME2(7)),
            CAST('2026-12-02T10:42:00.0000000' AS DATETIME2(7)),
            N'dispatch.supervisor@fieldsync.local'
        )
) AS source (
    [Id],
    [WorkOrderId],
    [DeviceId],
    [ClientPayloadJson],
    [ServerSnapshotJson],
    [ConflictReason],
    [Status],
    [ResolutionNotes],
    [DetectedAtUtc],
    [ResolvedAtUtc],
    [ResolvedBy]
)
ON target.[Id] = source.[Id]
WHEN MATCHED THEN
    UPDATE SET
        target.[DeviceId]           = source.[DeviceId],
        target.[ClientPayloadJson]  = source.[ClientPayloadJson],
        target.[ServerSnapshotJson] = source.[ServerSnapshotJson],
        target.[ConflictReason]     = source.[ConflictReason],
        target.[Status]             = source.[Status],
        target.[ResolutionNotes]    = source.[ResolutionNotes],
        target.[DetectedAtUtc]      = source.[DetectedAtUtc],
        target.[ResolvedAtUtc]      = source.[ResolvedAtUtc],
        target.[ResolvedBy]         = source.[ResolvedBy]
WHEN NOT MATCHED THEN
    INSERT (
        [Id], [WorkOrderId], [DeviceId], [ClientPayloadJson], [ServerSnapshotJson],
        [ConflictReason], [Status], [ResolutionNotes], [DetectedAtUtc], [ResolvedAtUtc], [ResolvedBy]
    )
    VALUES (
        source.[Id], source.[WorkOrderId], source.[DeviceId], source.[ClientPayloadJson], source.[ServerSnapshotJson],
        source.[ConflictReason], source.[Status], source.[ResolutionNotes], source.[DetectedAtUtc], source.[ResolvedAtUtc], source.[ResolvedBy]
    );
GO
