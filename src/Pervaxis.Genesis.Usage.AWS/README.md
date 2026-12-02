# Pervaxis.Genesis.Usage.AWS

DynamoDB-backed `ITenantUsageLedger`. Each change is a conditional write, retried on conflict. The tenant comes from `ITenantContext`; no method takes a tenant ID. Register with `AddGenesisDynamoDbUsage`.
