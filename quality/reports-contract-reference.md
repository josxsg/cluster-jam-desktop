# Reports client contract reference

This is an implementation-derived integration reference, **not a versioned
OpenAPI export or a replacement backend contract**. No Reports snapshot exists
under `contracts/openapi/` in the reviewed checkout. The desktop tests use
response fixtures derived from the sources below; they cannot detect a later
backend change automatically or prove integrated acceptance.

Reference repository: `AngelPuch/cluster-jam`, commit
`6637fa48c0666644e65ea7171c51823b7775b137`. The Reports source and OpenAPI directories
had no local changes when reviewed. Only public source/documentation was read.

Sources relative to that backend repository:

- `services/reportsService/src/interfaces/http/financial-report.controller.ts`
- `services/reportsService/src/interfaces/http/financial-report.response.ts`
- `services/reportsService/src/interfaces/http/order-reports.controller.ts`
- `services/reportsService/src/interfaces/http/order-reports.response.ts`
- `services/reportsService/src/interfaces/http/problem-details.filter.ts`
- `services/reportsService/src/application/report-interval.ts`
- `services/reportsService/src/application/financial-report.ts`
- `services/reportsService/src/application/order-reports.ts`
- `services/reportsService/src/infrastructure/database/typeorm-financial-report.store.ts`
- `services/reportsService/src/infrastructure/database/typeorm-order-reports.store.ts`
- `services/reportsService/test/financial-report.test.cjs`
- `services/reportsService/test/reports-http-and-security.test.cjs`
- `services/reportsService/test/reports-stores.test.cjs`
- `services/reportsService/README.md`

## Common boundary

All three operations require a verified administrator Bearer token. Queries use
inclusive `from`/`to` calendar dates (`yyyy-MM-dd`) in `America/Mexico_City`, covering
1–366 days. Backend defaults are the last 30 days; the desktop computes the same
Mexico-local default with `TimeProvider` and sends both dates explicitly. It does
not convert selected calendar days to UTC request instants. Garment `limit` is
1–100, default 10. No customer ID or client-side financial/status filter is sent.

Metadata includes the requested interval, `generatedAt`, `consistency: eventual`
and `dataScope: receivedEvents`. Order metrics additionally use
`stateBasis: latestReceivedVersion`. Last-processing timestamps are nullable:
`lastEventProcessedAt` for finance and `lastOrderProcessedAt` for order metrics.
They describe processing freshness, not a guarantee of zero broker lag or complete
earlier history. Each query has its own snapshot/generation time; there is no
atomic combined snapshot across the three responses.

The existing transport handles RFC 9457 errors and trace headers. Reports omits
the `code` field, so the transport produces `HTTP_<status>`. UI mapping uses HTTP
status: 401 authentication, 403 permissions, 422 invalid interval/limit, 503
unavailable storage/schema/authentication keys. Reads can use the existing single
session-renewal retry; no automatic polling or business writes are introduced.

## Operations and meaning

| GET route | Response fields used | Meaning |
| --- | --- | --- |
| `/api/v1/reports/financial` | `interval.currency`, `totals`, `daily`, `generatedAt`, `lastEventProcessedAt`, consistency/scope and availability | Real confirmed payments and completed refunds by their own confirmation dates; includes actual cash movements even if an order is cancelled. |
| `/api/v1/reports/orders` | `totalOrders`, six `byStatus` entries, metadata and `dateBasis: orderCreatedAt` | Orders created within the interval grouped by latest received state; includes unpaid/cancelled orders, not historical state-as-of. |
| `/api/v1/reports/garments` | `limit`, `items`, metadata, `dateBasis: paymentConfirmedAt`, `rankingMetric: netPaidUnits`, included states/refund rule | Paid units grouped by product across variants, requiring CONFIRMADO/PRODUCCION/LISTO/ENTREGADO and excluding any received completed full refund, even outside the selected dates. |

Financial `totals` and each `daily` item contain `confirmedPaymentsCents`,
`completedRefundsCents`, `netCashFlowCents`, `paymentCount`, `refundCount`; daily
items also contain `date`. The store emits every day in ascending order, including
zeros. Availability is `orderMetrics: true`, `cancelledOrderFiltering: false`.
Cash amounts are **JSON strings of exact integer cents**; net cash flow can be
negative. Counts are JSON integers bounded by JavaScript's safe-integer limit.

Ranking items contain `productId`, `productName`, `garmentType`, `quantity` as an
exact nonnegative integer **JSON string**, and `paidOrderCount` as a positive JSON
integer. Names/types come from the latest eligible paid historical line. There
is no monetary amount per garment: prototype A14's monetary column cannot be
filled from this endpoint and is deliberately absent from the desktop table.

## Desktop mapping and acceptance

- `ReportsHttpClient` validates interval/time zone, required metadata, numeric
  types, MXN, enum/semantic markers, daily continuity and ranking identity/limit.
- Monetary aggregates and quantities use `BigInteger`, not `double`, `long`
  truncation or `decimal` limits. Exact cents are formatted by quotient/remainder.
  Financial totals, refunds and ranking rules are not recomputed in the client.
- Independent panels distinguish loading, valid zero/empty data and errors.
  Changing filters or ending the session clears results and invalidates late
  responses; previously loaded figures cannot remain under a different interval.
- Finance's returned daily series is available to the following dashboard branch;
  it does not require a new backend endpoint.

Automated HTTP fixtures, behavior tests and WPF STA rendering complement real
acceptance. For integrated QA, agree an administrator account, HTTPS gateway and
received test events; inspect a known interval, empty interval, refund-only day,
order states, paid/refunded garment eligibility, independent failure/recovery,
refresh and logout. Starting containers, changing projections or replaying events
is an explicit environment operation and was not performed by this desktop change.
