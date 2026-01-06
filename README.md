## Enterprise microservices (ASP.NET Core / .NET 8)

This repository is a production-oriented baseline for a 5-microservice enterprise system built with **ASP.NET Core Web API**, **SQL Server (database-per-service)**, and an **API Gateway (YARP)**.

### Architecture goals (non-negotiable)

- **5 independent services** with **Clean Architecture** boundaries per service:
  - `Api` (HTTP boundary) → `Application` (use-cases) → `Domain` (business rules) → `Infrastructure` (EF Core, external I/O)
- **JWT authentication + role-based authorization** (issued by Identity, validated by all services)
- **Database per service** (SQL Server) with EF Core migrations
- **Service-to-service communication**
  - **HTTP** for synchronous requests (e.g., Order → Inventory)
  - **Event-driven** via RabbitMQ + an **EF Core Outbox** publisher (for reliable publishing)
- **Centralized logging** (Serilog + Seq)
- **Health checks** (`/health/live`, `/health/ready`)
- **Docker / docker-compose** for local orchestration

---

## Solution layout (real-world)

### Top-level

- `src/Gateway/Yarp.Gateway`: API gateway (YARP reverse proxy)
- `src/Services/*`: 5 microservices
- `building-blocks/*`: shared infrastructure primitives (auth/logging/health/event bus/web defaults)
- `contracts/Contracts`: integration event contracts (shared message schema only)
- `docker-compose.yml`: local dev orchestration (SQL Server per service, RabbitMQ, Seq, gateway)

### Service structure (example)

- `src/Services/Product/`
  - `Product.Api`: controllers, auth, middleware, OpenAPI, health endpoints
  - `Product.Application`: use-cases, DTOs, interfaces
  - `Product.Domain`: entities and business rules
  - `Product.Infrastructure`: EF Core DbContext, repositories, external integrations

---

## Responsibilities per service

### 1) Identity Service

- **Owns authentication and identity lifecycle**
  - user registration, login, password policies, lockout, role assignment
- **Issues JWT access tokens** signed with a shared symmetric key (for this baseline)
- **Seeds roles and an admin** for local development

### 2) Product Service

- Owns the **product catalog** (SKU, name, price, active flag)
- Enforces **Admin-only** modifications and authenticated reads (configurable)

### 3) Inventory Service (planned)

- Owns **stock levels** per product
- Synchronous **reservation API** used by Order
- Publishes inventory-related integration events (e.g., `StockReserved`, `StockReservationFailed`)

### 4) Order Service (planned)

- Owns order creation/queries and order lifecycle state transitions
- Performs **synchronous inventory reservation** then persists order
- Publishes `OrderCreatedIntegrationEvent` via **Outbox** for reliable delivery

### 5) Notification Service (planned)

- Subscribes to integration events (e.g., `OrderCreatedIntegrationEvent`)
- Persists notifications and sends messages (email/SMS/push) via provider adapters
- Exposes a query API for notification history and delivery status

---

## Shared building blocks (cross-cutting)

- `BuildingBlocks.Auth`: JWT validation + `ICurrentUser`
- `BuildingBlocks.Logging`: Serilog defaults + Seq sink
- `BuildingBlocks.HealthChecks`: standardized live/ready endpoints + SQL/RabbitMQ checks
- `BuildingBlocks.EventBus`: RabbitMQ pub/sub + **EF Core Outbox** primitives
- `BuildingBlocks.Web`: problem details + exception handling middleware

---

## Running locally (Docker)

### Prereqs

- Docker + Docker Compose

### Start the stack

```bash
docker compose up --build
```

### Default ports

- **Gateway**: `http://localhost:5000`
- **Identity API**: `http://localhost:5101`
- **Product API**: `http://localhost:5102`
- **Seq**: `http://localhost:5341`
- **RabbitMQ Management**: `http://localhost:15672` (guest/guest)

### Health checks

- Gateway: `GET /health/live`, `GET /health/ready`
- Identity/Product: `GET /health/live`, `GET /health/ready`

---

## Implementation plan (step-by-step, production grade)

### Phase 1 — Platform baseline (gateway + shared infra)

- Standardize **repo conventions**: central package management, analyzers, editorconfig, dockerignore
- Implement and validate cross-cutting libraries:
  - structured logging + correlation IDs
  - problem-details error handling
  - health checks and readiness probes
  - JWT auth and role policies
  - RabbitMQ event bus + Outbox
- Gateway:
  - YARP routes/clusters
  - authentication at edge (optional policy per route)
  - rate limiting (optional), request size limits, header sanitization

### Phase 2 — Identity Service (auth source of truth)

- ASP.NET Core Identity (EF Core SQL Server)
- JWT token issuance:
  - issuer/audience/clock skew
  - role claims
  - key management strategy (KMS/KeyVault in production)
- Seed roles + admin user (dev only)
- Security hardening:
  - lockout, password rules, audit logging
  - refresh tokens (recommended next)

### Phase 3 — Domain services (Product/Inventory/Order/Notification)

- Each service:
  - domain model + use-cases
  - DTOs + AutoMapper profiles
  - EF Core DbContext + migrations
  - role-based authorization at controller boundary
- Order/Inventory:
  - synchronous reservation API with idempotency keys
  - publish order events via outbox; consume in Notification

### Phase 4 — Operations & production readiness

- Observability:
  - OpenTelemetry traces/metrics (optional but recommended)
  - distributed correlation across gateway and services
- Reliability:
  - retries/timeouts/circuit breakers for HTTP clients
  - poison message handling + dead-letter queues
  - outbox backoff + monitoring dashboards
- Security:
  - secrets management, rotation, JWT key storage, TLS
  - service-to-service auth (mTLS or token exchange)

---

## Notes

- This baseline is intentionally structured for enterprise evolution (outbox, subscriptions registry, strict layering).
- Replace the JWT signing key and SQL passwords before any real deployment.

