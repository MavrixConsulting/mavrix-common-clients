# Changelog

All notable changes to this project will be documented in this file.

The format is based on Keep a Changelog (https://keepachangelog.com/en/1.1.0/) and this project adheres to Semantic Versioning.

## [Unreleased]
### Added
- Keyed Dataverse clients, repositories, and batch services for applications connecting to multiple environments, with named configuration, startup validation, and per-key serializer options.
- Optional keyed continuation-token pagers with per-key lifetimes and token isolation.
- Companion `Mavrix.Common.Dataverse.Testing` package with an execution context builder (in-memory contexts and Dataverse JSON message bodies via `BuildJson()`) and a typed recording change set, without Service Bus or test-framework dependencies.
- Public `DataverseBatchBuilder` constructor for composition with a custom or substituted batch executor.

### Changed
- **Breaking (2.0.0):** `IDataverseBatchService.CreateChangeSet` now returns `IDataverseChangeSet` rather than the sealed concrete builder, enabling fluent change set substitution. The concrete service retains its concrete return type.
- Build and release workflows now build, test and pack the companion testing package alongside the main package using .NET 10.

## [1.0.7] - 2026-02-25
### Added
- Introduced atomic Dataverse batch change set support via `IDataverseBatchService`, `DataverseBatchService`, and fluent `DataverseBatchBuilder`.
- Added `DataverseBatchOperation` and parsed batch response models (`DataverseBatchResult`, `DataverseBatchOperationResult`) for ordered per-operation outcomes and created entity ID lookup by `content-id`.
- Added `DataverseKey` as a first-class key type supporting GUID, alternate key, composite alternate key, and raw OData key expression scenarios.

### Changed
- Expanded README documentation for the new batch feature, including fluent change set usage and direct operation patterns.
- Expanded README guidance for `DataverseKey` usage across repositories, lookups, and batch operations.

## [1.0.6] - 2026-02-23
### Changed
- Expanded README documentation for `Lookup<T>` usage, including DTO property definitions and assignment patterns (GUID, nullable GUID, alternate key, and raw key expression).

## [1.0.1] - 2025-10-03
### Added
- Centralized `JsonSerializerOptions` with shared configuration and customization hooks.
- `DataverseJsonSerializerOptionsFactory` to build default serializer options.
- `IDataverseJsonSerializerOptionsConfigurator` interface for pluggable serializer customization.
- `AddDataverseJsonSerializerConfigurator` extension method.
- README documentation for JSON serialization customization.

### Changed
- `DataverseRepository<T>` now receives `JsonSerializerOptions` via DI instead of constructing internally.

## [1.0.0] - 2025-10-02
### Added
- Initial release with HTTP client, repository pattern, query builder, DTO base, execution context models, retry & logging helpers.
