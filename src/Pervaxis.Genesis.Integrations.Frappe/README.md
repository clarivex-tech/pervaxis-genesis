# Pervaxis.Genesis.Integrations.Frappe

Generic REST connector for Frappe (`/api/resource/{doctype}`). It contains no business DocTypes or product logic. Products decide the DocType names, the fields they need, and how tenants are scoped.

## What it provides

- **Token auth.** Sends `Authorization: token {ApiKey}:{ApiSecret}` on every call.
- **Operations.** `GetDocumentAsync`, `ListDocumentsAsync` (fields, filters, ordering, paging), `CreateDocumentAsync`, `UpdateDocumentAsync`, `DeleteDocumentAsync`.
- **Retries and circuit breaker.** Uses the shared Genesis resilience pipeline. Retries network errors, timeouts, HTTP 408, 429 and 5xx.
- **Error mapping.**
  - `FrappeApiException`: a permanent rejection (4xx). It carries the status code and Frappe's exception class name, never the response body, because bodies can contain personal data.
  - `FrappeUnavailableException`: Frappe is unreachable or still failing after retries. Treat it as a temporary outage.
  - `GetDocumentAsync` returns `null` on HTTP 404.
- **Observability.** A `frappe.request` span per call, the `genesis.frappe.operations` counter, and the `genesis.frappe.operation.duration` histogram, tagged by operation and outcome.

## Configuration

```json
"Frappe": {
  "BaseUrl": "https://your-site.frappe.cloud",
  "ApiKey": "",
  "ApiSecret": "",
  "RequestTimeoutSeconds": 30,
  "Resilience": { "RetryCount": 3 }
}
```

Set `ApiKey` and `ApiSecret` from Secrets Manager in deployed environments. Never commit them.

## Registration

```csharp
services.AddGenesisFrappe(configuration.GetSection("Frappe"));
```

Inject `IFrappeClient`. The connector sends requests exactly as given, so pass Frappe's own field names (for example `first_name`).

## Tenant scoping

The connector does not add tenant filters. The product must pass a company or tenant filter on every query, and must set the company itself from the verified token, never from the request body.
