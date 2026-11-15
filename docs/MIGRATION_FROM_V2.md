# Migration from V1/V2 and V3 beta

Install v3 alongside the older program. It uses a distinct install registration and `%LOCALAPPDATA%\HyperBoostX\v3` data root. No old program files are overwritten, no old Flask service is imported and no legacy backup is assumed valid.

The legacy audit found `disable_startup_item` and `enable_startup_item` returning True without a state change in V1. Such records cannot safely become verified v3 restore records. Review old changes in their original tool and verify Windows state directly.

Automatic import of old preferences, profiles, secrets and restore data is not implemented. Only new changes performed by the v3 engine have v3 ownership and rollback guarantees.
