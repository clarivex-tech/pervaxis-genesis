# Pervaxis.Genesis.Entitlements

Module and feature switches per tenant and per role.

- **Catalog (code):** each product registers its modules and features at startup with `AddGenesisEntitlements<TContext>(...)`. The code is the record of what exists.
- **Platform admin:** `SetModuleEnabledAsync` turns a module on or off for a tenant.
- **Tenant admin:** `SetRoleFeatureAsync` grants or revokes a feature for a role within a tenant.
- **Check:** `IsEnabledAsync(tenant, roles, feature)` is true only when the module is on for the tenant and a role is granted the feature. Default is off.
- **Storage:** EF Core tables `entitlement_tenant_modules` and `entitlement_role_features`. The host DbContext maps them in `OnModelCreating` with `ConfigureGenesisEntitlements()`, and runs its own migration.

The BFF must check the feature on every request. The UI only hides what is off.
