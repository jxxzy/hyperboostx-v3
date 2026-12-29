# Feature contract inventory

`HyperBoostX.App.FeatureContractRegistry` is the first machine-readable contract layer between the 73-route navigation catalog and implementation evidence. It creates one `FeatureContract` per route and one `SubfeatureContract` per navigation feature entry.

The contract records route identity, workspace surface, read-only/mutating intent, required permission, supported Windows scope, verification/recovery text, evidence path, and current route support. It is deliberately conservative:

- `Limited` contracts have no automatic behavioral evidence and are returned by `GapsFor`.
- Rendering or navigation tests do not promote a route to `Implemented`.
- Provider-specific `ActionId`, integration, recovery, and UI automation evidence must be added to each subfeature as its vertical slice is completed.
- The registry is an audit/validation boundary, not a substitute for provider behavior.

The registry currently validates 73 unique route contracts and 12 Limited contracts. Its next use is to drive per-route command/provider/evidence completion without changing status labels prematurely.
