# Payment Gateway API (.NET)

A clean, maintainable Payment Gateway API built in .NET 10 that validates card payment requests, integrates with the acquiring bank simulator, masks sensitive card details, and exposes payment retrieval and health endpoints.

---

## Architecture & Design Decisions

```
Client / Merchant
       │
       ▼
CorrelationIdMiddleware (X-Correlation-ID + W3C TraceId / SpanId log scope)
       │
       ▼
GlobalExceptionHandler (IExceptionHandler -> RFC 9457 ProblemDetails on 502 / 500)
       │
       ▼
PaymentsController (POST /api/payments -> 201 Created / 200 Replay, GET /api/payments/{id})
       │
       ▼
PaymentService (Validate -> Idempotency Check -> Bank Call -> Mask -> Store -> Metrics & Log)
   ├── PostPaymentRequestValidator (Injects TimeProvider for deterministic expiry checks)
   ├── InMemoryIdempotencyStore (IIdempotencyStore deduplicating retries via Idempotency-Key)
   ├── AcquiringBankClient (Typed HttpClient ACL translating to snake_case bank API)
   ├── PaymentsRepository (Thread-safe ConcurrentDictionary in-memory store)
   └── PaymentMetrics (IPaymentMetrics emitting payments.processed via IMeterFactory)
```

### Key Choices
* **Anti-Corruption Layer (`Clients/AcquiringBankClient.cs`):** Isolates the bank simulator's snake_case JSON (`card_number`, `expiry_date` as `MM/YYYY`, `authorization_code`) from our public camelCase API contract.
* **Typed `HttpClient` via `IHttpClientFactory`:** Avoids socket exhaustion and applies an explicit 5-second timeout so a hanging bank endpoint cannot exhaust thread pools.
* **PCI-Safe Data Handling:**
  * `CardNumber` and `Cvv` are accepted as `string` (preserving leading zeros such as `"042"`).
  * Only `CardNumberLastFour` (`string`, preserving leading zeros like `"0017"`) is stored and returned.
  * Full card numbers and CVVs are **never logged**; structured logs record only `PaymentId`, `Status`, `Amount`, `Currency`, `CardNumberLastFour`, `CorrelationId`, and `TraceId`.
* **Deterministic Validation (`TimeProvider`):** Injecting `TimeProvider.System` allows unit and integration tests to pin the current date via `FakeTimeProvider`.
* **Idempotency (`IIdempotencyStore` / `Idempotency-Key`):**
  * Callers can pass an optional `Idempotency-Key` HTTP header on `POST /api/payments`.
  * The first valid request executes against the bank, persists the masked result, and returns `201 Created` (`Location` header).
  * Subsequent retries with the same `Idempotency-Key` short-circuit via `InMemoryIdempotencyStore` and return `200 OK` with the cached response—never calling the acquiring bank a second time.
* **Observability & Outcome Metrics (`Observability/PaymentMetrics.cs`):**
  * `CorrelationIdMiddleware` unifies `X-Correlation-ID` with W3C `TraceId` / `SpanId` in `ILogger.BeginScope` (and `HttpClient` automatically propagates `traceparent` to the bank simulator).
  * `PaymentMetrics` uses .NET's built-in `IMeterFactory` (`Meter("PaymentGateway.Api")`) to emit a `payments.processed` `Counter<long>` tagged with `status` (`Authorized`, `Declined`, `Rejected`) and `currency` (`GBP`, `USD`, `EUR`).
  * Verified in automated tests via `MeterListener` (`PaymentServiceTests`), watchable locally via `dotnet-counters monitor -n PaymentGateway.Api --counters PaymentGateway.Api`, and ready for OpenTelemetry OTLP export in production.
* **Enum Serialization & Shared Status Model:** `PaymentStatus` (`Authorized`, `Declined`, `Rejected`) serializes as strings via `JsonStringEnumConverter`. For a 2-endpoint service, sharing this enum directly on the response DTOs avoids unnecessary mapping boilerplate; in a larger multi-state payment lifecycle (e.g., `Pending3DS`, `RetryScheduled`), we would decouple internal domain states from the public API contract via an explicit mapper.

---

## Assumptions
1. **Supported Currencies:** Validated against 3 ISO 4217 currencies (`GBP`, `USD`, `EUR`), case-sensitive uppercase.
2. **Expiry Date:** The combination of `ExpiryMonth` and `ExpiryYear` must be strictly in the future relative to UTC now (e.g., if today is `2026-11`, `11/2026` is rejected and `12/2026` is accepted).
3. **Bank Unavailability vs. Contract Rejection:** If the acquiring bank returns `5xx` or times out (`AcquiringBankUnavailableException`), the gateway returns `502 Bad Gateway` (`ProblemDetails`). If the bank returns `4xx` or malformed JSON (`AcquiringBankRejectedException`), the gateway returns `500 Internal Server Error` (`ProblemDetails`) without leaking internals. Neither case persists a payment record.
4. **Validation Failures:** Invalid requests return `400 Bad Request` (`ValidationProblemDetails`) without calling the acquiring bank.
5. **Created Resource Response:** Valid requests sent to the bank (`Authorized` or `Declined`) return `201 Created` with a `Location` header pointing to `GET /api/payments/{id}`.

---

## Running & Testing

### 1. Run Automated Tests (No Docker Required)
All 57 unit and `WebApplicationFactory` integration tests use isolated fakes in `test/PaymentGateway.Api.Tests/Fakes/`:
```bash
dotnet test
```

### 2. Run Full Stack with Docker Compose (API + Bank Simulator)
```bash
docker compose up --build
```
* **Payment Gateway API:** `http://localhost:5001` (Swagger UI: `http://localhost:5001/swagger`, Health: `http://localhost:5001/health`)
* **Bank Simulator:** `http://localhost:8080`
* **Bruno Collection:** Open `bruno/` with the `Local` environment to run all 8 pre-configured scenarios (`01-Health` through `08-Post-Payment-Idempotent-Replay`).

### 3. Run API Locally Against Simulator
```bash
docker compose up bank_simulator
dotnet run --project src/PaymentGateway.Api
```

### Example Requests
```bash
# Process a payment (ending in odd digit -> Authorized; even -> Declined; 0 -> 502)
# Including Idempotency-Key ensures retries return 200 OK with the cached payment
curl -X POST http://localhost:5001/api/payments \
  -H "Content-Type: application/json" \
  -H "Idempotency-Key: demo-idem-key-001" \
  -d '{
    "cardNumber": "2222405343248877",
    "expiryMonth": 12,
    "expiryYear": 2027,
    "currency": "GBP",
    "amount": 1050,
    "cvv": "042"
  }'

# Retrieve payment details
curl http://localhost:5001/api/payments/<payment-id>
```

---

## What I Would Add for Production
* **Authentication & Authorization:** Enforce merchant authentication (OAuth 2.0 / API Keys) at the API Gateway / Edge, plus tenant-scoped authorization so a merchant can only retrieve payments belonging to their own `MerchantId`.
* **Idempotency at Scale:** Evolve in-memory `Idempotency-Key` tracking to Redis (`SET NX` + TTL) backed by a database `Pending` row and unique `(MerchantId, IdempotencyKey)` constraint to handle concurrent in-flight races across replicas.
* **Resilience Policies:** Add Polly circuit breakers and bounded retries with jitter on `AcquiringBankClient` (only for safe/idempotent or read operations).
* **Persistence & Outbox:** Replace `ConcurrentDictionary` with PostgreSQL/SQL Server and a Transactional Outbox for reliable event publishing (`PaymentAuthorized` / `PaymentDeclined`).
* **OpenTelemetry Exporter & Load Testing:** Wire `OpenTelemetry.Exporter.OpenTelemetryProtocol` to export traces and `payments.processed` / RED / USE metrics to Datadog/Grafana, and run `k6` sustained load tests to validate throughput and p99 latency.
* **API Versioning:** Favor additive, backward-compatible changes first; introduce URL path (`/api/v1/payments`) or `Api-Version` header versioning when breaking contract changes are unavoidable.
