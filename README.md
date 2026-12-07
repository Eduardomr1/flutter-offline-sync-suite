# Flutter Offline Sync Suite (`FieldSync`)

[![CI — Backend (.NET 9) & Mobile (Flutter 3)](https://github.com/Eduardomr1/flutter-offline-sync-suite/actions/workflows/ci.yml/badge.svg)](https://github.com/Eduardomr1/flutter-offline-sync-suite/actions/workflows/ci.yml)
![.NET 9](https://img.shields.io/badge/.NET-9.0-512BD4?logo=dotnet&logoColor=white)
![Flutter 3](https://img.shields.io/badge/Flutter-3.x%20%7C%20Dart%203-02569B?logo=flutter&logoColor=white)
![SQL Server 2022](https://img.shields.io/badge/SQL%20Server-2022%20%7C%20SQLite%20Drift-CC2927?logo=microsoftsqlserver&logoColor=white)

A production-grade, **local-first offline synchronization suite** for field-service operations, pairing a **Flutter 3 + Drift SQLite + Riverpod** mobile application with a **Clean Architecture .NET 9** synchronization API backed by **SQL Server** (EF Core 9 + Dapper).

![FieldSync Mobile Preview](docs/mobile-sync-preview.svg)

---

## Core Engineering Highlights

- **100% Offline-First Mobile UX**: Technicians create, update, inspect checklists, capture GPS coordinates, and soft-delete field work orders with zero network connectivity; every local write commits atomically alongside an outbox mutation record in Drift SQLite.
- **ACID Idempotent Batch Push (`POST /api/v1/sync/push`)**: Processes device outbox queues inside a database transaction, enforcing idempotency via unique `ClientMutationId` keys so retried deliveries return `DuplicateIgnored` without duplicating data or drifting versions.
- **Deterministic Optimistic Conflict Resolution & Audit Trail**: Detects version divergence (`BaseVersion != ServerVersion`), records pending conflicts with full client/server JSON snapshots in `sync.SyncConflicts`, and applies explicit resolution policies (`ServerWins`, `ClientWins`, `MergeNotes`) with idempotent double-resolution protection (`409 Conflict` RFC 7807) and mobile review UI.
- **Incremental Delta & Tombstone Pull (`GET /api/v1/sync/pull`)**: Streams only changed rows since `sinceUtc`, including soft-deleted tombstones (`DeletedAtUtc != null`) so offline devices converge cleanly on deletions.
- **Strict RFC 7807 `application/problem+json`**: Central `GlobalExceptionHandler` + FluentValidation emit standardized Problem Details for validation (`400`), missing entities (`404`), version conflicts (`409`), and unexpected faults (`500`).
- **OpenTelemetry Prometheus Observability (`GET /metrics`)**: Exposes ASP.NET Core, HTTP client, and custom `FieldSync.Sync` domain metrics (`fieldsync.sync.push.batches`, `fieldsync.sync.mutations.*`, `fieldsync.sync.pull.*`) in Prometheus text exposition format for scraping and alerting.
- **Idempotent Database Provisioning**: Re-runnable SQL Server scripts (`sync` schema, unique idempotency index, `(UpdatedAtUtc, Id)` delta sync covering index, `sync.usp_GetDeviceSyncSummary` stored procedure, and `MERGE` seeds).

---

## Architecture & Synchronization Flow

```mermaid
flowchart LR
    subgraph Mobile["Flutter 3 Mobile Client (Offline-First)"]
        UI["Orders UI & Sync Outbox Inspector\n(Riverpod)"]
        DB[("Drift SQLite\nLocalFieldOrders + SyncOutboxEntries")]
        ENGINE["SyncEngine\n(Connectivity Listener + Backoff)"]
        UI -->|Atomic Local Write| DB
        UI -->|Manual Sync / Watch Streams| ENGINE
        ENGINE <-->|Read Due Queue / Reconcile State| DB
    end

    subgraph Backend[".NET 9 Clean Architecture Sync API"]
        API["SyncController & WorkOrdersController\n(RFC 7807 ProblemDetails)"]
        APP["SyncService & WorkOrderService\n(FluentValidation + ACID Batch)"]
        EF["EF Core 9\n(Write Path + Concurrency Tokens)"]
        DAPPER["Dapper Read Repository\n(Delta Pull + Device Metrics)"]
        API --> APP
        APP --> EF
        APP --> DAPPER
    end

    SQL[("SQL Server 2022\nschema: sync")]

    ENGINE -->|POST /api/v1/sync/push| API
    ENGINE -->|GET /api/v1/sync/pull?sinceUtc=...| API
    EF --> SQL
    DAPPER --> SQL
```

### Offline Conflict Resolution & Idempotent Retry Sequence

```mermaid
sequenceDiagram
    autonumber
    participant TechA as Device A (Online)
    participant API as FieldSync API (.NET 9)
    participant DB as SQL Server (sync schema)
    participant TechB as Device B (Offline)

    TechB->>TechB: Edit WO-1001 locally (baseVersion=1)<br/>Enqueue Outbox (ClientMutationId=mut-B1)
    TechA->>API: POST /api/v1/sync/push (Update WO-1001, baseVersion=1)
    API->>DB: BEGIN TRAN -> Update v1 -> v2 + Audit (Applied) -> COMMIT
    API-->>TechA: 200 OK (Outcome=Applied, serverVersion=2)

    Note over TechB: Device B regains connectivity
    TechB->>API: POST /api/v1/sync/push (mut-B1, baseVersion=1, strategy=MergeNotes)
    API->>DB: BEGIN TRAN -> Detect 1 != 2 -> MergeNotes v2 -> v3 + Audit (ConflictResolved)
    API--xTechB: Network timeout before response arrives

    Note over TechB: Exponential backoff retry with SAME ClientMutationId=mut-B1
    TechB->>API: POST /api/v1/sync/push (mut-B1, baseVersion=1)
    API->>DB: Lookup UX_SyncMutationAudits_ClientMutationId -> Already processed
    API-->>TechB: 200 OK (Outcome=DuplicateIgnored, serverVersion=3, serverState)
    TechB->>TechB: Remove mut-B1 from Outbox & overwrite local row with v3
```

---

## Repository Layout

```text
flutter-offline-sync-suite/
├── backend/
│   ├── Directory.Build.props
│   ├── Directory.Packages.props
│   ├── FieldSync.sln
│   ├── src/
│   │   ├── FieldSync.Domain/           # FieldWorkOrder, SyncMutationAudit, conflict policies
│   │   ├── FieldSync.Application/      # ACID SyncService, WorkOrderService, DTOs, FluentValidation
│   │   ├── FieldSync.Infrastructure/   # EF Core 9 (SqlServer/Sqlite), Dapper repo, InitialCreate migration
│   │   └── FieldSync.Api/              # v1 REST endpoints, Swagger, GlobalExceptionHandler (RFC 7807)
│   └── tests/
│       ├── FieldSync.UnitTests/        # Domain & SyncService unit tests
│       └── FieldSync.IntegrationTests/ # WebApplicationFactory SQLite end-to-end tests
├── database/
│   ├── 01_schema_sync.sql              # Idempotent schema, constraints, unique & delta indexes
│   ├── 02_stored_procedures.sql        # sync.usp_GetDeviceSyncSummary & sync.usp_GetDeltaWorkOrders
│   └── 03_seed_data.sql                # MERGE-based idempotent seed data (active + tombstone)
├── mobile/
│   ├── pubspec.yaml
│   ├── lib/
│   │   ├── core/config/                # Environment sync configuration
│   │   ├── core/database/              # Drift SQLite tables & LocalSyncStore implementation
│   │   ├── core/network/               # Typed HTTP client for /api/v1/sync/*
│   │   ├── core/sync/                  # SyncEngine (backoff, idempotency, conflict reconciliation)
│   │   ├── features/orders/            # Riverpod providers, list with sync badges, offline form
│   │   └── features/sync_queue/        # Outbox inspector & manual Sync Now screen
│   └── test/sync_engine_test.dart      # Outbox, idempotency, conflict & tombstone unit tests
├── Dockerfile.api
├── docker-compose.yml
├── .env.example
└── .github/workflows/ci.yml
```

---

## API Reference

| Method | Endpoint | Purpose |
| :--- | :--- | :--- |
| `POST` | `/api/v1/sync/push` | ACID batch outbox processor with `ClientMutationId` idempotency and optimistic version conflict resolution (`ServerWins`, `ClientWins`, `MergeNotes`). |
| `GET` | `/api/v1/sync/pull?sinceUtc=&limit=100` | Incremental delta feed returning updated work orders **and** soft-deleted tombstones (`DeletedAtUtc != null`) alongside `ServerTimestampUtc` and `HasMore`. |
| `GET` | `/api/v1/sync/audit?deviceId=&limit=100` | Audit trail of applied, duplicate-ignored, and conflict-resolved sync mutations per device. |
| `GET` | `/api/v1/sync/summary/{deviceId}` | Aggregated device synchronization telemetry (backed by `sync.usp_GetDeviceSyncSummary` on SQL Server). |
| `GET` | `/api/v1/orders` | Paginated work order listing (`status`, `includeDeleted`, `page`, `pageSize`). |
| `GET` | `/api/v1/orders/{id}` | Retrieve a single work order by GUID. |
| `POST` | `/api/v1/orders` | Direct work order creation (`201 Created`). |
| `PUT` | `/api/v1/orders/{id}` | Optimistically locked work order update (`ExpectedVersion` check returning `409 Conflict` on mismatch). |
| `DELETE` | `/api/v1/orders/{id}?expectedVersion=` | Soft-delete creating a tombstone (`DeletedAtUtc`) for downstream delta propagation. |
| `POST` | `/api/v1/attachments/register` | Idempotent offline field attachment metadata registration (`ClientAttachmentId` + 64-hex SHA-256 verification; `201 Created` / `200 OK` on retry). |
| `GET` | `/api/v1/attachments/order/{workOrderId}` | List verified offline attachments linked to a field work order. |
| `DELETE` | `/api/v1/attachments/{id}` | Remove an attachment metadata record (`204 No Content`). |
| `POST` | `/api/v1/devices/heartbeat` | Upsert device sync telemetry (`Platform`, `AppVersion`, `PendingOutboxCount`, `BatteryPercent`). |
| `GET` | `/api/v1/devices?platform=` | Fleet sync diagnostics list with optional platform filtering (`Android`, `iOS`, `Web`). |
| `GET` | `/api/v1/conflicts?status=` | List offline sync conflict audit records with optional status filter (`Pending`, `ResolvedKeepServer`, `ResolvedKeepClient`, `ResolvedMerged`). |
| `GET` | `/api/v1/conflicts/summary` | Conflict audit metrics by resolution status plus oldest pending conflict timestamp and age in minutes. |
| `POST` | `/api/v1/conflicts` | Record a detected offline sync conflict with client payload and server snapshot JSON (`201 Created`). |
| `POST` | `/api/v1/conflicts/{id}/resolve` | Resolve a pending conflict with strategy (`ServerWins`, `ClientWins`, `MergeNotes`), operator identity, and notes (`200 OK`, `404 Not Found`, or `409 Conflict`). |
| `GET` | `/health` | Readiness & database connectivity health probe. |
| `GET` | `/metrics` | OpenTelemetry Prometheus text exposition endpoint (`FieldSync.Sync` custom sync counters/histograms plus ASP.NET Core & HTTP metrics). |

---

## Local Setup & Execution

### 1. Docker Compose (Full Stack: SQL Server 2022 + Auto-Init + API)

```bash
cp .env.example .env
docker compose up --build
```

Swagger UI is available at `http://localhost:8080/swagger`, health check at `http://localhost:8080/health`, and Prometheus metrics at `http://localhost:8080/metrics`.

### 2. Backend (.NET 9 CLI)

```bash
cd backend
dotnet restore FieldSync.sln
dotnet build FieldSync.sln --configuration Release
dotnet test FieldSync.sln --configuration Release
```

To initialize a local SQL Server / LocalDB instance directly using the idempotent SQL scripts:

```powershell
sqlcmd -S "(localdb)\MSSQLLocalDB" -I -b -Q "IF DB_ID(N'FieldSyncDb') IS NULL CREATE DATABASE [FieldSyncDb];"
sqlcmd -S "(localdb)\MSSQLLocalDB" -d FieldSyncDb -I -b -i database/01_schema_sync.sql
sqlcmd -S "(localdb)\MSSQLLocalDB" -d FieldSyncDb -I -b -i database/02_stored_procedures.sql
sqlcmd -S "(localdb)\MSSQLLocalDB" -d FieldSyncDb -I -b -i database/03_seed_data.sql
```

### 3. Mobile Client (Flutter 3 / Dart 3)

```bash
cd mobile
flutter pub get
dart run build_runner build --delete-conflicting-outputs
flutter analyze
flutter test
flutter run --dart-define=SYNC_API_BASE_URL=http://10.0.2.2:8080
```
