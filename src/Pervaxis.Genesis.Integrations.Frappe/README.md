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
  "SecretId": "arn:aws:secretsmanager:us-east-1:123456789012:secret:frappe-abc",
  "RequestTimeoutSeconds": 30,
  "Resilience": { "RetryCount": 3 }
}
```

The credentials live in one Secrets Manager secret as JSON, with two fields:

```json
{ "apiKey": "<integration user API key>", "apiSecret": "<integration user API secret>" }
```

- **Deployed environments:** set `SecretId` (ARN or name). The connector reads the secret once at startup. A missing or malformed secret stops the host from starting, so the problem shows at deploy time, not on the first Frappe call.
- **Local development only:** `ApiKey` and `ApiSecret` can be set directly instead. Never commit them. `SecretId` takes precedence when both are set.
- The connector needs `IAmazonSecretsManager` in the container. The Forge print registers it.

## Registration

```csharp
services.AddGenesisFrappe(configuration.GetSection("Frappe"));
```

Inject `IFrappeClient`. The connector sends requests exactly as given, so pass Frappe's own field names (for example `first_name`).

## Tenant scoping

The connector does not add tenant filters. The product must pass a company or tenant filter on every query, and must set the company itself from the verified token, never from the request body.
