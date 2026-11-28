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
